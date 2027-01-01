// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;

namespace Client.Platform.Graphics;

// Lay out the existing expandable groups and their original left/right-click
// controls. The diary and the HUD both follow GameScene's server quest updates.
internal sealed class JournalArt
{
    private const int Pitch = 32, Rows = 13;
    private readonly QuestDiaryDialog diary;
    private readonly MirButton previous, next;
    private readonly int width;
    private int start, total;

    internal JournalArt(QuestDiaryDialog panel, MirButton done, MirButton close)
    {
        diary = panel;
        width = Math.Clamp(Settings.ScreenWidth-412,368,532);
        Setup(diary,width,536);
        diary.Location = new Point(16,14);
        Button(close,width-41,12,26,24,"×");
        Button(done,width-109,492,92,30,"关闭");
        previous = new MirButton { Parent = diary };
        next = new MirButton { Parent = diary };
        Button(previous,16,492,34,30,"▲");
        Button(next,55,492,34,30,"▼");
        previous.Click += (_,_) => Scroll(-Rows);
        next.Click += (_,_) => Scroll(Rows);
        diary.MouseWheel += Wheel;
        diary.BeforeDraw += (_,_) =>
        {
            var p = diary.DisplayLocation;
            Panel(diary);
            Label("任务日志",p.X+16,p.Y+31,18,Gold);
            Label($"{diary.Quests.Count} / {Globals.MaxConcurrentQuests}",p.X+112,p.Y+30,13,Muted);
            Label("左键查看详情   ·   右键切换追踪",p.X+16,p.Y+57,13,Muted);
            if (total == 0) Label("还没有接取任务",p.X+width/2,p.Y+252,16,Muted,true);
            else Label($"{start+1} – {Math.Min(total,start+Rows)}  /  {total}",p.X+104,p.Y+512,12,Muted);
        };
    }

    private void Wheel(object sender, MouseEventArgs e) => Scroll(-Math.Sign(e.Delta));
    private void Scroll(int amount) { start += amount; Layout(); }

    internal void Bind()
    {
        foreach (var group in diary.TaskGroups)
        {
            group.GroupLabel.Visible = false;
            var expand = group.ExpandButton;
            Setup(expand,width-32,30);
            expand.MouseWheel += Wheel;
            expand.BeforeDraw += (_,_) =>
            {
                var p = expand.DisplayLocation;
                Box(p.X,p.Y,expand.Size.Width,30,Well);
                Label(group.Expanded ? "−" : "+",p.X+16,p.Y+20,16,Ice,true);
                Label(string.IsNullOrWhiteSpace(group.Group) ? "未分类" : JevText.Translate(group.Group),p.X+36,p.Y+20,14,Gold);
                Label($"{group.Entries.Count}",p.X+expand.Size.Width-22,p.Y+20,13,Muted,true);
            };
            foreach (var entry in group.Entries)
            {
                entry.StateLabel.Visible = false;
                entry.Size = new Size(width-32,30);
                var button = entry.EntryButton;
                button.AutoSize = button.OutLine = false;
                button.Size = entry.Size;
                button.Text = "";
                button.MouseWheel += Wheel;
                button.BeforeDraw += (_,_) =>
                {
                    var p = button.DisplayLocation;
                    var quest = entry.Quest;
                    bool hot = button == MirControl.MouseControl || entry.Selected;
                    Box(p.X,p.Y,button.Size.Width,30,hot ? 0xff21494b : 0xff0e2028);
                    Label(entry.TrackQuest ? "●" : "○",p.X+16,p.Y+20,13,entry.TrackQuest ? Ice : Muted,true);
                    var name = JevText.Translate(quest.QuestInfo.Name);
                    int limit = (width-145)/14;
                    Label(name.Length > limit ? name[..limit]+"…" : name,p.X+36,p.Y+20,14,Text);
                    Label(quest.Completed ? "可交付" : "进行中",p.X+button.Size.Width-42,p.Y+20,13,quest.Completed ? Ice : Muted,true);
                };
            }
        }
        Layout();
    }

    internal void Layout()
    {
        total = diary.TaskGroups.Sum(g => 1+(g.Expanded ? g.Entries.Count : 0));
        start = Math.Clamp(start,0,Math.Max(0,total-Rows));
        previous.Enabled = start > 0;
        next.Enabled = start+Rows < total;
        int index = 0;
        foreach (var group in diary.TaskGroups)
        {
            int first = Math.Max(0,index-start);
            int local = 0;
            group.Location = new Point(16,68 + first*Pitch);
            group.ExpandButton.Visible = index >= start && index < start+Rows;
            if (group.ExpandButton.Visible) local++;
            index++;
            foreach (var entry in group.Entries)
            {
                entry.Visible = group.Expanded && index >= start && index < start+Rows;
                if (entry.Visible) entry.Location = new Point(0,local++*Pitch);
                if (group.Expanded) index++;
            }
            group.Size = new Size(width-32,local*Pitch);
            group.Visible = local > 0;
        }
    }

    internal static void AttachTracker(QuestTrackingDialog panel)
    {
        panel.Location = new Point(16,210);
        panel.NotControl = true;
        panel.BeforeDraw += (_,_) =>
        {
            var p = panel.DisplayLocation;
            Panel(panel);
            Label("任务追踪",p.X+14,p.Y+23,13,Gold);
            Label("Q  日志",p.X+196,p.Y+23,12,Muted);
        };
    }

    internal static void PositionTracker(QuestTrackingDialog panel)
    {
        int line = 0;
        foreach (var label in panel.TaskLines)
        {
            label.Visible = line < Math.Max(3,(Settings.ScreenHeight-402)/19);
            if (!label.Visible) continue;
            bool header = label.Location.X == 5;
            int x = header ? 14 : 24;
            label.Text = JevText.Translate(label.Text);
            label.NotControl = true;
            label.AutoSize = label.OutLine = false;
            label.Size = new Size(245-x,19);
            label.Location = new Point(x,32+19*line++);
            label.ForeColour = Color.FromArgb(unchecked((int)(header ? Ice : Text)));
        }
        panel.Size = new Size(254,40+19*line);
    }
}
