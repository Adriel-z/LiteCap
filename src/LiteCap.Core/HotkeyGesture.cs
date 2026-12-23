using System.Windows.Forms;

namespace LiteCap.Core;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Windows = 0x0008,
    NoRepeat = 0x4000
}

public readonly struct HotkeyGesture : IEquatable<HotkeyGesture>
{
    public Keys Key { get; }
    public bool Control { get; }
    public bool Alt { get; }
    public bool Shift { get; }
    public bool Windows { get; }

    public HotkeyGesture(Keys key, bool control = false, bool alt = false, bool shift = false, bool windows = false)
    {
        Key = key & Keys.KeyCode;
        Control = control;
        Alt = alt;
        Shift = shift;
        Windows = windows;
    }

    public HotkeyModifiers Win32Modifiers
    {
        get
        {
            var m = HotkeyModifiers.NoRepeat;
            if (Alt) m |= HotkeyModifiers.Alt;
            if (Control) m |= HotkeyModifiers.Control;
            if (Shift) m |= HotkeyModifiers.Shift;
            if (Windows) m |= HotkeyModifiers.Windows;
            return m;
        }
    }

    public bool HasModifier => Control || Alt || Shift || Windows;

    public bool IsValid =>
        Key != Keys.None && Key != Keys.KeyCode && !IsModifierKey(Key) &&
        (HasModifier || IsSafeBareKey(Key));

    /// <summary>Unmodified letters, digits and punctuation would hijack normal typing globally.</summary>
    private static bool IsSafeBareKey(Keys key)
    {
        key &= Keys.KeyCode;
        return (key >= Keys.F1 && key <= Keys.F24) ||
               key is Keys.Snapshot or Keys.Pause or Keys.Scroll or Keys.Insert;
    }

    public static bool IsModifierKey(Keys key)
    {
        key &= Keys.KeyCode;
        return key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
            or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu
            or Keys.LWin or Keys.RWin;
    }

    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var tokens = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0) return false;
        bool ctrl = false, alt = false, shift = false, win = false;
        Keys key = Keys.None;

        for (int i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var lower = token.ToLowerInvariant();
            bool isLast = i == tokens.Length - 1;
            switch (lower)
            {
                case "ctrl":
                case "control":
                    if (isLast) return false;
                    ctrl = true;
                    continue;
                case "alt":
                    if (isLast) return false;
                    alt = true;
                    continue;
                case "shift":
                    if (isLast) return false;
                    shift = true;
                    continue;
                case "win":
                case "windows":
                case "super":
                    if (isLast) return false;
                    win = true;
                    continue;
            }

            if (!isLast || key != Keys.None) return false;
            if (!TryParseKey(token, out key)) return false;
        }

        var g = new HotkeyGesture(key, ctrl, alt, shift, win);
        if (!g.IsValid) return false;
        gesture = g;
        return true;
    }

    private static bool TryParseKey(string token, out Keys key)
    {
        key = Keys.None;
        var t = token.Trim();
        if (t.Length == 1)
        {
            char c = char.ToUpperInvariant(t[0]);
            if (c >= 'A' && c <= 'Z') { key = (Keys)((int)Keys.A + (c - 'A')); return true; }
            if (c >= '0' && c <= '9') { key = (Keys)((int)Keys.D0 + (c - '0')); return true; }
        }
        if ((t.StartsWith("F", StringComparison.OrdinalIgnoreCase)) &&
            int.TryParse(t.AsSpan(1), out var fnum) && fnum >= 1 && fnum <= 24)
        {
            key = (Keys)((int)Keys.F1 + (fnum - 1));
            return true;
        }
        var alias = t.ToLowerInvariant() switch
        {
            "printscreen" or "print" or "prtsc" => Keys.Snapshot,
            "ins" => Keys.Insert,
            "del" => Keys.Delete,
            "pgup" => Keys.PageUp,
            "pgdn" => Keys.PageDown,
            "esc" => Keys.Escape,
            "return" => Keys.Enter,
            "back" => Keys.Back,
            "spacebar" => Keys.Space,
            "menu" or "apps" => Keys.Apps,
            "plus" => Keys.Oemplus,
            "minus" => Keys.OemMinus,
            "tilde" => Keys.Oemtilde,
            "comma" => Keys.Oemcomma,
            "period" => Keys.OemPeriod,
            "slash" => Keys.OemQuestion,
            "semicolon" => Keys.OemSemicolon,
            "quote" => Keys.OemQuotes,
            "backslash" => Keys.OemPipe,
            "bracketleft" => Keys.OemOpenBrackets,
            "bracketright" => Keys.OemCloseBrackets,
            _ => Keys.None
        };
        if (alias != Keys.None) { key = alias; return true; }

        if (Enum.TryParse<Keys>(t, true, out var parsed))
        {
            parsed &= Keys.KeyCode;
            if (parsed != Keys.None && !IsModifierKey(parsed))
            {
                key = parsed;
                return true;
            }
        }
        return false;
    }

    public string Format()
    {
        var parts = new List<string>();
        if (Control) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Windows) parts.Add("Win");
        parts.Add(FormatKey(Key));
        return string.Join("+", parts);
    }

    private static string FormatKey(Keys key)
    {
        key &= Keys.KeyCode;
        if (key >= Keys.A && key <= Keys.Z) return ((char)('A' + (key - Keys.A))).ToString();
        if (key >= Keys.D0 && key <= Keys.D9) return ((char)('0' + (key - Keys.D0))).ToString();
        if (key >= Keys.F1 && key <= Keys.F24) return "F" + ((int)(key - Keys.F1) + 1);
        return key switch
        {
            Keys.Snapshot => "PrintScreen",
            Keys.Insert => "Insert",
            Keys.Delete => "Delete",
            Keys.PageUp => "PageUp",
            Keys.PageDown => "PageDown",
            Keys.Escape => "Esc",
            Keys.Enter => "Enter",
            Keys.Back => "Backspace",
            Keys.Oemtilde => "Tilde",
            Keys.OemMinus => "Minus",
            Keys.Oemplus => "Plus",
            Keys.Oemcomma => "Comma",
            Keys.OemPeriod => "Period",
            Keys.OemQuestion => "Slash",
            Keys.OemSemicolon => "Semicolon",
            Keys.OemQuotes => "Quote",
            Keys.OemPipe => "Backslash",
            Keys.OemOpenBrackets => "BracketLeft",
            Keys.OemCloseBrackets => "BracketRight",
            _ => key.ToString()
        };
    }

    public bool Equals(HotkeyGesture other) =>
        Key == other.Key && Control == other.Control && Alt == other.Alt && Shift == other.Shift && Windows == other.Windows;

    public override bool Equals(object? obj) => obj is HotkeyGesture other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Key, Control, Alt, Shift, Windows);
    public override string ToString() => Format();
}
