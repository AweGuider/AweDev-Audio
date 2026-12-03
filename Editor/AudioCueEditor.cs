using System.Collections.Generic;

using UnityEditor;
using UnityEngine;

using AweDev.Audio;

namespace AweDev.Audio.Editor
{
	[CustomEditor(typeof(AudioCue))]
	public sealed class AudioCueEditor : UnityEditor.Editor
	{
		private const string StableIdPropertyName = "_stableId";

		public override void OnInspectorGUI()
		{
			serializedObject.Update();
			DrawDefaultInspector();
			serializedObject.ApplyModifiedProperties();

			EditorGUILayout.Space(6f);
			DrawAuthoringControls();

			EditorGUILayout.Space(6f);
			DrawClipTiming();

			EditorGUILayout.Space(6f);
			DrawPlaybackVariation();

			EditorGUILayout.Space(6f);
			DrawBackendStatus();

			EditorGUILayout.Space(6f);
			DrawValidation();

			EditorGUILayout.Space(6f);
			DrawPreviewControls();
		}

		private void DrawAuthoringControls()
		{
			SerializedProperty stableIdProperty = serializedObject.FindProperty(StableIdPropertyName);
			string assetPath = AssetDatabase.GetAssetPath(target);
			string assetGuid = AssetDatabase.AssetPathToGUID(assetPath);
			bool canGenerateStableId = stableIdProperty != null
				&& string.IsNullOrWhiteSpace(stableIdProperty.stringValue)
				&& !string.IsNullOrWhiteSpace(assetGuid);

			using (new EditorGUI.DisabledScope(!canGenerateStableId))
			{
				if (GUILayout.Button("Generate Missing Stable ID From Asset GUID"))
				{
					Undo.RecordObject(target, "Generate AudioCue Stable ID");
					stableIdProperty.stringValue = assetGuid;
					serializedObject.ApplyModifiedProperties();
					EditorUtility.SetDirty(target);
				}
			}
		}

		private void DrawClipTiming()
		{
			AudioCue cue = target as AudioCue;
			EditorGUILayout.LabelField("Clip Timing", EditorStyles.boldLabel);

			if (cue == null || !cue.TryGetShortestClipDuration(out float shortestDurationSeconds))
			{
				EditorGUILayout.HelpBox("Shortest clip: no playable clips assigned.", MessageType.Info);
				return;
			}

			float totalFadeSeconds = cue.FadeInSeconds + cue.FadeOutSeconds;
			MessageType messageType = totalFadeSeconds > shortestDurationSeconds ? MessageType.Warning : MessageType.Info;
			string message = $"Shortest clip: {shortestDurationSeconds:0.###}s. Fade total: {totalFadeSeconds:0.###}s.";

			if (totalFadeSeconds > shortestDurationSeconds)
			{
				message += " Runtime will scale fades down for clips shorter than the total fade duration.";
			}

			EditorGUILayout.HelpBox(message, messageType);
		}

		private void DrawPlaybackVariation()
		{
			AudioCue cue = target as AudioCue;
			EditorGUILayout.LabelField("Playback Variation", EditorStyles.boldLabel);

			if (cue == null)
			{
				EditorGUILayout.HelpBox("AudioCue is unavailable.", MessageType.Warning);
				return;
			}

			if (cue.PlayableClipCount <= 1)
			{
				EditorGUILayout.HelpBox("Variation needs at least two assigned Unity clips.", MessageType.Info);
				return;
			}

			if (cue.ShouldAutoAdvanceClips)
			{
				EditorGUILayout.HelpBox(
					$"{cue.Category} {cue.PlaybackType} cue will automatically advance clips using {cue.ClipSelectionMode}.",
					MessageType.Info);
				return;
			}

			EditorGUILayout.HelpBox($"One-shot playback will select clips using {cue.ClipSelectionMode}.", MessageType.Info);
		}

		private void DrawBackendStatus()
		{
			AudioCue cue = target as AudioCue;
			EditorGUILayout.LabelField("Backend", EditorStyles.boldLabel);

			if (cue == null)
			{
				EditorGUILayout.HelpBox("AudioCue is unavailable.", MessageType.Warning);
				return;
			}

			if (cue.BackendMode != AudioBackendMode.FMOD && !cue.HasFmodEvent)
			{
				EditorGUILayout.HelpBox("Unity backend will be used.", MessageType.Info);
				return;
			}

			if (FmodAudioBackend.IsAvailable)
			{
				EditorGUILayout.HelpBox("FMOD backend is available for this cue.", MessageType.Info);
				return;
			}

			EditorGUILayout.HelpBox(
				"FMOD is not available. Install FMOD and enable AWEDEV_AUDIO_FMOD before this cue can play through FMOD.",
				MessageType.Warning);
		}

		private void DrawValidation()
		{
			AudioCue cue = target as AudioCue;
			List<AudioCueValidationIssue> issues = AudioCueValidationUtility.ValidateCue(cue, FindAllCues());

			EditorGUILayout.LabelField("Validation", EditorStyles.boldLabel);

			if (issues.Count == 0)
			{
				EditorGUILayout.HelpBox("AudioCue looks valid.", MessageType.Info);
				return;
			}

			foreach (AudioCueValidationIssue issue in issues)
			{
				EditorGUILayout.HelpBox(issue.Message, ToMessageType(issue.Severity));
			}
		}

		private void DrawPreviewControls()
		{
			AudioCue cue = target as AudioCue;

			EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
			using (new EditorGUI.DisabledScope(cue == null || cue.PlayableClipCount == 0 || !AudioPreviewUtility.CanPreview))
			{
				if (GUILayout.Button("Play Selected Clip"))
				{
					if (cue.TryGetClip(out AudioClip clip))
					{
						AudioPreviewUtility.Play(clip);
					}
				}
			}

			using (new EditorGUI.DisabledScope(!AudioPreviewUtility.CanPreview))
			{
				if (GUILayout.Button("Stop Preview"))
				{
					AudioPreviewUtility.StopAll();
				}
			}

			if (cue == null || cue.PlayableClipCount == 0)
			{
				EditorGUILayout.HelpBox("Assign at least one clip to enable preview.", MessageType.Info);
			}
			else if (!AudioPreviewUtility.CanPreview)
			{
				EditorGUILayout.HelpBox("Unity audio preview API is not available in this editor version.", MessageType.Warning);
			}
		}

		private static IReadOnlyCollection<AudioCue> FindAllCues()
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

		private static MessageType ToMessageType(AudioCueValidationSeverity severity)
		{
			switch (severity)
			{
				case AudioCueValidationSeverity.Error:
					return MessageType.Error;
				case AudioCueValidationSeverity.Warning:
					return MessageType.Warning;
				default:
					return MessageType.Info;
			}
		}
	}
}
