# Host Tools (Pummel Party)

🇩🇪 Deutsch: [README.de.md](README.de.md)

BepInEx 5 mod with tools for the **host** and the group. Every feature can be switched on or off in the config or in the mod menu. Anything that changes the game is an open house rule: it is off by default and announced in the chat as soon as it applies. For all host features, the other players do not need the mod.

> ⚠️ **Exception: looking around while spectating (Freedom to roam).** This feature runs on your own computer. **Every player who wants to use it has to install the mod.** For everything else, the mod on the host is enough.

All in-game texts, including the chat announcements, are English or German. They follow the language of the mod menu, without it that of the game (German, otherwise English). Everyone sees the chat announcements in the language of the host.

## Features

### End a minigame (host only; up to 0.1.1 the separate mod "Minigame Skip")
The host can end a running minigame early, e.g. when it is stuck. After that the game continues normally (results screen, rewards, next round). The mod uses the same way as the game's built-in "Skip minigame" button. The other players do not need a mod for this.
- **F3** (host only, during countdown or play) opens a small choice (the same buttons are also on the Host Tools page in the mod menu, F4):
  - **1** – Score current standings: the game's regular scoring at the moment of ending. In survival minigames the players still alive get the top score.
  - **2** – No scoring: everyone shares 1st place and gets its reward. The minigame does not count for consolation items.
  - **F3** again – cancel. The choice closes by itself after 15 s.
- **Pause menu**: the "Skip minigame" button appears in all minigames (otherwise only in workshop minigames). Scoring there: current standings.
- On clients, F3 only shows the hint that only the host can end a minigame.
- If you had Minigame Skip before: the installer removes the old folder `BepInEx/plugins/MinigameSkip`, and Host Tools takes over its key and pause menu setting once (an old key F9 becomes F3). While the old folder is still there, the feature stays off in Host Tools so that nothing runs twice.

### Consolation items (house rule, default: off)
Whoever was often near the bottom in the last minigames of the current match gets a consolation item with the minigame result.
- Default rule: at least **3×** last or second to last in the last **5** minigames. With 2 participants only last place counts.
- The item is drawn at random from a fixed list. Items disabled in the game rules are skipped.
- Whoever already gets an item in the result gets no extra one. After a consolation item there is none for **3** minigames.
- Team mode: statistics and consolation item apply to the team.
- Minigames in which everyone is placed the same (e.g. "no scoring" when ending a minigame) do not count.
- At the first scored minigame of a match, the host announces in the chat that the house rule is active. Every consolation item is announced as well.
- The statistics start over with every board start.

### Give gifts: items, keys, trophies (house rule, default: off)
On the board the host can give items, keys and trophies to players and bots, e.g. a shotgun to everyone. The other players do not need a mod, and the mod menu is not required.
- **F2** or `Open "Give gifts"` in the mod menu (F4, Host Tools page) opens a separate window. Switch the house rule on first (mod menu or config).
- Tick the **players** on the left (several at once, plus "All" and "None"), choose the **gift** on the right: keys, trophies or one of the items enabled in the lobby rules, with the game's own icons. At the bottom: **Amount** per player (items 1–5, keys 5–100 in steps of 5, trophies 1–3) and **Give**. The window stays open afterwards.
- Mouse or keyboard: arrows move, Tab switches between players and gifts, Space ticks a player, + / - amount, Enter gives, Esc or F2 closes. Controller: d-pad, A ticks a player, LB/RB amount, X gives, B closes.
- The game gets no input while the window is open. It closes by itself when a minigame starts.
- Every grant is announced in one chat line, e.g. "Host gives Anna, Ben: Shotgun" or "Host gives Anna: 10 keys".
- If a trophy reaches the number needed to win, the game ends the match itself: after the next landing on a space, at the latest at the end of the round.
- Keys given this way count as collected keys in the game's own statistics, so also for the end-of-match trophy "most keys gained".
- Works only on the board, not in a minigame or on the results screen.
- Team mode: the gift goes to the team's shared stock, once per team even if several members are ticked.
- The game cannot store more than 255 of one item, 255 trophies or 32767 keys. What does not fit is not given and the host is told.
- The icons are only read from the running game. The mod contains no game images and saves none.

### Save the game and keep backups (default: on)
Changes nothing in the game flow, only how it is saved. Host only.
- **Save game** in the mod menu (F4, Host Tools page) or an optional key of your choice queues a save. At the start of the next turn the game writes the state safely to disk, even where it would not do so otherwise (first turn, right after loading). Then "Spielstand gespeichert (Zug N)" appears in the chat.
- **20** turn saves per match are kept instead of 4. They appear in the game's normal load dialog.
- After every save the mod puts a copy of `BoardSaves.pps` into `BepInEx/data/host-tools/saves/`, e.g. `BoardSaves_20261128-213005_Zug07.pps` ("Zug" = turn). It keeps at most 50 backups and none older than 30 days; the newest one always stays.

