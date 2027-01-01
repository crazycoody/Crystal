// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes.Dialogs;
using System.Text.RegularExpressions;

namespace Client.Platform.Graphics;

// Wrap before paging, preserving the original quest links and colour tags. Each
// visible span owns its hit rectangle instead of drawing over a second copy.
internal sealed class QuestText
{
    private readonly record struct Run(string Text, Color Color, string Type = null, string Id = null);
    private readonly List<List<Run>> rows = [];
    private readonly QuestMessage body;
    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private static readonly Regex Tags = new(@"\{(?<word>[^{}\/]+)/(?<color>[^{}]+)\}|" +
        NPCDialog.ItemLink + "|" + NPCDialog.NPCLink + "|" + NPCDialog.MonsterLink, RegexOptions.IgnoreCase);
    private static readonly Regex Words = new(@"\S+|\s+");
    private static readonly Color Gold = Color.FromArgb(244, 212, 157), Ice = Color.FromArgb(117, 234, 217);
    private int used;

    internal QuestText(QuestMessage message, params string[] headings)
    {
        body = message;
        foreach (string line in message.CurrentLines)
        {
            Color color = rows.Count == 0 ? Gold : headings.Contains(line) ? Ice : Color.FromArgb(222, 234, 231);
            foreach (string paragraph in JevText.Translate(line).ReplaceLineEndings("\n").Split('\n'))
            {
                NewRow();
                int start = 0;
                foreach (Match tag in Tags.Matches(paragraph))
                {
                    Add(new Run(paragraph[start..tag.Index], color));
                    if (tag.Groups["word"].Success)
                    {
                        var shade = Color.FromName(tag.Groups["color"].Value);
                        Add(new Run(tag.Groups["word"].Value, shade.A == 0 ? color : shade));
                    }
                    else
                    {
                        var type = NPCDialog.ItemLink.IsMatch(tag.Value) ? "ITEM" :
                            NPCDialog.NPCLink.IsMatch(tag.Value) ? "NPC" : "MONSTER";
                        var id = tag.Groups["idx"].Value;
                        string caption = NPCDialog.GetDisplayNameForLink(type, id, tag.Groups["name"].Value);
                        Add(new Run(caption ?? id, Ice, type, id));
                    }
                    start = tag.Index + tag.Length;
                }
                Add(new Run(paragraph[start..], color));
            }
        }
        message.CurrentLines = rows.Select(row => string.Concat(row.Select(run => run.Text))).ToList();
    }

    private int Measure(string text) => TextRenderer.MeasureText(CMain.Graphics, text, body.Font, default, Flags).Width;

    private void NewRow()
    {
        rows.Add([]);
        used = 0;
    }

    private void Add(Run run)
    {
        foreach (Match match in Words.Matches(run.Text))
        {
            string word = match.Value;
            int width = Measure(word);
            if (used + width > body.Size.Width && used > 0) NewRow();
            if (width <= body.Size.Width)
            {
                Append(run with { Text = word }, width);
                continue;
            }

            // A Chinese sentence may have no spaces. Keep surrogate pairs intact.
            foreach (var rune in word.EnumerateRunes())
            {
                var text = rune.ToString();
                int advance = Measure(text);
                if (used + advance > body.Size.Width) NewRow();
                Append(run with { Text = text }, advance);
            }
        }
    }

    private void Append(Run run, int width)
    {
        if (used == 0 && string.IsNullOrWhiteSpace(run.Text)) return;
        var row = rows[^1];
        if (row.Count > 0 && row[^1].Color == run.Color && row[^1].Type == run.Type && row[^1].Id == run.Id)
            row[^1] = run with { Text = row[^1].Text + run.Text };
        else row.Add(run);
        used += width;
    }

    internal void Display()
    {
        foreach (var old in body.Controls.ToArray()) old.Dispose();
        body.BottomLine = Math.Min(rows.Count, body.TopLine + body.LineCount);
        body.ScrollUpButton.Enabled = body.TopLine > 0;
        body.ScrollDownButton.Enabled = body.BottomLine < rows.Count;
        for (int i = body.TopLine; i < body.BottomLine; i++)
        {
            int x = 0;
            foreach (var run in rows[i])
            {
                int width = Measure(run.Text);
                var label = new MirLabel
                {
                    Parent = body, Text = run.Text, Font = body.Font,
                    Location = new Point(x, (i - body.TopLine) * 18), Size = new Size(width, 18),
                    DrawFormat = Flags | TextFormatFlags.VerticalCenter, OutLine = false,
                    ForeColour = run.Color, NotControl = run.Type == null
                };
                if (run.Type != null)
                {
                    label.MouseEnter += (_, _) =>
                    {
                        label.ForeColour = Gold;
                        NPCDialog.ShowTooltipForLink(run.Type, run.Id, label.DisplayLocation);
                    };
                    label.MouseLeave += (_, _) =>
                    {
                        label.ForeColour = Ice;
                        NPCDialog.HideTooltipForLink();
                    };
                    label.MouseWheel += (_, e) => body.OnMouseWheel(e);
                }
                x += width;
            }
        }
        body.Redraw();
    }
}
