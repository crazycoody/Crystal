// SPDX-License-Identifier: MIT
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.Platform.Input;
using SkiaSharp;
using A = Avalonia.Input;
using UI = Avalonia.Controls;

var checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

void CheckInput()
{
    // Actual virtual key values persisted by the Windows client in KeyBinds.ini.
    (A.Key Key, int Code)[] keys =
    [
        (A.Key.A, 65), (A.Key.Z, 90), (A.Key.D1, 49), (A.Key.NumPad8, 104),
        (A.Key.F1, 112), (A.Key.F12, 123), (A.Key.Escape, 27), (A.Key.Back, 8),
        (A.Key.Tab, 9), (A.Key.Left, 37), (A.Key.Right, 39), (A.Key.PageDown, 34),
        (A.Key.PageUp, 33), (A.Key.OemTilde, 223), (A.Key.LeftAlt, 18), (A.Key.RightCtrl, 17),
        (A.Key.Return, 13), (A.Key.PrintScreen, 44), (A.Key.CapsLock, 20), (A.Key.Home, 36),
        (A.Key.Insert, 45), (A.Key.Delete, 46)
    ];
    foreach (var (key, code) in keys)
    {
        var args = new A.KeyEventArgs { Key = key, KeyModifiers = A.KeyModifiers.Control | A.KeyModifiers.Shift };
        var translated = GameInput.Translate(args);
        Check((int)translated.KeyCode == code && translated.Shift && translated.Control && !translated.Alt,
            $"{key} was mapped to {translated.KeyCode} with modifiers {translated.Modifiers}.");
    }
    Check(GameInput.ControlCharacter(Keys.Enter) == '\r' && GameInput.ControlCharacter(Keys.A) == null,
        "Printable text must arrive through the platform editor.");

    var editor = new TextBox();
    bool changed = false;
    editor.TextChanged += (_, _) => changed = true;
    editor.Text = "测试中文";
    Check(changed, "Validation must run immediately on a text change.");
    editor.SelectionStart = 1;
    editor.SelectionLength = 2;
    Check(editor.SelectedText == "试中", "Wrong Chinese text selection.");
    editor.SelectionLength = 0;
    editor.SelectionStart = 4;
    Check(editor.CaretIndex == 4 && editor.SelectionLength == 0, "Caret failed to move to end.");
    editor.KeyPress += (_, e) => e.Handled = e.KeyChar == '\r';
    Check(PressEnter(editor), "Handled Enter bubbled through the editor.");
    if (OperatingSystem.IsMacOS())
    {
        int downs = 0, ups = 0;
        editor.KeyDown += (_, _) => downs++;
        editor.KeyUp += (_, _) => ups++;
        void Stroke(A.Key key, A.KeyModifiers modifiers, bool down)
        {
            editor.RaiseEvent(new A.KeyEventArgs { Key = key, KeyModifiers = modifiers,
                RoutedEvent = down ? A.InputElement.KeyDownEvent : A.InputElement.KeyUpEvent });
        }
        Stroke(A.Key.LWin, A.KeyModifiers.Meta, true);
        Stroke(A.Key.F8, A.KeyModifiers.Meta, true);
        Stroke(A.Key.LWin, A.KeyModifiers.None, false);
        Stroke(A.Key.F8, A.KeyModifiers.None, false);
        Check(downs == 0 && ups == 0, "Command shortcut leaked through the text editor.");
        Stroke(A.Key.F8, A.KeyModifiers.None, true);
        Stroke(A.Key.F8, A.KeyModifiers.None, false);
        Check(downs == 1 && ups == 1, "Plain key lost after Command release.");
        Stroke(A.Key.F8, A.KeyModifiers.Meta, true);
        GameInput.ResetCommands();
        Stroke(A.Key.F8, A.KeyModifiers.None, true);
        Stroke(A.Key.F8, A.KeyModifiers.None, false);
        Check(downs == 2 && ups == 2, "Lost focus left Command suppression active.");
    }
}

static bool PressEnter(TextBox editor)
{
    var key = new A.KeyEventArgs { Key = A.Key.Return, RoutedEvent = A.InputElement.KeyDownEvent };
    editor.RaiseEvent(key);
    return key.Handled;
}

void Show(MirControl panel)
{
    panel.Show();
    DXManager.FrameBuffer.Erase(new SKColor(0xff305555));
    panel.Draw();
    var screen = new Rectangle(0, 0, Settings.ScreenWidth, Settings.ScreenHeight);
    var name = panel.GetType().Name;
    Check(panel.Size.Width > 200 && screen.Contains(panel.DisplayRectangle), $"{name} outside screen.");
    foreach (var button in panel.Controls.OfType<MirButton>())
    {
        var bounds = button.DisplayRectangle;
        Check(panel.DisplayRectangle.Contains(bounds) && bounds.Width > 0 && bounds.Height >= 24,
            $"{name} missing button bounds.");
        Check(button.IsMouseOver(new Point(bounds.X + 5, bounds.Y + 5)), $"{name} missing button hit area.");
    }
    Check(DXManager.FrameBuffer.GetPixel(screen.Width / 2, screen.Height / 2) !=
        DXManager.FrameBuffer.GetPixel(1, 1), $"{name} did not draw over the backdrop.");
}

