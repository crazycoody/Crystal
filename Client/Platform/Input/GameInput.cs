// SPDX-License-Identifier: MIT
using Client.MirControls;
using A = Avalonia.Input;
using UI = Avalonia.Controls;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacInput")]

namespace Client.Platform.Input;

// Preserve the names and virtual-key values stored by Crystal's KeyBinds.ini.
[Flags]
public enum Keys
{
    None = 0, Back = 8, Tab = 9, Clear = 12, Enter = 13, Return = Enter,
    ShiftKey = 16, ControlKey, Menu, Pause, CapsLock, Capital = CapsLock,
    Escape = 27, Space = 32, PageUp, Prior = PageUp, PageDown, Next = PageDown,
    End, Home, Left, Up, Right, Down, Select, Print, Execute, PrintScreen,
    Snapshot = PrintScreen, Insert, Delete, Help,
    D0 = 48, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    A = 65, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    LWin, RWin, Apps, Sleep = 95,
    NumPad0 = 96, NumPad1, NumPad2, NumPad3, NumPad4, NumPad5, NumPad6, NumPad7, NumPad8, NumPad9,
    Multiply, Add, Separator, Subtract, Decimal, Divide,
    F1 = 112, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    F13, F14, F15, F16, F17, F18, F19, F20, F21, F22, F23, F24,
    NumLock = 144, Scroll,
    OemSemicolon = 186, Oem1 = OemSemicolon, Oemplus, Oemcomma, OemMinus, OemPeriod,
    OemQuestion, Oem2 = OemQuestion, Oemtilde, Oem3 = Oemtilde,
    OemOpenBrackets = 219, Oem4 = OemOpenBrackets, OemPipe, Oem5 = OemPipe,
    OemCloseBrackets, Oem6 = OemCloseBrackets, OemQuotes, Oem7 = OemQuotes, Oem8,
    OemBackslash = 226, Oem102 = OemBackslash,
    KeyCode = 0xffff, Shift = 0x10000, Control = 0x20000, Alt = 0x40000, Modifiers = ~KeyCode
}

[Flags]
public enum MouseButtons
{
    None = 0, Left = 0x100000, Right = 0x200000, Middle = 0x400000, XButton1 = 0x800000, XButton2 = 0x1000000
}

public sealed class MouseEventArgs(MouseButtons button, int clicks, int x, int y, int delta) : EventArgs
{
    public MouseButtons Button { get; } = button;
    public int Clicks { get; } = clicks;
    public int X { get; } = x;
    public int Y { get; } = y;
    public int Delta { get; } = delta;
    public Point Location => new(X, Y);
}

public sealed class KeyEventArgs(Keys keyData) : EventArgs
{
    public Keys KeyCode => keyData & Keys.KeyCode;
    public Keys Modifiers => keyData & Keys.Modifiers;
    public bool Shift => (keyData & Keys.Shift) != 0;
    public bool Control => (keyData & Keys.Control) != 0;
    public bool Alt => (keyData & Keys.Alt) != 0;
    public bool Handled { get; set; }
}

public sealed class KeyPressEventArgs(char keyChar) : EventArgs
{
    public char KeyChar { get; } = keyChar;
    public bool Handled { get; set; }
}

public delegate void KeyPressEventHandler(object sender, KeyPressEventArgs e);
public delegate void KeyEventHandler(object sender, KeyEventArgs e);
public delegate void MouseEventHandler(object sender, MouseEventArgs e);

public static class SystemInformation
{
    public const int MouseWheelScrollDelta = 120;
    public static int DoubleClickTime => (int)(GameInput.Window?.PlatformSettings?
        .GetDoubleTapTime(A.PointerType.Mouse).TotalMilliseconds ?? 500);
}

public static class Control
{
    public static Keys ModifierKeys { get; internal set; }
}

internal sealed class WheelInput
{
    // Native trackpads provide fractions of a wheel notch. Crystal dialogs
    // consume whole notches. Do not keep an old scene alive between gestures.
    private readonly WeakReference<MirControl> owner = new(null);
    private double remainder;
    private long last;

    internal void Reset() => remainder = 0;

