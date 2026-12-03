# AweDev Audio System

`AweDev.Audio` is a portable cue-based audio package for Unity. `AudioCue` assets are the source of truth for authored sounds, while the runtime service routes playback to Unity audio or, when installed and enabled, FMOD.

## Architecture

```text
Caller
    -> AudioCue reference
    -> AudioManager facade or IAudioService
    -> AudioService
    -> AudioBackendRouter
        -> UnityAudioBackend
        -> FmodAudioBackend
```

`AudioManager` is the Unity-facing bootstrap and convenience facade. It owns source registration, backend construction, startup music, and static helper methods.

The `Starter Audio Setup` package sample includes an `AudioManager.prefab` with `Music Source`, `SFX Source`, `UI Source`, and `Ambience Source` children already mapped. Import it from Package Manager, place it in a bootstrap scene, and optionally assign a startup music cue.

`One Shot Pool Size` controls how many reusable AudioSources are reserved for overlapping one-shot playback. The default is 12, which is enough for typical SFX and UI bursts. Increase it only when many one-shots overlap and the backend reports that no pooled category source is available.

`AudioService` is the runtime API boundary. It validates missing cues/backends and delegates playback, stopping, and volume changes to the active backend.

`AudioBackendRouter` chooses the backend from `AudioCue.BackendMode`. `Auto` uses FMOD when the cue has an FMOD event and the FMOD backend is available; otherwise it uses Unity.

`UnityAudioBackend` owns Unity `AudioSource` playback, one-shot pooling, global persistent music/ambience, local persistent spatial loops, fades, cooldowns, cue instance limits, priority, playlist advance, and cue-aware volume updates. UI one-shots use the assigned UI source template when available and fall back to SFX; global ambience uses the assigned ambience source when available and falls back to an internally cloned music source.

`FmodAudioBackend` is compiled only when `AWEDEV_AUDIO_FMOD` is enabled. It is compatibility-ready, but FMOD import/testing and local spatial parity are deferred.

## Categories And Playback

Categories route volume and authoring intent:

| Category | Intended use |
|---|---|
| `Music` | Global soundtrack layer, usually one active. |
| `Ambience` | Global room/world bed or local spatial ambience. |
| `SFX` | Gameplay and object sounds. |
| `UI` | Interface sounds. |
| `Master` | Overall volume control; usually no physical AudioSource mapping. |

Playback types define lifetime:

| Playback type | Behavior |
|---|---|
| `OneShot` | Plays a selected clip once through the one-shot pool. |
| `Loop` | Persistent looping playback. |
| `Music` | Persistent music-style playback. |
| `PersistentInstance` | Persistent cue instance for authored long-running sounds. |

Global persistent playback uses category-owned slots for music and ambience. Starting a new global persistent cue in the same category replaces the active one with the cue fade settings.

Local persistent spatial playback is owned by the emitter context. Multiple spatial emitters can use the same ambience or SFX cue at the same time without replacing global ambience or each other.

## Cue Authoring

An `AudioCue` contains:

- stable ID for validation and future migration support
- category and playback type
- backend mode: `Auto`, `Unity`, or `FMOD`
- Unity clips, and optionally FMOD event payload when FMOD is enabled
- clip selection mode: `Random`, `Sequential`, or `ShuffleNoRepeat`
- spatial mode: `Global2D`, `Positioned3D`, or `Emitter3D`
- spatial blend, minimum distance, maximum distance, and rolloff
- volume, pitch range, cooldown, maximum simultaneous instances, priority, fade in, and fade out

Looping cues with multiple playable clips can auto-advance when the current clip ends. The selected clip can change according to the cue selection mode.

The AudioCue inspector reports missing stable IDs, duplicate IDs, missing payloads, empty clip slots, spatial range issues, FMOD availability, and shortest clip duration for fade tuning.

## Spatial Audio

`Global2D` ignores position and plays as a non-spatial cue.

`Positioned3D` is for code-triggered or event-triggered audio at a known position. Use `AudioManager.TryPlayCueAtPosition(...)` or an `AudioEventTrigger` that uses its transform position.

`Emitter3D` is for placed or moving world-owned audio. Use `AudioSpatialEmitter` when designers need to place the sound, see the audible range, start or stop it from object lifecycle/events, or make it follow an object.

`AudioSpatialEmitter` playback modes:

| Mode | Behavior |
|---|---|
| `Global` | Plays without a spatial position but still uses the emitter as context. |
| `AtEmitterPosition` | Starts at the emitter position. |
| `FollowEmitter` | Follows the emitter transform while playing. |
| `FollowTarget` | Follows an assigned target, falling back to the emitter transform. |

The emitter inspector and scene view draw spatial cue range, selected status, and setup warnings. Non-spatial cues do not draw audible range.

## Common Usage

Use direct cue references in gameplay code:

```csharp
AudioManager.TryPlayCue(_playerShootCue, this);
AudioManager.TryPlayCueAtPosition(_impactCue, hitPoint, this);
AudioManager.TryPlayCueFollowing(_movingMachineCue, transform, this);
AudioManager.TryStopCue(_movingMachineCue, this);
```

Use `AudioEventTrigger` for simple designer-authored object events.

Use `AudioSpatialEmitter` for local world loops, moving emitters, local ambience, and diegetic music such as a speaker or radio. Do not use global `Music` for music heard from an in-world source.

| Need | Recommended setup |
|---|---|
| Global soundtrack | `Music` cue played globally. |
| Room tone or world bed | Global `Ambience` cue. |
| Vent, machine, elevator speaker, window wind | Spatial cue on `AudioSpatialEmitter`. |
| Explosion, bullet hit, pickup | Code-triggered one-shot cue, often at a position. |
| Footsteps | Animation event or movement code with one or more SFX cues. |
| Lamp switch modes | Interaction script or UnityEvent with separate cue refs per mode. |
| UI click or menu sound | `UI` cue, usually `Global2D`. |

## Validation And FMOD

Open `AweDev > Audio > Validation Report` to scan AudioCue assets, prefabs, and ScriptableObject assets. The report does not open scenes or modify scene-local overrides.

FMOD integration steps for a host project:

1. Import and configure FMOD for Unity.
2. Enable the `AWEDEV_AUDIO_FMOD` scripting define.
3. Assign FMOD events on selected `AudioCue` assets.
4. Set those cues to `FMOD` or leave them on `Auto`.
5. Validate one FMOD one-shot, one persistent FMOD cue, bank loading, and category bus paths.

Known deferred FMOD work:

- compile and run validation with FMOD installed
- confirm bank loading and default bus paths
- confirm Unity and FMOD cues can coexist
- confirm persistent FMOD stop/fade behavior
- design and validate FMOD local spatial loop parity
