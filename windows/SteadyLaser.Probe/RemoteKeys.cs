using System.ComponentModel;
using System.Runtime.InteropServices;
using SteadyLaser.Core;

namespace SteadyLaser.Probe;

/// <summary>
/// Watches what Norwii devices type and click, through Raw Input. Keys from
/// any other device are dropped on the spot: neither shown nor written down.
///
/// The keyboard hook is there for one question: when an app wants to swallow
/// the remote's Ctrl+L, does Windows ask the hook before Raw Input has said
/// which device it came from? It only looks at L and A with Ctrl.
/// </summary>
internal sealed class RemoteKeys : IDisposable
{
    private readonly nint _hwnd;
    private readonly Native.HookProc _hookProc;
    private readonly nint _hook;
    private readonly Dictionary<nint, HidCollection?> _devices = [];
    private double _hookSawLetterAt = double.NaN;

    public event Action<string>? Seen;
    public event Action<int, bool, bool>? Key;
    public int Moves { get; private set; }

    public RemoteKeys(nint hwnd)
    {
        _hwnd = hwnd;
        Register(Native.RIDEV_INPUTSINK, hwnd);
        _hookProc = Hook;
        const int WH_KEYBOARD_LL = 13;
        _hook = Native.SetWindowsHookExW(WH_KEYBOARD_LL, _hookProc, Native.GetModuleHandleW(null), 0);
        if (_hook == 0) Report.Log($"keyboard hook failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
    }

    private static void Register(uint flags, nint target)
    {
        Native.RAWINPUTDEVICE[] devices =
        [
            new() { UsagePage = 1, Usage = 6, Flags = flags, Target = target },   // keyboards
            new() { UsagePage = 1, Usage = 2, Flags = flags, Target = target },   // mice
        ];
        if (!Native.RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>()))
            Report.Log($"raw input registration failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
    }

    private nint Hook(int code, nint w, nint l)
    {
        if (code >= 0 && w is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN && Marshal.ReadInt32(l) is 0x4C or 0x41
            && Native.GetAsyncKeyState(0x11) < 0)
            _hookSawLetterAt = Report.Now;
        return Native.CallNextHookEx(_hook, code, w, l);
    }

    /// <summary>For WM_INPUT.</summary>
    public void Input(nint handle)
    {
        const int header = 24;   // RAWINPUTHEADER on 64-bit Windows
        uint size = 0;
        Native.GetRawInputData(handle, Native.RID_INPUT, null, ref size, header);
        if (size < header) return;
        var data = new byte[size];
        if (Native.GetRawInputData(handle, Native.RID_INPUT, data, ref size, header) != size) return;

        var device = Device((nint)BitConverter.ToInt64(data, 8));
        if (device?.Vendor != DongleProtocol.VendorId) return;
        var body = data.AsSpan(header);
        if (BitConverter.ToUInt32(data, 0) == 1)
        {
            // RAWKEYBOARD: MakeCode, Flags (1 up, 2 E0), Reserved, VKey
            int scan = BitConverter.ToUInt16(body), flags = BitConverter.ToUInt16(body[2..]), vk = BitConverter.ToUInt16(body[6..]);
            bool down = (flags & 1) == 0, extended = (flags & 2) != 0;
            var order = "";
            if (down && vk is 0x4C or 0x41)
            {
                var wait = (Report.Now - _hookSawLetterAt) * 1000;
                order = wait is >= 0 and < 200 ? $"  [hook came {wait:0.0} ms before]" : "  [hook not yet]";
                _hookSawLetterAt = double.NaN;
            }
            Seen?.Invoke($"{device.Product:X4} key vk {vk:X2} scan {(extended ? "E0 " : "")}{scan:X2} {(down ? "down" : "up")}{order}");
            Key?.Invoke(scan, extended, down);
        }
        else
        {
            // RAWMOUSE: usFlags, pad, usButtonFlags, usButtonData, ulRawButtons, lLastX, lLastY
            var buttons = BitConverter.ToUInt16(body[4..]);
            if (buttons != 0) Seen?.Invoke($"{device.Product:X4} mouse buttons {buttons:X4}");
            else Moves++;
        }
    }

    private HidCollection? Device(nint handle)
    {
        if (_devices.TryGetValue(handle, out var known)) return known;
        HidCollection? device = null;
        uint length = 0;
        Native.GetRawInputDeviceInfoW(handle, Native.RIDI_DEVICENAME, null, ref length);
        if (length > 0)
        {
            var name = new char[length];
            if (Native.GetRawInputDeviceInfoW(handle, Native.RIDI_DEVICENAME, name, ref length) != uint.MaxValue)
                device = HidCollection.Read(new string(name).TrimEnd('\0'));
        }
        return _devices[handle] = device;
    }

    public void Dispose()
    {
        Register(Native.RIDEV_REMOVE, 0);
        if (_hook != 0) Native.UnhookWindowsHookEx(_hook);
    }
}
