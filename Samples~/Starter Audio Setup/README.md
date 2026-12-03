# Starter Audio Setup

Import this sample from Package Manager to get a ready-to-place `AudioManager` prefab.

## Use

1. Import `Starter Audio Setup`.
2. Place `AudioManager.prefab` in the first or bootstrap scene that needs audio.
3. Optionally assign a startup music `AudioCue`.
4. Keep one active `AudioManager` in play mode. The component marks itself `DontDestroyOnLoad`.

The prefab contains:

- `AudioManager` root with the `AudioManager` component
- `Music Source` child assigned to the Music route
- `SFX Source` child assigned to the SFX route
- `UI Source` child assigned to the UI route
- `Ambience Source` child assigned to the Ambience route
- one-shot pool size set to 12

There is no `Master Source` child. Master is volume-only by default.

`SFX Source` is the template for gameplay one-shots. `UI Source` is the template for UI one-shots. `Ambience Source` is used for global ambience instead of requiring the backend to clone the music source.

`One Shot Pool Size` is the number of reusable AudioSources reserved for overlapping one-shot sounds, mostly SFX and UI. Increase it only when a project has many simultaneous one-shots and the backend reports that no pooled category source is available.
