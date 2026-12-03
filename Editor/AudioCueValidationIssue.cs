using UnityEngine;

using AweDev.Audio;

namespace AweDev.Audio.Editor
{
	internal enum AudioCueValidationSeverity
	{
		Info,
		Warning,
		Error
	}

	internal readonly struct AudioCueValidationIssue
	{
		public AudioCueValidationIssue(
			AudioCueValidationSeverity severity,
			string message,
			Object target,
			string assetPath)
		{
			Severity = severity;
			Message = message;
			Target = target;
			AssetPath = assetPath;
		}

		public AudioCueValidationSeverity Severity { get; }
		public string Message { get; }
		public Object Target { get; }
		public string AssetPath { get; }
	}
}
