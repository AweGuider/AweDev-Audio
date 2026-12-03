using System.Collections.Generic;

using UnityEngine;

#if AWEDEV_AUDIO_FMOD
using FMOD;
using FMOD.Studio;
using FMODUnity;
#endif

namespace AweDev.Audio
{
	public sealed class AudioService : IAudioService
	{
		private readonly IAudioBackend _backend;

		public AudioService(IAudioBackend backend)
		{
			_backend = backend;
		}

		public bool TryPlay(AudioCue cue, out string failureReason)
		{
			return TryPlay(cue, AudioPlaybackContext.Default, out failureReason);
		}

		public bool TryPlay(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (cue == null)
			{
				failureReason = "Audio cue is missing.";
				return false;
			}

			if (_backend == null)
			{
				failureReason = "Audio backend is missing.";
				return false;
			}

			return _backend.TryPlay(cue, context, out failureReason);
		}

		public bool TryStop(AudioCue cue, out string failureReason)
		{
			return TryStop(cue, AudioPlaybackContext.Default, out failureReason);
		}

		public bool TryStop(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (cue == null)
			{
				failureReason = "Audio cue is missing.";
				return false;
			}

			if (_backend == null)
			{
				failureReason = "Audio backend is missing.";
				return false;
			}

			return _backend.TryStop(cue, context, out failureReason);
		}

		public void SetVolume(AudioCategory category, float normalizedVolume)
		{
			_backend?.SetVolume(category, normalizedVolume);
		}

		public float GetVolume(AudioCategory category)
		{
			if (_backend == null)
			{
				return 0f;
			}

			return _backend.GetVolume(category);
		}
	}

	public sealed class AudioBackendRouter : IAudioBackend
	{
		private readonly IAudioBackend _unityBackend;
		private readonly IAudioBackend _fmodBackend;

		public AudioBackendRouter(IAudioBackend unityBackend, IAudioBackend fmodBackend)
		{
			_unityBackend = unityBackend;
			_fmodBackend = fmodBackend;
		}

		public bool TryPlay(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (!TryGetBackend(cue, out IAudioBackend backend, out failureReason))
			{
				return false;
			}

			return backend.TryPlay(cue, context, out failureReason);
		}

		public bool TryStop(AudioCue cue, out string failureReason)
		{
			return TryStop(cue, AudioPlaybackContext.Default, out failureReason);
		}

		public bool TryStop(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (!TryGetBackend(cue, out IAudioBackend backend, out failureReason))
			{
				return false;
			}

			return backend.TryStop(cue, context, out failureReason);
		}

		public void SetVolume(AudioCategory category, float normalizedVolume)
		{
			_unityBackend?.SetVolume(category, normalizedVolume);
			_fmodBackend?.SetVolume(category, normalizedVolume);
		}

		public float GetVolume(AudioCategory category)
		{
			if (_unityBackend != null)
			{
				return _unityBackend.GetVolume(category);
			}

			if (_fmodBackend != null)
			{
				return _fmodBackend.GetVolume(category);
			}

			return 0f;
		}

		private bool TryGetBackend(AudioCue cue, out IAudioBackend backend, out string failureReason)
		{
			backend = null;

			if (cue == null)
			{
				failureReason = "Audio cue is missing.";
				return false;
			}

			switch (cue.BackendMode)
			{
				case AudioBackendMode.Unity:
					backend = _unityBackend;
					break;
				case AudioBackendMode.FMOD:
					backend = _fmodBackend;
					break;
				default:
					backend = cue.HasFmodEvent ? _fmodBackend : _unityBackend;
					break;
			}

			if (backend != null)
			{
				failureReason = null;
				return true;
			}

			failureReason = cue.BackendMode == AudioBackendMode.FMOD || cue.HasFmodEvent
				? "FMOD backend is unavailable. Install FMOD and enable the AWEDEV_AUDIO_FMOD scripting define to play this cue."
				: "Unity audio backend is unavailable.";
			return false;
		}
	}

	public sealed class FmodAudioBackend : IAudioBackend
	{
		private readonly Dictionary<AudioCategory, float> _volumes = new();

#if AWEDEV_AUDIO_FMOD
		private readonly Dictionary<AudioCategory, EventInstance> _persistentInstances = new();
		private readonly Dictionary<AudioCategory, AudioCue> _activePersistentCues = new();
#endif

		public FmodAudioBackend()
		{
			InitializeVolumes();
		}

		public static bool IsAvailable
		{
			get
			{
#if AWEDEV_AUDIO_FMOD
				return true;
#else
				return false;
#endif
			}
		}

		public bool TryPlay(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
#if AWEDEV_AUDIO_FMOD
			if (cue == null)
			{
				failureReason = "Audio cue is missing.";
				return false;
			}

			if (!cue.HasFmodEvent)
			{
				failureReason = $"Audio cue '{cue.name}' has no FMOD event.";
				return false;
			}

			if (cue.PlaybackType == AudioPlaybackType.OneShot)
			{
				return TryPlayOneShot(cue, out failureReason);
			}

			return TryPlayPersistent(cue, out failureReason);
#else
			failureReason = "FMOD backend is unavailable. Install FMOD and enable the AWEDEV_AUDIO_FMOD scripting define.";
			return false;
#endif
		}

