# Changelog

## 0.1.7

- **Upload now tells you what happened**: right after the click the Companion app says "Checking your log…", then the answer, in its window and as a note next to the clock: "Sent 3 fights just now.", "Checked just now: no new fights since 14:32." or why it couldn't, and that it tries again by itself.
- **World PvP fights go up too**: with PvP Bootcamp addon 0.8.6, logging turns on when an enemy player comes near, and the Companion app takes those fights to pvpbootcamp.com like your battlegrounds and duels.

## 0.1.6

- **Signed by Reihax UG**: Windows now shows Reihax UG (haftungsbeschränkt), the company behind PvP Bootcamp, as the Companion app's publisher, signed through Microsoft Artifact Signing.

## 0.1.5

- **Your character on your account**: the Companion app brings each character's newest build to your pvpbootcamp.com account: its talents and, with the next addon version, its name, action bars and keys, your keys for moving and targeting included. Whenever your build changes, it goes again by itself, so what's coming next on pvpbootcamp.com plays your own character, with your bars and your keys.

## 0.1.4

- **Updates in one click**: when a new version is out, click the note, **Update** in the menu or the button in the Companion app's window. It downloads the new version from GitHub, checks it and restarts as the new version in a few seconds, with your link, folder and Startup shortcut as they were.
- **Starts with Windows every time**: the Companion app now starts from a shortcut in your Startup folder, and it shows in Task Manager's Startup apps. Your old setting moves over by itself, and the shortcut follows each new version.
- **Stays linked after a sign-in**: when Windows isn't ready to hand over the Companion app's settings right after you sign in, it waits for them instead of asking you to link again, and it never saves over them.

## 0.1.2

- **Your own window**: click the icon next to the clock and the app shows whether this PC is connected, your WoW folder, your last upload and your focus with your last battle and streak, with **Upload now** and **Open my page**.

## 0.1.1

- One link window at a time: clicking the icon while you link brings the open window to the front.

## 0.1.0

The first release.

- Links this PC to your pvpbootcamp.com account with a code (no password); the key is stored encrypted for your Windows user.
- Finds your World of Warcraft: Forever folder by itself, or asks once.
- After each battleground or duel, sends the new part of your combat log to pvpbootcamp.com, compressed.
- Writes your focus (Focus.lua) and the drill and combos picked from your fights (Synced.lua) into the
  PvP Bootcamp addon's folder; a `/reload` at the gates shows them.
- Sends the addon's own counts (presses that couldn't work) back, so your goal and streak follow every battle.
- Sits next to the clock: status, upload now, pause, start with Windows (on once linked), unlink.
- Tells you when a newer version is out (it asks GitHub for the latest release at start and twice a day).
