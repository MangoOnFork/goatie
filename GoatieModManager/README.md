# Goatie Mod Manager

Mod manager for HIGH HORNS. Finds the game through Steam, installs BepInEx + Goatie Core, and lets you add, remove
and toggle mods and spawnables.

.NET Framework 4.8 WinForms, so it's a single exe that runs on any Windows 10/11 PC.

Build:

    cd ..\GoatieCore && dotnet build -c Release
    cd ..\GoatieModManager && dotnet build -c Release

GoatieCore.dll gets embedded into the exe, so build that first.

Disabled mods go in BepInEx\plugins_disabled. "Turn off modding" only removes winhttp.dll and the doorstop files, so
mods and configs are still there if you set it up again.

`--selftest out.txt` runs everything against a fake game folder in %TEMP%. `--shot <gameDir> <png> [spawnables|maker]`
renders a window to a png.

dist\ has the exe and the zip to share. BepInEx is LGPL-2.1, see THIRD_PARTY_NOTICES.txt.
