# Avatar Skins for Pummel Party

🇩🇪 [Deutsche Anleitung (einfach erklärt)](README.de.md) · 💬 [Discord for questions and sharing](https://discord.gg/wgSkWYPK6c)

**Play Pummel Party as your own avatar.** A BepInEx 5 mod that replaces the default figure with your own **VRM avatar**, shared with your friends over Steam. Visual only, it changes nothing about the game.

![Two players with their own avatars on the win screen](docs/screenshots/win-screen.jpg)

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/minigame.jpg" alt="Avatar with wings and toon shading in a minigame"></td>
    <td width="50%"><img src="docs/screenshots/results.jpg" alt="Avatar next to the default figures of players without an avatar"></td>
  </tr>
  <tr>
    <td align="center"><sub>Works in minigames, with toon shading, glitter and outlines</sub></td>
    <td align="center"><sub>Players without an avatar keep the default figure</sub></td>
  </tr>
</table>

### Highlights
- 🎭 **Your avatar everywhere:** lobby, board, minigames, ragdoll and result screens. It follows the figure's animations and is scaled to fit automatically.
- 🔗 **Shared over Steam:** friends with the mod see your avatar without copying files around. The host approves new avatars with one key press.
- 🎛️ **Expressions in the game:** switch your avatar's VRChat expressions menu while playing: clothes and parts on/off, variants, sliders for blendshapes and colours, makeup, decals and glow. Radial menu like in VRChat (**F** or the right stick), everyone sees the result.
- 💃 **Emotes:** a wheel with dances, gestures and taunts (**G** or the left stick), with your avatar or the default figure. Players with the mod see them.
- ✨ **Toon shader:** rim lights, matcaps, emission, glitter, outlines, normal maps and transparency, taken over from Poiyomi materials. Decals are baked into the textures.
- 🛠️ **Converter:** pick your VRChat Unity project and avatar in a window, switch toggles (horns, jacket …), see a preview and get a ready-to-use VRM. Runs on Windows, macOS and Linux.
- 🌍 **English and German:** in-game texts and converter follow your system language.

**[⬇ Download the latest release](https://github.com/RichtigerBot/pummelmods/releases)**

> Unofficial fan mod. Not affiliated with or endorsed by Rebuilt Games. Contains no game files and no avatar models. Only use and share avatars you own and whose licence allows it.

## Installation (players)
**Windows:** download `AvatarSkins-Installieren.bat` from the latest release and double-click it. It finds the game, installs BepInEx, the mod and the converter (`<game>/AvatarSkins-Converter`), and asks for the group's invite code (optional). Running it again updates everything.

**Manual / Linux / Steam Deck:** download the ZIP from the releases and follow `INSTRUCTIONS.txt` inside (German: `ANLEITUNG.txt`). In short: copy the contents of `Into-the-game-folder` next to `PummelParty.exe`; on Linux/Steam Deck add the launch option `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

**Updates:** at game start the mod looks for a newer release on GitHub and asks (*Download*, *Later*, *Skip this version*). The download is checked against the release's SHA-256 and installed at the next game start by a small preloader patcher (`BepInEx/patchers/AvatarSkins`), because the running plugin cannot be replaced. Only the plugin and patcher files are updated. Off: `[Update] Check = false`.

**Uninstall:** Windows: double-click `AvatarSkins-Deinstallieren.bat` (in the ZIP and on the release page). It removes the mod, the converter, the config and the cache, asks before deleting your own avatar files, and removes BepInEx only if no other mod still uses it. By hand: delete `BepInEx/plugins/AvatarSkins`, `BepInEx/patchers/AvatarSkins`, `AvatarSkins-Converter` and `BepInEx/config/avatarskins.pummelparty.cfg`; see `INSTRUCTIONS.txt` for removing BepInEx.

## How it works
- Avatar files live in `BepInEx/data/avatar-skins/`. Your own avatar: `OwnAvatar = Split.vrm` in the config (independent of your player name). For other players a file `<PlayerName>.vrm` applies to that player automatically; alternatively use `Assignment`.
- The avatar is attached to the player figure and follows its movement (lobby, board, minigames with the normal figure, ragdoll, result screen). Size: automatically so the head sits as high as on the game figure (`FitTo = head|hips`), times the factor from the file and `Scale`.
- **F8** toggles avatars on and off for you (not saved). **F7** cycles your own avatar through all files in the folder (then the default figure) without restarting; the choice is saved as `OwnAvatar`.

## Expressions in the game
Avatars converted with 0.8.0 or later carry their VRChat expressions menu. In the game:

- **F** (or the right stick button) opens and closes the radial menu, like in VRChat. Mouse: click an entry, click the centre or right click to go back, Esc closes. Controller: left stick points, A chooses, B goes back. Submenus and the creator's icons are kept.
- Left of the radial stands your avatar: drag to turn it, mouse wheel to zoom at the pointer, drag with the right button to move the view, double click for the whole avatar.
- The button below the radial sets all entries of your avatar back to default; one more click undoes that, as long as you have not changed anything since.
- Developer tools (off by default, switch them on in the F9 window or with `[Debug] DevTools`): **Looks wrong** (below the radial) notes that the avatar or the last used entry does not look like in VRChat, with a picture and an optional description. The notes stay on your PC (`BepInEx/data/avatar-reports/`), nothing is sent; they help to find converter problems.
- **Import VRChat settings** (mod menu, Avatar Skins page) takes the values you last used for this avatar in VRChat (`LocalAvatarData`, searched automatically or set with `[Avatars] VRChatData`). If several VRChat uploads of the avatar fit, choose the file (date, Windows or Linux) above the button; the newest is the default.
- Right of the radial is the list of all your avatars: click one to wear it, click the header to fold the list (remembered). The search field finds avatars by name (Enter wears the first hit, Esc clears it), avatars with a star come first. The dots below change the colours of the menu.
- Toggles and choices switch parts, clothes and variants. Sliders (VRChat radial puppets): hold the mouse button on the ring and turn, the mouse wheel changes by 1 %, or turn the left stick.
- What can be switched: objects and material slots on/off, blendshapes, bone scales, UV tiles, and with the toon shader also colour (hue, tint, saturation, brightness), decals, emission, colour masks (makeup, freckles), matcaps (sclera, stockings, latex), glitter and post processing (grayscale, brightness).
- Choices are saved per avatar (in `<Avatar>.json` next to the VRM) and synced like the other avatar settings, so the other players see the same state.
- Entries the game cannot reproduce (gestures, sounds, particles, SPS, some shader effects) are left out; the converter lists them in its log.
- Older VRM files keep working unchanged, just without the menu. Convert again to get it.

### Emotes
**G** (or the left stick button) opens the emote wheel: dances, gestures and taunts, without sound. It works in the lobby, on the board, in minigames and on the result screens, with your avatar or the default figure. The same key stops a running emote, moving or the next turn stops it too. The animations are the game's own, the mod contains none; some can only be chosen once the game has loaded them. Only players with this version of the mod see the emotes. The host can switch them off for minigames (`[Sync] EmotesInMinigames`).

### Mod menu
With the mod menu (`modmenue.pummelparty`, opens with **F4**) installed, Avatar Skins adds its own page there: *Open VRM folder* (on Linux/Proton in the system file manager), the sync window, the VRChat import and all settings sorted by use. The expressions are only in the radial menu. Hints, questions and updates appear as cards in the style of the game (mod menu 0.2.0 or later). F4 then opens only the mod menu; an old `StatusKey = F4` is cleared once, the sync window stays reachable from the menu. The radial menu does not react while the mod menu is open.

## Sharing avatars
- Players with the mod share their avatars over Steam (a separate channel next to the game). With `[Sync] AlwaysShare` (default on, switch in the F4 window) every own avatar is shared; you confirm that you may distribute your avatars. With it off, **F6** confirms once per file.
- As host you accept new avatars with **F6** and reject them with **Ctrl+F6**, in a prompt at the top centre (buttons or keys). Until approval everyone, the host included, sees the default figure, unless the host turns on the preview (button, or `[Sync] PreviewBeforeApproval = true`).
- Approved without asking: files that are byte-identical (SHA-256) to one in your own avatar folder (these are not transferred either), avatars of your Steam friends (`[Sync] ApproveFriends`, default on, switch in the F4 window), and avatars from Steam IDs in `[Sync] TrustedSteamIDs` (the "Trust" switch in the F4 window; Steam IDs on purpose, names can be faked). Size and triangle limits still apply.
- Downloaded avatars are stored in `data/avatar-skins/cache/<sha256>.vrm`, decisions in `approved.txt` / `rejected.txt`.
- **F4** opens the status window: players with their mod version, loading progress, approval status (accept/reject as host), who has received your avatar, and sliders for your avatar's settings (written to the JSON below, applied for everyone at once).
- Setting changes only count in the lobby by default; during a match the state from the match start stays. The host can allow changes during the match (`[Sync] AllowChangesInMatch = true` or the switch in the F4 window); otherwise the sliders are locked during the match.
- At match start a hint appears if your avatar is not visible to everyone (not confirmed, not received, not approved, players without the mod).

### Faster downloads with a group server (optional)
Steam P2P manages roughly 0.25 MB/s, so a 20 MB avatar takes over a minute. If someone in the group runs the small file server in `server/`, avatars load from there in seconds:

- Everyone needs `[Sync] SourceUrl` (e.g. `https://avatars.example.org`) and `[Sync] SourceToken` (the group token). Easiest: an **invite code** (`AVS1-…`, URL and token in one string). Whoever has the server set up copies it in the F4 window (*Copy invite code*) and sends it privately; the others paste it in the F4 window (*Paste invite code*, from the clipboard) or into the installer. Without a server, a hint in the lobby offers the same button once per game start (`[Sync] ServerHint`).
- Once your avatar is shared, the mod uploads it once. The others load it from the server and fall back to Steam while the server does not have it yet or is unreachable.
- Files are addressed by their SHA-256 and checked after download, so the host's approval keeps applying to exactly that file. The server only stores files; approvals stay in the game.
- The F4 window shows the server state (`on`, last error, token rejected).

Running the server (Docker, Python standard library only):

    cd server
    cp env.example .env            # set AVS_TOKEN (openssl rand -hex 24), limits if needed
    docker compose up -d --build   # listens on 127.0.0.1:8091

Behind Nginx Proxy Manager: also `-f docker-compose.npm.yml` (set `NPM_NETWORK` in `.env`), proxy host to `avatar-skins-store` port 8080 with SSL, and in the *Advanced* tab `client_max_body_size 70m;` (uploads are up to 60 MB). Limits: `AVS_MAX_MB` (60), `AVS_MAX_TOTAL_GB` (5), `AVS_MAX_TRIANGLES` (300000), `AVS_UPLOADS_PER_DAY` (20 per Steam ID), avatars nobody downloaded for `AVS_KEEP_DAYS` (90) are deleted. Tests: `python3 -m unittest server/test_server.py`.

### Settings per avatar
A file with the same name next to the VRM, e.g. `Split.json`:

```json
{ "scale": 1.1, "brightness": 0.7, "shading": 0.35, "hatScale": 0.45, "hatHeight": 1.0, "hideHat": true, "hideCape": false }
```

All fields are optional; missing ones come from the local config. The values apply for all players and are synced without re-sending the VRM. Brightness and shading only work with the toon shader. `hatScale` applies when the hat is visible: it then sits on the avatar's head, shrunk by this factor. `hatHeight` raises it, measured in neck→head bone distances; negative values lower it.

## Configuration
`BepInEx/config/avatarskins.pummelparty.cfg`

| Section | Keys |
|---|---|
| `[Avatars]` | `Enabled`, `Language` (auto/en/de), `Folder`, `OwnAvatar`, `Assignment` (e.g. `PlayerOne=Split.vrm; PlayerTwo=Other.vrm`), `Scale`, `FitTo` (head/hips), `HideHat`, `HideCape`, `HideExtras`, `Shader` (auto/toon/game/Standard), `Glitter`, `Outline`, `Brightness` (0.65), `Shading` (0.35), `ToggleKey` (F8), `CycleKey` (F7), `RadialMenuKey` (F; until 0.8.1 `RadialKey` = R, changed once), `RadialPad` (on), `RadialShowcase` (on, your avatar large next to the radial), `RadialShowcaseLight` (0.5, brightness of that preview), `RadialListOpen` (on, avatar list unfolded), `RadialTheme` (Lagoon/Violet/Ember/Graphite), `RadialFavourites` (avatars with a star, separated by `|`), `RadialAnimation` (on), `EmoteWheelKey` (G), `EmoteWheelPad` (on), `AutoLoadout` (on, game preset A when joining a lobby), `VRChatData` (LocalAvatarData folder for the VRChat import, empty = search), `CastShadows` (on), `ExtraLights` (on), `PreciseBounds` (off) |
| `[Sync]` | `Enabled`, `MaxMB` (60), `MaxTriangles` (300000), `Shared`, `ApproveKey` (F6), `RejectKey` (Ctrl+F6), `AllowChangesInMatch`, `PreviewBeforeApproval`, `TrustedSteamIDs`, `AlwaysShare` (on), `ApproveFriends` (on), `StatusKey` (F4), `EmotesInMinigames` (on, host only), `SourceUrl`, `SourceToken`, `ServerHint` (on) |
| `[Update]` | `Check` (on), `Skip` (version not to ask for again) |
| `[Debug]` | `PerfKey` (F9), `PerfLogEvery` (0 = off; seconds between rows of a performance CSV), `DevTools` (off) |

For converter work, F9 (in the lobby, with developer tools on) has **Check all avatars**: it takes pictures of every menu entry of every avatar into `BepInEx/data/avatar-check/`; `tools/check_report.py` turns them into an overview of entries that change nothing.

Configs from versions up to 0.4.9 used German key names; they are migrated automatically on first start (`src/AvatarSkins/Logic/ConfigCompat.cs`). Old German fields in the per-avatar JSON files are still read.

## Toon shader
Poiyomi is not available in the game. `unity/AvatarSkinsShaders` contains a custom toon shader (flat lighting, 2 rim lights, 4 matcaps, 2 emissions, glitter, outline, normal map, cutout and alpha blending). Build it with Unity **2021.3** (same version as the game, module "Windows Build Support (Mono)"):

    tools/build_shaders.sh          # UNITY_EXE=… if not in the Unity Hub default path

Result: `out/avatarskins.shaders`; `-t:InstallPlugin` copies it next to the DLL. Without the bundle the mod uses the game figure's shader. The converter writes the effect values from the Poiyomi materials into the VRM (`extras.avatarSkinsToon`) and sets the glTF `alphaMode` from Poiyomi's rendering preset (Cutout → `MASK`, Fade/Transparent/TransClipping → `BLEND`). Normal maps use tangents from screen-space derivatives, so meshes need no tangents. What the expressions menu changes (colour, decals, emission, colour masks, matcaps, glitter, post processing) is computed in the shader at runtime instead of baked into the textures; with the game shader these parts stay unchanged.

On Arch-based Linux with Unity Hub as Flatpak, the script also needs libssl 1.1 in `~/.local/lib/unity-ssl11` and replaces `Editor/Data/bee_backend` with a wrapper without `--stdin-canary` (see the comments in the script).

## Converting an avatar from a VRChat project
Straight from the Unity project folder, no manual work. Platform independent (Python); without arguments it opens a window:

    python3 tools/convert.py                                        # window: project → avatar → settings → convert
    python3 tools/convert.py --cli                                  # the same choice in the console
    python3 tools/convert.py --projects [--dir FOLDER]              # VRChat projects found
    python3 tools/convert.py "<unity project>" --list               # avatars in the project
    python3 tools/convert.py "<unity project>" out/Name.vrm [--avatar TEXT] [--name Name] [--hide Wings ...] [--scale 0.9] [--set Wings=1 ...] [--install]

- Projects come from VRChat Creator Companion/ALCOM (`settings.json`, `vcc.liteDb`), Unity Hub (`projects-v1.json`), folders you add, and on Linux/macOS also from mounted Windows drives (Windows paths are mapped). Only projects with the avatar SDK are listed (`tools/projects.py`).
- In the window: toggles from the expressions menu (checkboxes, a choice for multiple values, radial as slider; optionally all parameters) and parts to hide (materials). The choice is remembered per avatar (`converter.json` in the user config folder). "Also put it into the mod's avatar folder" finds Pummel Party via the Steam libraries and respects `[Avatars] Folder`.
- Preview: after choosing an avatar, Blender renders a front view (Workbench with textures, about 10–20 s, cached per settings). It is also saved as `<Name>.png` next to the VRM.
- Live 3D preview ("3D (browser, live)" above the preview): Blender exports a preview model once per avatar (all parts, shape keys, original textures; `blender_export.py … viewer`, cached). `tools/viewer.py` serves it on `127.0.0.1` with a random token, the page (`tools/viewer/`, three.js 0.187 bundled, MIT) shows it in the browser. Every toggle or hidden part is re-evaluated in Python (`avatar_spec.SpecBuilder`, milliseconds) and applied by the page: hidden parts, discarded UV tiles, hue shift, colour, blendshapes. Toggles are only set in the window; the colours are approximate (no Poiyomi/toon shader).
- Blender is searched for (Windows: Program Files/Steam; macOS: /Applications; Linux: PATH, Snap, Steam, Flatpak). `--blender` / `BLENDER_EXE` takes precedence; a `blender.exe` on Linux runs via Wine.
- Needs Python 3.9+ with PyYAML (the converter offers to install it) and tkinter for the window. Language: `--lang en|de` or the selector in the window.
- It finds the avatar itself (uploaded scene instance before prefabs, nested prefabs and unpacked avatars supported), reads FBX, prefab overrides, materials, FX controller and expression parameters (evaluated like VRChat on load: built-in parameters such as `IsLocal`, parameter drivers, VRChat's value ranges; objects switched off with `m_IsActive` are left out), removes hidden parts, bakes the hue shift, Poiyomi decals (up to 4 per material, UV0) and the alpha map into the textures, takes over Poiyomi values for the toon shader and writes a VRM with humanoid mapping. Renderer-to-mesh assignment is read from Unity's import cache (`Library/`) when present (`tools/unity_library.py`).
- Triangle budget: heavy avatars are reduced to **280 000 triangles** by default ("Triangles up to" in the window, `--max-triangles N`, `0` = keep all). The largest meshes are decimated first, small ones (eyes, teeth) never, no mesh below a fifth. Reason: other players only show avatars up to `[Sync] MaxTriangles` (300 000); the F4 window warns you when your own avatar is above it.
- Expressions menu: every control of the avatar's VRChat menu is evaluated for each of its values; what changes is written into the VRM (`extras.avatarSkins.expressions`) with the menu icons. Controls without a visible effect in the game are listed in the log ("Expressions not in the game menu").
- Environment: `MAXTEX` (default 1024), `DECIMATE` (1.0), `BLENDER_EXE`.
- **Avatar files are licensed content**: only convert and share avatars you own and whose licence allows it.

## Development
- Requirements: .NET SDK, a Pummel Party installation (game DLLs are referenced from `$(GameDir)`, override with `-p:GameDir=...`).
- Build: `dotnet build` · Test: `dotnet test`, `python3 -m unittest discover tools` and `python3 -m unittest server/test_server.py`
- Test with a real file: `AVATAR_TEST_FILE=out/Split.vrm dotnet test`
- Install into the game: `dotnet build src/AvatarSkins -t:InstallPlugin`
- Package: `package/make-package.sh` → `dist/AvatarSkins-PummelParty-<version>.zip`

## License
MIT, see [LICENSE](LICENSE). The package bundles BepInEx (LGPL-2.1) and its libraries, see `package/templates/LICENSES.txt`.
