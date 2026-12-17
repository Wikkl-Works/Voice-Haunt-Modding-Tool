# Changelog

## [1.3.0] - 2026-12-17

- Build Map warns when the project's graphics settings don't match Voice Haunt's (BatchRendererGroup Variants set to Keep All, GPU Resident Drawer set to Instanced Drawing, Forward+ rendering path). With other settings, maps take longer to load and custom shaders can be invisible in game. **Match Voice Haunt** fixes them in one click; build the map again afterwards.
- The SDK now depends on the Universal Render Pipeline (URP) 17.7.0, which Voice Haunt uses.

## [1.2.0] - 2026-12-16

- Maps are now built with **Unity 6000.7.0f1**, the version Voice Haunt uses. Maps built with 6000.3 can't be loaded anymore: rebuild them with 6000.7.0f1.
- The SDK version and the required Unity version are read from the SDK's `package.json`: `ModSdk.Version` and `ModSdk.UnityVersion` are removed.

## [1.1.0] - 2026-12-16

- **Spectator Bounds**: boxes (objects you can move, rotate and scale) that keep the spectator camera near the map, shown together as one shape in the Scene view. Voice Haunt → Spectator Bounds generates them around the map's props and hider spawns (or its ground), turned to fit; Build Map warns when a map has none.

## [1.0.0] - 2026-12-15

- **Hider Spawn Position**: where hiders spawn, and where the hunters are let loose when the search phase starts.
- **Hunter Spawn Position**: where hunters wait during the hiding phase.
- Map Spawn Point is removed: use the two above instead.
- Hauntable Prop: **Automatic Timing** (on by default): Build Map works out when each prop plays in the map's sound cycle, keeping props that can be heard together (close by, few walls in between) apart. Turn it off to set the **Timing** (0-1) yourself; automatic props are planned around it.

## [0.2.0] - 2026-12-10

- Voice Haunt → Build Map window: map details, checks with fixes, and the Addressables build into a map folder with `map.json`.
- Build Map step 4: upload the build to the Steam Workshop (needs Steamworks.NET), with visibility, change notes and progress. Map Info remembers the Workshop item.
- `MapManifest`, `ModRules` and `ModSdk`, shared with the game.
- Map Info gets an ID that identifies the map between builds.
- Map Info no longer has an author: Steam shows the uploader as the author.
- Building a map leaves no changes in the project's Addressables settings.

## [0.1.0] - 2026-12-10

- Hauntable Prop, Map Spawn Point and Map Info components.
- `ModPaths` runtime load path for maps built with the SDK.
