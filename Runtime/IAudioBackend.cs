namespace AweDev.Audio
{
	public interface IAudioBackend
	{
		bool TryPlay(AudioCue cue, AudioPlaybackContext context, out string failureReason);
		bool TryStop(AudioCue cue, out string failureReason);
		bool TryStop(AudioCue cue, AudioPlaybackContext context, out string failureReason);
		void SetVolume(AudioCategory category, float normalizedVolume);
		float GetVolume(AudioCategory category);
	}
}
