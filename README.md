# PvP Bootcamp Companion

Your personal PvP coach for **World of Warcraft: Forever**, on your PC. A small free Windows app that works with
[pvpbootcamp.com](https://pvpbootcamp.com) and the free PvP Bootcamp addon:

1. The moment a battleground (or duel) ends, it brings the fight to pvpbootcamp.com.
2. pvpbootcamp.com finds the mistake that cost you the most and sets your goal for the next battles.
3. At the next battleground gates it's waiting in your addon: what to fix, what to do instead, and the drill and combos
   picked from your fights. After the battle you see whether you beat your goal, and your streak.

Set up in a minute, then just play. The app sits next to the clock and does the rest; click its icon to see your status
and your focus.

## How it works

- **After every battleground** it picks up the new part of your combat log (`Logs\WoWCombatLog*.txt`) and the addon's
  battle counts, and sends them to pvpbootcamp.com.
- **Your build** goes along whenever it changes: each character's talents and, with addon 0.8.5, its name, action bars and
  keys and your keys for moving and targeting, so the arena on pvpbootcamp.com plays your own character.
- **pvpbootcamp.com** turns them into your focus, your goal, your drills and your progress on your own page.
- **Back in the addon** they wait for you at the next gates: `Interface\AddOns\PvPBootcamp\Focus.lua` and `Synced.lua`.

## Linking

Like signing in on a TV: the app shows a code, you confirm it on pvpbootcamp.com/link while signed in, done. The app gets
its own key for your account, stored encrypted for your Windows user (DPAPI).

## Build

Needs the .NET 10 SDK on Windows.

```
dotnet build
dotnet test
dotnet run --project src/PvPBootcampCompanion -- --server http://localhost:5014
```

The release file (one .exe, no .NET needed on the player's PC; GitHub Actions builds the published one from a `v<version>` tag):

```
dotnet publish src/PvPBootcampCompanion -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```

`--server` points the app at another server (for testing against a local copy of the site); it's remembered, and the link
starts over.

## Code signing policy

Releases will be signed with Microsoft Artifact Signing, publisher Reihax UG (haftungsbeschränkt), once Microsoft has
confirmed the company's identity.

Every release is built from this repository's source by GitHub Actions ([Build](.github/workflows/build.yml)) and
published on the [releases page](https://github.com/nedimm/pvpbootcamp-companion/releases).

- Committers and reviewers: [nedimm](https://github.com/nedimm)
- Approvers: [nedimm](https://github.com/nedimm)

Privacy: the Companion app sends your battlegrounds and duels, and your characters' builds, to pvpbootcamp.com once you
link it to your account. See
the [privacy policy](https://pvpbootcamp.com/privacy).

## License

MIT, see [LICENSE](LICENSE). PvP Bootcamp is a fan project and isn't affiliated with Blizzard Entertainment. World of
Warcraft is a trademark of Blizzard Entertainment, Inc.
