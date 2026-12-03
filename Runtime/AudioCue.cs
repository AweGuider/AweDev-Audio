using System.Collections.Generic;

using UnityEngine;

namespace AweDev.Audio
{
	public enum AudioBackendMode
	{
		Auto = 0,
		Unity = 1,
		FMOD = 2
	}

	public enum AudioCueSpatialMode
	{
		Global2D = 0,
		Positioned3D = 1,
		Emitter3D = 2
	}

	[CreateAssetMenu(fileName = "Audio Cue", menuName = "AweDev/Audio/Audio Cue", order = 1)]
	public sealed class AudioCue : ScriptableObject
	{
		private const float MinimumVolume = 0f;
		private const float MaximumVolume = 1f;
		private const float MinimumSpatialBlend = 0f;
		private const float MaximumSpatialBlend = 1f;
		private const float DefaultMinimumDistance = 1f;
		private const float DefaultMaximumDistance = 25f;
		private const int MinimumSimultaneousInstances = 1;
		private const int MinimumPriority = 0;
		private const int MaximumPriority = 256;

		[SerializeField, Tooltip("Stable identifier used by validation and future migrations. Generate it from the AudioCue inspector if empty.")]
		private string _stableId;

		[SerializeField, Tooltip("Volume route and authoring intent for this cue, such as Music, SFX, UI, or Ambience.")]
		private AudioCategory _category = AudioCategory.SFX;

		[SerializeField]
		[Tooltip("How long playback lives: one-shots play once; loop, music, and persistent cues keep playing until replaced or stopped.")]
		private AudioPlaybackType _playbackType = AudioPlaybackType.OneShot;

		[SerializeField, Tooltip("Backend preference. Auto uses FMOD when an FMOD event exists and FMOD is available; otherwise it uses Unity clips.")]
		private AudioBackendMode _backendMode = AudioBackendMode.Auto;

		[SerializeField, Tooltip("How Unity clips are selected when this cue has multiple playable clips.")]
		private AudioClipSelectionMode _clipSelectionMode = AudioClipSelectionMode.Random;

		[SerializeField, Tooltip("Unity audio clips available to this cue. Empty slots are ignored but reported by validation.")]
		private AudioClip[] _clips = new AudioClip[0];
#if AWEDEV_AUDIO_FMOD
		[SerializeField, Tooltip("FMOD event used when FMOD is installed, AWEDEV_AUDIO_FMOD is enabled, and this cue routes to FMOD.")]
		private FMODUnity.EventReference _fmodEvent;
#endif
		[SerializeField]
		[Tooltip("Spatial authoring mode. Global2D ignores position; Positioned3D uses a playback position; Emitter3D is for placed emitters.")]
		private AudioCueSpatialMode _spatialMode = AudioCueSpatialMode.Global2D;

		[SerializeField, Range(MinimumSpatialBlend, MaximumSpatialBlend), Tooltip("How much this cue uses 3D spatialization. 0 is 2D, 1 is fully spatial.")]
		private float _spatialBlend = MaximumSpatialBlend;

		[SerializeField, Min(0f), Tooltip("Distance from the source where the cue is heard at full volume before rolloff starts.")]
		private float _minimumDistance = DefaultMinimumDistance;

		[SerializeField, Min(0.01f), Tooltip("Approximate farthest audible range for spatial rolloff and scene-view emitter gizmos.")]
		private float _maximumDistance = DefaultMaximumDistance;

		[SerializeField, Tooltip("Unity AudioSource rolloff mode used by spatial cues.")]
		private AudioRolloffMode _rolloffMode = AudioRolloffMode.Logarithmic;

		[SerializeField, Range(MinimumVolume, MaximumVolume), Tooltip("Cue volume before category volume is applied.")]
		private float _volume = MaximumVolume;

		[SerializeField, Tooltip("Random pitch range. Set both values to 1 for normal pitch.")]
		private Vector2 _pitchRange = Vector2.one;

