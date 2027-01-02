// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using AI = Avalonia.Input;
using C = ClientPackets;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private int accountLogins;
    private int interruptions;

    private void ObserveAccount(Packet packet)
    {
        if (packet is S.ClientVersion { Result: 1 }) approvals++;
        if (packet is S.LoginSuccess) accountLogins++;
        if (packet is S.Login reply)
            throw new InvalidOperationException($"Account fixture login failed: {reply.Result}");
    }

    private void AccountClick(MirControl control, MouseButtons button = MouseButtons.Left)
    {
        var r = control.DisplayRectangle;
        var mouse = new MouseEventArgs(button, 1, r.X + r.Width/2, r.Y + r.Height/2, 0);
        CMain_MouseMove(this, mouse);
        if (Program.VerifyGuild && MirControl.MouseControl is MirMessageBox prompt && prompt != control)
            throw new InvalidOperationException($"Guild step {step} blocked by {prompt.Label.Text}.");
        if (MirControl.MouseControl != control)
            throw new InvalidOperationException($"Hit {MirControl.MouseControl?.GetType().Name} instead of {control.GetType().Name} at {r}");
        CMain_MouseDown(this, mouse);
        ReleasePointer(mouse);
    }
    private void AccountAdvance(int target)
    {
        step = target;
        next = Time + 140;
    }

    private void VerifyAccount()
    {
        // Only the private helper created by this process has these fixtures.
        if (!Program.OwnsWorld || Settings.IPAddress != "127.0.0.1" || Program.Local)
            throw new InvalidOperationException("Invalid account verification endpoint.");
        if (!loginCaptured)
        {
            Network.Received += ObserveAccount;
            loginCaptured = true;
        }
        if (Time < next) return;

        void SubmitOnce<T>(LoginScene.AccountForm form, MirButton ok, MirButton cancel) where T : Packet
        {
            // Hold the reply for another frame. Neither form reaches the socket.
            var requests = new List<Packet>();
            form.Send = requests.Add;
            if (!ok.Enabled) throw new InvalidOperationException("Valid form cannot be submitted.");
            AccountClick(ok);
            // Invoke directly too: callback guards must survive a stale click
            // already queued before the desktop editors became disabled.
            ok.InvokeMouseClick(EventArgs.Empty);
            cancel.InvokeMouseClick(EventArgs.Empty);
            if (requests.Count != 1 || requests[0] is not T || form.IsDisposed || !form.Visible || form.Enabled || ok.Enabled || cancel.Enabled ||
                GameInput.Controls.Any(box => box.IsVisible && box.IsEnabled))
                throw new InvalidOperationException($"Pending {typeof(T).Name} allowed editing, cancellation or resubmission.");
        }
        static void Type(MirTextBox box, string text, AI.Key key)
        {
            var input = box.TextBox;
            if (!input.IsVisible || !input.Focused) throw new InvalidOperationException("Login field not focused");
            input.RaiseEvent(new AI.TextInputEventArgs { Text = text, RoutedEvent = AI.InputElement.TextInputEvent });
            if (input.Text != text) throw new InvalidOperationException("Commit failed");
            input.RaiseEvent(new AI.KeyEventArgs { Key = key, RoutedEvent = AI.InputElement.KeyDownEvent });
        }

        void Drop()
        {
            Network.InterruptForVerification();
            // Respect the helper's per-IP cooldown before manually reconnecting.
            step = 11;
            next = Time + 1250;
        }

        var scene = MirScene.ActiveScene;
        if (scene is LoginScene login)
        {
            var backdrop = login.Controls.OfType<MirAnimatedControl>().First();
            var panel = backdrop.Controls.OfType<LoginScene.LoginDialog>().FirstOrDefault();
            switch (step)
            {
                case 0:
                    if (panel?.Visible != true) return;
                    if (GameInput.Controls.Count(c => c.IsVisible) != 2 || !panel.PasswordTextBox.Password ||
                        panel.OKButton.Enabled || GameInput.Controls.Any(c => c.Text.Length != 0) ||
                        approvals != interruptions + 1 || accountLogins != Math.Max(0, interruptions - 1))
                        throw new InvalidOperationException("Unexpected login data or automatic login.");
                    if (interruptions > 0)
                    {
                        if (GameScene.User != null || MapObject.TargetObject != null || MapControl.ObjectsList.Count != 0 ||
                            GameInput.Controls.Count != rosterEditorCount)
                            throw new InvalidOperationException("Previous session leaked into the new login.");
                        if (interruptions >= 2)
                        {
                            AccountAdvance(6);
                            break;
                        }
                    }
                    else rosterEditorCount = GameInput.Controls.Count;
                    Snapshot("account");
                    AccountClick(panel.AccountButton);
                    AccountAdvance(1);
                    break;
                case 1:
                    if (GameInput.Controls.Count(c => c.IsVisible) != 8) throw new InvalidOperationException("Registration fields missing");
                    if (interruptions > 0) Snapshot("registration");
                    var registration = backdrop.Controls.OfType<LoginScene.NewAccountDialog>().Single();
                    registration.AccountIDTextBox.Text = "Draft";
                    registration.Password1TextBox.Text = registration.Password2TextBox.Text = "Example12";
                    SubmitOnce<C.NewAccount>(registration, registration.OKButton, registration.CancelButton);
                    panel.AccountButton.InvokeMouseClick(EventArgs.Empty);
                    panel.PassButton.InvokeMouseClick(EventArgs.Empty);
                    if (backdrop.Controls.OfType<LoginScene.AccountForm>().Single() != registration)
                        throw new InvalidOperationException("Pending registration was replaced.");
                    if (interruptions == 0)
                    {
                        Drop();
                        break;
                    }
                    AccountAdvance(12);
                    break;
                case 12:
                    var pending = backdrop.Controls.OfType<LoginScene.NewAccountDialog>().Single();
                    if (pending.Enabled || panel.Visible) throw new InvalidOperationException("Registration unlocked before reply.");
                    login.ProcessPacket(new S.NewAccount { Result = 7 });
                    VerifyModalKey(login.Controls.OfType<MirMessageBox>().Single().OKButton, AI.Key.Return);
                    if (!pending.CancelButton.Enabled || pending.OKButton.Enabled || pending.AccountIDTextBox.Text != "")
                        throw new InvalidOperationException("Registration retry did not revalidate the account ID.");
                    AccountClick(pending.CancelButton);
                    login.ProcessPacket(new S.NewAccount { Result = 8 });
                    if (!panel.Visible || login.Controls.OfType<MirMessageBox>().Any())
                        throw new InvalidOperationException("Registration reply reached a closed form.");
                    AccountAdvance(2);
                    break;
                case 2:
                    AccountClick(panel.PassButton);
                    AccountAdvance(3);
                    break;
                case 3:
                    if (GameInput.Controls.Count(c => c.IsVisible) != 4) throw new InvalidOperationException("Password fields missing");
                    Snapshot("change");
                    var password = backdrop.Controls.OfType<LoginScene.ChangePasswordDialog>().Single();
                    password.AccountIDTextBox.Text = "Draft";
                    password.CurrentPasswordTextBox.Text = "Example12";
                    password.NewPassword1TextBox.Text = password.NewPassword2TextBox.Text = "Example34";
                    SubmitOnce<C.ChangePassword>(password, password.OKButton, password.CancelButton);
                    AccountAdvance(13);
                    break;
                case 13:
                    var change = backdrop.Controls.OfType<LoginScene.ChangePasswordDialog>().Single();
                    if (change.Enabled || panel.Visible) throw new InvalidOperationException("Password form unlocked before reply.");
                    login.ProcessPacket(new S.ChangePassword { Result = 5 });
                    VerifyModalKey(login.Controls.OfType<MirMessageBox>().Single().OKButton, AI.Key.Escape);
                    if (!change.CancelButton.Enabled || change.OKButton.Enabled || change.CurrentPasswordTextBox.Text != "")
                        throw new InvalidOperationException("Password retry did not revalidate the current password.");
                    AccountClick(change.CancelButton);
                    AccountClick(panel.PassButton);
                    AccountAdvance(14);
                    break;
                case 14:
                    var reopened = backdrop.Controls.OfType<LoginScene.ChangePasswordDialog>().Single();
                    login.ProcessPacket(new S.ChangePassword { Result = 6 });
                    login.ProcessPacket(new S.ChangePasswordBanned());
                    if (reopened.IsDisposed || !reopened.Enabled || login.Controls.OfType<MirMessageBox>().Any())
                        throw new InvalidOperationException("Late password reply reached a reopened form.");
                    reopened.AccountIDTextBox.Text = "Draft";
                    reopened.CurrentPasswordTextBox.Text = "Example12";
                    reopened.NewPassword1TextBox.Text = reopened.NewPassword2TextBox.Text = "Example34";
                    SubmitOnce<C.ChangePassword>(reopened, reopened.OKButton, reopened.CancelButton);
                    login.ProcessPacket(new S.ChangePassword { Result = 6 });
                    if (!reopened.IsDisposed || !panel.Visible)
                        throw new InvalidOperationException("Password success did not return to login.");
                    VerifyModalKey(login.Controls.OfType<MirMessageBox>().Single().OKButton, AI.Key.Return);
                    Console.WriteLine("ACCOUNT_FORMS_PASS");
                    AccountAdvance(4);
                    break;
                case 4:
                    AccountClick(panel.ViewKeyButton);
                    AccountAdvance(5);
                    break;
                case 5:
                    Snapshot("keyboard");
                    var keyboard = backdrop.Controls.OfType<LoginScene.InputKeyDialog>().Single();
                    var id = panel.AccountIDTextBox.TextBox;
                    id.Text = "abcde";
                    id.SelectionStart = 1;
                    id.SelectionLength = 3;
                    AccountClick(keyboard.Controls.OfType<MirButton>().First(c => c.Controls.OfType<MirLabel>().Any(label => label.Text == "0")));
                    if (id.Text != "a0e") throw new InvalidOperationException("Keyboard did not replace the selected text");
                    AccountClick(keyboard.KeyDelButton);
                    if (id.Text != "ae") throw new InvalidOperationException("Keyboard deleted outside the caret");
                    id.Text = "";
                    AccountClick(keyboard.KeyEscButton);
                    AccountAdvance(6);
                    break;
                case 6:
                    if (GameInput.Controls.Count != rosterEditorCount) throw new InvalidOperationException("Account editor leak");
                    panel.AccountIDTextBox.SetFocus();
                    Type(panel.AccountIDTextBox, "crystal01", AI.Key.Tab);
                    Type(panel.PasswordTextBox, "Mirror2027", AI.Key.Return);
                    if (panel.OKButton.Enabled || panel.AccountButton.Enabled || panel.PasswordTextBox.Enabled)
                        throw new InvalidOperationException("Pending login can still be resubmitted");
                    AccountAdvance(7);
                    break;
            }
            return;
        }
        if (scene is SelectScene select && step is 7 or 8 or 9)
        {
            if (step == 8)
            {
                var create = select.Controls.OfType<NewCharacterDialog>().Single();
                if (interruptions == 1)
                {
                    create.NameTextBox.Text = "Draft";
                    Drop();
                    return;
                }
                foreach (var name in new[] { "张三A", "星_2", "ABC", new string('X', Globals.MaxCharacterNameLength) })
                {
                    create.NameTextBox.Text = name;
                    if (!create.OKButton.Enabled) throw new InvalidOperationException("Valid character name rejected.");
                }
                foreach (var name in new[] { "A!", "Ab", "A!B", "1 中文", "#张三丰", "" })
                {
                    create.NameTextBox.Text = name;
                    if (create.OKButton.Enabled) throw new InvalidOperationException("Invalid character name accepted.");
                }
                if (Globals.ValidCharacterName("ABC\n") || Globals.ValidCharacterName(new string('X', Globals.MaxCharacterNameLength + 1)))
                    throw new InvalidOperationException("Character name boundary failed.");
                Console.WriteLine("CHARACTER_NAME_PASS");
                Snapshot("create");
                AccountClick(create.CancelButton);
                AccountAdvance(9);
                return;
            }
            if (!select.StartGameButton.Enabled || !MirGraphics.Libraries.Loaded) return;
            if (select.Characters.Count != 1 || select.Characters[0].Name != "Aster" ||
                GameInput.Controls.Any(c => c.IsVisible)) throw new InvalidOperationException("Unexpected selection state");
            if (step == 7 && interruptions <= 2)
            {
                Snapshot("selection");
                AccountClick(select.NewCharacterButton);
                AccountAdvance(8);
            }
            else
            {
                AccountClick(select.StartGameButton);
                AccountAdvance(10);
            }
            return;
        }
        if (scene is GameScene game && GameScene.User is { Name: "Aster" } me && game.MapControl?.Width == 700 && step == 10)
        {
            if (interruptions == 2)
            {
                Snapshot("before-loss");
                Drop();
            }
            else
            {
                if (approvals != 4 || accountLogins != 3) throw new InvalidOperationException("Unexpected number of handshakes or user logins");
                Network.Received -= ObserveAccount;
                Snapshot("recovered");
                Console.WriteLine($"ACCOUNT_PASS approvals={approvals} logins={accountLogins}");
                Passed(me);
            }
            return;
        }
        if (scene is ReconnectScene reconnect && step == 11)
        {
            if (reconnect.AttemptsExhausted || Network.Connected) throw new InvalidOperationException("Unexpected recovery state");
            var prompt = reconnect.Controls.OfType<MirMessageBox>().Single();
            Snapshot("reconnect");
            if (GameInput.Controls.Count != 0 || Settings.AccountID.Length != 0 || Settings.Password.Length != 0)
                throw new InvalidOperationException("Account input retained after socket loss.");
            if (interruptions == 0) VerifyModalKey(prompt.YesButton, AI.Key.Return);
            else AccountClick(prompt.YesButton);
            Console.WriteLine($"ACCOUNT_LOSS_PASS {++interruptions}");
            AccountAdvance(0);
        }
    }
}
