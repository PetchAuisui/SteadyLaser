using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SteadyLaser.App;

/// <summary>One HID collection. Windows shows each top-level collection of an
/// interface as a device of its own, so the dongle is several of these.</summary>
internal sealed record HidCollection(string Path, int Vendor, int Product, string Name, Native.HIDP_CAPS Caps)
{
    public static SafeFileHandle Open(string path, uint access)
    {
        const uint shareReadWrite = 3, openExisting = 3;
        return Native.CreateFileW(path, access, shareReadWrite, 0, openExisting, 0, 0);
    }

    /// <summary>Every collection of <paramref name="vendor"/> plugged in now.</summary>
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
                if (PathOf(set, ref data) is { } path && Read(path, vendor) is { } c)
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

    /// <summary>Opened without access, which works for keyboards and mice too.
    /// Null for one that isn't HID, or isn't <paramref name="vendor"/>'s: no
    /// more is asked of those.</summary>
    public static HidCollection? Read(string path, int? vendor = null)
    {
        using var h = Open(path, 0);
        var a = new Native.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<Native.HIDD_ATTRIBUTES>() };
        if (h.IsInvalid || !Native.HidD_GetAttributes(h, ref a) || vendor is { } v && a.VendorID != v) return null;
        Native.HIDP_CAPS caps = default;
        if (Native.HidD_GetPreparsedData(h, out var parsed))
        {
            if (Native.HidP_GetCaps(parsed, out var c) == Native.HIDP_STATUS_SUCCESS) caps = c;
            Native.HidD_FreePreparsedData(parsed);
        }
        var name = new byte[254];
        var text = Native.HidD_GetProductString(h, name, name.Length) ? Encoding.Unicode.GetString(name).Split('\0')[0].Trim() : "";
        return new HidCollection(path, a.VendorID, a.ProductID, text, caps);
    }
}