		[SerializeField, Min(0f), Tooltip("Minimum seconds between successful plays of this cue. Use 0 for no cooldown.")]
		private float _cooldownSeconds;

		[SerializeField, Min(MinimumSimultaneousInstances), Tooltip("Maximum active instances allowed for this cue before new plays are rejected.")]
		private int _maximumSimultaneousInstances = 8;

		[SerializeField, Range(MinimumPriority, MaximumPriority)]
		[Tooltip("Unity AudioSource priority. Lower values are treated as more important by Unity.")]
		private int _priority = 128;

		[SerializeField, Min(0f), Tooltip("Seconds used to fade in persistent cues and shaped one-shots.")]
		private float _fadeInSeconds;

		[SerializeField, Min(0f), Tooltip("Seconds used to fade out persistent cues and shaped one-shots.")]
		private float _fadeOutSeconds;

		[System.NonSerialized] private readonly List<int> _shuffleClipIndices = new();
		[System.NonSerialized] private int _nextSequentialClipIndex;
		[System.NonSerialized] private int _lastSelectedClipIndex = -1;

		public string StableId => _stableId;
		public AudioCategory Category => _category;
		public AudioPlaybackType PlaybackType => _playbackType;
		public AudioBackendMode BackendMode => _backendMode;
		public AudioClipSelectionMode ClipSelectionMode => _clipSelectionMode;
#if AWEDEV_AUDIO_FMOD
		public FMODUnity.EventReference FmodEvent => _fmodEvent;
		public bool HasFmodEvent => !_fmodEvent.IsNull;
#else
		public bool HasFmodEvent => false;
#endif
		public AudioCueSpatialMode SpatialMode => _spatialMode;
		public bool IsSpatial => _spatialMode != AudioCueSpatialMode.Global2D;
		public float SpatialBlend => IsSpatial ? Mathf.Clamp01(_spatialBlend) : MinimumSpatialBlend;
		public float MinimumDistance => Mathf.Max(0f, _minimumDistance);
		public float MaximumDistance => Mathf.Max(MinimumDistance + 0.01f, _maximumDistance);
		public AudioRolloffMode RolloffMode => _rolloffMode;
		public float Volume => Mathf.Clamp01(_volume);
		public float CooldownSeconds => Mathf.Max(0f, _cooldownSeconds);
		public int MaximumSimultaneousInstances => Mathf.Max(MinimumSimultaneousInstances, _maximumSimultaneousInstances);
		public int Priority => Mathf.Clamp(_priority, MinimumPriority, MaximumPriority);
		public float FadeInSeconds => Mathf.Max(0f, _fadeInSeconds);
		public float FadeOutSeconds => Mathf.Max(0f, _fadeOutSeconds);
		public bool IsLooping => _playbackType == AudioPlaybackType.Loop || _playbackType == AudioPlaybackType.Music;
		public int PlayableClipCount => CountPlayableClips();
		public bool ShouldAutoAdvanceClips => IsLooping && PlayableClipCount > 1;

		public bool TryGetShortestClipDuration(out float durationSeconds)
		{
			durationSeconds = 0f;

			if (_clips == null || _clips.Length == 0)
			{
				return false;
			}

			float shortestDurationSeconds = float.PositiveInfinity;
			foreach (AudioClip clip in _clips)
			{
				if (clip == null)
				{
					continue;
				}

				shortestDurationSeconds = Mathf.Min(shortestDurationSeconds, clip.length);
			}

			if (float.IsPositiveInfinity(shortestDurationSeconds))
			{
				return false;
			}

			durationSeconds = shortestDurationSeconds;
			return true;
		}

		public bool TryGetClip(out AudioClip clip)
		{
			clip = null;

			if (_clips == null || _clips.Length == 0)
			{
				return false;
			}

			switch (_clipSelectionMode)
			{
				case AudioClipSelectionMode.Sequential:
					return TryGetSequentialClip(out clip);
				case AudioClipSelectionMode.ShuffleNoRepeat:
					return TryGetShuffleNoRepeatClip(out clip);
				default:
					return TryGetRandomClip(out clip);
			}
		}