void CheckDialogs()
{
    var overlay = new UI.Canvas();
    GameInput.Attach(overlay, new UI.Canvas());
    MirScene.ActiveScene.Dispose();
    MirScene.ActiveScene = new TestScene();
    Check(!Libraries.Prguse.HasImages, "The modal tests require a missing Prguse library.");
    int initialEditors = overlay.Children.Count;

    foreach (var option in Enum.GetValues<MirMessageBoxButtons>())
    {
        var box = new MirMessageBox("正在离开世界。\n确定要退出游戏吗？", option);
        Show(box);
        box.OnKeyPress(new KeyPressEventArgs((char)Keys.Escape));
        Check(box.IsDisposed, $"{option} did not close on Escape.");
    }

    var input = new MirInputBox("请输入行会名称\n最多 10 个汉字或英文字符。");
    Show(input);
    var editor = input.InputTextBox.TextBox;
    var location = input.InputTextBox.DisplayLocation;
    Check(editor.IsVisible && UI.Canvas.GetLeft(editor) == location.X && UI.Canvas.GetTop(editor) == location.Y,
        "Native text editor and game input bounds differ.");
    input.InputTextBox.Password = true;
    Check(editor.PasswordChar != '\0', "Password input is unmasked.");
    var cover = new MirMessageBox("重试");
    cover.Show();
    Check(!editor.IsVisible, "Covered editor still visible.");
    cover.Dispose();
    Check(editor.IsVisible, "Editor was not restored after closing the child dialog.");

    int submissions = 0;
    input.OKButton.Click += (_, _) => submissions++;
    input.OKButton.Enabled = false;
    Check(PressEnter(editor) && submissions == 0, "Disabled button accepted Enter from editor.");
    input.OnKeyPress(new KeyPressEventArgs((char)Keys.Enter));
    Check(submissions == 0, "Disabled button accepted Enter from scene.");
    input.OKButton.Enabled = true;
    Check(PressEnter(editor) && submissions == 1, "Enter should submit once.");
    input.Dispose();

    var amount = new MirAmountBox("丢弃数量", 116, 100, 5, 14);
    Show(amount);
    Check(amount.Amount == 14 && amount.InputTextBox.TextBox.SelectedText == "14", "Initial amount not selected.");
    amount.InputTextBox.Text = "3";
    Check(!amount.OKButton.Visible, "Below-minimum amount did not hide OK.");
    Check(PressEnter(amount.InputTextBox.TextBox) && !amount.IsDisposed, "Invalid amount submitted from editor.");
    amount.OnKeyPress(new KeyPressEventArgs((char)Keys.Enter));
    Check(!amount.IsDisposed, "Invalid amount submitted from scene.");
    amount.InputTextBox.Text = "999";
    Check(amount.OKButton.Visible && amount.Amount == 100 && amount.InputTextBox.Text == "100",
        "Amount and editor must clamp together.");
    amount.OnKeyPress(new KeyPressEventArgs((char)Keys.Enter));
    Check(amount.IsDisposed, "Valid amount did not submit.");

    var readout = new MirAmountBox("购买", 116, "15000 金币");
    Show(readout);
    readout.CloseButton.InvokeMouseClick(EventArgs.Empty);
    Check(readout.IsDisposed, "Read-only amount dialog failed to close.");
    Check(overlay.Children.Count == initialEditors, "A disposed dialog leaked a native editor.");
    MirScene.ActiveScene.Dispose();
}

var working = Environment.CurrentDirectory;
var profile = Directory.CreateTempSubdirectory("crystal-input-");
try
{
    Environment.CurrentDirectory = profile.FullName;
    Settings.Language = "Chinese";
    Settings.ScreenWidth = 800;
    Settings.ScreenHeight = 600;
    BigMapTests.WriteLibraries();
    GameLanguage.LoadClientLanguage(Path.Combine(AppContext.BaseDirectory, "Localization", "Chinese.json"), updateFile: false);
    DXManager.Create();
    CheckInput();
    CheckDialogs();
    PointerTests.Run(Check);
    DamageTests.Run(Check);
    ChatTests.Run(Check);
    GuildScrollTests.Run(Check);
    ShortcutTests.CheckBagModifiers(Check);
    ShortcutTests.Run(Check);
    Check(Client.MirScenes.MapControl.Objects.Count == 0 && Client.MirScenes.MapControl.ObjectsList.Count == 0,
        "Disposing a scene before the first map left stale actors.");
    BigMapTests.Run(Check, PressEnter);
    PreferencesTests.Run(Check);
    PointerTests.CheckHost(Check);
    Console.WriteLine($"PASS MacInput ({checks} checks)");
}
finally
{
    DXManager.Dispose();
    Environment.CurrentDirectory = working;
    profile.Delete(recursive: true);
}

sealed class TestScene : MirScene
{
    public override void Process() { }
}
