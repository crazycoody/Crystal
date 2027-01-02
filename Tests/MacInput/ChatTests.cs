// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Input;
using S = ServerPackets;

internal static class ChatTests
{
    internal static void Run(Action<bool, string> check)
    {
        GameScene.User = new UserObject(551) { Name = "茶客_1" };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        var chat = scene.ChatDialog;
        var box = chat.ChatTextBox;
        void Receive(string text, ChatType type)
        {
            chat.FullHistory.Clear();
            chat.StartIndex = 0;
            scene.ProcessPacket(new S.Chat { Message = text, Type = type });
            check(chat.ChatLines.Count > 0, "Missing received chat.");
        }
        foreach (var (type, text, target) in new[]
        {
            (ChatType.Normal, "初行者2: 你好", "初行者2"),
            (ChatType.Group, "青_石: " + new string('界', 75), "青_石"),
            (ChatType.Guild, "A_B: test", "A_B"),
            (ChatType.WhisperIn, "天山客=> 晚上好", "天山客"),
            (ChatType.WhisperOut, "/云中_客 早上好", "云中_客"),
            (ChatType.Shout, " (!)North_1:hello", "North_1"),
            (ChatType.Shout3, "(!)北海客:集合", "北海客")
        })
        {
            Receive(text, type);
            if (type == ChatType.Group) check(chat.ChatLines.Count > 1, "Expected a wrapped player message.");
            foreach (var line in chat.ChatLines)
            {
                box.Text = "";
                line.InvokeMouseClick(EventArgs.Empty);
                check(box.Text == "/" + target + " " && box.TextBox.SelectionStart == box.Text.Length,
                    $"Reply target for {type} became {box.Text}.");
            }
        }
        foreach (var (type, text) in new[] { (ChatType.System, "Notice: test"), (ChatType.Normal, "?????: hello") })
        {
            Receive(text, type);
            box.Text = "草稿";
            chat.ChatLines[0].InvokeMouseClick(EventArgs.Empty);
            check(box.Text == "草稿", "Non-player message overwrote a draft.");
        }
    }
}