		private bool TryGetRandomClip(out AudioClip clip)
		{
			clip = null;

			int playableClipCount = CountPlayableClips();
			if (playableClipCount == 0)
			{
				return false;
			}

			int targetPlayableIndex = Random.Range(0, playableClipCount);
			return TryGetClipAtPlayableIndex(targetPlayableIndex, out clip);
		}

		private bool TryGetSequentialClip(out AudioClip clip)
		{
			clip = null;

			if (_clips == null || _clips.Length == 0)
			{
				return false;
			}

			for (int offset = 0; offset < _clips.Length; offset++)
			{
				int candidateIndex = (_nextSequentialClipIndex + offset) % _clips.Length;
				if (_clips[candidateIndex] == null)
				{
					continue;
				}

				clip = _clips[candidateIndex];
				_nextSequentialClipIndex = (candidateIndex + 1) % _clips.Length;
				_lastSelectedClipIndex = candidateIndex;
				return true;
			}

			return false;
		}

		private bool TryGetShuffleNoRepeatClip(out AudioClip clip)
		{
			clip = null;

			int playableClipCount = CountPlayableClips();
			if (playableClipCount == 0)
			{
				return false;
			}

			PruneShuffleClipIndices();

			if (_shuffleClipIndices.Count == 0)
			{
				FillShuffleClipIndices(playableClipCount > 1 ? _lastSelectedClipIndex : -1);
			}

			if (_shuffleClipIndices.Count == 0)
			{
				FillShuffleClipIndices(-1);
			}

			int selectedBagIndex = Random.Range(0, _shuffleClipIndices.Count);
			int selectedClipIndex = _shuffleClipIndices[selectedBagIndex];
			_shuffleClipIndices.RemoveAt(selectedBagIndex);

			clip = _clips[selectedClipIndex];
			_lastSelectedClipIndex = selectedClipIndex;
			return true;
		}

		private int CountPlayableClips()
		{
			if (_clips == null)
			{
				return 0;
			}

			int count = 0;
			foreach (AudioClip clip in _clips)
			{
				if (clip != null)
				{
					count++;
				}
			}

			return count;
		}

		private bool TryGetClipAtPlayableIndex(int targetPlayableIndex, out AudioClip clip)
		{
			clip = null;

			int playableIndex = 0;
			for (int i = 0; i < _clips.Length; i++)
			{
				AudioClip candidate = _clips[i];
				if (candidate == null)
				{
					continue;
				}

				if (playableIndex == targetPlayableIndex)
				{
					clip = candidate;
					_lastSelectedClipIndex = i;
					return true;
				}

				playableIndex++;
			}

			return false;
		}

		private void FillShuffleClipIndices(int excludedClipIndex)
		{
			if (_clips == null)
			{
				return;
			}

			for (int i = 0; i < _clips.Length; i++)
			{
				if (_clips[i] != null && i != excludedClipIndex)
				{
					_shuffleClipIndices.Add(i);
				}
			}
		}

		private void PruneShuffleClipIndices()
		{
			for (int i = _shuffleClipIndices.Count - 1; i >= 0; i--)
			{
				int clipIndex = _shuffleClipIndices[i];
				if (_clips == null || clipIndex < 0 || clipIndex >= _clips.Length || _clips[clipIndex] == null)
				{
					_shuffleClipIndices.RemoveAt(i);
				}
			}
		}

		public float GetPitch()
		{
			float minimumPitch = Mathf.Min(_pitchRange.x, _pitchRange.y);
			float maximumPitch = Mathf.Max(_pitchRange.x, _pitchRange.y);

			if (Mathf.Approximately(minimumPitch, maximumPitch))
			{
				return minimumPitch;
			}

			return Random.Range(minimumPitch, maximumPitch);
		}
	}
}
