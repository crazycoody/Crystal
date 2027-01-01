# Portable client input tests

Run from the Crystal repository root with .NET 8 on macOS.

```sh
dotnet build Tests/MacInput -c Release -p:UsedAvaloniaProducts=
dotnet Tests/MacInput/bin/Release/net8.0/MacInput.dll
```

The test references the portable Client project and uses a temporary empty working directory. It runs without a visible window, game data, a server, or a user profile. Success prints `PASS MacInput`.

It checks Windows-compatible shortcut values, modifier translation, Chinese text selection, immediate validation, Enter handling, password masking, dialog stacking and disposal. It renders message, text input and amount dialogs with the primary UI library absent, checking their bounds, hit areas and amount limits.

The shortcut tests cover legacy numeric bindings, malformed keys, strict modifier matching, held spell lock across a cast, focus resets, reserved combinations, binding conflicts, repeat suppression, skill-bar mode changes, failed saves, and restoring defaults. A deliberately unwritable KeyBinds.ini produces a diagnostic during the rollback test. The map test runs after a scene is disposed before its first map arrives, so a stale player would obscure the map fixture.

With chat history present, the tests bind Ctrl plus Up, Down, Home, End, Page Up or Page Down to the first spell slot. Each chord must queue the assigned spell at both ends and in the middle of the log. The plain key must still scroll. The tests also cover modal dialogs and the chat editor. The separate switch-session check routes Page Up through the Avalonia window and reports `CHAT_SHORTCUT_PASS`.

The map test writes four temporary solid-colour library frames for the background, search button, map and NPC marker. It checks that short Chinese NPC names and original names locate the same server records, scrolls between pages, checks rendered pixels and exercises coordinate routing. System IME composition, OS clipboard integration and desktop focus changes still require a window.
