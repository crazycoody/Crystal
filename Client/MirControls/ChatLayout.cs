// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace Client.MirControls;

internal static class ChatLayout
{
    internal readonly record struct Link(string Title, ulong Id, int X);
    internal sealed class Line
    {
        internal string Text = "";
        internal readonly List<Link> Links = [];
    }

    // Only a numeric suffix is an item id. Other angle brackets are normal chat.
    private static readonly Regex Item = new(@"<([^<>\r\n]+)/([0-9]+)>");

    internal static List<Line> Wrap(string text, Font font, int width)
    {
        var lines = new List<Line>();
        var line = new Line();
        void Break()
        {
            lines.Add(line);
            line = new Line();
        }
        bool Fits(string value) => TextRenderer.MeasureText(CMain.Graphics, value, font).Width <= width;
        void Append(string part, ulong? id = null)
        {
            if (part.Length == 0) return;
            // Keep an item on one line whenever the full title fits an empty line.
            if (id.HasValue && line.Text.Length > 0 && !Fits(line.Text + part)) Break();
            while (part.Length > 0)
            {
                int count = part.Length;
                if (!Fits(line.Text + part))
                {
                    count = 0;
                    while (count < part.Length)
                    {
                        int next = count + StringInfo.GetNextTextElementLength(part.AsSpan(count));
                        if ((count > 0 || line.Text.Length > 0) && !Fits(line.Text + part[..next])) break;
                        count = next;
                    }
                    if (count == 0) { Break(); continue; }
                }
                var segment = part[..count];
                if (id.HasValue)
                {
                    int x = TextRenderer.MeasureText(CMain.Graphics, line.Text, font, Size.Empty, TextFormatFlags.NoPadding).Width;
                    line.Links.Add(new Link(segment, id.Value, x));
                }
                line.Text += segment;
                part = part[count..];
                if (part.Length > 0) Break();
            }
        }

        int start = 0;
        foreach (Match match in Item.Matches(text))
        {
            if (!ulong.TryParse(match.Groups[2].Value, out ulong id)) continue;
            Append(text[start..match.Index]);
            Append(match.Groups[1].Value, id);
            start = match.Index + match.Length;
        }
        Append(text[start..]);
        lines.Add(line);
        return lines;
    }
}
