# Changelog

All notable changes to AweDev Audio are documented in this file.

## [0.1.0] - 2026-12-03

### Added

- Cue-based audio service with Unity and optional FMOD backend routing.
- Unity one-shot pooling, global persistent playback, local persistent loops, fades, clip selection, cooldowns, voice limits, and category volume controls.
- Audio event triggers, spatial emitters, editor inspectors, preview controls, validation reports, documentation, and starter setup sample.
- Local persistent playback support for context-owned non-spatial loops.
- Safe restart behavior when replaying the same context-owned cue at its voice limit.
- Runtime regression tests for service routing and local persistent playback.
