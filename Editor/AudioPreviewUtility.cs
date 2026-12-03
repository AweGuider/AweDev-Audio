using System;
using System.Reflection;

using UnityEditor;
using UnityEngine;

using AweDev.Audio;

namespace AweDev.Audio.Editor
{
	internal static class AudioPreviewUtility
	{
		private static readonly Type AudioUtilType = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");

		public static bool CanPreview => AudioUtilType != null && GetPlayMethod() != null;

		public static void Play(AudioClip clip)
		{
			if (clip == null)
			{
				return;
			}

			MethodInfo playMethod = GetPlayMethod();
			if (playMethod == null)
			{
				Debug.LogWarning("[AudioPreviewUtility] Unity audio preview API is not available.");
				return;
			}

			StopAll();
			playMethod.Invoke(null, new object[] { clip, 0, false });
		}

		public static void StopAll()
		{
			MethodInfo stopMethod = GetStopMethod();
			stopMethod?.Invoke(null, null);
		}

		private static MethodInfo GetPlayMethod()
		{
			return AudioUtilType?.GetMethod(
				"PlayPreviewClip",
				BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
				null,
				new[] { typeof(AudioClip), typeof(int), typeof(bool) },
				null)
				?? AudioUtilType?.GetMethod(
					"PlayClip",
					BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
					null,
					new[] { typeof(AudioClip), typeof(int), typeof(bool) },
					null);
		}

		private static MethodInfo GetStopMethod()
		{
			return AudioUtilType?.GetMethod(
				"StopAllPreviewClips",
				BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
				null,
				Type.EmptyTypes,
				null)
				?? AudioUtilType?.GetMethod(
					"StopAllClips",
					BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
					null,
					Type.EmptyTypes,
					null);
		}
	}
}
