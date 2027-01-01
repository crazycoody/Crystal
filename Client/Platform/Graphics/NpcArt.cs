// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes.Dialogs;
using System.Text.RegularExpressions;
using static Client.Platform.Graphics.DialogArt;
using static System.Math;

namespace Client.Platform.Graphics;

// All actions still belong to the controls created by NPCDialog's script parser.
// Each large-button row occupies two text lines in the same scroll range.
internal sealed class NpcArt
{
    private const int BodyTop = 38, LineHeight = 19, Inset = 16;
    private const int ThumbTop = 62, ThumbRange = 80;
    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private readonly NPCDialog dialog;
    private readonly Font font;
    private readonly int width, columns;
    private int textRows;
    private int ScrollX => width-31;

    internal static string Display(string line) => JevText.Translate(line);

    internal NpcArt(NPCDialog dialog, Font font, MouseEventHandler wheel)
    {
        this.dialog = dialog;
        this.font = font;
        width = Clamp(Settings.ScreenWidth-404,370,610);
        columns = width >= 520 ? 3 : 2;
        Setup(dialog,width,198);
        dialog.Location = new Point(16,14);
        dialog.NameLabel.Visible = false;
        Button(dialog.CloseButton,width-40,7,25,23,"×");
        Button(dialog.HelpButton,width-70,7,25,23,"?");
        Button(dialog.QuestButton,width-142,7,67,23,Settings.Language == "Chinese" ? "任务" : "Quests");
        Button(dialog.UpButton,ScrollX,38,20,20,"▲");
        Button(dialog.DownButton,ScrollX,166,20,20,"▼");
        Button(dialog.PositionBar,ScrollX,ThumbTop,20,20,"≡");
        dialog.BigButtonDialog.MouseWheel += wheel;
        dialog.BeforeDraw += (_,_) =>
        {
            var p = dialog.DisplayLocation;
            Panel(dialog);
            string name = dialog.NameLabel.Text;
            Label(string.IsNullOrWhiteSpace(name) ? "NPC" : Display(name),p.X+Inset,p.Y+24,15,Gold);
            Box(p.X+Inset,p.Y+34,width-2*Inset,1,Edge);
            if (dialog.PositionBar.Visible) Box(p.X+ScrollX+9,p.Y+ThumbTop,2,ThumbRange+20,Well);
        };
    }

    internal int IndexAt(int y) =>
        (int)Round(Clamp((y-ThumbTop)/(double)ThumbRange,0,1)*Max(0,dialog.CurrentLines.Count-dialog.MaximumLines));

    internal void ScrollTo(int index)
    {
        int max = Max(1,dialog.CurrentLines.Count-dialog.MaximumLines);
        dialog.PositionBar.Location = new Point(ScrollX,ThumbTop+(int)Round(index*ThumbRange/(double)max));
        dialog.UpButton.Enabled = index > 0;
        dialog.DownButton.Enabled = index < max;
    }

    internal void Reset()
    {
        foreach (var child in dialog.BigButtonDialog.Controls.ToArray()) child.Dispose();
        dialog.BigButtons.Clear();
        dialog.BigButtonDialog.Hide();
    }

    internal void LargeButton(BigButton button,string text,MouseEventHandler wheel)
    {
        button.Parent = dialog.BigButtonDialog;
        button.Text = "";
        button.MouseWheel += wheel;
        int w = (width-Inset-39)/columns;
        Button(button,0,0,w-6,31,text);
    }

    private int Measure(string text) => TextRenderer.MeasureText(CMain.Graphics,text,font,default,Flags).Width;

    // Wrap between words without cutting through an action, colour or tooltip.
    private static readonly Regex Words = new(@"<[^>]*>|\{[^}]*\}|\([^)]*\)|\[[^\]]*\]|\s+|[^\s<{(\[]+|.", RegexOptions.Compiled);

    internal List<string> Rows(List<string> source)
    {
        var rows = new List<string>();
        int limit = width-Inset-39;
        foreach (string line in source)
        {
            if (Measure(line) <= limit) { rows.Add(line); continue; }
            int x = 0, start = 0;
            foreach (Match part in Words.Matches(line))
            {
                string word = part.Value;
                int slash = word.IndexOf('/');
                if (slash > 1 && word[0] is '<' or '{' or '(') word = word[1..slash];
                int span = Measure(word);
                if (x+span > limit && x > 0 && !string.IsNullOrWhiteSpace(word))
                {
                    rows.Add(line[start..part.Index].TrimEnd());
                    start = part.Index;
                    x = 0;
                }
                x += span;
            }
            rows.Add(line[start..]);
        }
        textRows = rows.Count;
        for (int i=0;i<dialog.BigButtons.Count;i+=columns)
        {
            rows.Add("");
            rows.Add("");
        }
        return rows;
    }

    internal void Layout(int first)
    {
        int y = Max(0,textRows-first);
        var container = dialog.BigButtonDialog;
        container.Location = new Point(Inset,BodyTop+y*LineHeight);
        int height = Max(0,Min(dialog.MaximumLines-y,dialog.CurrentLines.Count-first-y))*LineHeight;
        Setup(container,width-Inset-39,height);
        container.Visible = height > 0 && dialog.BigButtons.Count > 0;
        for (int i=0;i<dialog.BigButtons.Count;i++)
        {
            int row = textRows-first+i/columns*2;
            var button = dialog.BigButtons[i];
            button.Visible = row >= 0 && row+2 <= dialog.MaximumLines;
            button.Location = new Point(i%columns*(container.Size.Width/columns),(row-y)*LineHeight+3);
        }
        ScrollTo(first);
    }

    internal void Line(MirLabel label,int row)
    {
        label.OutLine = false;
        label.DrawFormat = Flags;
        label.Size = new Size(width-Inset-39,LineHeight);
        label.Location = new Point(Inset,BodyTop+row*LineHeight);
        label.ForeColour = Color.FromArgb(unchecked((int)Text));
    }

    internal Point Offset(string prefix) => new(Measure(prefix),0);

    internal void Inline(MirLabel label,string action = null)
    {
        label.AutoSize = false;
        label.OutLine = false;
        label.DrawFormat = Flags;
        int available = width-39-label.Location.X;
        label.Size = new Size(Clamp(Measure(label.Text)+1,1,Max(1,available)),LineHeight);
        label.BeforeDraw += (_,_) =>
        {
            var r = label.DisplayRectangle;
            bool hot = MirControl.MouseControl == label;
            // Cover the original inline glyphs so only the coloured word is drawn.
            Box(r.X,r.Y,r.Width,r.Height,action == null ? 0xff0a171d : hot ? 0xff24534f : Well,2);
            if (action == null) return;
            label.ForeColour = Color.FromArgb(unchecked((int)(hot ? Gold : Ice)));
            Box(r.X,r.Bottom-2,r.Width,1,hot ? Gold : Ice,0);
        };
    }
}
