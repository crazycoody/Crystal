using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirScenes;
using Client.MirSounds;
using Avalonia.Threading;
using AC = Avalonia.Controls;
using AI = Avalonia.Input;
using AM = Avalonia.Media;
using SkiaSharp;

namespace Client;

// The desktop host contains no world state. All messages go through the original CMain.
public partial class CMain
{
    internal readonly AC.Window Window = new();
    private readonly FrameView view = new();
    private readonly AC.Grid stage = new();
    private readonly DispatcherTimer timer = new();
    private readonly Bitmap metrics = new(1, 1);
    internal IReadOnlyList<TextBox> Controls => GameInput.Controls;
    internal TextBox ActiveControl { get => GameInput.ActiveControl; set => GameInput.ActiveControl = value; }
    public string Text { get => Window.Title; set => Window.Title = value; }
    public void Close() => Window.Close();

    public CMain()
    {
        Graphics = Graphics.FromImage(metrics);
        Text = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.GameName);
        Window.Background = AM.Brushes.Black;
        Window.Width = stage.Width = Settings.ScreenWidth;
        Window.Height = stage.Height = Settings.ScreenHeight;
        Window.WindowStartupLocation = AC.WindowStartupLocation.CenterScreen;
        Window.Content = new AC.Viewbox { Child = stage, Stretch = AM.Stretch.Uniform };
        var overlay = new AC.Canvas();
        stage.Children.Add(view);
        stage.Children.Add(overlay);
        GameInput.Attach(overlay, view);
        ConnectInput();
        Window.Deactivated += CMain_Deactivate;
        Window.Opened += (_, _) =>
        {
            DXManager.Create();
            SoundManager.Create();
            ApplyDisplay();
            timer.Tick += OnFrame;
            timer.Start();
        };
        Window.Closing += (_, e) =>
        {
            if (Program.OwnsWorld)
            {
                timer.Stop();
                Network.Disconnect();
                try { Program.StopWorld(); }
                catch (Exception ex)
                {
                    Program.VerificationPassed = false;
                    Environment.ExitCode = 1;
                    Console.Error.WriteLine($"LOCAL_SAVE_FAIL {ex.Message}");
                    if (Program.Verify == null)
                    {
                        e.Cancel = true;
                        LocalWorld.ShowFailure(Window, ex.Message);
                    }
                }
                return;
            }
            if (Time < GameScene.LogTime && !Settings.UseTestConfig && !GameScene.Observing)
            {
                GameScene.Scene.ChatDialog.ReceiveChat(GameLanguage.ClientTextMap.GetLocalization(
                    ClientTextKeys.CannotLeaveGame, (GameScene.LogTime - Time) / 1000), ChatType.System);
                e.Cancel = true;
            }
        };
        Window.Closed += (_, _) =>
        {
            timer.Stop();
            if (!Program.OwnsWorld) Network.Disconnect();
            if (Program.Verify == null && (!Program.Local || Program.SaveDirectory != null))
            {
                try { Settings.SavePreferences(); }
                catch (Exception ex) { SaveError($"Preferences: {ex.Message}"); }
            }
            SoundManager.Dispose();
            DXManager.Dispose();
            FieldArt.Instance.Dispose();
            view.Dispose();
            Graphics.Dispose();
            metrics.Dispose();
        };
    }

    private readonly WheelInput wheelInput = new();

    internal static void CancelPointer()
    {
        MapControl.MapButtons = MouseButtons.None;
        GameScene.CanRun = false;
        MirScene.ActiveScene?.ResetClicks();
    }

    private void ConnectInput()
    {
        MouseButtons held = MouseButtons.None;
        int clicks = 1;
        Window.Deactivated += (_, _) =>
        {
            held = MouseButtons.None;
            wheelInput.Reset();
            GameInput.ResetCommands();
        };
        view.PointerExited += (_, _) => wheelInput.Reset();
        view.PointerCaptureLost += (_, _) =>
        {
            // Capture(null) after a normal release must preserve double-click history.
            if (held == MouseButtons.None) return;
            held = MouseButtons.None;
            CancelPointer();
        };
        MouseEventArgs Mouse(AI.PointerEventArgs args, MouseButtons button)
        {
            var location = args.GetPosition(view);
            MPoint = new Point((int)location.X, (int)location.Y);
            return new MouseEventArgs(button, clicks, MPoint.X, MPoint.Y, 0);
        }
        view.PointerMoved += (_, e) => CMain_MouseMove(this, Mouse(e, held));
        view.PointerPressed += (_, e) =>
        {
            var button = e.GetCurrentPoint(view).Properties.PointerUpdateKind switch
            {
                AI.PointerUpdateKind.RightButtonPressed => MouseButtons.Right,
                AI.PointerUpdateKind.MiddleButtonPressed => MouseButtons.Middle,
                _ => MouseButtons.Left
            };
            clicks = e.ClickCount;
            held |= button;
            e.Pointer.Capture(view);
            var args = Mouse(e, button);
            CMain_MouseMove(this, args);
            CMain_MouseDown(this, args);
        };
        view.PointerReleased += (_, e) =>
        {
            var button = e.InitialPressMouseButton switch
            {
                AI.MouseButton.Right => MouseButtons.Right,
                AI.MouseButton.Middle => MouseButtons.Middle,
                _ => MouseButtons.Left
            };
            held &= ~button;
            var args = Mouse(e, button);
            // The last keyboard event may belong to a different window or editor.
            GameInput.UpdateModifiers(e.KeyModifiers);
            ReleasePointer(args);
            if (held == MouseButtons.None) e.Pointer.Capture(null);
        };
        view.PointerWheelChanged += (_, e) => DispatchWheel(Mouse(e, held), e.Delta.Y);
        Window.KeyDown += (_, e) =>
        {
            if (e.Handled || ActiveControl != null || e.Source is TextBox || GameInput.IsCommand(e, true)) return;
            var args = GameInput.Translate(e);
            // The original boxes consume KeyDown but act on KeyPress. Only bridge
            // the event if it reaches the top box through Crystal's normal dispatch.
            // A binding capture or another handler can intercept it before then.
            if (args.KeyCode is Keys.Enter or Keys.Escape &&
                MirScene.ActiveScene?.Controls?.LastOrDefault(c => c.Visible && c.Modal) is { } modal &&
                modal is MirMessageBox or MirAmountBox or MirInputBox)
            {
                modal.KeyDown += ModalKeyDown;
                try { CMain_KeyDown(this, args); }
                finally { modal.KeyDown -= ModalKeyDown; }
                e.Handled = true;
                return;
            }
            CMain_KeyDown(this, args);
            if (args.Handled) { e.Handled = true; return; }
            if (ActiveControl == null && GameInput.ControlCharacter(args.KeyCode) is char c) CMain_KeyPress(this, new KeyPressEventArgs(c));
        };
        Window.KeyUp += (_, e) =>
        {
            if (ActiveControl != null || e.Source is TextBox || GameInput.IsCommand(e, false)) return;
            CMain_KeyUp(this, GameInput.Translate(e));
        };
        Window.TextInput += (_, e) =>
        {
            if (ActiveControl != null || e.Text == null) return;
            foreach (char c in e.Text) CMain_KeyPress(this, new KeyPressEventArgs(c));
        };

        static void ModalKeyDown(object sender, KeyEventArgs key)
        {
            if (key.Handled || sender is not MirControl { Visible: true, Enabled: true, IsDisposed: false } panel) return;
            key.Handled = true;
            panel.OnKeyPress(new KeyPressEventArgs((char)key.KeyCode));
        }
    }

    private void DispatchWheel(MouseEventArgs pointer, double lines)
    {
        // Scrolling can replace the label under a stationary pointer.
        if (MirControl.MouseControl == null) CMain_MouseMove(this, pointer);
        var target = MirControl.MouseControl ?? MirScene.ActiveScene;
        if (target?.Parent is MirScenes.Dialogs.ChatDialog chat) target = chat;
        int delta = wheelInput.Read(target, lines, Time);
        if (delta != 0)
            CMain_MouseWheel(this, new MouseEventArgs(pointer.Button, pointer.Clicks, pointer.X, pointer.Y, delta));
    }

    private void ReleasePointer(MouseEventArgs args)
    {
        // MirScene dispatches Click to ActiveControl. MirControl.MouseUp then
        // releases that control, in the order used by the original Windows host.
        try { CMain_MouseClick(this, args); }
        finally { CMain_MouseUp(this, args); }
    }

    private bool entered;
    private void OnFrame(object sender, EventArgs args)
    {
        try
        {
            Tick();
            EntryArt.Draw(DXManager.FrameBuffer, MirScene.ActiveScene);
            GameInput.Synchronize();
            if (MirScene.ActiveScene is LoginScene) entered = false;
            if (Program.QuickPlay && !entered && MirScene.ActiveScene is SelectScene select &&
                select.StartGameButton.Enabled && Libraries.Loaded)
            {
                entered = true;
                select.StartGame();
            }
            view.Present(DXManager.FrameBuffer);
            DXManager.TextureList.EndFrame();
            if (Program.Verify != null) VerifyFrame();
        }
        catch (Exception ex)
        {
            SaveError(ex.ToString());
            if (Program.Verify != null) FailProbe(ex.Message);
        }
    }

    private static void ToggleFullScreen()
    {
        Settings.FullScreen = !Settings.FullScreen;
        Program.Form.Window.WindowState = Settings.FullScreen ? AC.WindowState.FullScreen : AC.WindowState.Normal;
    }
    public static void SetResolution(int width, int height)
    {
        if (width == Settings.ScreenWidth && height == Settings.ScreenHeight) return;
        Settings.ScreenWidth = width;
        Settings.ScreenHeight = height;
        Program.Form.stage.Width = width;
        Program.Form.stage.Height = height;
        DXManager.Resize(width, height);
    }
    public static MouseCursor CurrentCursor = MouseCursor.None;
    public static void SetMouseCursor(MouseCursor cursor)
    {
        if (!Settings.UseMouseCursors || cursor == CurrentCursor) return;
        CurrentCursor = cursor;
        Program.Form.view.Cursor = new AI.Cursor(cursor switch
        {
            MouseCursor.Attack or MouseCursor.AttackRed => AI.StandardCursorType.Cross,
            MouseCursor.TextPrompt => AI.StandardCursorType.Ibeam,
            MouseCursor.NPCTalk => AI.StandardCursorType.Hand,
            _ => AI.StandardCursorType.Arrow
        });
    }

    private static void WriteFrame(string path)
    {
        using var file = File.Create(path);
        DXManager.FrameBuffer.Encode(file, SKEncodedImageFormat.Png, 100);
    }
    public void CreateScreenShot()
    {
        Directory.CreateDirectory("Screenshots");
        WriteFrame(Path.Combine("Screenshots", $"Crystal-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png"));
    }
}

internal sealed class FrameView : AC.Control, IDisposable
{
    private AM.Imaging.WriteableBitmap target;
    public FrameView() { Focusable = true; }

    public void Present(SKBitmap bitmap)
    {
        if (target == null || target.PixelSize.Width != bitmap.Width || target.PixelSize.Height != bitmap.Height)
        {
            target?.Dispose();
            target = new(new(bitmap.Width, bitmap.Height), new(96, 96),
                Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        }
        using (var frame = target.Lock())
            using (var pixels = bitmap.PeekPixels())
                pixels.ReadPixels(bitmap.Info, frame.Address, frame.RowBytes, 0, 0);
        InvalidateVisual();
    }

    public override void Render(AM.DrawingContext context)
    {
        if (target != null) context.DrawImage(target, new Avalonia.Rect(Bounds.Size));
    }
    public void Dispose() => target?.Dispose();
}
