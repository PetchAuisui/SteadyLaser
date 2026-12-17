using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
/// The Norwii dongle's vendor collection: finds it, keeps it open and passes
/// reports both ways. Reading and writing each have a thread of their own, so
/// a dongle that doesn't answer never holds the app up. Everything is told
/// through <paramref name="post"/>, which brings it to the UI thread.
/// </summary>
internal sealed class DongleDevice(Action<Action> post) : IDisposable
{
    private sealed class Connection(HidCollection collection, SafeFileHandle read, SafeFileHandle write)
    {
        public HidCollection Collection { get; } = collection;
        public SafeFileHandle Read { get; } = read;
        public SafeFileHandle Write { get; } = write;
        public BlockingCollection<byte[]> Outbox { get; } = [];
        public required Thread Reader { get; init; }
        public required Thread Writer { get; init; }
        public volatile bool Closing;
    }

    /// <summary>How long until a dongle that's there but doesn't work is tried again.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(2);

    private readonly Lock _scanning = new();
    private Connection? _open;
    private string? _lastError;
    private int _scansWaiting, _retryWaiting;
    private volatile bool _disposed;

    /// <summary>The dongle is there and open. With its name.</summary>
    public event Action<string>? Attached;
    public event Action? Removed;
    public event Action<byte[]>? Received;

    /// <summary>Looks again for the dongle: at the start, and whenever a device came or went.</summary>
    public void Rescan()
    {
        // One running and one waiting is enough, however many devices came at once.
        if (_disposed || Interlocked.Increment(ref _scansWaiting) > 2)
        {
            Interlocked.Decrement(ref _scansWaiting);
            return;
        }
        Task.Run(() =>
        {
            try
            {
                lock (_scanning) Scan();
            }
            catch (Exception e)
            {
                Log.Error("looking for the dongle", e);
            }
            finally
            {
                Interlocked.Decrement(ref _scansWaiting);
            }
        });
    }

    /// <summary>For when no device has to come or go for the dongle to work again.</summary>
    private void RescanLater()
    {
        if (Interlocked.Exchange(ref _retryWaiting, 1) == 1) return;
        Task.Delay(RetryAfter).ContinueWith(_ =>
        {
            Volatile.Write(ref _retryWaiting, 0);
            Rescan();
        });
    }

    private void Scan()
    {
        if (_disposed) return;
        var found = HidCollection.Find(DongleProtocol.VendorId).Where(c =>
            c.Caps.UsagePage == DongleProtocol.UsagePage && c.Caps.InputReportByteLength > 0 && c.Caps.OutputReportByteLength > 0).ToList();
        if (_open is { } open)
        {
            if (!open.Closing && found.Any(c => c.Path == open.Collection.Path)) return;
            Close(open);
            _open = null;
            post(() => Removed?.Invoke());
        }
        foreach (var c in found)
        {
            if (Open(c) is not { } connection) continue;
            _open = connection;
            post(() => Attached?.Invoke(c.Name));
            return;
        }
        if (found.Count > 0) RescanLater();   // another app may have it for itself
    }

    private Connection? Open(HidCollection c)
    {
        var read = HidCollection.Open(c.Path, Native.GENERIC_READ);
        var error = read.IsInvalid ? LastError() : null;
        var write = HidCollection.Open(c.Path, Native.GENERIC_WRITE);
        error ??= write.IsInvalid ? LastError() : null;
        var isNews = error != _lastError;
        _lastError = error;
        if (error is not null)
        {
            if (isNews) Log.Write($"the dongle couldn't be opened: {error}");
            read.Dispose();
            write.Dispose();
            return null;
        }
        Log.Write($"dongle {c.Vendor:X4}:{c.Product:X4} \"{c.Name}\" open");
        Connection connection = null!;
        connection = new Connection(c, read, write)
        {
            Reader = new Thread(() => ReadLoop(connection)) { IsBackground = true, Name = "dongle in" },
            Writer = new Thread(() => WriteLoop(connection)) { IsBackground = true, Name = "dongle out" },
        };
        connection.Reader.Start();
        connection.Writer.Start();
        return connection;
    }

    private static string LastError() => new Win32Exception(Marshal.GetLastWin32Error()).Message;

    private void ReadLoop(Connection c)
    {
        var buffer = new byte[c.Collection.Caps.InputReportByteLength];
        while (!c.Closing)
        {
            if (!Native.ReadFile(c.Read, buffer, buffer.Length, out var n, 0))
            {
                if (c.Closing) return;
                Log.Write($"the dongle went away: {LastError()}");
                c.Closing = true;
                // Not at once: still listed, it would open and fail again and again.
                // If it was unplugged, Windows says so sooner.
                RescanLater();
                return;
            }
            if (n == 0) continue;
            var report = buffer[..n];
            post(() => Received?.Invoke(report));
        }
    }

    public void Send(byte[] report)
    {
        if (_open is not { } c) return;
        try { c.Outbox.Add(report); }
        catch (InvalidOperationException) { }   // it's being closed
    }

    private static void WriteLoop(Connection c)
    {
        foreach (var report in c.Outbox.GetConsumingEnumerable())
        {
            // Windows wants the whole report length the device declares.
            var padded = new byte[Math.Max(c.Collection.Caps.OutputReportByteLength, report.Length)];
            report.CopyTo(padded, 0);
            if (Native.WriteFile(c.Write, padded, padded.Length, out _, 0)) continue;
            var error = LastError();
            if (c.Closing) return;
            if (!Native.HidD_SetOutputReport(c.Write, padded, padded.Length))
                Log.Write($"the dongle didn't take {DongleProtocol.Hex(padded)}: {error}");
        }
    }

    private static void Close(Connection c)
    {
        c.Outbox.CompleteAdding();
        c.Writer.Join(700);   // what it was told last still goes out
        c.Closing = true;
        for (var tries = 0; tries < 50; tries++)
        {
            // More than once: a read that starts right after it isn't cancelled.
            Native.CancelIoEx(c.Read, 0);
            Native.CancelIoEx(c.Write, 0);
            if (!c.Reader.Join(10) || !c.Writer.Join(10)) continue;
            c.Read.Dispose();
            c.Write.Dispose();
            c.Outbox.Dispose();
            return;
        }
        // Its next call would fail on a closed handle, so they stay open until the app quits.
        Log.Write("the dongle doesn't let go");
    }

    public void Dispose()
    {
        _disposed = true;
        lock (_scanning)
        {
            if (_open is { } c) Close(c);
            _open = null;
        }
    }
}
