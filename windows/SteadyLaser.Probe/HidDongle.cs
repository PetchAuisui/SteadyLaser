using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SteadyLaser.Core;

namespace SteadyLaser.Probe;

/// <summary>One HID collection. Windows shows each top-level collection of an
/// interface as a device of its own, so the dongle is several of these.</summary>
internal sealed record HidCollection(string Path, int Vendor, int Product, string Name, Native.HIDP_CAPS Caps)
{
    public bool IsVendorPage => Caps.UsagePage >= 0xFF00;

    public override string ToString() =>
        $"{Vendor:X4}:{Product:X4} \"{Name}\" usage {Caps.UsagePage:X4}/{Caps.Usage:X2}, " +
        $"reports in {Caps.InputReportByteLength} out {Caps.OutputReportByteLength} feature {Caps.FeatureReportByteLength}";

    public static SafeFileHandle Open(string path, uint access)
    {
        const uint shareReadWrite = 3, openExisting = 3;
        return Native.CreateFileW(path, access, shareReadWrite, 0, openExisting, 0, 0);
    }

    /// <summary>Every collection of <paramref name="vendor"/>. They're opened
    /// without access, which works for keyboards and mice too.</summary>
    public static List<HidCollection> Find(int vendor)
    {
        var found = new List<HidCollection>();
        Native.HidD_GetHidGuid(out var hid);
        const uint presentInterfaces = 0x12;
        var set = Native.SetupDiGetClassDevsW(ref hid, null, 0, presentInterfaces);
        if (set == -1) throw new Win32Exception();
        try
        {
            var data = new Native.SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<Native.SP_DEVICE_INTERFACE_DATA>() };
            for (uint i = 0; Native.SetupDiEnumDeviceInterfaces(set, 0, ref hid, i, ref data); i++)
                if (PathOf(set, ref data) is { } path && Read(path) is { } c && c.Vendor == vendor)
                    found.Add(c);
        }
        finally
        {
            Native.SetupDiDestroyDeviceInfoList(set);
        }
        return found;
    }

    private static string? PathOf(nint set, ref Native.SP_DEVICE_INTERFACE_DATA data)
    {
        Native.SetupDiGetDeviceInterfaceDetailW(set, ref data, 0, 0, out var size, 0);
        if (size == 0) return null;
        var detail = Marshal.AllocHGlobal((int)size);
        try
        {
            Marshal.WriteInt32(detail, 8);   // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W on 64-bit Windows
            return Native.SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, size, out _, 0)
                ? Marshal.PtrToStringUni(detail + 4) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    public static HidCollection? Read(string path)
    {
        using var h = Open(path, 0);
        var a = new Native.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<Native.HIDD_ATTRIBUTES>() };
        if (h.IsInvalid || !Native.HidD_GetAttributes(h, ref a)) return null;
        Native.HIDP_CAPS caps = default;
        if (Native.HidD_GetPreparsedData(h, out var parsed))
        {
            if (Native.HidP_GetCaps(parsed, out var c) == Native.HIDP_STATUS_SUCCESS) caps = c;
            Native.HidD_FreePreparsedData(parsed);
        }
        var name = new byte[254];
        var text = Native.HidD_GetProductString(h, name, name.Length) ? Encoding.Unicode.GetString(name).Split('\0')[0] : "";
        return new HidCollection(path, a.VendorID, a.ProductID, text, caps);
    }
}

/// <summary>Reads and writes the dongle's vendor collections. Each has a
/// handle for reading, which blocks a thread of its own, and one for writing.</summary>
internal sealed class HidDongle : IDisposable
{
    private readonly List<(HidCollection Collection, SafeFileHandle Read, SafeFileHandle Write)> _open = [];
    private volatile bool _closing;

    /// <summary>A report arrived. Called on a background thread.</summary>
    public event Action<byte[]>? Received;

    public bool IsOpen => _open.Count > 0;
    public string Name { get; private set; } = "";

    public void Open(IEnumerable<HidCollection> collections)
    {
        foreach (var c in collections)
        {
            var read = HidCollection.Open(c.Path, Native.GENERIC_READ);
            var readError = read.IsInvalid ? LastError() : "ok";
            var write = HidCollection.Open(c.Path, Native.GENERIC_WRITE);
            var writeError = write.IsInvalid ? LastError() : "ok";
            Report.Log($"open {c}: read {readError}, write {writeError}");
            if (read.IsInvalid && write.IsInvalid) continue;
            _open.Add((c, read, write));
            Name = c.Name;
            if (!read.IsInvalid && c.Caps.InputReportByteLength > 0)
                new Thread(() => ReadLoop(c, read)) { IsBackground = true, Name = "dongle" }.Start();
        }
    }

    private static string LastError() => new Win32Exception(Marshal.GetLastWin32Error()).Message;

    private void ReadLoop(HidCollection c, SafeFileHandle handle)
    {
        var buffer = new byte[c.Caps.InputReportByteLength];
        while (!_closing)
        {
            if (!Native.ReadFile(handle, buffer, buffer.Length, out var n, 0))
            {
                if (!_closing) Report.Log($"dongle read ended: {LastError()}");
                return;
            }
            if (n > 0) Received?.Invoke(buffer[..n]);
        }
    }

    /// <summary>Gives a device that doesn't take it a second, not the whole program.</summary>
    public void Send(byte[] report)
    {
        if (!Task.Run(() => Write(report)).Wait(1000)) Report.Log("the dongle hasn't taken that for a second");
    }

    private void Write(byte[] report)
    {
        foreach (var (c, _, write) in _open)
        {
            if (write.IsInvalid || c.Caps.OutputReportByteLength == 0) continue;
            // Windows wants the whole report length the device declares.
            var padded = new byte[Math.Max(c.Caps.OutputReportByteLength, report.Length)];
            report.CopyTo(padded, 0);
            var hex = DongleProtocol.Hex(padded);
            if (Native.WriteFile(write, padded, padded.Length, out _, 0))
            {
                Report.Log($"sent {hex} (WriteFile)");
                continue;
            }
            Report.Log($"WriteFile {hex} failed: {LastError()}");
            var ok = Native.HidD_SetOutputReport(write, padded, padded.Length);
            Report.Log($"HidD_SetOutputReport {hex} -> {(ok ? "ok" : LastError())}");
        }
    }

    public void Dispose()
    {
        _closing = true;
        foreach (var (_, read, write) in _open)
        {
            if (!read.IsInvalid) Native.CancelIoEx(read, 0);   // lets the reading thread go
            read.Dispose();
            write.Dispose();
        }
        _open.Clear();
    }
}
