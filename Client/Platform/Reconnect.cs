// SPDX-License-Identifier: MIT
using Avalonia.Threading;
using Client.MirControls;
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.MirSounds;

namespace Client;

// An interrupted session must not keep ticking or accept input underneath the
// prompt. A separate scene also cancels any pending login animation callbacks.
internal sealed class ReconnectScene : MirScene
{
    internal bool AttemptsExhausted { get; }
    private bool? retry;

    private ReconnectScene(bool attemptsExhausted)
    {
        AttemptsExhausted = attemptsExhausted;
        BackColour = Color.FromArgb(12, 30, 39);
    }

    internal static void ShowPrompt(bool attemptsExhausted, string mapError = null)
    {
        if ((Program.QuickPlay && mapError == null) || ActiveScene is ReconnectScene) return;
        Network.Disconnect();
        if (!Program.QuickPlay) Settings.AccountID = Settings.Password = string.Empty;
        if (ActiveScene is LoginScene login)
        {
            // These dialogs' Disposing callbacks access the parent login form,
            // which LoginScene.Dispose clears before disposing child controls.
            foreach (var dialog in login.Controls.SelectMany(c => c.Controls)
                .Where(c => c is LoginScene.NewAccountDialog or LoginScene.ChangePasswordDialog).ToArray())
                dialog.Dispose();
        }
        SessionCleanup.Leave(disconnected: true);
        if (Program.Form != null) CMain.SetResolution(1024, 768);

        var scene = new ReconnectScene(attemptsExhausted);
        ActiveScene = scene; // MirMessageBox.Show attaches to the active scene.
        bool chinese = Settings.Language == "Chinese";
        string text = attemptsExhausted
            ? (chinese ? $"已尝试连接 {Network.ConnectAttempt} 次，仍无法连接服务器。请检查网络后重试。"
                       : $"Could not reach the server after {Network.ConnectAttempt} attempts. Check your connection and retry.")
            : (chinese ? "重新连接后，请再次输入账号和密码。"
                       : "Reconnect and sign in again to continue.");
        if (mapError != null)
        {
            string question = Program.QuickPlay
                ? (chinese ? "返回本机选角页？" : "Return to character selection?")
                : (chinese ? "返回登录页？" : "Return to sign-in?");
            text = $"{mapError}\n{question}";
        }
        var prompt = new MirMessageBox(text, MirMessageBoxButtons.YesNo);
        prompt.YesButton.Click += (_, _) => scene.retry = true;
        prompt.NoButton.Click += (_, _) => scene.retry = false;
        prompt.Show();
    }

    public override void Process()
    {
        // Wait until both the button's disposal and input dispatch have ended.
        if (retry == null || ActiveScene != this || IsDisposed) return;
        bool connect = retry.Value;
        retry = null;
        if (connect)
        {
            Dispose();
            // LoginScene.Shown owns the single new handshake. Do not submit a
            // login request or replay anything from the previous connection.
            ActiveScene = new LoginScene();
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (ActiveScene == this && !IsDisposed) Program.Form?.Close();
        });
    }
}

// A normal character switch reuses the authenticated connection. A network
// failure or a change of quick-play account also ends that connection.
internal static class SessionCleanup
{
    internal static void Leave(bool disconnected)
    {
        GameInput.ActiveControl = null;
        MirScene.ActiveScene?.Dispose();
        // Some auxiliary dialogs detach from their parent while hidden.
        foreach (var editor in GameInput.Controls.ToArray())
            if (editor.Tag is MirTextBox owner) owner.Dispose();
        MirControl.ActiveControl = MirControl.MouseControl = null;
        SoundManager.Dispose();
        GameScene.ClearSession(disconnected);
        ClearWorld(disconnected);
        ClearDialogs();
    }

    private static void ClearWorld(bool disconnected)
    {
        MapControl.Objects.Clear();
        MapControl.Effects.Clear();
        MapControl.AutoHit = MapControl.AutoRun = MapControl.AwakeningAction = false;
        MapControl.MapButtons = MouseButtons.None;
        MapControl.NextAction = MapControl.InputDelay = 0;
        CMain.ResetKeys();
        if (disconnected) CMain.PingTime = CMain.NextPing = 0;
        Missile.Missiles.Clear();
        InterruptionEffect.effectlist.Clear();
        DelayedExplosionEffect.effectlist.Clear();
        TrackableEffect.effectlist.Clear();
        foreach (var label in MapObject.LabelList.ToArray()) label.Dispose();
        foreach (var label in MapObject.DamageLabelList.ToArray()) label.Dispose();
        MapObject.LabelList.Clear();
        MapObject.DamageLabelList.Clear();
    }

    private static void ClearDialogs()
    {
        GroupDialog.GroupList.Clear();
        GroupDialog.GroupMembersMap.Clear();
        GroupDialog.AllowGroup = false;
        BigMapViewPort.PlayerLocations.Clear();
        GuildDialog.MyRankId = 0;
        GuildDialog.MyOptions = default;
        InspectDialog.InspectID = 0;
        Array.Clear(InspectDialog.Items);
        Array.Clear(GuestTradeDialog.GuestItems);
        Array.Clear(MailComposeParcelDialog.Items);
        Array.Clear(MailComposeParcelDialog.ItemsIdx);
        Array.Clear(NPCAwakeDialog.Items);
        Array.Clear(NPCAwakeDialog.ItemsIdx);
        Array.Clear(CraftDialog.Slots);
        Array.Clear(CraftDialog.ShadowItems);
        NPCDropDialog.TargetItem = ItemRentingDialog.RentalItem = GuestItemRentingDialog.GuestLoanItem = null;
        TrustMerchantDialog.Selected = null;
        TrustMerchantDialog.SellItemSlot = null;
        TrustMerchantDialog.UserMode = false;
        TrustMerchantDialog.SearchTime = TrustMerchantDialog.MarketTime = 0;
    }
}
