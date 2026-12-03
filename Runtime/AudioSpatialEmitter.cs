using UnityEngine;

namespace AweDev.Audio
{
	[AddComponentMenu("AweDev/Audio/Audio Spatial Emitter")]
	public sealed class AudioSpatialEmitter : MonoBehaviour
	{
		[Tooltip("Cue owned by this emitter.")]
		[SerializeField] private AudioCue _cue;

		[Tooltip("How this emitter provides playback position or follow behavior.")]
		[SerializeField] private AudioSpatialEmitterPlaybackMode _playbackMode = AudioSpatialEmitterPlaybackMode.FollowEmitter;

		[Tooltip("Optional target used by Follow Target mode. Falls back to this transform when missing.")]
		[SerializeField] private Transform _followTarget;

		[Tooltip("Prevent this emitter from starting a second persistent playback while it already owns one.")]
		[SerializeField] private bool _preventDuplicatePersistentPlayback = true;

		[Tooltip("Play when this component becomes enabled.")]
		[SerializeField] private bool _playOnEnable;

		[Tooltip("Play from Start after the object has initialized.")]
		[SerializeField] private bool _playOnStart;

		[Tooltip("Stop this emitter's persistent cue when the component is disabled.")]
		[SerializeField] private bool _stopOnDisable;

		private bool _hasActivePersistentPlayback;

		public AudioCue Cue => _cue;
		public AudioSpatialEmitterPlaybackMode PlaybackMode => _playbackMode;
		public Transform FollowTarget => _followTarget != null ? _followTarget : transform;
		public bool HasActivePersistentPlayback => _hasActivePersistentPlayback;

		private void OnEnable()
		{
			if (_playOnEnable)
			{
				Play();
			}
		}

		private void Start()
		{
			if (_playOnStart)
			{
				Play();
			}
		}

		private void OnDisable()
		{
			if (_stopOnDisable)
			{
				Stop();
			}
		}

		public void Play()
		{
			TryPlay(GetPlaybackContext());
		}

		public void PlayGlobal()
		{
			TryPlay(AudioPlaybackContext.FromContext(this));
		}

		public void PlayAtEmitterPosition()
		{
			TryPlay(AudioPlaybackContext.AtPosition(transform.position, this));
		}

		public void PlayFollowingEmitter()
		{
			TryPlay(AudioPlaybackContext.Following(transform, this));
		}

		public void PlayFollowingTarget()
		{
			TryPlay(AudioPlaybackContext.Following(FollowTarget, this));
		}

		public void Stop()
		{
			if (_cue == null)
			{
				Debug.LogWarning("[AudioSpatialEmitter] Cannot stop cue because no AudioCue is assigned.", this);
				return;
			}

			if (_cue.PlaybackType == AudioPlaybackType.OneShot)
			{
				return;
			}

			if (AudioManager.Service == null)
			{
				Debug.LogWarning("[AudioSpatialEmitter] Cannot stop cue because AudioManager is not available.", this);
				_hasActivePersistentPlayback = false;
				return;
			}

			if (!AudioManager.Service.TryStop(_cue, GetPlaybackContext(), out string failureReason))
			{
				Debug.LogWarning($"[AudioSpatialEmitter] Failed to stop cue '{_cue.name}': {failureReason}", this);
			}

			_hasActivePersistentPlayback = false;
		}

		private bool TryPlay(AudioPlaybackContext context)
		{
			if (!CanPlayLocalPersistentCue())
			{
				return false;
			}

			if (AudioManager.Service == null)
			{
				Debug.LogWarning("[AudioSpatialEmitter] Cannot play cue because AudioManager is not available.", this);
				return false;
			}

			if (!AudioManager.Service.TryPlay(_cue, context, out string failureReason))
			{
				string cueName = _cue != null ? _cue.name : "None";
				Debug.LogWarning($"[AudioSpatialEmitter] Failed to play cue '{cueName}': {failureReason}", this);
				return false;
			}

			if (IsPersistentCue(_cue))
			{
				_hasActivePersistentPlayback = true;
			}

			return true;
		}

		private bool CanPlayLocalPersistentCue()
		{
			if (!_preventDuplicatePersistentPlayback || !IsPersistentCue(_cue) || !_hasActivePersistentPlayback)
			{
				return true;
			}

			string cueName = _cue != null ? _cue.name : "None";
			Debug.LogWarning($"[AudioSpatialEmitter] Skipped cue '{cueName}' because this emitter already owns a persistent playback.", this);
			return false;
		}

		private AudioPlaybackContext GetPlaybackContext()
		{
			switch (_playbackMode)
			{
				case AudioSpatialEmitterPlaybackMode.Global:
					return AudioPlaybackContext.FromContext(this);
				case AudioSpatialEmitterPlaybackMode.AtEmitterPosition:
					return AudioPlaybackContext.AtPosition(transform.position, this);
				case AudioSpatialEmitterPlaybackMode.FollowTarget:
					return AudioPlaybackContext.Following(FollowTarget, this);
				default:
					return AudioPlaybackContext.Following(transform, this);
			}
		}

		private static bool IsPersistentCue(AudioCue cue)
		{
			return cue != null && cue.PlaybackType != AudioPlaybackType.OneShot;
		}
	}
}
