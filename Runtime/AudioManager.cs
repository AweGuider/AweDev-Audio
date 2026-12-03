using System;
using System.Collections.Generic;

using UnityEngine;

namespace AweDev.Audio
{
	[Serializable]
	public class AudioSourceByType
	{
		[Tooltip("Audio route this source provides for the Unity backend. Master is volume-only and usually has no source.")]
		public AudioType audioType;

		[Tooltip("AudioSource used by this route. Music drives global music, SFX and UI are one-shot templates, and Ambience drives global ambience.")]
		public AudioSource source;
	}

	public enum AudioType
	{
		Master = 0,
		Music = 1,
		SFX = 2,
		UI = 3,
		Ambience = 4
	}

	public class AudioManager : MonoBehaviour
	{
		[Tooltip("AudioSource mappings used to build the Unity audio backend. Assign Music, SFX, UI, and Ambience when available. Master is volume-only.")]
		[SerializeField] private List<AudioSourceByType> _audioSources;

		[Tooltip("Number of reusable AudioSources reserved for overlapping one-shot sounds. The backend keeps at least 12.")]
		[SerializeField, Min(1)] private int _oneShotPoolSize = 12;

		[Tooltip("Optional music cue played automatically when this AudioManager starts.")]
		[SerializeField] private AudioCue _startupMusicCue;

		private readonly Dictionary<AudioType, AudioSource> _sources = new();
		private AudioService _audioService;

		private static AudioManager _instance;

		public static AudioManager instance
		{
			get { return _instance; }
		}

		public static IAudioService Service
		{
			get
			{
				if (_instance == null)
				{
					return null;
				}

				return _instance._audioService;
			}
		}

		private void Awake()
		{
			if (_instance != null && _instance != this)
			{
				Destroy(gameObject);
				return;
			}

			_instance = this;
			DontDestroyOnLoad(gameObject);

			Init();
		}

		private void OnDestroy()
		{
			if (_instance == this)
			{
				_instance = null;
			}
		}

		private void Start()
		{
			if (_startupMusicCue != null)
			{
				TryPlayCue(_startupMusicCue, this);
			}
		}

		public bool TryPlay(AudioCue cue, out string failureReason)
		{
			return TryPlay(cue, AudioPlaybackContext.Default, out failureReason);
		}

		public bool TryPlay(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (_audioService == null)
			{
				failureReason = "Audio service is not initialized.";
				return false;
			}

			return _audioService.TryPlay(cue, context, out failureReason);
		}

		public bool TryStop(AudioCue cue, out string failureReason)
		{
			return TryStop(cue, AudioPlaybackContext.Default, out failureReason);
		}

		public bool TryStop(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (_audioService == null)
			{
				failureReason = "Audio service is not initialized.";
				return false;
			}

			return _audioService.TryStop(cue, context, out failureReason);
		}

		public static bool TryPlayCue(AudioCue cue, UnityEngine.Object context)
		{
			return TryPlayCueWithContext(cue, AudioPlaybackContext.FromContext(context), context);
		}

		public static bool TryPlayCueAtPosition(AudioCue cue, Vector3 position, UnityEngine.Object context)
		{
			return TryPlayCueWithContext(cue, AudioPlaybackContext.AtPosition(position, context), context);
		}

		public static bool TryPlayCueFollowing(AudioCue cue, Transform followTransform, UnityEngine.Object context)
		{
			return TryPlayCueWithContext(cue, AudioPlaybackContext.Following(followTransform, context), context);
		}

		public static bool TryStopCue(AudioCue cue, UnityEngine.Object context)
		{
			if (_instance == null)
			{
				Debug.LogWarning("[AudioManager] Cannot stop AudioCue because AudioManager is not available.", context);
				return false;
			}

			if (_instance.TryStop(cue, out string failureReason))
			{
				return true;
			}

			string cueName = cue != null ? cue.name : "None";
			Debug.LogWarning($"[AudioManager] Failed to stop AudioCue '{cueName}': {failureReason}", context);
			return false;
		}

		private static bool TryPlayCueWithContext(AudioCue cue, AudioPlaybackContext playbackContext, UnityEngine.Object context)
		{
			if (_instance == null)
			{
				Debug.LogWarning("[AudioManager] Cannot play AudioCue because AudioManager is not available.", context);
				return false;
			}

			if (_instance.TryPlay(cue, playbackContext, out string failureReason))
			{
				return true;
			}

			string cueName = cue != null ? cue.name : "None";
			Debug.LogWarning($"[AudioManager] Failed to play AudioCue '{cueName}': {failureReason}", context);
			return false;
		}

		private void Init()
		{
			_sources.Clear();
			RegisterSources();

			IAudioBackend unityBackend = new UnityAudioBackend(
				this,
				GetSource(AudioType.Music),
				GetSource(AudioType.SFX),
				GetSource(AudioType.UI),
				GetSource(AudioType.Ambience),
				_oneShotPoolSize);
			IAudioBackend fmodBackend = FmodAudioBackend.IsAvailable ? new FmodAudioBackend() : null;

			_audioService = new AudioService(new AudioBackendRouter(unityBackend, fmodBackend));
		}

		private void RegisterSources()
		{
			if (_audioSources == null)
			{
				Debug.LogWarning("[AudioManager] Audio source mappings are missing.", this);
				return;
			}

			foreach (AudioSourceByType source in _audioSources)
			{
				if (source == null || source.source == null)
				{
					Debug.LogWarning("[AudioManager] Cannot register a missing audio source.", this);
					continue;
				}

				if (_sources.ContainsKey(source.audioType))
				{
					Debug.LogWarning($"[AudioManager] Duplicate audio source mapping for '{source.audioType}'.", this);
					continue;
				}

				_sources.Add(source.audioType, source.source);
			}
		}

		private AudioSource GetSource(AudioType type)
		{
			if (!_sources.TryGetValue(type, out AudioSource source))
			{
				return null;
			}

			return source;
		}
	}
}
