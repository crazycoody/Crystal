// SPDX-License-Identifier: MIT
using Media = Avalonia.Media;
using Canvas = Avalonia.Controls.Canvas;

namespace Client.MirControls;

public sealed class MirTextBox : MirControl
{
    public readonly TextBox TextBox;
    public bool CanLoseFocus;
    private bool _requestFocus;
    private Font _font;

    public MirTextBox()
    {
        BackColour = Color.Black;
        TextBox = new TextBox
        {
            Tag = this,
            IsVisible = false,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Avalonia.Thickness(0),
            BorderThickness = new Avalonia.Thickness(0),
            CornerRadius = new Avalonia.CornerRadius(0),
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Background = Brush(BackColour),
            Foreground = Brush(ForeColour)
        };
        Font = new Font(Settings.FontName, 10f);
        TextBox.KeyPress += (_, e) =>
        {
            OnKeyPress(e);
            if (e.KeyChar == (char)Keys.Escape)
            {
                GameInput.ActiveControl = null;
                e.Handled = true;
            }
        };
        TextBox.KeyUp += (_, e) =>
        {
            if (e.KeyCode == Keys.PrintScreen) CMain.CMain_KeyUp(this, e);
        };
        TextBox.GotFocus += (_, _) =>
        {
            CMain.ResetKeys();
        };
        GameInput.Add(TextBox);
    }

    public int MaxLength { get => TextBox.MaxLength; set => TextBox.MaxLength = value; }
    public string Text { get => TextBox.Text; set => TextBox.Text = value; }
    public bool Password
    {
        get => TextBox.PasswordChar != '\0';
        set => TextBox.PasswordChar = value ? '●' : '\0';
    }

    public Font Font
    {
        get => _font;
        set
        {
            _font = value;
            TextBox.FontSize = value.Pixels;
            TextBox.FontWeight = (value.Style & FontStyle.Bold) != 0 ? Media.FontWeight.Bold : Media.FontWeight.Normal;
        }
    }

    public string[] MultiText
    {
        get => Text.Length == 0 ? Array.Empty<string>() : Text.ReplaceLineEndings("\n").Split('\n');
        set => Text = value == null ? "" : string.Join("\r\n", value);
    }

    public override void MultiLine()
    {
        TextBox.AcceptsReturn = true;
        TextBox.TextWrapping = Media.TextWrapping.Wrap;
        TextBox.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Top;
    }

    private static Media.IBrush Brush(Color c) => new Media.SolidColorBrush(Media.Color.FromArgb(c.A, c.R, c.G, c.B));

    protected override void OnForeColourChanged()
    {
        base.OnForeColourChanged();
        if (TextBox != null) TextBox.Foreground = Brush(ForeColour);
    }

    protected override void OnBackColourChanged()
    {
        base.OnBackColourChanged();
        if (TextBox != null) TextBox.Background = Brush(BackColour);
    }

    public void SetFocus()
    {
        _requestFocus = !TextBox.IsVisible || !TextBox.Focus();
    }

    public void DialogChanged() => GameInput.Synchronize();

    internal void Synchronize(MirScene scene, MirControl modal)
    {
        MirControl root = this;
        while (root.Parent != null && root.Parent != scene) root = root.Parent;
        bool show = scene != null && root.Parent == scene && Visible && !IsDisposed && !Size.IsEmpty &&
                    (modal == null || modal == root);
        if (!show)
        {
            if (TextBox.Focused) GameInput.ActiveControl = null;
            TextBox.IsVisible = false;
            return;
        }

        var location = DisplayLocation;
        Canvas.SetLeft(TextBox, location.X);
        Canvas.SetTop(TextBox, location.Y);
        TextBox.Width = Size.Width;
        TextBox.Height = Size.Height;
        TextBox.IsEnabled = Enabled;
        TextBox.IsVisible = true;
        if (_requestFocus && Enabled) _requestFocus = !TextBox.Focus();
    }

    public override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Enabled) SetFocus();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) GameInput.Remove(TextBox);
        base.Dispose(disposing);
    }
}
