# PvP Bootcamp Companion

A small Windows app for **World of Warcraft: Forever** players who use [pvpbootcamp.com](https://pvpbootcamp.com) and the
free PvP Bootcamp addon. It makes the site's **1% better** focus automatic:

1. After each battleground (or duel), it uploads the new part of your combat log to pvpbootcamp.com.
2. pvpbootcamp.com finds your most frequent mistake and sets your goal: 1% better than your last 10 battles.
3. The app writes that focus into the addon's folder (`Focus.lua`), together with the drill and combos the site picked
   from your fights (`Synced.lua`). At the next battleground gates (after a `/reload`), the addon shows your focus, your
   goal and how your last battle went.
4. The addon counts what the combat log doesn't hold (presses that couldn't work); the app sends those counts back.

Nothing to copy or paste. The app sits next to the clock and does this by itself.

## What it reads and sends

- **Reads:** `Logs\WoWCombatLog*.txt` (only the part since its last upload) and the addon's saved file
  `WTF\Account\...\SavedVariables\PvPBootcamp.lua` (only its battle counts and your level per class).
- **Sends to pvpbootcamp.com:** those log parts (compressed) and the counts, with your key. The site reads each log part
  and throws it away at once; it keeps short fight summaries for your account. Details: pvpbootcamp.com/privacy.
- **Writes:** `Interface\AddOns\PvPBootcamp\Focus.lua` and `Synced.lua`, and its own settings in
  `%APPDATA%\PvPBootcampCompanion`.
- It never touches the game itself, reads no game memory and sends no keys or clicks to the game.

## Linking (no password)

Like signing in on a TV: the app shows a code, you open pvpbootcamp.com/link while signed in and confirm the code. The app
gets its own key for your account, stored encrypted for your Windows user (DPAPI). Remove a PC any time under
**Connected PCs** on your account page; its key stops working at once.

## Build

Needs the .NET 10 SDK on Windows.

```
dotnet build
dotnet test
dotnet run --project src/PvPBootcampCompanion -- --server http://localhost:5014
```

The release file (one .exe, no .NET needed on the player's PC):

```
dotnet publish src/PvPBootcampCompanion -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```

`--server` points the app at another server (for testing against a local copy of the site); it's remembered, and the link
starts over.

## License

MIT, see [LICENSE](LICENSE). PvP Bootcamp is a fan project and isn't affiliated with Blizzard Entertainment. World of
Warcraft is a trademark of Blizzard Entertainment, Inc.
