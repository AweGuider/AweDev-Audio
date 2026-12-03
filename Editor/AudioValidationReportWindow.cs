using System.Collections.Generic;
using System.Linq;

using UnityEditor;
using UnityEngine;

using AweDev.Audio;

namespace AweDev.Audio.Editor
{
	public sealed class AudioValidationReportWindow : EditorWindow
	{
		private readonly List<AudioCueValidationIssue> _issues = new();
		private Vector2 _scrollPosition;
		private int _cueCount;
		private int _referenceOwnerCount;

		[MenuItem("AweDev/Audio/Validation Report")]
		public static void Open()
		{
			GetWindow<AudioValidationReportWindow>("Audio Validation");
		}

		private void OnEnable()
		{
			Refresh();
		}

		private void OnGUI()
		{
			DrawToolbar();
			DrawSummary();
			DrawIssues();
		}

		private void DrawToolbar()
		{
			using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
			{
				if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(80f)))
				{
					Refresh();
				}

				GUILayout.FlexibleSpace();
			}
		}

		private void DrawSummary()
		{
			int errorCount = _issues.Count(issue => issue.Severity == AudioCueValidationSeverity.Error);
			int warningCount = _issues.Count(issue => issue.Severity == AudioCueValidationSeverity.Warning);
			int infoCount = _issues.Count(issue => issue.Severity == AudioCueValidationSeverity.Info);

			EditorGUILayout.Space(6f);
			EditorGUILayout.LabelField("Summary", EditorStyles.boldLabel);
			EditorGUILayout.LabelField($"AudioCue assets: {_cueCount}");
			EditorGUILayout.LabelField($"Assets or prefab components with AudioCue fields: {_referenceOwnerCount}");
			EditorGUILayout.LabelField($"Errors: {errorCount}  Warnings: {warningCount}  Info: {infoCount}");
			EditorGUILayout.HelpBox("This report scans AudioCue assets, prefabs, and ScriptableObject assets. Scene-local overrides are not opened or modified.", MessageType.Info);
		}

		private void DrawIssues()
		{
			EditorGUILayout.Space(6f);
			EditorGUILayout.LabelField("Issues", EditorStyles.boldLabel);

			if (_issues.Count == 0)
			{
				EditorGUILayout.HelpBox("No audio validation issues found.", MessageType.Info);
				return;
			}

			_scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

			foreach (AudioCueValidationIssue issue in _issues.OrderByDescending(issue => issue.Severity).ThenBy(issue => issue.AssetPath))
			{
				DrawIssue(issue);
			}

			EditorGUILayout.EndScrollView();
		}

		private void DrawIssue(AudioCueValidationIssue issue)
		{
			using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
			{
				EditorGUILayout.LabelField(issue.Severity.ToString(), EditorStyles.boldLabel);
				EditorGUILayout.LabelField(issue.Message, EditorStyles.wordWrappedLabel);

				if (!string.IsNullOrWhiteSpace(issue.AssetPath))
				{
					EditorGUILayout.LabelField(issue.AssetPath, EditorStyles.miniLabel);
				}

				using (new EditorGUILayout.HorizontalScope())
				{
					using (new EditorGUI.DisabledScope(issue.Target == null))
					{
						if (GUILayout.Button("Select", GUILayout.Width(80f)))
						{
							Selection.activeObject = issue.Target;
							EditorGUIUtility.PingObject(issue.Target);
						}
					}
				}
			}
		}

		private void Refresh()
		{
			_issues.Clear();
			_issues.AddRange(AudioCueValidationUtility.ValidateProject(out _cueCount, out _referenceOwnerCount));
		}
	}
}
