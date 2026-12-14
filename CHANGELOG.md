# Changelog

## [Unreleased]

- **Hider Spawn Position**: where hiders spawn, and where the hunters are let loose when the search phase starts.
- **Hunter Spawn Position**: where hunters wait during the hiding phase.
- Map Spawn Point is removed: use the two above instead.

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
