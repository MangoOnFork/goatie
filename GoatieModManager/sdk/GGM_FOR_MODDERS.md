# GGM for modders

Goatie Core (GGM) gets installed for everyone by Goatie Mod Manager, so you can depend on it.

Reference GoatieCore.dll (Private=false) and add:

```csharp
[BepInDependency(GoatieCore.Plugin.Guid)]
```

## Settings

Your BepInEx config shows up on the TV under GGM > Settings by itself. bools are toggles, ints/floats with an
AcceptableValueRange are sliders, enums and AcceptableValueList are pickers. Strings and unranged numbers are skipped
since there's no keyboard.

If you need more than that:

```csharp
GGM.AddButton("Cool Mod", "Reset", () => ResetAll());
GGM.AddToggle("Cool Mod", "Party mode", () => party, v => party = v);
GGM.AddSlider("Cool Mod", "Volume", 0f, 1f, () => vol, v => vol = v);
GGM.AddChoice("Cool Mod", "Colour", new[] { "Red", "Blue" }, () => colour, i => colour = i);
GGM.AddText("Cool Mod", () => "spawned: " + count);
GGM.HideConfig("you.coolmod"); // only show your own rows
```

## Tablet

```csharp
GGM.AddTabletButton("Cool Mod", "Launch me", () => { Launch(); return "wheee"; });
```

Return null if you don't want a message.

## Lobbies

```csharp
if (GGM.InModdedLobby) { ... }   // everyone here has mods
GGM.ModdedMatchmaking = true;
GGM.ModdedModeChanged += () => { ... };
GGM.Message("hi");               // shows on the TV and tablet
```

Modded lobbies use priv = "m" (S1) instead of "0", plus goatie = "1" (S2). Use the same tags if you touch Unity Lobby
yourself so everyone ends up in the same pool.

## Spawnables

```csharp
Spawnables.Installed
Spawnables.Spawn(pack, out GameObject go);
Spawnables.Spawned += (go, pack) => { ... };
ObjMesh.Parse(lines, "name", 1f, false, 30000);
```

Please keep stuff that affects other people behind GGM.InModdedLobby.
