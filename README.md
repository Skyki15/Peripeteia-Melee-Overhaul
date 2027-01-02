# Melee Overhaul

BepInEx mod for the game Peripeteia. Block and parry bullets, slash combos, a pistol in the off hand, and two new weapons: the Hook and the Katana.

**Download:** [Melee Overhaul on ModDB](https://www.moddb.com/games/peripeteia/addons/melee-overhaul)

See [README.txt](README.txt) for the full guide, settings and changelog.

Her finger poses need [Flexible Finger Bones](https://github.com/Skyki15/Peripeteia-Flexible-Finger-Bones) 1.0.0 or newer. Everything else works without it.

## Credits

- Hook model: MAN_ticore (Creative Commons).
- Katana model: Colorado Stark, OpenGameArt.org (public domain, CC0).
- Sounds: royalty-free sounds from YouTube.

The Hook model and the sounds are **not** covered by the CC BY 4.0 license.

## Install

Requires BepInEx 6 bleeding edge build 793 (`BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip` from https://builds.bepinex.dev/projects/bepinex_be). BepInEx 5 and the Mono versions don't work: the game is IL2CPP.

Put `MeleeOverhaul.dll` into `Peripeteia\BepInEx\plugins\MeleeOverhaul\`.

## Building

```
dotnet build -c Release -p:GameDir="C:\path\to\Peripeteia"
```

The game folder must have BepInEx installed and started once (for the `BepInEx\interop` assemblies). The build copies the mod into `BepInEx\plugins\MeleeOverhaul`.

## License

Copyright (c) 2026 SkyKi. [Creative Commons Attribution 4.0 International](https://creativecommons.org/licenses/by/4.0/) (CC BY 4.0): you may use, change and share it, as long as you credit SkyKi, link the license and say if you changed it. This covers the code; for the rest see Credits.
