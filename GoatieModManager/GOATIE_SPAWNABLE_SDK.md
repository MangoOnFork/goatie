# Making spawnables

Spawnables are props you can spawn from the MOD tab on your tablet in modded lobbies. If someone in the lobby doesn't
have yours, their game downloads it.

Cone Buddy comes built into Goatie Core, so everyone already has that one.

## Model

Export an .obj (Blender: File > Export > Wavefront). One .png texture, up to 2048x2048. Max 30k triangles, but keep
it lower since people have to download it. 1 unit = 1 metre.

## Making the pack

Goatie Mod Manager > Spawnables > Make a spawnable. Fill it in and save the .goatie.

- weight is in kg
- collider: convex is closest to the model's shape, box/sphere are cheaper
- download link is where you'll upload it (https, GitHub / Thunderstore / catbox.moe)

Tick "Also install it in my game" to test it straight away.

## Sharing

Upload the .goatie to the link you put in. People can also just add the file themselves from the Spawnables tab.

If you change it, remake it and upload the new one. Packs are matched by hash, so an old file at the link won't
load for a new spawn (they'll just see a block).

## Spawning

GGM tab on the TV > Lobbies > pick one of the modded options. Then press the Cone Buddy button on your tablet and
tap your spawnable. Hit "Reload packs" if you added some while the game was open.

They count towards the trinket limit and despawn after 5 minutes if nobody touches them.

## Under the hood

A .goatie is just a zip with spawnable.json, model.obj and texture.png:

```json
{"id":"giant_wrench","name":"Giant Wrench","author":"you","version":"1.0.0",
 "url":"https://github.com/you/stuff/releases/download/v1/giant_wrench.goatie",
 "mass":3,"scale":1,"collider":"convex"}
```

In game it's a copy of the Block Cube trinket with your mesh swapped in, so it syncs like any other trinket.
Packs never contain code. Downloads are https only, allowed hosts only, 8 MB max and hash checked. You can turn
auto-download off in GGM > Settings.
