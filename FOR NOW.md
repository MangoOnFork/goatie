# For now

Temporary changes for the first public release. Undo these when the feature is ready.

- Custom mountains are "coming soon".
  - GoatieCore/src/Mountains.cs: `Ready = false` (summon refused, mountain markers ignored, TV page says coming soon)
  - GoatieModManager/src/MainForm.cs: `MountainsReady = false` (Mountains tab says coming soon)
  - Release zip leaves out Making mountains.md and the Goatie Mountain SDK. The SDK stays outside this repo for now.
  - .gitignore keeps MAKING_MOUNTAINS.md and the SDK zip out of the repo. Remove those lines when mountains ship.
