# Missing-library actor rendering

From the repository root, run the headless renderer against the original portable Client project with .NET 8.

```sh
dotnet run --project Tests/MacHero/MacHero.csproj -c Release -p:UsedAvaloniaProducts= -- Build/hero
```

Omit the argument after `--` to run the checks without saving images. The checks draw real `PlayerObject`, `NPCObject` and `MonsterObject` instances through `HeroArt` and use their original frame definitions. No connection or game artwork is required.

- `directions.png` shows the five professions and a merchant. Columns start at north and proceed clockwise.
- `impact.png` shows the same eight directions during each profession's attack or spell.
- `attacks.png` shows eight successive poses, returning to stance after a six-frame action.
- `motion.png` shows walking, running, taking damage, falling and jumping. Shorter cycles repeat.
- `archery.png` compares Delayed Explosion, Straight Shot and Double Shot. The projectile after release belongs to the game scene and is intentionally outside this renderer.

The test verifies actor poses in isolation. Use the full client to check tile positioning, game effects and collisions.