**Restoring a backup** (quit the game first):
1. Copy the current `BoardSaves.pps` somewhere safe. Under Proton it is in `~/.local/share/Steam/steamapps/compatdata/880940/pfx/drive_c/users/steamuser/AppData/LocalLow/Rebuilt Games/Pummel Party/`, on Windows in `%USERPROFILE%\AppData\LocalLow\Rebuilt Games\Pummel Party\`.
2. Copy the backup you want from `BepInEx/data/host-tools/saves/` there and rename it to `BoardSaves.pps`.
3. Start the game and pick the turn save in the load dialog.

### Chest diagnostics (default: on)
Read only, host only. When a new chest (or weapon space) appears, the mod recomputes the game's choice of space and writes it to `BepInEx/data/host-tools/chest-log/Chests_<date>.txt`, one file per match.
The game gives every free space the smallest distance as its score: each player's walking distance forward, the distance to and from every other chest, the distance from every weapon space. It picks one of the 15 spaces with the highest score at random. If it finds no path, the distance counts as 1000.
The report shows player and chest positions, the chosen space with rank, score and the limiting distance, the limit of the pool of 15, ties at the limit and spaces with distance 1000. On a tie the order in the game is random; the ranking in the report then sorts by space number.

### Look around while spectating – Freedom to roam (default: on) – ⚠️ everyone needs the mod
On the board you can look around freely at any time with the game's look-around key ("View Map": **R**, the same button on a controller), even when another player is on turn. This also works during dice rolls, walking, items, the shop and events.
- The controls are the same as when looking around on your own turn: move and zoom.
- **R** again ends the view. When it is your turn or a minigame starts, it returns automatically.
- For the player on turn everything stays as in the game.
- In the map view an arrow in the colour of the player on turn points to them, with their name. If they are off screen, the arrow sits at the screen edge and points in their direction. The arrow also appears when looking around normally on your turn, but only for players with the mod.
- Purely local: the other players see nothing of it, nothing changes in the game flow. Camera moves of the game, e.g. to an event, are caught up after the view ends.

## Settings
`BepInEx/config/hosttools.pummelparty.cfg` (created on first start). All settings are also in the mod menu (F4).
Up to 0.4.0 the section and key names were German; they are renamed once on first start, the values stay.

Section `[ConsolationItems]`:
`Enabled` (false), `Window` (5), `MinTimesAtBottom` (3), `BottomPlaces` (2), `Cooldown` (3), `Items` (`BoxingGlove, HealthKit, Magnet, BeeHive, Eggplant`).

Section `[GiveItems]` (give gifts): `Enabled` (false), `Key` (F2).

Section `[Saving]`: `Key` (empty = mod menu only), `TurnSaves` (20, 0 = game default), `Backup` (true), `BackupFolder` (empty = default), `BackupsKept` (50), `BackupMaxAgeDays` (30).

Section `[Diagnostics]`: `ChestLog` (true).

Section `[EndMinigame]`: `Key` (F3), `PauseMenuButtonForAll` (true).

Section `[LookAround]`: `Enabled` (true), `Key` (empty = only the game binding "View Map"; otherwise an additional keyboard key).

Possible item names: BoxingGlove, Shotgun, HealthKit, BeeHive, Magnet, Eggplant, SwapItem, WreckingBall, RocketSkewer, TacticalCactus, Present, SummoningStaff, GigaLaser, NukeBarrel, Challenge.

## Installation
Easiest with the shared installer from the [pummelmods release](https://github.com/RichtigerBot/pummelmods/releases).

From source (requires BepInEx 5 in the game folder):
```
dotnet build src/HostTools -t:InstallPlugin
```
This copies `HostTools.dll` to `<game folder>/BepInEx/plugins/HostTools/`. Consolation items are off by default; switch them on in the mod menu or in the config (`[ConsolationItems] Enabled = true`).

## Uninstall
Delete the folder `BepInEx/plugins/HostTools/`, optionally also `BepInEx/config/hosttools.pummelparty.cfg`.

## Development
- Build: `dotnet build`, test: `dotnet test` (logic without Unity in `src/HostTools/Logic/`).

## Interface for other plugins: early minigame end
Static class `HostTools.ForcedEnd` in `HostTools.dll` (up to minigame-skip 0.1.1: `MinigameSkip.ForcedEnd, MinigameSkip`), readable via reflection:

| Member | Type | Meaning |
|---|---|---|
| `Active` | bool | the current/last minigame was ended early |
| `Mode` | string | `intermediate`, `noScore` or `unknown` (client: the host's scoring is unknown) |
| `Source` | string | `hotkey`, `pauseMenu` (host) or `host` (client, the end came from the host) |
| `MinigameName` | string | `MinigameDefinition.minigameName` |
| `Count` | int | goes up by 1 on every early end |

Set as soon as the game starts the end (before the results screen). Reset when the next minigame has loaded.

## License
MIT, see [LICENSE](LICENSE). Unofficial fan mod, not affiliated with Rebuilt Games.
