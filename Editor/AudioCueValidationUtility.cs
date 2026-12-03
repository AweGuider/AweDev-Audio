using System.Collections.Generic;
using System.Linq;

using UnityEditor;
using UnityEngine;

using AweDev.Audio;

namespace AweDev.Audio.Editor
{
	internal static class AudioCueValidationUtility
	{
		private const string StableIdPropertyName = "_stableId";
		private const string CategoryPropertyName = "_category";
		private const string PlaybackTypePropertyName = "_playbackType";
		private const string BackendModePropertyName = "_backendMode";
		private const string ClipSelectionModePropertyName = "_clipSelectionMode";
		private const string ClipsPropertyName = "_clips";
		private const string SpatialModePropertyName = "_spatialMode";
		private const string SpatialBlendPropertyName = "_spatialBlend";
		private const string MinimumDistancePropertyName = "_minimumDistance";
		private const string MaximumDistancePropertyName = "_maximumDistance";

		public static List<AudioCueValidationIssue> ValidateProject(out int cueCount, out int referenceOwnerCount)
		{
			List<AudioCue> cues = FindAudioCues();
			List<AudioCueValidationIssue> issues = new();

			foreach (AudioCue cue in cues)
			{
				issues.AddRange(ValidateCue(cue, cues));
			}

			issues.AddRange(ValidateAudioCueReferences(out referenceOwnerCount));
			cueCount = cues.Count;

			return issues;
		}

