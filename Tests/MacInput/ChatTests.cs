// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Input;
using Client.Platform.Drawing;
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
        void Slash(string expected)
        {
            var key = new KeyPressEventArgs('/');
            chat.OnKeyPress(key);
            check(key.Handled && box.Visible && box.Text == expected && box.TextBox.SelectionStart == expected.Length,
                $"Slash opened the wrong channel or recipient: [{box.Text}].");
            box.TextBox.RaiseEvent(new Avalonia.Input.KeyEventArgs
                { Key = Avalonia.Input.Key.Escape, RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent });
            check(!box.Visible && box.Text.Length == 0, "Cancelling a whisper left the draft open.");
        }
        Slash("/");
        chat.LastPM = "/云中_客";
        Slash("/云中_客 ");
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
        int width = Settings.Resolution == 800 ? 390 : 614;
        int Measure(string value) => TextRenderer.MeasureText(CMain.Graphics, value, chat.ChatFont).Width;
        string prefix = "青_石: ";
        while (Measure(prefix + "界") <= width) prefix += "界";
        Receive(prefix + "界", ChatType.Normal);
        check(chat.ChatLines.Count == 2 && chat.ChatLines.All(l => l.Size.Width <= width),
            "The last character overflowed the chat area.");
        bool filtered = Settings.FilterWhisperChat;
        try
        {
            Settings.FilterWhisperChat = true;
            foreach (int size in new[] { 4, 7, 11 })
            {
                chat.LineCount = size;
                chat.FullHistory.Clear();
                chat.StartIndex = 0;
                chat.Update();
                for (int i = 1; i < size; i++) chat.ReceiveChat($"消息 {i}", ChatType.Normal);
                chat.ReceiveChat(prefix + "界", ChatType.Normal);
                check(chat.StartIndex == 1 && chat.ChatLines.Last().Text == "界",
                    $"Wrapped message stopped following at {size} lines.");
                chat.ReceiveChat("青_石=> 已过滤", ChatType.WhisperIn);
                check(chat.StartIndex == 1 && chat.ChatLines.Count == size,
                    "A filtered whisper scrolled the chat window.");
                chat.ReceiveChat("新消息", ChatType.Normal);
                check(chat.StartIndex == 2 && chat.ChatLines.Last().Text == "新消息",
                    "Chat stopped following after wrapping.");
                chat.StartIndex = 0;
                chat.Update();
                chat.ReceiveChat("后续消息", ChatType.Normal);
                check(chat.StartIndex == 0 && chat.ChatLines[0].Text == "消息 1",
                    "An incoming message scrolled away from older history.");
            }
        }
        finally
        {
            Settings.FilterWhisperChat = filtered;
            chat.LineCount = 4;
        }
        var item = new UserItem(new ItemInfo { Name = "木剑", Type = ItemType.Weapon }) { UniqueID = 872 };
        GameScene.ChatItemList.Add(item);
        try
        {
            string longMessage = prefix + "<木剑/872> 和 <木剑/872> 结束";
            Receive(longMessage, ChatType.Normal);
            check(string.Concat(chat.ChatLines.Select(l => l.Text)) == prefix + "木剑 和 木剑 结束",
                "Wrapping lost chat text around an item link.");
            check(chat.LinkedItemButtons.Count == 2 && chat.LinkedItemButtons[0].Location == chat.ChatLines[1].Location &&
                  chat.LinkedItemButtons[1].Location.X > chat.LinkedItemButtons[0].Location.X,
                "Item link buttons did not follow the displayed text.");
            var second = chat.LinkedItemButtons[1];
            var origin = chat.ChatLines[1].DisplayRectangle.Location;
            int offset = TextRenderer.MeasureText(CMain.Graphics, "木剑 和 ", chat.ChatFont,
                default, TextFormatFlags.NoPadding).Width;
            check(second.IsMouseOver(new(origin.X + offset + Measure("木剑") / 2, origin.Y + 6)),
                "The second title is outside the clickable link.");
            second.InvokeMouseClick(EventArgs.Empty);
            check(GameScene.HoverItem == item && scene.ItemLabel is { IsDisposed: false },
                "Clicking the wrapped link did not show its item details.");
            scene.CreateItemLabel(null);
            Receive("青_石: 价格 <买/卖> 参考", ChatType.Normal);
            check(chat.ChatLines.Single().Text.Contains("<买/卖>") && chat.LinkedItemButtons.Count == 0,
                "Plain angled text became a link.");
        }
        finally { GameScene.ChatItemList.Remove(item); }
        var mixed = string.Concat(Enumerable.Repeat("🌙星e\u0301", 32));
        Receive(mixed, ChatType.Normal);
        var actor = GameScene.User;
        actor.Chat("物品 <木剑/872> 价格 <买/卖>");
        check(actor.ChatLabel.Text == "物品 木剑 价格 <买/卖>", "Chat bubble changed a literal or exposed an item id.");
        actor.Chat(mixed);
        void CheckLines(string[] lines)
        {
            check(lines.Length > 1 && string.Concat(lines) == mixed &&
                  lines.All(s => s.Length > 0 && !char.IsLowSurrogate(s[0]) && s[0] != '\u0301'),
                "Chat split a Unicode text element.");
        }
        CheckLines(chat.ChatLines.Select(l => l.Text).ToArray());
        CheckLines(actor.ChatLabel.Text.Split('\n'));
        actor.ChatLabel.Dispose();
    }
}
