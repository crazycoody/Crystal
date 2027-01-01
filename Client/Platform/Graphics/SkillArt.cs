using Client.MirControls;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;

namespace Client.Platform.Graphics;

internal static class SkillArt
{
    internal static string SkillsHint =>
        GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.SkillsKey, HelpArt.Binding(KeybindOptions.Skills));

    // Magic.Key is a protocol slot. The hero bindings are not adjacent to bar 2 in KeybindOptions.
    internal static string Binding(int slot) => slot switch
    {
        >= 1 and <= 16 => HelpArt.Binding(KeybindOptions.Bar1Skill1 + (slot-1)),
        >= 17 and <= 24 => HelpArt.Binding(KeybindOptions.HeroSkill1 + (slot-17)),
        _ => Settings.Language == "Chinese" ? "未分配" : "Unassigned"
    };

    // Sprite buttons are only 25–32 pixels wide. Keep the main key on its own line
    // and leave the full chord available in the control's hint.
    internal static string KeyText(int slot, bool singleLine = false)
    {
        if (slot == 0) return "";
        var binding = Binding(slot);
        if (binding is "未绑定" or "Unbound") return "—";
        int split = binding.LastIndexOf('+');
        string key = binding[(split+1)..];
        key = key switch
        {
            "PageUp" or "Prior" => "PgUp", "PageDown" or "Next" => "PgDn",
            "Return" => "Enter", "Escape" => "Esc", "Insert" => "Ins",
            "OemSemicolon" or "Oem1" => ";", "Oemplus" => "=", "Oemcomma" => ",",
            "OemMinus" => "-", "OemPeriod" => ".", "OemQuestion" or "Oem2" => "/",
            "Oemtilde" or "Oem3" => "`", "OemOpenBrackets" or "Oem4" => "[",
            "OemPipe" or "Oem5" => "\\", "OemCloseBrackets" or "Oem6" => "]",
            "OemQuotes" or "Oem7" => "'", _ => key.Replace("NumPad","N")
        };
        if (split < 0) return key;
        string modifiers = binding[..split];
        if (singleLine || modifiers.Contains('+'))
            modifiers = modifiers.Replace("Ctrl","C").Replace("Alt","A").Replace("Shift","S");
        return modifiers + (singleLine ? "+" : Environment.NewLine) + key;
    }

    internal static void FitLabel(MirLabel label, string text, int width, int height)
    {
        if (label.Text == text) return;
        label.Text = text;
        using var face = new Font(Settings.FontName,8f);
        var size = TextRenderer.MeasureText(CMain.Graphics,text,face);
        float scale = Math.Min(1,Math.Min((width-2f)/Math.Max(1,size.Width),(height-2f)/Math.Max(1,size.Height)));
        label.Font = new Font(Settings.FontName,8f*scale);
    }

    internal static void RefreshBindings(GameScene scene)
    {
        if (scene == null || scene.IsDisposed) return;
        if (scene.MainDialog is { } main)
        {
            string Hint(ClientTextKeys text, KeybindOptions key) =>
                GameLanguage.ClientTextMap.GetLocalization(text, HelpArt.Binding(key));
            main.SkillButton.Hint = SkillsHint;
            main.InventoryButton.Hint = Hint(ClientTextKeys.InventoryKey, KeybindOptions.Inventory);
            main.CharacterButton.Hint = Hint(ClientTextKeys.CharacterKey, KeybindOptions.Equipment);
            main.OptionButton.Hint = Hint(ClientTextKeys.OptionsKey, KeybindOptions.Options);
            main.QuestButton.Hint = Hint(ClientTextKeys.QuestsKey, KeybindOptions.Quests);
            main.GameShopButton.Hint = Hint(ClientTextKeys.GameShopKey, KeybindOptions.GameShop);
        }
        if (GameScene.User != null)
            foreach (var bar in scene.SkillBarDialogs) bar.Update();
        if (scene.HelpDialog != null)
            foreach (var page in scene.HelpDialog.Pages)
                if (page.Page is ShortcutInfoPage keys) keys.RefreshBindings();
        // CharacterDialog refreshes both player and hero rows during BeforeDraw.
        scene.Redraw();
    }

    // Give the original eight controls a hit area even without MagIcon.Lib.
    internal static void Attach(SkillBarDialog bar)
    {
        Setup(bar,272,44);
        bar.BindNumberLabel.Visible = false;
        bar.BeforeDraw += (_,_) => Panel(bar);
        for (int i = 0; i < bar.Cells.Length; i++)
        {
            int slot = i;
            var cell = bar.Cells[i];
            Setup(cell,30,32);
            cell.Location = new Point(9+i*32,6);
            bar.KeyNameLabels[i].Visible = false;
            cell.BeforeDraw += (_,_) =>
            {
                var owner = GameScene.User;
                int key = slot + bar.BarIndex * 8 + 1;
                var spell = owner?.Magics.Find(m => m.Key == key);
                var p = cell.DisplayLocation;
                bool active = spell?.Spell == Spell.HalfMoon && owner.HalfMoon ||
                    spell?.Spell == Spell.DoubleSlash && owner.DoubleSlash;
                bool hot = active || cell == MirControl.MouseControl;
                Box(p.X,p.Y,30,32,hot ? 0xff23494b : Well);
                if (hot) Box(p.X+.5f,p.Y+.5f,29,31,Ice,4,1);
                Label(KeyText(key,true),p.X+15,p.Y+(spell == null ? 20 : 12),10,spell == null ? Muted : Text,true,28);
                if (spell == null) return;
                string label = Drawing.Professions.Skill(spell.Spell,spell.Name);
                if (label.Length > 2) label = label[..2];
                Label(label,p.X+15,p.Y+26,11,active ? Ice : Gold,true);
                long left = spell.CastTime + spell.Delay - CMain.Time;
                if (left > 0 && spell.Delay > 0)
                    Box(p.X+2,p.Y+30,26*Math.Clamp(left/(float)spell.Delay,0,1),2,Ice);
            };
        }
    }

    internal static Point Position(int index, Point saved)
    {
        if (saved == new Point(index*216,0))
        {
            int offset = Settings.ScreenWidth < 1000 ? 64 : 0;
            return new Point(Settings.ScreenWidth/2-136, Settings.ScreenHeight-102-index*49-offset);
        }
        return new Point(Math.Clamp(saved.X,0,Settings.ScreenWidth-272),
            Math.Clamp(saved.Y,0,Settings.ScreenHeight-44));
    }
}
