// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private int deaths, returnsToTown, revivals;

    private void ObserveRevival(Packet packet)
    {
        switch (packet)
        {
            case S.Death death when death.Location == new Point(296, 632):
                deaths++;
                break;
            case S.MapChanged map when deaths == 1 && map.Location == new Point(288, 616):
                returnsToTown++;
                break;
            case S.Revived:
                revivals++;
                break;
        }
    }

    private void VerifyRevival(GameScene scene, UserObject me, Action<MirControl> click,
        Action<int,int> hover, Action<int> advance)
    {
        switch (step)
        {
            case 0:
                if (deaths == 0 || !me.Dead || scene.RevivePrompt?.Visible != true) return;
                advance(900);
                break;
            case 1:
                Snapshot("death");
                click(scene.RevivePrompt.NoButton);
                advance(700);
                break;
            case 2:
                if (!me.Dead || returnsToTown != 0 || scene.RevivePrompt?.Visible == true ||
                    !scene.ReviveButton.Visible || scene.RevivePending)
                    throw new InvalidOperationException("Waiting for rescue must leave a usable return option.");
                Snapshot("wait");
                click(scene.ReviveButton);
                advance(250);
                break;
            case 3:
                if (scene.RevivePrompt?.Visible != true) throw new InvalidOperationException("Missing return prompt");
                click(scene.RevivePrompt.YesButton);
                advance(0);
                break;
            case 4:
                if (revivals == 0 || me.Dead) return;
                if (me.CurrentLocation != new Point(288,616) || me.HP != 29 || me.MP != 65 ||
                    scene.RevivePrompt?.Visible == true || scene.ReviveButton.Visible || scene.RevivePending)
                    throw new InvalidOperationException($"Invalid respawn state {me.CurrentLocation} {me.HP}/{me.MP}");
                advance(620);
                break;
            case 5:
                Snapshot("revival");
                hover(0,-2);
                advance(100);
                break;
            case 6:
                CMain_MouseDown(this,pointer);
                advance(0);
                break;
            case 7:
                if (me.CurrentLocation.Y != 615) return;
                ReleasePointer(pointer);
                advance(1200);
                break;
            case 8:
                if (me.Dead || me.CurrentLocation != new Point(288,615) || deaths != 1 ||
                    returnsToTown != 1 || revivals != 1 || scene.ReviveButton.Visible || scene.RevivePending)
                    throw new InvalidOperationException("Expected one death, one return and one step.");
                Snapshot("walk");
                Console.WriteLine($"REVIVE_PASS deaths={deaths} returns={returnsToTown} revivals={revivals} hp={me.HP} mp={me.MP}");
                Passed(me);
                break;
        }
    }
}
