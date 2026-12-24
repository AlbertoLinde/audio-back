using System.Text.Json.Serialization;

namespace AudioBack.Core.Configuration;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>A global shortcut. Values match the Win32 RegisterHotKey arguments.</summary>
public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey)
{
    public static Hotkey Default { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x78);

    /// <summary>The user chose not to have a global shortcut.</summary>
    public static Hotkey None { get; } = new(HotkeyModifiers.None, 0);

    /// <summary>Letters, digits and function keys, with a modifier unless it is a function key.</summary>
    [JsonIgnore]
    public bool IsValid => IsFunctionKey
        || (Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Windows)) != 0
        && VirtualKey is >= 0x30 and <= 0x5A;

    private bool IsFunctionKey => VirtualKey is >= 0x70 and <= 0x87;

    [JsonIgnore]
    public IReadOnlyList<string> Parts
    {
        get
        {
            var parts = new List<string>();
            if (VirtualKey == 0) return parts;
            if (Modifiers.HasFlag(HotkeyModifiers.Windows)) parts.Add("Win");
            if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
            if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
            if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
            parts.Add(IsFunctionKey ? $"F{VirtualKey - 0x6F}" : ((char)VirtualKey).ToString());
            return parts;
        }
    }
}