    internal int Read(MirControl target, double lines, long now)
    {
        if (!double.IsFinite(lines) || lines == 0) return 0;
        if (now - last > 400 || !owner.TryGetTarget(out var previous) || previous != target ||
            Math.Sign(lines) != Math.Sign(remainder))
            Reset();
        owner.SetTarget(target);
        last = now;
        remainder += lines;
        // Allow for rounding in a sequence such as ten 0.1 events.
        double steps = Math.Truncate(remainder + Math.CopySign(1e-9, remainder));
        remainder -= steps;
        if (Math.Abs(remainder) < 1e-9) remainder = 0;
        const int unit = SystemInformation.MouseWheelScrollDelta;
        return (int)Math.Clamp(steps, int.MinValue / unit, int.MaxValue / unit) * unit;
    }
}

public static class GameInput
{
    private static UI.Canvas _overlay;
    private static UI.Control _surface;
    private static readonly List<TextBox> Editors = new();
    public static IReadOnlyList<TextBox> Controls => Editors;
    internal static UI.TopLevel Window => _surface == null ? null : UI.TopLevel.GetTopLevel(_surface);

    public static TextBox ActiveControl
    {
        get => Editors.Find(editor => editor.Focused);
        set
        {
            if (value == null) _surface?.Focus();
            else value.Focus();
        }
    }

    public static void Attach(UI.Canvas overlay, UI.Control gameSurface)
    {
        if (_overlay != null)
            foreach (var editor in Editors) _overlay.Children.Remove(editor);
        _overlay = overlay;
        _surface = gameSurface;
        _surface.Focusable = true;
        foreach (var editor in Editors) _overlay.Children.Add(editor);
    }

    internal static void Add(TextBox editor)
    {
        Editors.Add(editor);
        _overlay?.Children.Add(editor);
    }

    internal static void Remove(TextBox editor)
    {
        if (editor.Focused) ActiveControl = null;
        Editors.Remove(editor);
        _overlay?.Children.Remove(editor);
    }

    // A cached MirControl layer can move or become obscured without redrawing
    // its text boxes. Synchronize in the game tick, independent of texture draws.
    public static void Synchronize()
    {
        if (Editors.Count == 0 || _overlay == null) return;
        var scene = MirScene.ActiveScene;
        var modal = scene?.Controls?.LastOrDefault(c => c.Modal && c.Visible);
        for (int i = Editors.Count - 1; i >= 0; i--)
            ((MirTextBox)Editors[i].Tag).Synchronize(scene, modal);
    }

    public static char? ControlCharacter(Keys key) => key switch
    {
        Keys.Enter or Keys.Escape or Keys.Tab or Keys.Back => (char)key,
        _ => null
    };

    private static readonly Dictionary<A.Key, Keys> KeyMap = Enum.GetValues<A.Key>().Distinct()
        .ToDictionary(key => key, key => key switch
        {
            A.Key.LeftShift or A.Key.RightShift => Keys.ShiftKey,
            A.Key.LeftCtrl or A.Key.RightCtrl => Keys.ControlKey,
            A.Key.LeftAlt or A.Key.RightAlt => Keys.Menu,
            A.Key.OemTilde => Keys.Oem8, // CMain uses Oem8 for the tilde modifier.
            _ => Enum.TryParse<Keys>(key.ToString(), true, out var mapped) ? mapped : Keys.None
        });

    // Native editors and the window share this state: focus and Command may
    // change before the corresponding release reaches the other control.
    private static readonly HashSet<A.Key> commandKeys = new();
    internal static void ResetCommands() => commandKeys.Clear();

    internal static bool IsCommand(A.KeyEventArgs e, bool down)
    {
        if (!OperatingSystem.IsMacOS()) return false;
        bool command = (e.KeyModifiers & A.KeyModifiers.Meta) != 0 || e.Key is A.Key.LWin or A.Key.RWin;
        if (down)
        {
            if (command) commandKeys.Add(e.Key);
            return command || commandKeys.Contains(e.Key);
        }
        if (!commandKeys.Remove(e.Key) && !command) return false;
        // Release an already-held game binding, but never fire a KeyUp action.
        CMain.ReleaseKey(Translate(e));
        return true;
    }

    internal static Keys UpdateModifiers(A.KeyModifiers state)
    {
        Keys modifiers = Keys.None;
        if ((state & A.KeyModifiers.Control) != 0) modifiers |= Keys.Control;
        if ((state & A.KeyModifiers.Alt) != 0) modifiers |= Keys.Alt;
        if ((state & A.KeyModifiers.Shift) != 0) modifiers |= Keys.Shift;
        Control.ModifierKeys = modifiers;
        return modifiers;
    }

    public static KeyEventArgs Translate(A.KeyEventArgs e) =>
        new(KeyMap.GetValueOrDefault(e.Key) | UpdateModifiers(e.KeyModifiers));
}
