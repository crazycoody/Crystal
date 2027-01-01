// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

// Exercise the server hit paths and decode their original client packets in memory.
Packet.IsServer = false;
int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

var map = new Map(new MapInfo { NoDropPlayer = true });
var player = new TestPlayer(map, "Alpha");
var other = new TestPlayer(map, "Beta");
var distant = new TestPlayer(map, "Distant") { CurrentLocation = new(Globals.DataRange + 1, 0) };
var a = new TestMonster(map);
var b = new TestMonster(map);
Check(player.ObjectID != other.ObjectID && a.ObjectID != b.ObjectID, "Object IDs must be distinct.");

void CheckPackets(TestPlayer attacker, MapObject target, int amount)
{
    foreach (var viewer in new[] { player, other })
    {
        var packets = viewer.Packets;
        var indicator = packets.OfType<S.DamageIndicator>().Single();
        Check(indicator.ObjectID == target.ObjectID && indicator.Damage == -amount &&
              indicator.Type == (amount == 0 ? DamageType.Miss : DamageType.Hit),
              $"Incorrect damage broadcast to {viewer.Name} for {target.ObjectID}.");
        if (amount == 0)
            Check(packets.Count == 1, "Blocked hit produced a struck packet.");
        else if (viewer == target)
            Check(packets.Count == 2 && packets[0] is S.Struck self && self.AttackerID == attacker.ObjectID,
                  "Player did not receive the original victim packet.");
        else
            Check(packets.Count == 2 && packets[0] is S.ObjectStruck struck &&
                  struck.ObjectID == target.ObjectID && struck.AttackerID == attacker.ObjectID &&
                  struck.Direction == target.Direction && struck.Location == target.CurrentLocation,
                  $"Incorrect struck broadcast to {viewer.Name}.");
        packets.Clear();
    }
    Check(distant.Packets.Count == 0, "Damage escaped the map visibility range.");
}

void Hit(TestPlayer attacker, TestMonster target, int power = 13, int expected = 11, DefenceType defence = DefenceType.AC)
{
    int before = target.HP;
    int returned = target.Attacked(attacker, power, defence, defence == DefenceType.AC);
    Check(returned == expected, $"Expected {expected}, received {returned} against {target.ObjectID}.");
    Check(target.HP == Math.Max(0, before - expected), "Incorrect monster health.");
    CheckPackets(attacker, target, expected);
}

// Fixed physical defence of two and magic defence of four remove random rolls.
for (int i = 0; i < 12; i++) Hit(player, a);
Check(a.HP == 868 && b.HP == 1000, "Repeated hits changed another target or scaled damage.");
Hit(player, a, power: 2, expected: 0);
Hit(player, a, power: 1, expected: 0);
Hit(player, a, power: 3, expected: 1);
for (int i = 0; i < 4; i++)
{
    Hit(player, b);
    Hit(other, a);
    Hit(player, a, expected: 9, defence: DefenceType.MAC);
}

var fire = new SpellObject { Caster = player, Spell = Spell.FireWall, Value = 13 };
for (int i = 0; i < 4; i++)
{
    int before = a.HP;
    fire.ProcessSpell(a);
    Check(a.HP == before - 9, "Ground spell ignored magic defence.");
    CheckPackets(player, a, 9);
}

player.Stats[Stat.Reflect] = 100;
for (int i = 0; i < 4; i++)
{
    int before = b.HP;
    int result = player.Attacked(b, 13, DefenceType.AC);
    Check(result == 0 && player.HP == 100 && b.HP == before - 11, "Incorrect reflected damage.");
    CheckPackets(player, b, 11);
}
player.Stats[Stat.Reflect] = 0;

var pet = new TestMonster(map) { Master = player };
for (int i = 0; i < 4; i++)
{
    Hit(player, pet);
    int before = other.HP;
    Check(other.Attacked(player, 13, DefenceType.AC) == 13 && other.HP == before - 13, "Incorrect PvP damage.");
    CheckPackets(player, other, 13);
}

var fragile = new TestMonster(map) { HP = 35 };
for (int i = 0; i < 3; i++) Hit(player, fragile);
Check(!fragile.Dead && fragile.HP == 2, "Monster died early.");
Hit(player, fragile);
Check(fragile.Dead && fragile.HP == 0, "Lethal hit did not clamp health.");
Console.WriteLine($"Combat damage checks passed: {checks}");

sealed class TestPlayer : PlayerObject
{
    public readonly List<Packet> Packets = new();

    public TestPlayer(Map map, string name)
    {
        Info = new CharacterInfo { Level = 10, Name = name, HP = 100 };
        CurrentMap = map;
        Node = new(this);
        ArmourRate = DamageRate = 1;
        Stats = new Stats { [Stat.HP] = HP };
        Report = new Reporting(this);
        map.Players.Add(this);
    }

    public override void Enqueue(Packet packet)
    {
        // Pin the client wire IDs and sizes independently of the current enum.
        var (id, length) = packet switch
        {
            S.Struck => (73, 8),
            S.ObjectStruck => (74, 21),
            S.DamageIndicator => (75, 13),
            _ => (0, 0)
        };
        if (length == 0) return;
        var bytes = packet.GetPacketBytes().ToArray();
        if (bytes.Length != length || BitConverter.ToInt16(bytes, 2) != id)
            throw new InvalidDataException($"Unexpected packet layout for {packet.GetType().Name}.");
        var decoded = Packet.ReceivePacket(bytes, out var extra);
        if (decoded?.GetType() != packet.GetType() || extra.Length != 0)
            throw new InvalidDataException($"Packet round trip failed for {packet.GetType().Name}.");
        Packets.Add(decoded);
    }
}

sealed class TestMonster : MonsterObject
{
    public TestMonster(Map map) : base(new MonsterInfo { Level = 10 })
    {
        CurrentMap = map;
        Node = new(this);
        ArmourRate = DamageRate = 1;
        HP = Stats[Stat.HP] = 1000;
        Stats[Stat.MinAC] = Stats[Stat.MaxAC] = 2;
        Stats[Stat.MinMAC] = Stats[Stat.MaxMAC] = 4;
    }

    // Keep the real hit and health paths, isolate loot and respawn.
    public override void Die() => Dead = true;
}