		public bool TryStop(AudioCue cue, out string failureReason)
		{
			return TryStop(cue, AudioPlaybackContext.Default, out failureReason);
		}

		public bool TryStop(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
#if AWEDEV_AUDIO_FMOD
			if (cue == null)
			{
				failureReason = "Audio cue is missing.";
				return false;
			}

			if (!_activePersistentCues.TryGetValue(cue.Category, out AudioCue activeCue) || activeCue != cue)
			{
				failureReason = $"Audio cue '{cue.name}' is not the active FMOD '{cue.Category}' cue.";
				return false;
			}

			if (!_persistentInstances.TryGetValue(cue.Category, out EventInstance instance) || !instance.isValid())
			{
				failureReason = $"FMOD instance for '{cue.name}' is missing.";
				return false;
			}

			instance.stop(STOP_MODE.ALLOWFADEOUT);
			instance.release();
			_persistentInstances.Remove(cue.Category);
			_activePersistentCues.Remove(cue.Category);

			failureReason = null;
			return true;
#else
			failureReason = "FMOD backend is unavailable. Install FMOD and enable the AWEDEV_AUDIO_FMOD scripting define.";
			return false;
#endif
		}

		public void SetVolume(AudioCategory category, float normalizedVolume)
		{
			float clampedVolume = Mathf.Clamp01(normalizedVolume);
			_volumes[category] = clampedVolume;

#if AWEDEV_AUDIO_FMOD
			ApplyBusVolume(category, clampedVolume);
			ApplyPersistentVolume(category);
#endif
		}

		public float GetVolume(AudioCategory category)
		{
			if (_volumes.TryGetValue(category, out float volume))
			{
				return volume;
			}

			return 1f;
		}

		private void InitializeVolumes()
		{
			_volumes[AudioCategory.Master] = 1f;
			_volumes[AudioCategory.Music] = 1f;
			_volumes[AudioCategory.SFX] = 1f;
			_volumes[AudioCategory.UI] = 1f;
			_volumes[AudioCategory.Ambience] = 1f;
		}

#if AWEDEV_AUDIO_FMOD
		private bool TryPlayOneShot(AudioCue cue, out string failureReason)
		{
			EventInstance instance = RuntimeManager.CreateInstance(cue.FmodEvent);
			if (!instance.isValid())
			{
				failureReason = $"FMOD could not create an event instance for '{cue.name}'.";
				return false;
			}

			instance.setVolume(GetEffectiveEventVolume(cue));
			instance.start();
			instance.release();

			failureReason = null;
			return true;
		}

		private bool TryPlayPersistent(AudioCue cue, out string failureReason)
		{
			StopCategoryInstance(cue.Category);

			EventInstance instance = RuntimeManager.CreateInstance(cue.FmodEvent);
			if (!instance.isValid())
			{
				failureReason = $"FMOD could not create a persistent event instance for '{cue.name}'.";
				return false;
			}

			instance.setVolume(GetEffectiveEventVolume(cue));
			instance.start();

			_persistentInstances[cue.Category] = instance;
			_activePersistentCues[cue.Category] = cue;

			failureReason = null;
			return true;
		}

		private void StopCategoryInstance(AudioCategory category)
		{
			if (!_persistentInstances.TryGetValue(category, out EventInstance instance) || !instance.isValid())
			{
				return;
			}

			instance.stop(STOP_MODE.ALLOWFADEOUT);
			instance.release();
			_persistentInstances.Remove(category);
			_activePersistentCues.Remove(category);
		}

		private void ApplyPersistentVolume(AudioCategory category)
		{
			if (!_persistentInstances.TryGetValue(category, out EventInstance instance) || !instance.isValid())
			{
				return;
			}

			if (_activePersistentCues.TryGetValue(category, out AudioCue cue))
			{
				instance.setVolume(GetEffectiveEventVolume(cue));
			}
		}

		private void ApplyBusVolume(AudioCategory category, float normalizedVolume)
		{
			string busPath = GetDefaultBusPath(category);
			if (string.IsNullOrWhiteSpace(busPath))
			{
				return;
			}

			RESULT result = RuntimeManager.StudioSystem.getBus(busPath, out Bus bus);
			if (result == RESULT.OK && bus.isValid())
			{
				bus.setVolume(normalizedVolume);
			}
		}

		private float GetEffectiveEventVolume(AudioCue cue)
		{
			if (cue.Category == AudioCategory.Master)
			{
				return cue.Volume;
			}

			return cue.Volume * GetVolume(cue.Category);
		}

		private static string GetDefaultBusPath(AudioCategory category)
		{
			switch (category)
			{
				case AudioCategory.Master:
					return "bus:/";
				case AudioCategory.Music:
					return "bus:/Music";
				case AudioCategory.SFX:
					return "bus:/SFX";
				case AudioCategory.UI:
					return "bus:/UI";
				case AudioCategory.Ambience:
					return "bus:/Ambience";
				default:
					return null;
			}
		}
#endif
	}
}
