// SPDX-License-Identifier: MIT
using Client.MirNetwork;
using Client.MirScenes;
using AI = Avalonia.Input;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    // VerifyNewPlayer limits this to a private loopback world with an isolated save.
    private const string WhisperSample = "中文i输入";
    private static readonly string ChatSample = new('春', Globals.MaxChatLength);
    private bool whisperSent, whisperReceived, normalReceived;

    private void ObserveChat(Packet packet)
    {
        string name = GameScene.User.Name;
        switch (packet)
        {
            case S.Chat { Type: ChatType.WhisperOut } sent:
                whisperSent = sent.Message == $"/{name} {WhisperSample}";
                break;
            case S.Chat { Type: ChatType.WhisperIn } received:
                whisperReceived = received.Message == $"{name}=> {WhisperSample}";
                break;
            case S.ObjectChat { Type: ChatType.Normal } normal when normal.ObjectID == GameScene.User.ObjectID:
                if (normal.Text != $"{name}: {ChatSample}")
                    throw new InvalidOperationException("Unexpected public message from the isolated character.");
                normalReceived = true;
                break;
        }
    }

    private static void CommitChatText(AI.InputElement target, string text) => target.RaiseEvent(new AI.TextInputEventArgs
        { Text = text, RoutedEvent = AI.InputElement.TextInputEvent });
    private static void PressChatKey(AI.InputElement target, AI.Key key)
    {
        target.RaiseEvent(new AI.KeyEventArgs { Key = key, RoutedEvent = AI.InputElement.KeyDownEvent });
        target.RaiseEvent(new AI.KeyEventArgs { Key = key, RoutedEvent = AI.InputElement.KeyUpEvent });
    }

    private void VerifyChat()
    {
        var scene = GameScene.Scene;
        var me = GameScene.User;
        var chat = scene.ChatDialog;
        var editor = chat.ChatTextBox.TextBox;
        void ExpectDraft(string text)
        {
            if (!editor.Focused || editor.Text != text || scene.InventoryDialog.Visible)
                throw new InvalidOperationException($"Wrong chat draft or focus at step {step}.");
        }

        switch (step)
        {
            case 11:
                CommitChatText(Window, "/");
                AccountAdvance(12);
                break;
            case 12:
                ExpectDraft("/");
                CommitChatText(editor, me.Name + " 中文");
                PressChatKey(editor, AI.Key.I);
                CommitChatText(editor, "i输入");
                ExpectDraft($"/{me.Name} {WhisperSample}");
                PressChatKey(editor, AI.Key.Enter);
                AccountAdvance(13);
                break;
            case 13:
                if (!whisperSent || !whisperReceived) return;
                Console.WriteLine("WHISPER_PASS sent and received on isolated account");
                CommitChatText(Window, "/");
                AccountAdvance(14);
                break;
            case 14:
                ExpectDraft($"/{me.Name} ");
                PressChatKey(editor, AI.Key.Escape);
                AccountAdvance(15);
                break;
            case 15:
                if (editor.Focused || editor.IsVisible) throw new InvalidOperationException("Escape left chat active.");
                PressChatKey(Window, AI.Key.Enter);
                AccountAdvance(16);
                break;
            case 16:
                ExpectDraft("");
                CommitChatText(editor, ChatSample);
                ExpectDraft(ChatSample);
                PressChatKey(editor, AI.Key.Enter);
                AccountAdvance(17);
                break;
            case 17:
                if (!normalReceived) return;
                var rows = chat.History.Where(row => row.Type == ChatType.Normal).ToList();
                string text = $"{me.Name}: {ChatSample}";
                if (rows.Count < 2 || string.Concat(rows.Select(r => r.Text)) != text ||
                    me.ChatLabel?.Text.Replace("\n", "") != text)
                    throw new InvalidOperationException("Public chat or bubble lost part of the long message.");
                AccountClick(chat.ChatLines.Last(l => l.Text == rows[^1].Text));
                AccountAdvance(18);
                break;
            case 18:
                ExpectDraft($"/{me.Name} ");
                PressChatKey(editor, AI.Key.Escape);
                Network.Received -= ObserveChat;
                Console.WriteLine($"CHAT_REPLY_PASS length={ChatSample.Length} recipient preserved");
                Passed(me);
                break;
        }
    }
}
