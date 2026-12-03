using UnityEditor;
using UnityEngine;

using AweDev.Audio;

namespace AweDev.Audio.Editor
{
	[CustomEditor(typeof(AudioSpatialEmitter))]
	public sealed class AudioSpatialEmitterEditor : UnityEditor.Editor
	{
		private const string MinimumDistancePropertyName = "_minimumDistance";
		private const string MaximumDistancePropertyName = "_maximumDistance";

		private static readonly Color MaximumRangeColor = new(0.22f, 0.62f, 1f, 0.45f);
		private static readonly Color MinimumRangeColor = new(0.32f, 0.95f, 0.68f, 0.55f);
		private static readonly Color InconsistentSetupColor = new(1f, 0.45f, 0.18f, 0.85f);
		private static readonly Color NonSelectedRangeColor = new(0.22f, 0.62f, 1f, 0.18f);

		public override void OnInspectorGUI()
		{
			DrawDefaultInspector();

			if (target is not AudioSpatialEmitter emitter)
			{
				return;
			}

			EditorGUILayout.Space(6f);
			DrawEmitterStatus(emitter);
		}

		private void OnSceneGUI()
		{
			if (target is AudioSpatialEmitter emitter)
			{
				DrawSelectedVisualization(emitter);
			}
		}

		[DrawGizmo(GizmoType.NonSelected)]
		private static void DrawNonSelectedGizmo(AudioSpatialEmitter emitter, GizmoType gizmoType)
		{
			if (!TryGetSpatialCue(emitter, out AudioCue cue))
			{
				return;
			}

			Handles.color = HasInconsistentSpatialSetup(emitter, cue) ? InconsistentSetupColor : NonSelectedRangeColor;
			DrawRangeSphere(emitter.transform.position, cue.MaximumDistance);
		}

		private static void DrawSelectedVisualization(AudioSpatialEmitter emitter)
		{
			AudioCue cue = emitter.Cue;
			Vector3 position = emitter.transform.position;

			if (cue == null)
			{
				DrawStatusLabel(position, "Audio Spatial Emitter\nMissing AudioCue", InconsistentSetupColor);
				return;
			}

			if (!cue.IsSpatial)
			{
				DrawStatusLabel(
					position,
					$"{cue.name}\n{cue.Category} | {cue.PlaybackType} | {emitter.PlaybackMode}\nGlobal 2D cue",
					InconsistentSetupColor);
				return;
			}

			bool hasInconsistentSetup = HasInconsistentSpatialSetup(emitter, cue);
			Color maximumRangeColor = hasInconsistentSetup ? InconsistentSetupColor : MaximumRangeColor;

			Handles.color = MinimumRangeColor;
			DrawRangeSphere(position, cue.MinimumDistance);

			Handles.color = maximumRangeColor;
			DrawRangeSphere(position, cue.MaximumDistance);

			string status = emitter.HasActivePersistentPlayback ? "Playing" : "Idle";
			string warning = hasInconsistentSetup ? "\nCheck spatial setup" : string.Empty;
			DrawStatusLabel(
				position,
				$"{cue.name}\n{cue.Category} | {cue.PlaybackType} | {emitter.PlaybackMode}\nRange {cue.MinimumDistance:0.##}m - {cue.MaximumDistance:0.##}m | {status}{warning}",
				maximumRangeColor);
		}

		private static void DrawEmitterStatus(AudioSpatialEmitter emitter)
		{
			AudioCue cue = emitter.Cue;
			if (cue == null)
			{
				EditorGUILayout.HelpBox("Emitter has no AudioCue assigned.", MessageType.Warning);
				return;
			}

			if (!cue.IsSpatial)
			{
				EditorGUILayout.HelpBox("Assigned cue is Global2D, so no audible range is drawn.", MessageType.Info);
				return;
			}

			MessageType messageType = HasInconsistentSpatialSetup(emitter, cue) ? MessageType.Warning : MessageType.Info;
			EditorGUILayout.HelpBox(
				$"Spatial range: {cue.MinimumDistance:0.##}m - {cue.MaximumDistance:0.##}m. Category: {cue.Category}. Playback: {cue.PlaybackType}.",
				messageType);
		}

		private static bool TryGetSpatialCue(AudioSpatialEmitter emitter, out AudioCue cue)
		{
			cue = emitter != null ? emitter.Cue : null;
			return cue != null && cue.IsSpatial;
		}

		private static bool HasInconsistentSpatialSetup(AudioSpatialEmitter emitter, AudioCue cue)
		{
			return emitter == null
				|| cue == null
				|| !cue.IsSpatial
				|| cue.SpatialBlend <= 0f
				|| HasInvalidAuthoredRange(cue);
		}

		private static bool HasInvalidAuthoredRange(AudioCue cue)
		{
			SerializedObject serializedCue = new(cue);
			SerializedProperty minimumDistanceProperty = serializedCue.FindProperty(MinimumDistancePropertyName);
			SerializedProperty maximumDistanceProperty = serializedCue.FindProperty(MaximumDistancePropertyName);

			return minimumDistanceProperty != null
				&& maximumDistanceProperty != null
				&& maximumDistanceProperty.floatValue <= minimumDistanceProperty.floatValue;
		}

		private static void DrawRangeSphere(Vector3 position, float radius)
		{
			float clampedRadius = Mathf.Max(0f, radius);

			Handles.DrawWireDisc(position, Vector3.up, clampedRadius);
			Handles.DrawWireDisc(position, Vector3.right, clampedRadius);
			Handles.DrawWireDisc(position, Vector3.forward, clampedRadius);
		}

		private static void DrawStatusLabel(Vector3 position, string label, Color color)
		{
			GUIStyle style = new(EditorStyles.boldLabel)
			{
				normal =
				{
					textColor = color
				}
			};

			Handles.Label(position, label, style);
		}
	}
}
