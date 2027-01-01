using C = ClientPackets;

namespace Client.MirNetwork;

// Shared by the Windows and macOS front ends. No scene or renderer dependencies.
public static class ClientCommands
{
    public static C.Login Login(string account, string password) =>
        new() { AccountID = account, Password = password };

    public static C.NewCharacter Create(string name, MirClass job, MirGender gender) =>
        new() { Name = name, Class = job, Gender = gender };

    public static C.StartGame Enter(SelectInfo character) =>
        new() { CharacterIndex = character.Index };

    public static C.Walk Walk(MirDirection direction) => new() { Direction = direction };

    public static C.Attack Attack(MirDirection direction, Spell spell = Spell.None) =>
        new() { Direction = direction, Spell = spell };
}
