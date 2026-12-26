# Floe One

A living dock for Windows. Your apps, the music that is playing, the weather and the time sit in one piece of glass,
and the bottom of your screen moves to the music. Free, in English and Turkish.

[![A few seconds of the Floe One film](docs/readme/film-preview.webp)](docs/readme/floe-one-film.mp4)

**[Download Floe One](https://github.com/SFRSKZ/Floe/releases/latest)** · [Watch the 90 second film, with sound](docs/readme/floe-one-film.mp4)

## Download

Get **FloeOneSetup.exe** from [Releases](https://github.com/SFRSKZ/Floe/releases/latest). It installs for the current
user into `%LOCALAPPDATA%\FloeOne`. Coming from the older Floe or Floe CP77: the setup closes them and Floe One takes
their settings over on its first start; uninstall the old ones from Windows Settings when you like.

Floe One needs Windows 10 version 2004 or later. The setups are not code signed, so Windows SmartScreen may warn you on first run.

## 22 lights inside the glass

![Six docks, each with another light inside](docs/readme/lights.webp)

Light ribbon, Neon tubes, Liquid, Edged columns, Prism and Crystal faces are six of them. They move with the music.

## How a new song arrives

![A light beam, an edge current and a rolling record bring the cover into the dock](docs/readme/song-intro.webp)

When music starts, the dock opens and takes the cover in. It then stays there as a block of crystal or a turning record.

## It reacts to whatever you play

![Ion Storm, Clouds and Spectrogram](docs/readme/visualizers.webp)

The visualizer runs from one end of the screen to the other and listens to the sound your PC is making.
Above: Ion Storm, Clouds and Spectrogram.

## The CP77 theme

![Blackwall, Signal loss, Redline and Canto Daemon](docs/readme/cp77.webp)

The same app, another dock: cut corners, Relic glitches and visualizers of its own. Above: Blackwall, Signal loss,
Redline and Canto Daemon.

- 7 colour presets, plus your own colours for the body, accent, strip and ink
- 199 Cyberpunk icon cards, and apps without a card get one made from their own icon
- Click effects (Relic glitch, Datamosh, Bit crush, Hex dump and Blackwall), click sound, drag and file drop frames

## The Blade Runner theme

![Lances, Solar flare, Warm columns and Glass bottles](docs/readme/blade-runner.webp)

Lights from a rainy Los Angeles night. Above: Lances, Solar flare, Warm columns and Glass bottles.

## The active app stands out

![Six active icon effects](docs/readme/active-icons.webp)

You can tell which window you are in from its icon. The effect and its colours are up to you; here are six.

## Left alone, it goes up in smoke

![Three docks falling asleep](docs/readme/sleep.webp)

Walk away and the dock scatters in the wind, fades in rings or burns in the fire of a single eye. Come back and it returns.

## It reaches beyond the dock

![Strand Curtain as a live wallpaper](docs/readme/wallpaper.webp)

- **Live wallpaper.** Strand Curtain can fill the whole desktop. It pauses when a game or a full-screen window covers it.
- **Floe Keys** mirrors the dock's visualizer on your RGB keyboard. Get `FloeKeys.exe` from the same
  [Releases](https://github.com/SFRSKZ/Floe/releases/latest) page.
- **Voice control.** Press Ctrl+Alt+K and say what you want. Commands are in Turkish only for now.

## Settings you can see

![The settings window and its ten topics](docs/readme/settings.webp)

Every option is a picture of what it does. Type to find one, or pick a scene and change the whole look in one click.

## Also in the dock

- Window previews on hover
- Apps with several windows show as a stack of cards; scroll on the icon to flip through the windows
- Media controls, weather and a clock
- WebGL2 visualizer plugins (glass dock; Tidepool and Loom ship with the app)
- Option to hide the Windows taskbar

## Using it

- **Click the first button** to open the Windows Start menu, and **the last one** to show the desktop
- **Right-click the gear** to open Floe One's settings; a left click opens the Windows quick settings
- **Right-click the clock** for the Windows calendar and notifications; **scroll on it** to change the volume
- **Right-click an icon** for its menu, where you can pin it or change its icon
- **Right-click the dock** for Show desktop, Veil mode, Task Manager, starting with Windows and Quit
- **Ctrl+Alt+V** toggles veil mode

## Visualizer plugins

The dock's visualizers are pluggable: a plugin is a folder with `manifest.json` and a WebGL2 page, run
in its own WebView2 process behind the dock's glass. **Tidepool** (Gelgit) is the reference plugin and
ships in `plugins/tidepool`.

- Authoring guide: [plugins/README.md](plugins/README.md)
- Design notes and the WebGL2 host: [docs/visualizer-plugins.md](docs/visualizer-plugins.md)

Drop a plugin folder into `%LOCALAPPDATA%\FloeOne\plugins` (or `plugins` next to `FloeOne.exe`), then pick it
under **Settings → Music → WebGL (plugin)**.

## Build from source

You need the .NET 8 SDK.

```bash
dotnet build src/Floe.App -c Release
dotnet test tests/Floe.Tests -c Release
```

`installer/build-setup.ps1` builds `FloeOneSetup.exe` into `work/`.

The build copies `plugins/` next to the executable, so the preview build has Tidepool out of the box.

---

Fan project, not affiliated with CD PROJEKT RED.