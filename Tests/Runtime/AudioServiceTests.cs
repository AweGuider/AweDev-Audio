using System.Reflection;

using NUnit.Framework;
using UnityEngine;

namespace AweDev.Audio.Tests
{
	public sealed class AudioServiceTests
	{
		[Test]
		public void TryPlay_MissingCueFailsWithoutCallingBackend()
		{
			RecordingAudioBackend backend = new();
			AudioService service = new(backend);

			bool result = service.TryPlay(null, out string failureReason);

			Assert.IsFalse(result);
			Assert.AreEqual("Audio cue is missing.", failureReason);
			Assert.IsFalse(backend.TryPlayCalled);
		}

		[Test]
		public void TryPlay_ForwardsCueAndContextToBackend()
		{
			RecordingAudioBackend backend = new();
			AudioService service = new(backend);
			AudioCue cue = ScriptableObject.CreateInstance<AudioCue>();
			GameObject contextObject = new("Audio Context");
			AudioPlaybackContext context = AudioPlaybackContext.AtPosition(Vector3.one, contextObject);

			bool result = service.TryPlay(cue, context, out string failureReason);

			Assert.IsTrue(result);
			Assert.IsNull(failureReason);
			Assert.AreSame(cue, backend.LastCue);
			Assert.AreEqual(contextObject, backend.LastContext.ContextObject);
			Assert.AreEqual(Vector3.one, backend.LastContext.Position);

			Object.DestroyImmediate(contextObject);
			Object.DestroyImmediate(cue);
		}

		[Test]
		public void Router_ExplicitFmodCueFailsWhenFmodBackendIsMissing()
		{
			RecordingAudioBackend unityBackend = new();
			AudioBackendRouter router = new(unityBackend, null);
			AudioCue cue = ScriptableObject.CreateInstance<AudioCue>();
			SetPrivateField(cue, "_backendMode", AudioBackendMode.FMOD);

			bool result = router.TryPlay(cue, AudioPlaybackContext.Default, out string failureReason);

			Assert.IsFalse(result);
			Assert.That(failureReason, Does.Contain("FMOD backend is unavailable"));
			Assert.IsFalse(unityBackend.TryPlayCalled);

			Object.DestroyImmediate(cue);
		}

		private static void SetPrivateField(object target, string fieldName, object value)
		{
			FieldInfo fieldInfo = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(fieldInfo, $"Missing field {fieldName}.");
			fieldInfo.SetValue(target, value);
		}

		private sealed class RecordingAudioBackend : IAudioBackend
		{
			public bool TryPlayCalled { get; private set; }
			public AudioCue LastCue { get; private set; }
			public AudioPlaybackContext LastContext { get; private set; }

			public bool TryPlay(AudioCue cue, AudioPlaybackContext context, out string failureReason)
			{
				TryPlayCalled = true;
				LastCue = cue;
				LastContext = context;
				failureReason = null;
				return true;
			}

			public bool TryStop(AudioCue cue, out string failureReason)
			{
				return TryStop(cue, AudioPlaybackContext.Default, out failureReason);
			}

			public bool TryStop(AudioCue cue, AudioPlaybackContext context, out string failureReason)
			{
				failureReason = null;
				return true;
			}

			public void SetVolume(AudioCategory category, float normalizedVolume)
			{
			}

			public float GetVolume(AudioCategory category)
			{
				return 1f;
			}
		}
	}
}
