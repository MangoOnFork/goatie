# Goatie

Modding for HIGH HORNS.

**Goatie Mod Manager** sets the game up for mods and lets you add, remove and turn mods on and off. No installing
anything else, it finds the game through Steam and does the rest.

**Goatie Core (GGM)** comes with it and adds:

- a GGM tab on the TV in spawn: modded lobbies, and settings for every mod you have installed
- a MOD button on your tablet for spawning stuff and buttons from your mods
- modded lobbies, so you only get matched with people who have mods too
- custom spawnables that sync for everyone in the lobby (Cone Buddy comes built in)
- custom mountains: coming soon

## Install

1. Download `GoatieModManager.zip` from [Releases](https://github.com/MangoOnFork/goatie/releases/latest) and unzip it anywhere.
2. Run `Goatie Mod Manager.exe` and press **Set up modding**.
3. Add mods with **Add mod...** (or drag them in), then **Launch game**.

The app updates itself when there's a new version, and keeps Goatie Core up to date in the game.

To go back to the normal game, press **Turn off modding**. Your saves are never touched.

PC only. Quest can't load mods.

## Making mods

The zip has a **For mod makers** folder:

- `GGM for modders.md`: settings on the TV, tablet buttons, modded lobbies
- `Making spawnables.md`: turning a model into something people can spawn
- `GoatieCore.dll` to reference

## Building

Needs the .NET SDK and HIGH HORNS installed (the projects reference the game's DLLs).

    cd GoatieMarkers && dotnet build -c Release
    cd ../GoatieCore && dotnet build -c Release
    cd ../GoatieModManager && dotnet build -c Release

Goatie Core gets bundled into the manager's exe, so build it first. `"Goatie Mod Manager.exe" --selftest out.txt`
runs the manager's checks against a fake game folder.

## License

MIT, see LICENSE. The bundled BepInEx files keep their own licenses (THIRD_PARTY_NOTICES.txt).

## Credits

Uses [BepInEx](https://github.com/BepInEx/BepInEx) (LGPL-2.1) to load mods, see THIRD_PARTY_NOTICES.txt.
Not made by or affiliated with the HIGH HORNS developers.
