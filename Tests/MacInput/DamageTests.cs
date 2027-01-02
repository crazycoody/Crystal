// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using S = ServerPackets;

internal static class DamageTests
{
    internal static void Run(Action<bool, string> check)
    {
        var saved = (CMain.Time, Settings.DisplayDamage);
        try
        {
            CMain.Time = 100;
            Settings.DisplayDamage = true;
            var player = GameScene.User = new UserObject(620);
            using var scene = new GameScene();
            MirScene.ActiveScene = scene;
            scene.MapControl = new MapControl { Parent = scene };
            var monster = new MonsterObject(621);
            monster.DisplayRectangle = new Rectangle(400, 300, 48, 32);
            player.DisplayRectangle = new Rectangle(100, 300, 48, 32);
            void Send(MapObject target, int amount, DamageType type = DamageType.Hit) =>
                scene.ProcessPacket(new S.DamageIndicator { ObjectID = target.ObjectID, Type = type, Damage = amount });
            void DrawDistinct(MapObject target, int count)
            {
                target.DrawDamages();
                check(target.Damages.Count == count, "Expected one label per indicator.");
                var bounds = new List<Rectangle>();
                foreach (var damage in target.Damages)
                {
                    var label = damage.DamageLabel;
                    var rect = label.DisplayRectangle;
                    check(!label.IsDisposed && rect.Width > 0 && rect.Height > 0 && rect.Y >= 0,
                        "A visible actor lost its damage text.");
                    check(!bounds.Any(rect.IntersectsWith), "Same-target damage labels overlapped.");
                    bounds.Add(rect);
                }
            }

            Send(monster, -11);
            Send(monster, -11);
            DrawDistinct(monster, 2);
            var start = monster.Damages[1].DamageLabel.Location;
            Send(player, -11);
            DrawDistinct(player, 1);
            check(player.Damages[0].DamageLabel.Location.Y == start.Y, "Different targets shared a stack.");
            CMain.Time += 300;
            monster.DisplayRectangle.Offset(60, 0);
            DrawDistinct(monster, 2);
            check(monster.Damages[1].DamageLabel.Location == new Point(start.X + 60, start.Y - 15),
                "Original float speed or target tracking changed.");
            Send(monster, 0, DamageType.Critical);
            Send(monster, -1234567);
            Send(monster, 0, DamageType.Miss);
            Send(monster, 0, DamageType.Miss);
            DrawDistinct(monster, 6);
            check(monster.Damages[2].Text == GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.Crit) &&
                  monster.Damages[4].Text == GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.Miss),
                "Critical and Miss must keep their localized labels.");
            for (int i = 0; i < 4; i++) Send(monster, -i);
            monster.DisplayRectangle.Y = 150;
            DrawDistinct(monster, 10);
            var first = monster.Damages[0].DamageLabel;
            CMain.Time = 1101;
            DrawDistinct(monster, 8);
            check(first.IsDisposed, "Expired damage label was retained.");
            CMain.Time = 1401;
            DrawDistinct(monster, 2);
            CMain.Time = 1601;
            DrawDistinct(monster, 0);
            DrawDistinct(player, 0);

            for (int i = 0; i < 9; i++) Send(monster, -1);
            Send(monster, 0, DamageType.Miss);
            Send(monster, -2);
            DrawDistinct(monster, 10);
            var miss = monster.Damages[^1];
            var expired = monster.Damages[0].DamageLabel;
            check(monster.Damages.All(d => d.Text != "-2"), "Ten live labels should still fill the queue.");
            // The receive loop precedes rendering. The map hasn't drawn since the ten packets.
            CMain.Time += 1001;
            scene.MapControl.TextureValid = true;
            Send(monster, -7);
            check(monster.Damages.Count == 2 && monster.Damages[0] == miss && monster.Damages[1].Text == "-7",
                "Expired hits crowded out a new packet or cleared a live Miss.");
            check(expired.IsDisposed && !scene.MapControl.TextureValid, "New damage did not refresh the cached map.");
            DrawDistinct(monster, 2);
            CMain.Time += 1001;
            DrawDistinct(monster, 0);

            Settings.DisplayDamage = false;
            Send(player, 99);
            Send(player, -99);
            check(player.Damages.Count == 0, "DisplayDamage was ignored.");
            Settings.DisplayDamage = true;
            foreach (var actor in new MapObject[] { player, monster })
            {
                int[] amounts = [1, -1, 0, 1234567, int.MinValue, int.MaxValue];
                foreach (int amount in amounts) Send(actor, amount);
                DrawDistinct(actor, amounts.Length);
                for (int i = 0; i < amounts.Length; i++)
                {
                    int amount = amounts[i];
                    var label = actor.Damages[i].DamageLabel;
                    var expected = amount.ToString("+#,##0;-#,##0;0");
                    check(label.Text == expected, "Displayed value or sign differs from the signed Hit packet.");
                    var original = actor == player ? Color.Red : Color.White;
                    check(label.ForeColour == (amount > 0 ? Color.LightGreen : original),
                        "Healing must be distinct from damage without recoloring negative or zero hits.");
                }
                CMain.Time += 1001;
                DrawDistinct(actor, 0);
            }

            MirLabel Live(MapObject target)
            {
                Send(target, -15);
                DrawDistinct(target, 1);
                var label = target.Damages[0].DamageLabel;
                check(DXManager.ControlList.Contains(label), "Expected a rendered damage label.");
                return label;
            }
            void Released(MapObject target, MirLabel label) =>
                check(label.IsDisposed && !DXManager.ControlList.Contains(label) && target.Damages.Count == 0,
                    "An actor left the map with a live damage label.");

            var removed = Live(monster);
            scene.MapControl.RemoveObject(monster);
            check(!removed.IsDisposed, "Changing map cells must preserve active labels.");
            monster.Remove();
            Released(monster, removed);
            var previous = Live(player);
            scene.MapControl.ResetMap();
            Released(player, previous);
            check(MapControl.Objects[player.ObjectID] == player, "Map reset must keep the same user.");
            var leaving = Live(player);
            scene.MapControl.Dispose();
            Released(player, leaving);
            var pending = new MonsterObject(622) { DisplayRectangle = monster.DisplayRectangle };
            var last = Live(pending);
            scene.Dispose();
            Released(pending, last);
        }
        finally
        {
            (CMain.Time, Settings.DisplayDamage) = saved;
        }
    }
}
