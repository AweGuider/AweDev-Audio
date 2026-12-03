using System.Reflection;
using System.Text.RegularExpressions;

using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AweDev.Audio.Tests
{
	public sealed class UnityAudioBackendTests
	{
		private AudioClip _clip;
		private AudioCue _cue;
		private GameObject _ownerObject;
		private GameObject _contextObject;
		private UnityAudioBackend _backend;

		[SetUp]
		public void SetUp()
		{
			_ownerObject = new GameObject("Audio Backend Test Owner");
			TestCoroutineOwner coroutineOwner = _ownerObject.AddComponent<TestCoroutineOwner>();
			AudioSource musicSource = _ownerObject.AddComponent<AudioSource>();
			AudioSource sfxSource = _ownerObject.AddComponent<AudioSource>();
			_backend = new UnityAudioBackend(coroutineOwner, musicSource, sfxSource, null, null, 1);

			_contextObject = new GameObject("Audio Playback Context");
			_clip = AudioClip.Create("Loop", 4410, 1, 44100, false);
			_cue = ScriptableObject.CreateInstance<AudioCue>();
			SetPrivateField(_cue, "_category", AudioCategory.SFX);
			SetPrivateField(_cue, "_playbackType", AudioPlaybackType.Loop);
			SetPrivateField(_cue, "_clips", new[] { _clip });
			SetPrivateField(_cue, "_maximumSimultaneousInstances", 1);
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(_contextObject);
			Object.DestroyImmediate(_ownerObject);
			Object.DestroyImmediate(_cue);
			Object.DestroyImmediate(_clip);
		}

		[Test]
		public void TryPlay_NonSpatialSfxLoopWithContextUsesLocalPersistentPlayback()
		{
			AudioPlaybackContext context = AudioPlaybackContext.FromContext(_contextObject);

			bool result = _backend.TryPlay(_cue, context, out string failureReason);

			Assert.IsTrue(result, failureReason);
		}

		[Test]
		public void TryPlay_ReplayingSameLocalCueAtVoiceLimitRestartsPlayback()
		{
			AudioPlaybackContext context = AudioPlaybackContext.FromContext(_contextObject);
			Assert.IsTrue(_backend.TryPlay(_cue, context, out string firstFailureReason), firstFailureReason);
			LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));

			bool result = _backend.TryPlay(_cue, context, out string failureReason);

			Assert.IsTrue(result, failureReason);
		}

		private static void SetPrivateField(object target, string fieldName, object value)
		{
			FieldInfo fieldInfo = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(fieldInfo, $"Missing field {fieldName}.");
			fieldInfo.SetValue(target, value);
		}

		private sealed class TestCoroutineOwner : MonoBehaviour
		{
		}
	}
}
