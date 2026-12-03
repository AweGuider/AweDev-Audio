# AweDev Audio

Reusable cue-based audio service, Unity backend, optional FMOD backend boundary, spatial emitters, and editor validation tools for Unity.

## Installation

Install the package from Unity Package Manager using this Git URL:

```text
https://github.com/AweGuider/AweDev-Audio.git
```

To pin a release, append its tag, for example `#v0.1.0`.

The package targets Unity 2022.3 LTS and is also validated against Unity 6.

## Runtime Setup

Add `AudioManager` to a bootstrap scene or persistent prefab. Assign audio source mappings for `Music`, `SFX`, `UI`, and `Ambience` when available. `Master` is volume-only by default and does not normally need a physical playback source.

The Unity backend uses `Music Source` for global music, `SFX Source` for gameplay one-shot pooling, `UI Source` for UI one-shot pooling when assigned, and `Ambience Source` for global ambience when assigned. If an older prefab only has Music/SFX mappings, UI falls back to the SFX template and ambience falls back to the previous internally cloned music-source behavior.

Optionally assign a startup music `AudioCue`. Project-specific settings should apply volume through `AudioManager.Service.SetVolume(...)` instead of being built into this package.

For a quick start, import the `Starter Audio Setup` sample from Package Manager. It contains an `AudioManager.prefab` with `Music Source`, `SFX Source`, `UI Source`, and `Ambience Source` children already mapped. Place that prefab in the first scene that needs audio.

`One Shot Pool Size` is the number of reusable AudioSources reserved for overlapping one-shot sounds, mostly SFX and UI. The default is 12; raise it only if a project has many simultaneous one-shot sounds and reports that no pooled category source is available.

The runtime path is:

```text
Gameplay / UI / Animation Event / Emitter
    -> AudioCue
    -> AudioManager facade
    -> AudioService
    -> AudioBackendRouter
        -> UnityAudioBackend
        -> FmodAudioBackend when FMOD is installed and AWEDEV_AUDIO_FMOD is enabled
```

## AudioCue Workflow

Create cues from `Assets > Create > AweDev > Audio > Audio Cue`.

Each `AudioCue` owns the sound content and tuning:

- category: `Music`, `SFX`, `UI`, `Ambience`, or `Master`
- playback type: one-shot, loop, music, or persistent instance
- backend mode: `Auto`, `Unity`, or `FMOD`
- Unity clips and clip selection mode: random, sequential, or shuffle no-repeat
- spatial mode: `Global2D`, `Positioned3D`, or `Emitter3D`
- volume, pitch range, cooldown, maximum simultaneous instances, priority, fade in, and fade out

Use direct `AudioCue` references for gameplay and designer-facing fields. Avoid string-based audio IDs in runtime gameplay code.

## Runtime Usage

Use the static `AudioManager` facade for common gameplay calls:

```csharp
AudioManager.TryPlayCue(_shootCue, this);
AudioManager.TryPlayCueAtPosition(_impactCue, hitPoint, this);
AudioManager.TryPlayCueFollowing(_machineLoopCue, transform, this);
AudioManager.TryStopCue(_machineLoopCue, this);
```

Use `AudioManager.Service` when a caller needs the lower-level `IAudioService` contract, explicit `AudioPlaybackContext`, or volume routing.

## Designer Components

`AudioEventTrigger` plays a cue from common object events such as enable, start, or 2D trigger enter. It can play globally, at its transform position, or while following its transform.

`AudioSpatialEmitter` is for placed world audio such as vents, machines, lamps, elevator speakers, alarms, and random local ambience. It can play globally, at its emitter position, follow itself, or follow another target. Persistent spatial emitter loops are owned per emitter, so multiple local ambience sources can coexist.

## Choosing A Playback Path

| Need | Use | Why |
|---|---|---|
| Global soundtrack | `Music` cue | One main soundtrack layer with global fades and music volume. |
| Room or world bed | Global `Ambience` cue | Broad non-positional ambience, usually one active room/world layer. |
| Vent, machine, elevator speaker, window wind | `AudioSpatialEmitter` with spatial cue | Local loop, visible range, can coexist with other emitters. |
| Explosion, bullet hit, pickup | Code one-shot with `AudioCue` | Event-driven sound that usually does not need a placed object. |
| Footsteps | Animation or movement code with `AudioCue` | Timing depends on animation or movement state. |
| Lamp switch modes | Serialized cue refs from interaction code or UnityEvent | Explicit cue per interaction state. |
| UI click | `UI` cue | Non-world sound routed through UI volume. |

## Editor Tools

The AudioCue inspector shows validation, Unity clip preview, backend status, and shortest clip duration for fade tuning.

Runtime authoring fields include tooltips for cue routing, spatial settings, fades, limits, emitters, triggers, and AudioManager setup.

`AudioSpatialEmitter` draws scene gizmos for spatial cues, including minimum and maximum distance ranges and selected-emitter status.

Open `AweDev > Audio > Validation Report` to scan AudioCue assets, prefabs, and ScriptableObject assets for missing cue references, invalid payloads, duplicate stable IDs, and spatial setup issues.

## FMOD Status

FMOD support is intentionally behind the audio service boundary. Gameplay should not call FMOD directly.

When FMOD is installed, enable the `AWEDEV_AUDIO_FMOD` scripting define, assign FMOD events on selected cues, then set those cues to `FMOD` or leave them on `Auto`.

The FMOD backend boundary exists, but FMOD package import, bank loading, bus paths, one-shot playback, persistent playback, and local spatial parity still need validation in a project with FMOD installed.

See `Documentation~/audio-system.md` for the fuller architecture guide.

## License

Licensed under the MIT License. See `LICENSE.md`.
