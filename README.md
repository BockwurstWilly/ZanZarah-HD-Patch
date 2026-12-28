# ZanZarah: The Hidden Portal – HD Patch & Launcher

*Deutsche Kurzfassung unten.* · **[Project page with pictures](https://bockwurstwilly.github.io/zanzarah-hd/)**

An unofficial HD patch for **ZanZarah: The Hidden Portal** (Funatics, 2002). One setup, one click: your screen's full
resolution up to 4K, undistorted widescreen, sharp menus, a smooth picture, 3D sound for headphones, WASD – and a launcher
that looks like it belongs to the game. No game file is changed, and uninstalling restores the folder byte for byte.

You need the **Steam version** of the game (1.010). No game files are part of this repository.

![The ZanZarah HD launcher](docs/images/launcher-start.jpg)

## What it does

| Area | Solution |
| --- | --- |
| Start | No crash at the intro video or in the Esc menu, no startup dialog, borderless window that survives Alt+Tab |
| Picture | Any resolution up to 4K and ultrawide; the field of view follows the shape of the screen instead of stretching the picture |
| Menus | Drawn at the right size for your screen, sharp and without the old slowdown (the original draws every letter with its own slow copy) |
| Frame rate | Follows your monitor or a limit of your choice; mouse and jump energy no longer depend on it |
| Details | Highest levels for new players, one click for everyone else |
| Sound | 3D sound for headphones (HRTF) or speakers up to surround through DSOAL and OpenAL Soft; the original sound stays available |
| Controls | WASD and a mouse that is not inverted, as long as you have not chosen your own keys |
| Fixes | Surfaces close behind each other no longer flicker, wide models no longer vanish at the edge of the picture, clean borders around pointer, text and main menu |
| In the game | **F9** opens a small menu for the field of view, with the result visible at once |
| Uninstall | Restores the game folder byte for byte; saved games stay |

## Install

1. Download `ZanZarahHD_Setup.exe` from [Releases](../../releases/latest). Its SHA-256 checksum is in the release notes.
2. Run it and click **Install**. The setup finds the game through Steam.
3. Start **ZanZarah HD** from the desktop and click **Play**. Starting the game in Steam works just as well.

The launcher looks for a new version at every start (can be switched off) and installs it on request, after checking its
SHA-256 checksum. Your settings stay.

**Uninstall:** in the launcher on the page *Info*, in the Windows settings under *Apps*, or with the setup.

**Windows warns or blocks the setup:** it is not digitally signed. *More info → Run anyway* gets past the SmartScreen
message. If Windows 11 mentions an application control policy, *Smart App Control* blocks it; it can be switched off under
Windows Security → App & browser control.

## Linux (Proton)

Not tested on Linux by the author; reports are welcome.

**Unpack only (no setup, no launcher):**

1. Download `ZanZarahHD_Linux.zip` from [Releases](../../releases/latest) and unpack it into the game folder (Steam: right-click
   ZanZarah → *Manage → Browse local files*). `version.dll` is then next to `zanthp.exe` in the folder `System`.
2. Set this launch option in Steam: `WINEDLLOVERRIDES="version,dsound=n,b" %command%`
3. Start the game in Steam.

The settings are explained in `System/ZanZarahHD.ini`, how to remove the patch in `ZanZarahHD_Linux.txt`. New versions are
unpacked over the old one; keep your own `ZanZarahHD.ini` if you changed it.

**With setup and launcher:** start the game in Steam once, then run `ZanZarahHD_Setup.exe` with
[Protontricks](https://github.com/Matoking/protontricks) for ZanZarah and click **Install**. The setup tells Proton to load the
patch, for this game only. If the game still does not start, use the launch option above.

## Good to know

- Sound is set to headphones at first. With speakers, choose *Speakers* on the start page of the launcher.
- There is no controller support. The original game has none either.
- The launcher speaks German and English. The language of the game is up to Steam.
- Already played? The launcher shows your existing settings and changes them only when you do.

## Building

- Windows 10/11 and the Visual Studio 2022 Build Tools (C++ x86 and Roslyn `csc.exe`), .NET Framework 4.
- DSOAL is not part of the repository. Unpack the `DSOAL.zip` of [kcat/dsoal](https://github.com/kcat/dsoal/releases) r699 to
  `tools\dl\dsoal-2026-12-23\y`; `build.ps1` checks both files by SHA-256.
- `build.ps1` builds everything, `build-apps.ps1` only launcher and setup, `build-zip.ps1` only the ZIP for Linux. Result:
  `out\setup\ZanZarahHD_Setup.exe` with its `.sha256` and `ZanZarahHD_Linux.zip`.
- The version is set in `src\asi\zzhd.rc`, `src\launcher\AssemblyInfo.cs` and `src\setup\AssemblyInfo.cs`.
- Launcher as pictures: `ZanZarahHD.exe /dir=<game> /snapshot=<folder> [/lang=en] [/scale=1.5] [/screen=3840x2160x144]`.
- Setup without a window: `ZanZarahHD_Setup.exe /install /silent [/dir=<game>] [/nodesktop] [/nostartmenu]`, or `/uninstall`.
- `python tools\setup_test.py` installs, updates and removes on a throw-away copy and compares every file.

## Layout

```
src/asi/       version.dll: the in-memory patch (C)
src/launcher/  launcher and update from the GitHub releases (C#)
src/setup/     setup, update, uninstall (C#)
src/ui/        window and controls shared by both, reader for the game's artwork
src/common/    settings, game.cfg, shortcuts
payload/       default settings, readme, third-party notes
tools/         tests and helpers
```

Game files are not part of the repository. Launcher and setup read their artwork from the installed game.

## Technical notes

- The game (`System\zanthp.exe`) uses Direct3D 7 with an exclusive fullscreen mode that crashes on current Windows. It is started
  in its own windowed path, and the window covers the screen.
- It knows three sizes up to 1024×768. The largest is replaced, the 2048 pixel limit of the Direct3D 7 runtime is raised, and the
  interface is laid out for a smaller picture and enlarged.
- The game picks the coarsest depth buffer on offer (16 bits). It gets one with 24 bits, `DepthBuffer=0` brings the old one back.
- Every vertex has room for a second texture coordinate, which the game fills in only where it needs one. Elsewhere it handed over
  leftovers from memory, even invalid numbers. The memory is now cleared, `CleanVertices=0` leaves it as it was.
- Every letter was copied from system to video memory on its own, about 0.27 ms each. The copies are now collected and
  uploaded once.
- The best sound setting of 2002 asks DirectSound for HRTF, which Windows no longer delivers. DSOAL takes its place.
- Everything can be switched in `System\ZanZarahHD.ini`.

## Credits

- [DSOAL](https://github.com/kcat/dsoal) and [OpenAL Soft](https://github.com/kcat/openal-soft) by Chris Robinson and contributors (LGPL), see
  [THIRD-PARTY.txt](payload/THIRD-PARTY.txt)
- ZanZarah: The Hidden Portal © 2002 Funatics Development GmbH. Unofficial fan project, not affiliated with the rights holders.
- Made by BockwurstWilly using generative AI. Licence: [PolyForm Noncommercial 1.0.0](LICENSE)

## Deutsch (Kurzfassung)

Inoffizieller HD-Patch für **ZanZarah: Das verborgene Portal** (Steam-Fassung 1.010): volle Auflösung bis 4K, Breitbild ohne
Verzerrung, scharfe Menüs, flüssiges Bild, 3D-Ton für Kopfhörer, WASD und ein Launcher im Stil des Spiels. Es wird keine Spieldatei
verändert, nach dem Entfernen ist der Spielordner wieder wie vorher, Spielstände bleiben.

**Installieren:** `ZanZarahHD_Setup.exe` unter [Releases](../../releases/latest) laden, starten, auf **Installieren** klicken. Danach
**ZanZarah HD** auf dem Desktop öffnen und **Spielen** wählen. Mit Lautsprechern vorher die Tonausgabe auf der Startseite
umstellen. Mehr auf der [Projektseite](https://bockwurstwilly.github.io/zanzarah-hd/).

**Linux (Proton):** `ZanZarahHD_Linux.zip` in den Spielordner entpacken und in Steam die Startoption
`WINEDLLOVERRIDES="version,dsound=n,b" %command%` eintragen. Unter Linux noch nicht getestet, Rückmeldungen sind willkommen.
