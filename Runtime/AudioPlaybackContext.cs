using UnityEngine;

namespace AweDev.Audio
{
	public readonly struct AudioPlaybackContext
	{
		public AudioPlaybackContext(Object contextObject, Vector3 position, bool hasPosition)
			: this(contextObject, position, hasPosition, null)
		{
		}

		private AudioPlaybackContext(Object contextObject, Vector3 position, bool hasPosition, Transform followTransform)
		{
			ContextObject = contextObject;
			Position = position;
			HasPosition = hasPosition;
			FollowTransform = followTransform;
		}

		public Object ContextObject { get; }
		public Vector3 Position { get; }
		public bool HasPosition { get; }
		public Transform FollowTransform { get; }
		public bool HasFollowTransform => FollowTransform != null;
		public Vector3 EffectivePosition => HasFollowTransform ? FollowTransform.position : Position;

		public static AudioPlaybackContext Default => new(null, Vector3.zero, false);

		public static AudioPlaybackContext FromContext(Object contextObject)
		{
			return new AudioPlaybackContext(contextObject, Vector3.zero, false);
		}

		public static AudioPlaybackContext AtPosition(Vector3 position, Object contextObject = null)
		{
			return new AudioPlaybackContext(contextObject, position, true);
		}

		public static AudioPlaybackContext Following(Transform followTransform, Object contextObject = null)
		{
			if (followTransform == null)
			{
				return FromContext(contextObject);
			}

			return new AudioPlaybackContext(contextObject, followTransform.position, true, followTransform);
		}
	}
}
