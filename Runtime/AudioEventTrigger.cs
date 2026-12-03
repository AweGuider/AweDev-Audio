using UnityEngine;
using UnityEngine.Serialization;

namespace AweDev.Audio
{
	public sealed class AudioEventTrigger : MonoBehaviour
	{
		[Tooltip("Cue played by this trigger.")]
		[SerializeField] private AudioCue _cue;

		[Tooltip("Play at this object's current position instead of as a global 2D/context-only cue.")]
		[SerializeField] private bool _useTransformPosition = true;

		[Tooltip("Keep playback following this transform while it is active.")]
		[SerializeField] private bool _followTransform;

		[Tooltip("Play when this component becomes enabled.")]
		[SerializeField] private bool _playOnEnable;

		[Tooltip("Play from Start after the object has initialized.")]
		[SerializeField] private bool _playOnStart;

		[Tooltip("Play when a 2D trigger enters this object's 2D collider.")]
		[SerializeField] private bool _playOnTriggerEnter2D;

		[Tooltip("Require the entering trigger to match the configured tag.")]
		[SerializeField, FormerlySerializedAs("_requirePlayerForTrigger")] private bool _requireTriggerTag = true;

		[Tooltip("Tag required for 2D trigger playback when tag filtering is enabled.")]
		[SerializeField] private string _requiredTriggerTag = "Player";

		[Tooltip("Destroy this GameObject after a successful play request.")]
		[SerializeField] private bool _destroyAfterPlay;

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

		private void OnTriggerEnter2D(Collider2D collision)
		{
			if (!_playOnTriggerEnter2D)
			{
				return;
			}

			if (_requireTriggerTag
				&& !string.IsNullOrWhiteSpace(_requiredTriggerTag)
				&& !collision.CompareTag(_requiredTriggerTag))
			{
				return;
			}

			Play();
		}

		public void Play()
		{
			if (AudioManager.Service == null)
			{
				Debug.LogWarning("[AudioEventTrigger] Cannot play cue because AudioManager is not available.", this);
				return;
			}

			AudioPlaybackContext context = GetPlaybackContext();

			if (!AudioManager.Service.TryPlay(_cue, context, out string failureReason))
			{
				string cueName = _cue != null ? _cue.name : "None";
				Debug.LogWarning($"[AudioEventTrigger] Failed to play cue '{cueName}': {failureReason}", this);
				return;
			}

			if (_destroyAfterPlay)
			{
				Destroy(gameObject);
			}
		}

		public void Stop()
		{
			if (AudioManager.Service == null)
			{
				Debug.LogWarning("[AudioEventTrigger] Cannot stop cue because AudioManager is not available.", this);
				return;
			}

			if (!AudioManager.Service.TryStop(_cue, out string failureReason))
			{
				string cueName = _cue != null ? _cue.name : "None";
				Debug.LogWarning($"[AudioEventTrigger] Failed to stop cue '{cueName}': {failureReason}", this);
			}
		}

		private AudioPlaybackContext GetPlaybackContext()
		{
			if (_followTransform)
			{
				return AudioPlaybackContext.Following(transform, this);
			}

			return _useTransformPosition
				? AudioPlaybackContext.AtPosition(transform.position, this)
				: AudioPlaybackContext.FromContext(this);
		}
	}
}
