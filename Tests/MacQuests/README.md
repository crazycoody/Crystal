# Portable quest dialogs

Run from the Crystal repository root with .NET 8.

```sh
dotnet build Tests/MacQuests -c Release -p:UsedAvaloniaProducts=
dotnet Tests/MacQuests/bin/Release/net8.0/MacQuests.dll
```

The test constructs a game scene and a sample NPC in an empty temporary profile. It opens the quest list through the NPC button, changes pages, checks links and coloured text, and drags a 200-line description to the end. It applies sample server progress packets, checks the reward selection required for completion, and opens a separate detail dialog to verify that its reward cells are independent.

It also verifies journal grouping, tracking, page limits for 20 quests, and retention of player progress after the diary is disposed.

Success prints `PASS MacQuests`. No server is contacted. Live acceptance, completion and inventory changes require the server integration check.
