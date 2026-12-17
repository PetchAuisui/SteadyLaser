using System.Text.Json.Nodes;

namespace SteadyLaser.Core;

/// <summary>The HID device an event came from. Vendor 0 is one without a USB or
/// Bluetooth ID, such as a laptop's own keyboard.</summary>
public sealed record InputDevice(int VendorId, int ProductId, string Name)
{
    public bool IsNorwii => VendorId == DongleProtocol.VendorId;

    /// <summary>Same maker, so one remote matches whether it comes in through
    /// its USB dongle (3243:0382) or straight over Bluetooth (3243:03A2).
    /// Devices without a vendor ID are matched by name.</summary>
    public bool IsSameMaker(InputDevice other) => VendorId != 0 || other.VendorId != 0
        ? VendorId == other.VendorId
        : Name == other.Name;
}

[Flags]
public enum KeyModifiers { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

/// <summary>A button someone bound to show the laser instead of the Norwii
/// Pointer key, which needs no binding (<see cref="Settings.LaserButton"/> is
/// null then). <paramref name="Device"/> is the one it was learned from.</summary>
public abstract record LaserButton(InputDevice? Device)
{
    /// <summary><paramref name="ScanCode"/> is set 1, with 0xE000 added for an
    /// extended key; it can be a modifier on its own.</summary>
    public sealed record Key(int ScanCode, KeyModifiers Modifiers, string Name, InputDevice? Device) : LaserButton(Device);

    /// <summary>3 is the middle button, 4 and 5 the side ones.</summary>
    public sealed record Mouse(int Button, InputDevice? Device) : LaserButton(Device);

    /// <summary>Whether a button may be bound. A Norwii remote's other keys
    /// send things slides need (Page Up / Down, B, E), and as a laser button
    /// each of their presses would latch the laser on. The same goes for a
    /// plain modifier on the PC's own keyboard: it's in every shortcut.</summary>
    public static bool Allowed(LaserButton button)
    {
        if (button.Device is not { } device) return true;
        if (device.IsNorwii) return false;
        return !(device.VendorId == 0 && button is Key k && IsModifier(k.ScanCode));
    }

    public static bool IsModifier(int scanCode) => scanCode
        is 0x1D or 0xE01D or 0x38 or 0xE038 or 0x2A or 0x36 or 0xE05B or 0xE05C;

    public string Title
    {
        get
        {
            var from = string.IsNullOrEmpty(Device?.Name) ? "" : $" จาก {Device.Name}";
            return this switch
            {
                Key k => k.Name + from,
                Mouse m => $"ปุ่มเมาส์ {m.Button}" + from,
                _ => "",
            };
        }
    }

    public JsonObject ToJson()
    {
        var json = this switch
        {
            Key k => new JsonObject
            {
                ["kind"] = "key", ["scanCode"] = k.ScanCode, ["modifiers"] = (int)k.Modifiers, ["name"] = k.Name,
            },
            Mouse m => new JsonObject { ["kind"] = "mouse", ["button"] = m.Button },
            _ => new JsonObject(),
        };
        if (Device is { } d)
            json["device"] = new JsonObject { ["vendor"] = d.VendorId, ["product"] = d.ProductId, ["name"] = d.Name };
        return json;
    }

    /// <summary>Null for anything that isn't a button this version knows.</summary>
    public static LaserButton? FromJson(JsonNode? json)
    {
        if (json is not JsonObject o) return null;
        InputDevice? device = null;
        if (o["device"] is JsonObject d && Json.Int(d["vendor"]) is { } vendor && Json.Int(d["product"]) is { } product)
            device = new InputDevice(vendor, product, Json.String(d["name"]) ?? "");
        switch (Json.String(o["kind"]))
        {
            case "key" when Json.Int(o["scanCode"]) is { } code && Json.Int(o["modifiers"]) is { } modifiers:
                return new Key(code, (KeyModifiers)modifiers, Json.String(o["name"]) ?? $"scan code {code:X}", device);
            case "mouse" when Json.Int(o["button"]) is { } button:
                return new Mouse(button, device);
            default:
                return null;
        }
    }
}

/// <summary>Reads JSON someone may have edited by hand: the wrong type is null, not an exception.</summary>
internal static class Json
{
    public static int? Int(JsonNode? n) => n is JsonValue v && v.TryGetValue(out int i) ? i : null;
    public static bool? Bool(JsonNode? n) => n is JsonValue v && v.TryGetValue(out bool b) ? b : null;
    public static string? String(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;
}
