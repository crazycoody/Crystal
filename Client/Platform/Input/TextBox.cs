// SPDX-License-Identifier: MIT
using A = Avalonia.Input;
using UI = Avalonia.Controls;

namespace Client.Platform.Input;

// Use the platform text editor for IME composition, password masking, selection,
// native clipboard shortcuts and caret rendering. Only committed text is filtered.
public sealed class TextBox : UI.TextBox
{
    protected override Type StyleKeyOverride => typeof(UI.TextBox);
    public new event KeyEventHandler KeyDown;
    public new event KeyEventHandler KeyUp;
    public event KeyPressEventHandler KeyPress;
    public new event EventHandler TextChanged;

    public bool Focused => IsKeyboardFocusWithin;
    public new string Text { get => base.Text ?? string.Empty; set => base.Text = value ?? string.Empty; }

    public new int SelectionStart
    {
        get => Math.Min(base.SelectionStart, SelectionEnd);
        set
        {
            int length = SelectionLength;
            CaretIndex = Math.Clamp(value, 0, Text.Length);
            base.SelectionStart = CaretIndex;
            SelectionEnd = Math.Min(Text.Length, CaretIndex + length);
        }
    }

    public int SelectionLength
    {
        get => Math.Abs(SelectionEnd - base.SelectionStart);
        set
        {
            int start = SelectionStart;
            CaretIndex = start;
            base.SelectionStart = start;
            SelectionEnd = Math.Clamp(start + value, start, Text.Length);
        }
    }

    public int GetFirstCharIndexFromLine(int line)
    {
        int start = 0;
        for (int i = 0; i < line; i++)
        {
            int end = Text.IndexOf('\n', start);
            if (end == -1) return Text.Length;
            start = end + 1;
        }
        return start;
    }

    public void ScrollToCaret()
    {
        int count = GetLineCount();
        if (count > 0)
            ScrollToLine(Math.Min(count - 1, Text.AsSpan(0, SelectionStart).Count('\n')));
    }

    protected override void OnPropertyChanged(Avalonia.AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Crystal validates account fields synchronously while constructing LoginScene.
        if (change.Property == TextProperty) TextChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(A.KeyEventArgs e)
    {
        if (GameInput.IsCommand(e, true))
        {
            base.OnKeyDown(e);
            return;
        }
        var key = GameInput.Translate(e);
        KeyDown?.Invoke(this, key);
        if (!key.Handled && GameInput.ControlCharacter(key.KeyCode) is char value)
        {
            var press = new KeyPressEventArgs(value);
            KeyPress?.Invoke(this, press);
            key.Handled = press.Handled;
        }
        if (!key.Handled && key.KeyCode == Keys.Tab)
        {
            // LoginScene constructs the password field first. Navigate by visual order.
            var fields = GameInput.Controls.Where(box => box.IsVisible && box.IsEnabled)
                .OrderBy(UI.Canvas.GetTop).ThenBy(UI.Canvas.GetLeft).ToList();
            int index = fields.IndexOf(this);
            if (index >= 0)
            {
                fields[(index + fields.Count + (key.Shift ? -1 : 1)) % fields.Count].Focus();
                key.Handled = true;
            }
        }
        if (key.Handled) e.Handled = true;
        else base.OnKeyDown(e);
    }

    protected override void OnKeyUp(A.KeyEventArgs e)
    {
        if (GameInput.IsCommand(e, false))
        {
            base.OnKeyUp(e);
            return;
        }
        var key = GameInput.Translate(e);
        KeyUp?.Invoke(this, key);
        if (key.Handled) e.Handled = true;
        else base.OnKeyUp(e);
    }

    protected override void OnTextInput(A.TextInputEventArgs e)
    {
        if (e.Text == null) return;
        foreach (char value in e.Text)
        {
            var press = new KeyPressEventArgs(value);
            KeyPress?.Invoke(this, press);
            if (press.Handled)
            {
                e.Handled = true;
                return;
            }
        }
        base.OnTextInput(e);
    }
}