		public static List<AudioCueValidationIssue> ValidateCue(AudioCue cue, IReadOnlyCollection<AudioCue> allCues)
		{
			List<AudioCueValidationIssue> issues = new();

			if (cue == null)
			{
				return issues;
			}

			SerializedObject serializedCue = new(cue);
			SerializedProperty stableIdProperty = serializedCue.FindProperty(StableIdPropertyName);
			SerializedProperty categoryProperty = serializedCue.FindProperty(CategoryPropertyName);
			SerializedProperty playbackTypeProperty = serializedCue.FindProperty(PlaybackTypePropertyName);
			SerializedProperty backendModeProperty = serializedCue.FindProperty(BackendModePropertyName);
			SerializedProperty clipSelectionModeProperty = serializedCue.FindProperty(ClipSelectionModePropertyName);
			SerializedProperty clipsProperty = serializedCue.FindProperty(ClipsPropertyName);
			SerializedProperty spatialModeProperty = serializedCue.FindProperty(SpatialModePropertyName);
			SerializedProperty spatialBlendProperty = serializedCue.FindProperty(SpatialBlendPropertyName);
			SerializedProperty minimumDistanceProperty = serializedCue.FindProperty(MinimumDistancePropertyName);
			SerializedProperty maximumDistanceProperty = serializedCue.FindProperty(MaximumDistancePropertyName);
			string assetPath = AssetDatabase.GetAssetPath(cue);
			string stableId = stableIdProperty?.stringValue;
			AudioBackendMode backendMode = backendModeProperty != null
				? (AudioBackendMode)backendModeProperty.enumValueIndex
				: AudioBackendMode.Auto;
			AudioCueSpatialMode spatialMode = spatialModeProperty != null
				? (AudioCueSpatialMode)spatialModeProperty.enumValueIndex
				: AudioCueSpatialMode.Global2D;

			if (string.IsNullOrWhiteSpace(stableId))
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Error,
					"AudioCue is missing a stable ID.",
					cue,
					assetPath));
			}
			else if (allCues.Count(otherCue => otherCue != null && GetStableId(otherCue) == stableId) > 1)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Error,
					$"AudioCue stable ID '{stableId}' is duplicated.",
					cue,
					assetPath));
			}

			if (!HasPlayablePayload(cue, clipsProperty, backendMode))
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Error,
					GetMissingPayloadMessage(backendMode),
					cue,
					assetPath));
			}
			else if (HasEmptyClipSlot(clipsProperty))
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Warning,
					"AudioCue has one or more empty clip slots.",
					cue,
					assetPath));
			}

			AudioCategory category = (AudioCategory)categoryProperty.enumValueIndex;
			AudioPlaybackType playbackType = (AudioPlaybackType)playbackTypeProperty.enumValueIndex;
			AudioClipSelectionMode clipSelectionMode = clipSelectionModeProperty != null
				? (AudioClipSelectionMode)clipSelectionModeProperty.enumValueIndex
				: AudioClipSelectionMode.Random;
			int assignedClipCount = CountAssignedClips(clipsProperty);

			if (category == AudioCategory.Master)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Warning,
					"AudioCue is routed to Master directly. Prefer Music, SFX, UI, or Ambience for playable cues.",
					cue,
					assetPath));
			}

			if (playbackType == AudioPlaybackType.Music && category != AudioCategory.Music)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Warning,
					"Music playback should usually use the Music category.",
					cue,
					assetPath));
			}

			if (category == AudioCategory.Music && playbackType == AudioPlaybackType.OneShot)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Warning,
					"Music category cue is configured as a one-shot.",
					cue,
					assetPath));
			}

			if (clipSelectionMode != AudioClipSelectionMode.Random && assignedClipCount < 2)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Info,
					"Sequential and shuffle playback need at least two assigned clips to create variation.",
					cue,
					assetPath));
			}

			if ((playbackType == AudioPlaybackType.Loop || playbackType == AudioPlaybackType.Music) && assignedClipCount > 1)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Info,
					"Looping Unity cues with multiple clips will automatically advance through their clips.",
					cue,
					assetPath));
			}

			AddSpatialValidationIssues(
				cue,
				assetPath,
				spatialMode,
				spatialBlendProperty,
				minimumDistanceProperty,
				maximumDistanceProperty,
				issues);

			if ((backendMode == AudioBackendMode.FMOD || cue.HasFmodEvent) && !FmodAudioBackend.IsAvailable)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Warning,
					"FMOD cue payload is unavailable in this project until FMOD is installed and AWEDEV_AUDIO_FMOD is enabled.",
					cue,
					assetPath));
			}

			return issues;
		}

		public static AudioClip GetFirstAssignedClip(AudioCue cue)
		{
			if (cue == null)
			{
				return null;
			}

			SerializedObject serializedCue = new(cue);
			SerializedProperty clipsProperty = serializedCue.FindProperty(ClipsPropertyName);

			if (clipsProperty == null || !clipsProperty.isArray)
			{
				return null;
			}

			for (int i = 0; i < clipsProperty.arraySize; i++)
			{
				SerializedProperty clipProperty = clipsProperty.GetArrayElementAtIndex(i);
				if (clipProperty.objectReferenceValue is AudioClip clip)
				{
					return clip;
				}
			}

			return null;
		}

		private static void AddSpatialValidationIssues(
			AudioCue cue,
			string assetPath,
			AudioCueSpatialMode spatialMode,
			SerializedProperty spatialBlendProperty,
			SerializedProperty minimumDistanceProperty,
			SerializedProperty maximumDistanceProperty,
			List<AudioCueValidationIssue> issues)
		{
			if (spatialMode == AudioCueSpatialMode.Global2D)
			{
				return;
			}

			float spatialBlend = spatialBlendProperty != null ? spatialBlendProperty.floatValue : cue.SpatialBlend;
			float minimumDistance = minimumDistanceProperty != null ? minimumDistanceProperty.floatValue : cue.MinimumDistance;
			float maximumDistance = maximumDistanceProperty != null ? maximumDistanceProperty.floatValue : cue.MaximumDistance;

			if (spatialBlend <= 0f)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Warning,
					"Spatial AudioCue has 0 spatial blend, so it will still sound like a 2D cue.",
					cue,
					assetPath));
			}

			if (maximumDistance <= minimumDistance)
			{
				issues.Add(new AudioCueValidationIssue(
					AudioCueValidationSeverity.Error,
					"Spatial AudioCue maximum distance must be greater than minimum distance.",
					cue,
					assetPath));
			}
		}

		private static List<AudioCue> FindAudioCues()
		{
			string[] cueGuids = AssetDatabase.FindAssets("t:AudioCue");
			List<AudioCue> cues = new();

			foreach (string cueGuid in cueGuids)
			{
				string assetPath = AssetDatabase.GUIDToAssetPath(cueGuid);
				AudioCue cue = AssetDatabase.LoadAssetAtPath<AudioCue>(assetPath);

				if (cue != null)
				{
					cues.Add(cue);
				}
			}

			return cues;
		}

		private static IEnumerable<AudioCueValidationIssue> ValidateAudioCueReferences(out int referenceOwnerCount)
		{
			List<AudioCueValidationIssue> issues = new();
			HashSet<int> scannedInstanceIds = new();
			referenceOwnerCount = 0;

			foreach (string prefabGuid in AssetDatabase.FindAssets("t:Prefab"))
			{
				string assetPath = AssetDatabase.GUIDToAssetPath(prefabGuid);
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);

				if (prefab == null)
				{
					continue;
				}

				MonoBehaviour[] components = prefab.GetComponentsInChildren<MonoBehaviour>(true);
				foreach (MonoBehaviour component in components)
				{
					AddMissingAudioCueReferenceIssues(component, assetPath, scannedInstanceIds, issues, ref referenceOwnerCount);
				}
			}

			foreach (string scriptableObjectGuid in AssetDatabase.FindAssets("t:ScriptableObject"))
			{
				string assetPath = AssetDatabase.GUIDToAssetPath(scriptableObjectGuid);
				Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);

				foreach (Object asset in assets)
				{
					if (asset is ScriptableObject scriptableObject)
					{
						AddMissingAudioCueReferenceIssues(scriptableObject, assetPath, scannedInstanceIds, issues, ref referenceOwnerCount);
					}
				}
			}

			return issues;
		}

		private static void AddMissingAudioCueReferenceIssues(
			Object target,
			string assetPath,
			HashSet<int> scannedInstanceIds,
			List<AudioCueValidationIssue> issues,
			ref int referenceOwnerCount)
		{
			if (target == null || !scannedInstanceIds.Add(target.GetInstanceID()))
			{
				return;
			}

			SerializedObject serializedObject;
			try
			{
				serializedObject = new SerializedObject(target);
			}
			catch
			{
				return;
			}

			bool hasAudioCueReference = false;
			SerializedProperty property = serializedObject.GetIterator();
			bool enterChildren = true;

			while (property.NextVisible(enterChildren))
			{
				enterChildren = false;

				if (!IsAudioCueReference(property))
				{
					continue;
				}

				hasAudioCueReference = true;
				if (property.objectReferenceValue == null)
				{
					issues.Add(new AudioCueValidationIssue(
						AudioCueValidationSeverity.Error,
						$"Missing AudioCue reference on '{target.name}.{property.displayName}'.",
						target,
						assetPath));
				}
			}

			if (hasAudioCueReference)
			{
				referenceOwnerCount++;
			}
		}

		private static bool IsAudioCueReference(SerializedProperty property)
		{
			return property.propertyType == SerializedPropertyType.ObjectReference && property.type.Contains(nameof(AudioCue));
		}

		private static string GetStableId(AudioCue cue)
		{
			SerializedObject serializedCue = new(cue);
			SerializedProperty stableIdProperty = serializedCue.FindProperty(StableIdPropertyName);

			return stableIdProperty?.stringValue;
		}

		private static bool HasAnyAssignedClip(SerializedProperty clipsProperty)
		{
			return CountAssignedClips(clipsProperty) > 0;
		}

		private static int CountAssignedClips(SerializedProperty clipsProperty)
		{
			if (clipsProperty == null || !clipsProperty.isArray)
			{
				return 0;
			}

			int count = 0;
			for (int i = 0; i < clipsProperty.arraySize; i++)
			{
				SerializedProperty clipProperty = clipsProperty.GetArrayElementAtIndex(i);
				if (clipProperty.objectReferenceValue != null)
				{
					count++;
				}
			}

			return count;
		}

		private static bool HasPlayablePayload(AudioCue cue, SerializedProperty clipsProperty, AudioBackendMode backendMode)
		{
			switch (backendMode)
			{
				case AudioBackendMode.FMOD:
					return cue.HasFmodEvent;
				case AudioBackendMode.Unity:
					return HasAnyAssignedClip(clipsProperty);
				default:
					return cue.HasFmodEvent || HasAnyAssignedClip(clipsProperty);
			}
		}

		private static string GetMissingPayloadMessage(AudioBackendMode backendMode)
		{
			switch (backendMode)
			{
				case AudioBackendMode.FMOD:
					return "AudioCue is FMOD-backed but has no FMOD event payload.";
				case AudioBackendMode.Unity:
					return "AudioCue is Unity-backed but has no assigned clips.";
				default:
					return "AudioCue has no playable Unity clip or FMOD event payload.";
			}
		}

		private static bool HasEmptyClipSlot(SerializedProperty clipsProperty)
		{
			if (clipsProperty == null || !clipsProperty.isArray)
			{
				return false;
			}

			for (int i = 0; i < clipsProperty.arraySize; i++)
			{
				SerializedProperty clipProperty = clipsProperty.GetArrayElementAtIndex(i);
				if (clipProperty.objectReferenceValue == null)
				{
					return true;
				}
			}

			return false;
		}
	}
}
