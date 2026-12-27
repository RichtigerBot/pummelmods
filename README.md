# Mod Menu (Pummel Party)

🇩🇪 Deutsch: [README.de.md](README.de.md)

One menu for all mods of the group. **F4** opens and closes it; on a controller **hold Select/Back**.
On the left there is one page per mod, on the right its settings and actions, at the bottom the description of the selected entry.
The menu itself changes nothing in the game. While it is open, the game gets no input (like the chat).
English and German (Auto = same as the game).

## Controls

| | Keyboard / mouse | Controller |
|---|---|---|
| Select | ↑ ↓, mouse, mouse wheel | D-pad / left stick |
| Change value | ← →, click on the arrows | ← → |
| Run / toggle | Enter, Space, click | A |
| Switch page | Q / E, Tab, Page ↑/↓, click on the left | LB / RB |
| Close | Esc, F4 | B, hold Select/Back |

Keys of other mods can be rebound right in the menu (Enter, then the new key; Del = no key).
A key that is already used by another entry is not accepted, and keys used twice are marked red.

## Settings (`BepInEx/config/modmenue.pummelparty.cfg`)

| Section | Entry | Default | |
|---|---|---|---|
| Menu | Key | F4 | Opens/closes the menu |
| Menu | Language | Auto | Auto = same as the game (German, otherwise English), Deutsch, English |
| Menu | ControllerHoldBack | true | Holding Select/Back opens the menu |
| Menu | HoldSeconds | 0.6 | How long to hold |
| Menu | Scale | 1.0 | Size of the menu (0.7–1.3) |

Up to 0.1.0 the section and entries had German names (`[Menü]`, `Taste`, `Sprache` …); they are renamed once on first start, the values stay.

## For mod developers: interface

No shared DLL, everything via reflection. Every mod also runs without the menu.

**Settings** appear automatically: all entries of every plugin's BepInEx config, by section.
Toggles, numbers (with `AcceptableValueRange` as a bar), enums, `AcceptableValueList`, keys.
Texts can only be changed in the config file; the menu lists their names at the end of the page, never their values (it may be a token). Tags in `ConfigDescription`:

- `"ModMenu.Label=Display name"`: name in the menu instead of the config key; per language `"ModMenu.Label.de=…"`, `"ModMenu.Label.en=…"`.
- `"ModMenu.Detail.en=…"` / `"ModMenu.Detail.de=…"`: description per language (otherwise the config text).
- `"ModMenu.Section.de=…"` / `"ModMenu.Section.en=…"`: name of the section. Entries without it stay in the section of the entry before; equal names are merged into one section.
- `"ModMenu.Hide"`: do not show the entry.

**Actions and displays**: public method `IEnumerable ModMenuItems()` in the plugin class (instance or static).
Every element is an `IDictionary<string, object>`:

| Key | Type | |
|---|---|---|
| `Kind` | `"Header"`, `"Info"`, `"Button"`, `"Toggle"`, `"Choice"` | default `Button` |
| `Label` | `string` or `Func<string>` | required; a `Func` is read every frame |
| `Section` | `string` | heading, a new one on every change |
| `Detail` | `string` | description at the bottom |
| `Key` | `string` | key hint, e.g. `"F3"` |
| `Blocked` | `Func<string>` | `null` = available, otherwise the reason (greyed out) |
| `Run` | `Action` | for `Button` |
| `Get` / `Set` | `Func<bool>` / `Action<bool>` | for `Toggle` |
| `Get` / `Set` / `Options` | `Func<int>` / `Action<int>` / `string[]` | for `Choice` |

`ModMenuItems()` is queried again on every opening.

**The other way** (static, `ModMenue.Api` in the assembly `ModMenue`):

```csharp
Type api = Type.GetType("ModMenue.Api, ModMenue");                // null if the menu is missing
api?.GetMethod("Open").Invoke(null, new object[] { "my.guid" });  // open the menu on my page
api?.GetMethod("Toast").Invoke(null, new object[] { "Text", 3f }); // hint at the top of the screen
// with name, colour and icon of the mod; kind "ok", "warn" or null (from 0.2.0):
api?.GetMethod("Notify")?.Invoke(null, new object[] { "my.guid", "Text", "ok", 3f });
// card with buttons ("+" = green, "-" = red), call every frame while it should be visible (from 0.2.0):
api?.GetMethod("Card")?.Invoke(null, new object[] { "id", "my.guid", "Title", "Text", null, new[] { "+Yes", "-No" }, (Action<int>)(i => { }) });
// also: Close(), IsOpen, Language ("de"/"en")
```

## Build

- `dotnet build`, `dotnet test`
- Install into the game: `dotnet build src/ModMenue -t:InstallPlugin`. For players: the shared installer from the [pummelmods release](https://github.com/RichtigerBot/pummelmods/releases).

## License
MIT, see [LICENSE](LICENSE). Unofficial fan mod, not affiliated with Rebuilt Games.
