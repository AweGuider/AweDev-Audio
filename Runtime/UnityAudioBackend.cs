using System.Collections;
using System.Collections.Generic;

using UnityEngine;

namespace AweDev.Audio
{
	public sealed class UnityAudioBackend : IAudioBackend
	{
		private const int DefaultOneShotPoolSize = 12;
		private const float MinimumFadeDuration = 0.01f;

		private readonly MonoBehaviour _coroutineOwner;
		private readonly AudioSource _musicSource;
		private readonly AudioSource _ambienceSource;
		private readonly AudioSource _sfxSourceTemplate;
		private readonly AudioSource _uiSourceTemplate;
		private readonly List<AudioSource> _oneShotSources = new();
		private readonly List<AudioSource> _uiOneShotSources = new();
		private readonly Dictionary<AudioCategory, float> _volumes = new();
		private readonly Dictionary<AudioCue, float> _lastPlayTimes = new();
		private readonly Dictionary<AudioCue, int> _activeInstances = new();
		private readonly Dictionary<AudioCategory, AudioCue> _activePersistentCues = new();
		private readonly Dictionary<AudioCategory, Coroutine> _persistentFadeRoutines = new();
		private readonly Dictionary<AudioCategory, Coroutine> _persistentAdvanceRoutines = new();
		private readonly Dictionary<AudioCategory, int> _persistentSourceVersions = new();
		private readonly Dictionary<int, LocalPersistentPlayback> _localPersistentPlaybacks = new();
		private readonly Dictionary<AudioSource, int> _oneShotSourceVersions = new();

		public UnityAudioBackend(
			MonoBehaviour coroutineOwner,
			AudioSource musicSource,
			AudioSource sfxSourceTemplate,
			AudioSource uiSourceTemplate,
			AudioSource ambienceSource,
			int oneShotPoolSize)
		{
			_coroutineOwner = coroutineOwner;
			_musicSource = musicSource;
			_sfxSourceTemplate = sfxSourceTemplate;
			_uiSourceTemplate = uiSourceTemplate != null ? uiSourceTemplate : sfxSourceTemplate;
			_ambienceSource = ambienceSource != null ? ambienceSource : CreatePersistentSource("Ambience Source", musicSource);

			if (_musicSource != null)
			{
				_musicSource.playOnAwake = false;
			}

			if (_sfxSourceTemplate != null)
			{
				_sfxSourceTemplate.playOnAwake = false;
			}

			if (_uiSourceTemplate != null)
			{
				_uiSourceTemplate.playOnAwake = false;
			}

			if (_ambienceSource != null)
			{
				_ambienceSource.playOnAwake = false;
			}

			InitializeVolumes();
			InitializeOneShotPool(Mathf.Max(1, oneShotPoolSize));
		}

		public bool TryPlay(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (cue == null)
			{
				failureReason = "Audio cue is missing.";
				return false;
			}

			if (!cue.TryGetClip(out AudioClip clip))
			{
				failureReason = $"Audio cue '{cue.name}' has no playable Unity clip.";
				return false;
			}

			if (cue.PlaybackType == AudioPlaybackType.OneShot)
			{
				return TryPlayOneShot(cue, clip, context, out failureReason);
			}

			return TryPlayLoop(cue, clip, context, out failureReason);
		}

		public bool TryStop(AudioCue cue, out string failureReason)
		{
			return TryStop(cue, AudioPlaybackContext.Default, out failureReason);
		}

		public bool TryStop(AudioCue cue, AudioPlaybackContext context, out string failureReason)
		{
			if (cue == null)
			{
				failureReason = "Audio cue is missing.";
				return false;
			}

			if (TryGetLocalPersistentKey(context, out int localKey)
				&& _localPersistentPlaybacks.TryGetValue(localKey, out LocalPersistentPlayback playback))
			{
				if (playback.Cue == cue || !IsPersistentCategory(cue.Category))
				{
					return TryStopLocalPersistentSource(cue, localKey, out failureReason);
				}
			}

			if (!IsPersistentCategory(cue.Category))
			{
				failureReason = $"Audio cue '{cue.name}' does not use a persistent Unity source yet.";
				return false;
			}

			AudioSource source = GetPersistentSource(cue.Category);
			if (source == null)
			{
				failureReason = $"Persistent source for '{cue.Category}' is missing.";
				return false;
			}

			if (!_activePersistentCues.TryGetValue(cue.Category, out AudioCue activeCue) || activeCue != cue)
			{
				failureReason = $"Audio cue '{cue.name}' is not the active '{cue.Category}' cue.";
				return false;
			}

			StopPersistentSource(cue.Category, source, cue.FadeOutSeconds);
			failureReason = null;
			return true;
		}

		public void SetVolume(AudioCategory category, float normalizedVolume)
		{
			float clampedVolume = Mathf.Clamp01(normalizedVolume);
			_volumes[category] = clampedVolume;

			if (category == AudioCategory.Master)
			{
				AudioListener.volume = clampedVolume;
				return;
			}

			if (IsPersistentCategory(category))
			{
				ApplyPersistentVolume(category);
			}

			ApplyLocalPersistentVolumes(category);
		}

		public float GetVolume(AudioCategory category)
		{
			if (_volumes.TryGetValue(category, out float volume))
			{
				return volume;
			}

			return 1f;
		}

		private void InitializeVolumes()
		{
			_volumes[AudioCategory.Master] = AudioListener.volume;
			_volumes[AudioCategory.Music] = _musicSource != null ? _musicSource.volume : 1f;
			_volumes[AudioCategory.SFX] = _sfxSourceTemplate != null ? _sfxSourceTemplate.volume : 1f;
			_volumes[AudioCategory.UI] = _uiSourceTemplate != null ? _uiSourceTemplate.volume : 1f;
			_volumes[AudioCategory.Ambience] = _ambienceSource != null ? _ambienceSource.volume : 1f;
		}

		private void InitializeOneShotPool(int oneShotPoolSize)
		{
			if (_coroutineOwner == null)
			{
				return;
			}

			int poolSize = Mathf.Max(DefaultOneShotPoolSize, oneShotPoolSize);
			InitializeOneShotPool(_oneShotSources, _sfxSourceTemplate, "SFX", poolSize);

			if (_uiSourceTemplate != null && _uiSourceTemplate != _sfxSourceTemplate)
			{
				InitializeOneShotPool(_uiOneShotSources, _uiSourceTemplate, "UI", poolSize);
			}
		}

		private void InitializeOneShotPool(List<AudioSource> oneShotSources, AudioSource sourceTemplate, string sourcePrefix, int poolSize)
		{
			if (sourceTemplate == null)
			{
				return;
			}

			for (int i = 0; i < poolSize; i++)
			{
				oneShotSources.Add(CreatePooledSource(sourceTemplate, sourcePrefix, i));
			}
		}

		private AudioSource CreatePooledSource(AudioSource sourceTemplate, string sourcePrefix, int index)
		{
			GameObject sourceObject = new($"Pooled {sourcePrefix} Source {index + 1}");
			sourceObject.transform.SetParent(_coroutineOwner.transform, false);

			AudioSource source = sourceObject.AddComponent<AudioSource>();
			CopySourceSettings(sourceTemplate, source);
			source.playOnAwake = false;
			source.loop = false;

			return source;
		}

		private static void CopySourceSettings(AudioSource source, AudioSource destination)
		{
			destination.outputAudioMixerGroup = source.outputAudioMixerGroup;
			destination.mute = source.mute;
			destination.bypassEffects = source.bypassEffects;
			destination.bypassListenerEffects = source.bypassListenerEffects;
			destination.bypassReverbZones = source.bypassReverbZones;
			destination.priority = source.priority;
			destination.panStereo = source.panStereo;
			destination.spatialBlend = source.spatialBlend;
			destination.reverbZoneMix = source.reverbZoneMix;
			destination.dopplerLevel = source.dopplerLevel;
			destination.spread = source.spread;
			destination.rolloffMode = source.rolloffMode;
			destination.minDistance = source.minDistance;
			destination.maxDistance = source.maxDistance;
		}

		private void ApplyPlaybackContext(AudioSource source, AudioPlaybackContext context)
		{
			if (source == null)
			{
				return;
			}

			if (context.HasFollowTransform)
			{
				source.transform.SetParent(context.FollowTransform, false);
				source.transform.localPosition = Vector3.zero;
				return;
			}

			ResetSourceTransform(source);
			if (context.HasPosition)
			{
				source.transform.position = context.Position;
			}
		}

		private void ResetSourceTransform(AudioSource source)
		{
			if (source == null)
			{
				return;
			}

			Transform sourceRoot = _coroutineOwner != null ? _coroutineOwner.transform : null;
			source.transform.SetParent(sourceRoot, false);
			source.transform.localPosition = Vector3.zero;
		}

		private bool TryPlayOneShot(AudioCue cue, AudioClip clip, AudioPlaybackContext context, out string failureReason)
		{
			if (_coroutineOwner == null)
			{
				failureReason = "Coroutine owner is missing.";
				return false;
			}

			if (IsCoolingDown(cue))
			{
				failureReason = $"Audio cue '{cue.name}' is cooling down.";
				return false;
			}

			if (GetActiveInstances(cue) >= cue.MaximumSimultaneousInstances)
			{
				failureReason = $"Audio cue '{cue.name}' reached its voice limit.";
				return false;
			}

			List<AudioSource> oneShotSources = GetOneShotSources(cue.Category);
			AudioSource source = GetAvailableOneShotSource(oneShotSources);
			if (source == null)
			{
				failureReason = $"No pooled {cue.Category} source is available.";
				return false;
			}

			float pitch = cue.GetPitch();
			float targetVolume = GetEffectiveSourceVolume(cue);
			float startingVolume = cue.FadeInSeconds > MinimumFadeDuration ? 0f : targetVolume;
			int sourceVersion = GetNextOneShotSourceVersion(source);

			ApplyPlaybackContext(source, context);
			ApplyCueSpatialSettings(source, cue);
			source.clip = clip;
			source.pitch = pitch;
			source.priority = cue.Priority;
			source.volume = startingVolume;
			source.Play();

			_lastPlayTimes[cue] = Time.time;
			_activeInstances[cue] = GetActiveInstances(cue) + 1;
			_coroutineOwner.StartCoroutine(ReleaseInstanceAfterPlayback(cue, source, sourceVersion, clip, pitch, targetVolume));

			failureReason = null;
			return true;
		}

		private bool TryPlayLoop(AudioCue cue, AudioClip clip, AudioPlaybackContext context, out string failureReason)
		{
			if (IsLocalPersistentPlayback(cue, context))
			{
				return TryPlayLocalPersistentSource(cue, clip, context, out failureReason);
			}

			if (!IsPersistentCategory(cue.Category))
			{
				failureReason = $"Looping cue '{cue.name}' must use the Music or Ambience category.";
				return false;
			}

			AudioSource source = GetPersistentSource(cue.Category);
			if (source == null)
			{
				failureReason = $"Persistent source for '{cue.Category}' is missing.";
				return false;
			}

			PlayPersistentSource(cue.Category, cue, clip, source, context);

			failureReason = null;
			return true;
		}

		private bool TryPlayLocalPersistentSource(AudioCue cue, AudioClip clip, AudioPlaybackContext context, out string failureReason)
		{
			if (_coroutineOwner == null)
			{
				failureReason = "Coroutine owner is missing.";
				return false;
			}

			if (!TryGetLocalPersistentKey(context, out int localKey))
			{
				failureReason = $"Local persistent cue '{cue.name}' needs a context object.";
				return false;
			}

			bool hasExistingPlayback = _localPersistentPlaybacks.TryGetValue(localKey, out LocalPersistentPlayback existingPlayback);
			if (hasExistingPlayback && existingPlayback.Cue == cue)
			{
				StopLocalPersistentSourceImmediately(localKey, existingPlayback, true);
				hasExistingPlayback = false;
			}

			if (GetActiveInstances(cue) >= cue.MaximumSimultaneousInstances)
			{
				failureReason = $"Audio cue '{cue.name}' reached its voice limit.";
				return false;
			}

			AudioSource template = GetLocalPersistentSourceTemplate(cue);
			if (template == null)
			{
				failureReason = $"No AudioSource template is available for local '{cue.Category}' playback.";
				return false;
			}

			if (hasExistingPlayback)
			{
				StopLocalPersistentSourceImmediately(localKey, existingPlayback, true);
			}

			AudioSource source = CreatePersistentSource($"Local {cue.name} Source", template);
			if (source == null)
			{
				failureReason = $"Could not create local persistent source for '{cue.name}'.";
				return false;
			}

			LocalPersistentPlayback playback = new(cue, source);
			_localPersistentPlaybacks[localKey] = playback;
			_activeInstances[cue] = GetActiveInstances(cue) + 1;

			float targetVolume = GetEffectiveSourceVolume(cue);
			float startingVolume = cue.FadeInSeconds > MinimumFadeDuration ? 0f : targetVolume;
			PlayLocalPersistentSourceNow(localKey, playback, cue, clip, context, startingVolume);

			if (cue.FadeInSeconds > MinimumFadeDuration)
			{
				playback.FadeRoutine = _coroutineOwner.StartCoroutine(FadeLocalPersistentSourceVolume(
					localKey,
					playback,
					playback.SourceVersion,
					0f,
					targetVolume,
					cue.FadeInSeconds));
			}

			failureReason = null;
			return true;
		}

		private bool TryStopLocalPersistentSource(AudioCue cue, int localKey, out string failureReason)
		{
			if (!_localPersistentPlaybacks.TryGetValue(localKey, out LocalPersistentPlayback playback))
			{
				failureReason = $"Audio cue '{cue.name}' is not active for this local context.";
				return false;
			}

			if (playback.Cue != cue)
			{
				string activeCueName = playback.Cue != null ? playback.Cue.name : "None";
				failureReason = $"Audio cue '{cue.name}' is not this local context's active cue. Active cue: '{activeCueName}'.";
				return false;
			}

			StopLocalPersistentSource(localKey, playback, cue.FadeOutSeconds);
			failureReason = null;
			return true;
		}

		private AudioSource CreatePersistentSource(string sourceName, AudioSource template)
		{
			if (_coroutineOwner == null || template == null)
			{
				return null;
			}

			GameObject sourceObject = new(sourceName);
			sourceObject.transform.SetParent(_coroutineOwner.transform, false);

			AudioSource source = sourceObject.AddComponent<AudioSource>();
			CopySourceSettings(template, source);
			source.playOnAwake = false;
			source.loop = true;

			return source;
		}

		private void PlayPersistentSource(AudioCategory category, AudioCue cue, AudioClip clip, AudioSource source, AudioPlaybackContext context)
		{
			StopPersistentFade(category);
			StopPersistentClipAdvance(category);

			if (_coroutineOwner != null && (source.isPlaying || cue.FadeInSeconds > MinimumFadeDuration))
			{
				Coroutine fadeRoutine = _coroutineOwner.StartCoroutine(TransitionPersistentSource(category, cue, clip, source, context));
				_persistentFadeRoutines[category] = fadeRoutine;
				return;
			}

			PlayPersistentSourceNow(category, cue, clip, source, context, GetEffectiveSourceVolume(cue));
		}

		private IEnumerator TransitionPersistentSource(AudioCategory category, AudioCue cue, AudioClip clip, AudioSource source, AudioPlaybackContext context)
		{
			if (source.isPlaying && cue.FadeOutSeconds > MinimumFadeDuration)
			{
				yield return FadeSourceVolume(source, source.volume, 0f, cue.FadeOutSeconds);
			}

			if (source.isPlaying)
			{
				source.Stop();
			}

			float targetVolume = GetEffectiveSourceVolume(cue);
			float startingVolume = cue.FadeInSeconds > MinimumFadeDuration ? 0f : targetVolume;

			PlayPersistentSourceNow(category, cue, clip, source, context, startingVolume);

			if (cue.FadeInSeconds > MinimumFadeDuration)
			{
				yield return FadeSourceVolume(source, 0f, targetVolume, cue.FadeInSeconds);
			}

			_persistentFadeRoutines.Remove(category);
		}

		private void PlayPersistentSourceNow(
			AudioCategory category,
			AudioCue cue,
			AudioClip clip,
			AudioSource source,
			AudioPlaybackContext context,
			float startingVolume)
		{
			float pitch = cue.GetPitch();
			int sourceVersion = GetNextPersistentSourceVersion(category);

			ApplyPlaybackContext(source, context);
			ApplyCueSpatialSettings(source, cue);
			source.clip = clip;
			source.loop = cue.IsLooping && !cue.ShouldAutoAdvanceClips;
			source.pitch = pitch;
			source.priority = cue.Priority;
			source.volume = startingVolume;
			source.Play();
			_activePersistentCues[category] = cue;

			StartPersistentClipAdvance(category, cue, clip, source, context, sourceVersion, pitch);
		}

		private void PlayLocalPersistentSourceNow(
			int localKey,
			LocalPersistentPlayback playback,
			AudioCue cue,
			AudioClip clip,
			AudioPlaybackContext context,
			float startingVolume)
		{
			float pitch = cue.GetPitch();
			AudioSource source = playback.Source;

			playback.Cue = cue;
			playback.SourceVersion++;

			ApplyPlaybackContext(source, context);
			ApplyCueSpatialSettings(source, cue);
			source.clip = clip;
			source.loop = cue.IsLooping && !cue.ShouldAutoAdvanceClips;
			source.pitch = pitch;
			source.priority = cue.Priority;
			source.volume = startingVolume;
			source.Play();

			StartLocalPersistentClipAdvance(localKey, playback, cue, clip, context, playback.SourceVersion, pitch);
		}

		private void StopPersistentSource(AudioCategory category, AudioSource source, float fadeOutSeconds)
		{
			StopPersistentFade(category);
			StopPersistentClipAdvance(category);

			if (_coroutineOwner != null && source.isPlaying && fadeOutSeconds > MinimumFadeDuration)
			{
				Coroutine fadeRoutine = _coroutineOwner.StartCoroutine(StopPersistentSourceAfterFade(category, source, fadeOutSeconds));
				_persistentFadeRoutines[category] = fadeRoutine;
				return;
			}

			source.Stop();
			_activePersistentCues.Remove(category);
			ResetSourceTransform(source);
		}

		private void StopLocalPersistentSource(int localKey, LocalPersistentPlayback playback, float fadeOutSeconds)
		{
			StopLocalPersistentFade(playback);
			StopLocalPersistentClipAdvance(playback);

			AudioSource source = playback.Source;
			if (_coroutineOwner != null && source != null && source.isPlaying && fadeOutSeconds > MinimumFadeDuration)
			{
				playback.FadeRoutine = _coroutineOwner.StartCoroutine(StopLocalPersistentSourceAfterFade(localKey, playback, fadeOutSeconds));
				return;
			}

			CompleteLocalPersistentStop(localKey, playback, true);
		}

		private void StopLocalPersistentSourceImmediately(int localKey, LocalPersistentPlayback playback, bool releaseInstance)
		{
			StopLocalPersistentFade(playback);
			StopLocalPersistentClipAdvance(playback);
			CompleteLocalPersistentStop(localKey, playback, releaseInstance);
		}

		private IEnumerator StopPersistentSourceAfterFade(AudioCategory category, AudioSource source, float fadeOutSeconds)
		{
			yield return FadeSourceVolume(source, source.volume, 0f, fadeOutSeconds);

			source.Stop();
			_activePersistentCues.Remove(category);
			ResetSourceTransform(source);
			_persistentFadeRoutines.Remove(category);
		}

		private IEnumerator StopLocalPersistentSourceAfterFade(int localKey, LocalPersistentPlayback playback, float fadeOutSeconds)
		{
			AudioSource source = playback.Source;
			int sourceVersion = playback.SourceVersion;
			float startVolume = source != null ? source.volume : 0f;
			float elapsedSeconds = 0f;

			while (elapsedSeconds < fadeOutSeconds && IsCurrentLocalPersistentSourceVersion(localKey, playback, sourceVersion))
			{
				elapsedSeconds += Time.unscaledDeltaTime;
				source.volume = Mathf.Lerp(startVolume, 0f, Mathf.Clamp01(elapsedSeconds / fadeOutSeconds));
				yield return null;
			}

			if (IsCurrentLocalPersistentSourceVersion(localKey, playback, sourceVersion))
			{
				CompleteLocalPersistentStop(localKey, playback, true);
			}
		}

		private void StartPersistentClipAdvance(
			AudioCategory category,
			AudioCue cue,
			AudioClip clip,
			AudioSource source,
			AudioPlaybackContext context,
			int sourceVersion,
			float pitch)
		{
			if (_coroutineOwner == null || !cue.ShouldAutoAdvanceClips)
			{
				return;
			}

			Coroutine advanceRoutine = _coroutineOwner.StartCoroutine(
				AdvancePersistentSourceAfterClip(category, cue, clip, source, context, sourceVersion, pitch));
			_persistentAdvanceRoutines[category] = advanceRoutine;
		}

		private void StartLocalPersistentClipAdvance(
			int localKey,
			LocalPersistentPlayback playback,
			AudioCue cue,
			AudioClip clip,
			AudioPlaybackContext context,
			int sourceVersion,
			float pitch)
		{
			if (_coroutineOwner == null || !cue.ShouldAutoAdvanceClips)
			{
				return;
			}

			playback.AdvanceRoutine = _coroutineOwner.StartCoroutine(
				AdvanceLocalPersistentSourceAfterClip(localKey, playback, cue, clip, context, sourceVersion, pitch));
		}

		private IEnumerator AdvancePersistentSourceAfterClip(
			AudioCategory category,
			AudioCue cue,
			AudioClip clip,
			AudioSource source,
			AudioPlaybackContext context,
			int sourceVersion,
			float pitch)
		{
			yield return WaitUnscaledSeconds(GetAdjustedClipDuration(clip, pitch));

			if (!IsCurrentPersistentSourceVersion(category, sourceVersion)
				|| !_activePersistentCues.TryGetValue(category, out AudioCue activeCue)
				|| activeCue != cue
				|| source == null)
			{
				yield break;
			}

			if (!cue.TryGetClip(out AudioClip nextClip))
			{
				yield break;
			}

			PlayPersistentSourceNow(category, cue, nextClip, source, context, GetEffectiveSourceVolume(cue));
		}

		private IEnumerator AdvanceLocalPersistentSourceAfterClip(
			int localKey,
			LocalPersistentPlayback playback,
			AudioCue cue,
			AudioClip clip,
			AudioPlaybackContext context,
			int sourceVersion,
			float pitch)
		{
			yield return WaitUnscaledSeconds(GetAdjustedClipDuration(clip, pitch));

			if (!IsCurrentLocalPersistentSourceVersion(localKey, playback, sourceVersion) || playback.Cue != cue)
			{
				yield break;
			}

			if (!cue.TryGetClip(out AudioClip nextClip))
			{
				yield break;
			}

			PlayLocalPersistentSourceNow(localKey, playback, cue, nextClip, context, GetEffectiveSourceVolume(cue));
		}

		private IEnumerator FadeSourceVolume(AudioSource source, float startVolume, float targetVolume, float duration)
		{
			float elapsedSeconds = 0f;

			while (elapsedSeconds < duration)
			{
				elapsedSeconds += Time.unscaledDeltaTime;
				source.volume = Mathf.Lerp(startVolume, targetVolume, Mathf.Clamp01(elapsedSeconds / duration));
				yield return null;
			}

			source.volume = targetVolume;
		}

		private IEnumerator FadeLocalPersistentSourceVolume(
			int localKey,
			LocalPersistentPlayback playback,
			int sourceVersion,
			float startVolume,
			float targetVolume,
			float duration)
		{
			float elapsedSeconds = 0f;

			while (elapsedSeconds < duration && IsCurrentLocalPersistentSourceVersion(localKey, playback, sourceVersion))
			{
				elapsedSeconds += Time.unscaledDeltaTime;
				playback.Source.volume = Mathf.Lerp(startVolume, targetVolume, Mathf.Clamp01(elapsedSeconds / duration));
				yield return null;
			}

			if (IsCurrentLocalPersistentSourceVersion(localKey, playback, sourceVersion))
			{
				playback.Source.volume = targetVolume;
				playback.FadeRoutine = null;
			}
		}

		private void ApplyPersistentVolume(AudioCategory category)
		{
			AudioSource source = GetPersistentSource(category);
			if (source == null)
			{
				return;
			}

			if (_activePersistentCues.TryGetValue(category, out AudioCue cue))
			{
				source.volume = GetEffectiveSourceVolume(cue);
				return;
			}

			source.volume = GetVolume(category);
		}

		private void ApplyLocalPersistentVolumes(AudioCategory category)
		{
			foreach (LocalPersistentPlayback playback in _localPersistentPlaybacks.Values)
			{
				if (playback == null || playback.Cue == null || playback.Source == null || playback.Cue.Category != category)
				{
					continue;
				}

				playback.Source.volume = GetEffectiveSourceVolume(playback.Cue);
			}
		}

		private void StopPersistentFade(AudioCategory category)
		{
			if (!_persistentFadeRoutines.TryGetValue(category, out Coroutine fadeRoutine))
			{
				return;
			}

			if (_coroutineOwner != null && fadeRoutine != null)
			{
				_coroutineOwner.StopCoroutine(fadeRoutine);
			}

			_persistentFadeRoutines.Remove(category);
		}

		private void StopPersistentClipAdvance(AudioCategory category)
		{
			if (!_persistentAdvanceRoutines.TryGetValue(category, out Coroutine advanceRoutine))
			{
				return;
			}

			if (_coroutineOwner != null && advanceRoutine != null)
			{
				_coroutineOwner.StopCoroutine(advanceRoutine);
			}

			_persistentAdvanceRoutines.Remove(category);
		}

		private void StopLocalPersistentFade(LocalPersistentPlayback playback)
		{
			if (playback == null || playback.FadeRoutine == null)
			{
				return;
			}

			if (_coroutineOwner != null)
			{
				_coroutineOwner.StopCoroutine(playback.FadeRoutine);
			}

			playback.FadeRoutine = null;
		}

		private void StopLocalPersistentClipAdvance(LocalPersistentPlayback playback)
		{
			if (playback == null || playback.AdvanceRoutine == null)
			{
				return;
			}

			if (_coroutineOwner != null)
			{
				_coroutineOwner.StopCoroutine(playback.AdvanceRoutine);
			}

			playback.AdvanceRoutine = null;
		}

		private void CompleteLocalPersistentStop(int localKey, LocalPersistentPlayback playback, bool releaseInstance)
		{
			if (!_localPersistentPlaybacks.TryGetValue(localKey, out LocalPersistentPlayback activePlayback) || activePlayback != playback)
			{
				return;
			}

			AudioCue cue = playback.Cue;
			AudioSource source = playback.Source;

			_localPersistentPlaybacks.Remove(localKey);

			if (source != null)
			{
				source.Stop();
				Object.Destroy(source.gameObject);
			}

			if (releaseInstance && cue != null)
			{
				ReleaseActiveInstance(cue);
			}
		}

		private AudioSource GetPersistentSource(AudioCategory category)
		{
			switch (category)
			{
				case AudioCategory.Music:
					return _musicSource;
				case AudioCategory.Ambience:
					return _ambienceSource ?? _musicSource;
				default:
					return null;
			}
		}

		private AudioSource GetLocalPersistentSourceTemplate(AudioCue cue)
		{
			if (cue == null)
			{
				return null;
			}

			switch (cue.Category)
			{
				case AudioCategory.Music:
					return _musicSource;
				case AudioCategory.Ambience:
					return _ambienceSource ?? _musicSource;
				case AudioCategory.UI:
					return _uiSourceTemplate ?? _sfxSourceTemplate ?? _musicSource;
				default:
					return _sfxSourceTemplate ?? _musicSource;
			}
		}

		private List<AudioSource> GetOneShotSources(AudioCategory category)
		{
			if (category == AudioCategory.UI && _uiOneShotSources.Count > 0)
			{
				return _uiOneShotSources;
			}

			return _oneShotSources;
		}

		private static void ApplyCueSpatialSettings(AudioSource source, AudioCue cue)
		{
			if (source == null || cue == null)
			{
				return;
			}

			source.spatialBlend = cue.SpatialBlend;
			source.rolloffMode = cue.RolloffMode;
			source.minDistance = cue.MinimumDistance;
			source.maxDistance = cue.MaximumDistance;
		}

		private static bool IsLocalPersistentPlayback(AudioCue cue, AudioPlaybackContext context)
		{
			return cue != null
				&& cue.PlaybackType != AudioPlaybackType.OneShot
				&& context.ContextObject != null
				&& (context.HasPosition || !IsPersistentCategory(cue.Category));
		}

		private static bool TryGetLocalPersistentKey(AudioPlaybackContext context, out int localKey)
		{
			localKey = 0;
			Object contextObject = context.ContextObject;

			if (contextObject == null)
			{
				return false;
			}

			localKey = contextObject.GetInstanceID();
			return true;
		}

		private static bool IsPersistentCategory(AudioCategory category)
		{
			return category == AudioCategory.Music || category == AudioCategory.Ambience;
		}

		private float GetEffectiveSourceVolume(AudioCue cue)
		{
			if (cue.Category == AudioCategory.Master)
			{
				return cue.Volume;
			}

			return cue.Volume * GetVolume(cue.Category);
		}

		private int GetNextOneShotSourceVersion(AudioSource source)
		{
			if (!_oneShotSourceVersions.TryGetValue(source, out int version))
			{
				version = 0;
			}

			version++;
			_oneShotSourceVersions[source] = version;
			return version;
		}

		private int GetNextPersistentSourceVersion(AudioCategory category)
		{
			if (!_persistentSourceVersions.TryGetValue(category, out int version))
			{
				version = 0;
			}

			version++;
			_persistentSourceVersions[category] = version;
			return version;
		}

		private bool IsCurrentOneShotSourceVersion(AudioSource source, int sourceVersion)
		{
			return source != null
				&& _oneShotSourceVersions.TryGetValue(source, out int currentVersion)
				&& currentVersion == sourceVersion;
		}

		private bool IsCurrentPersistentSourceVersion(AudioCategory category, int sourceVersion)
		{
			return _persistentSourceVersions.TryGetValue(category, out int currentVersion)
				&& currentVersion == sourceVersion;
		}

		private bool IsCurrentLocalPersistentSourceVersion(int localKey, LocalPersistentPlayback playback, int sourceVersion)
		{
			return playback != null
				&& playback.Source != null
				&& _localPersistentPlaybacks.TryGetValue(localKey, out LocalPersistentPlayback activePlayback)
				&& activePlayback == playback
				&& playback.SourceVersion == sourceVersion;
		}

		private bool IsCoolingDown(AudioCue cue)
		{
			if (cue.CooldownSeconds <= 0f)
			{
				return false;
			}

			if (!_lastPlayTimes.TryGetValue(cue, out float lastPlayTime))
			{
				return false;
			}

			return Time.time - lastPlayTime < cue.CooldownSeconds;
		}

		private int GetActiveInstances(AudioCue cue)
		{
			if (_activeInstances.TryGetValue(cue, out int activeCount))
			{
				return activeCount;
			}

			return 0;
		}

		private static AudioSource GetAvailableOneShotSource(List<AudioSource> oneShotSources)
		{
			for (int i = 0; i < oneShotSources.Count; i++)
			{
				AudioSource source = oneShotSources[i];
				if (source != null && !source.isPlaying)
				{
					return source;
				}
			}

			return null;
		}

		private IEnumerator ReleaseInstanceAfterPlayback(
			AudioCue cue,
			AudioSource source,
			int sourceVersion,
			AudioClip clip,
			float pitch,
			float targetVolume)
		{
			float duration = GetAdjustedClipDuration(clip, pitch);
			GetFadeDurations(cue, duration, out float fadeInSeconds, out float fadeOutSeconds);

			if (fadeInSeconds > MinimumFadeDuration)
			{
				yield return FadeOneShotSourceVolume(source, sourceVersion, 0f, targetVolume, fadeInSeconds);
			}

			float holdSeconds = Mathf.Max(0f, duration - fadeInSeconds - fadeOutSeconds);
			if (holdSeconds > 0f)
			{
				yield return WaitUnscaledSeconds(holdSeconds);
			}

			if (fadeOutSeconds > MinimumFadeDuration && IsCurrentOneShotSourceVersion(source, sourceVersion))
			{
				yield return FadeOneShotSourceVolume(source, sourceVersion, source.volume, 0f, fadeOutSeconds);
			}

			if (IsCurrentOneShotSourceVersion(source, sourceVersion))
			{
				source.Stop();
				source.clip = null;
				ResetSourceTransform(source);
			}

			ReleaseActiveInstance(cue);
		}

		private static float GetAdjustedClipDuration(AudioClip clip, float pitch)
		{
			float duration = clip.length;
			if (!Mathf.Approximately(pitch, 0f))
			{
				duration /= Mathf.Abs(pitch);
			}

			return Mathf.Max(0f, duration);
		}

		private static void GetFadeDurations(AudioCue cue, float duration, out float fadeInSeconds, out float fadeOutSeconds)
		{
			fadeInSeconds = cue.FadeInSeconds;
			fadeOutSeconds = cue.FadeOutSeconds;

			float totalFadeSeconds = fadeInSeconds + fadeOutSeconds;
			if (duration > 0f && totalFadeSeconds > duration)
			{
				float fadeScale = duration / totalFadeSeconds;
				fadeInSeconds *= fadeScale;
				fadeOutSeconds *= fadeScale;
			}

			if (fadeInSeconds <= MinimumFadeDuration)
			{
				fadeInSeconds = 0f;
			}

			if (fadeOutSeconds <= MinimumFadeDuration)
			{
				fadeOutSeconds = 0f;
			}
		}

		private IEnumerator FadeOneShotSourceVolume(AudioSource source, int sourceVersion, float startVolume, float targetVolume, float duration)
		{
			float elapsedSeconds = 0f;

			while (elapsedSeconds < duration && IsCurrentOneShotSourceVersion(source, sourceVersion))
			{
				elapsedSeconds += Time.unscaledDeltaTime;
				source.volume = Mathf.Lerp(startVolume, targetVolume, Mathf.Clamp01(elapsedSeconds / duration));
				yield return null;
			}

			if (IsCurrentOneShotSourceVersion(source, sourceVersion))
			{
				source.volume = targetVolume;
			}
		}

		private static IEnumerator WaitUnscaledSeconds(float duration)
		{
			float elapsedSeconds = 0f;

			while (elapsedSeconds < duration)
			{
				elapsedSeconds += Time.unscaledDeltaTime;
				yield return null;
			}
		}

		private void ReleaseActiveInstance(AudioCue cue)
		{
			int activeCount = GetActiveInstances(cue);
			if (activeCount <= 1)
			{
				_activeInstances.Remove(cue);
				return;
			}

			_activeInstances[cue] = activeCount - 1;
		}

		private sealed class LocalPersistentPlayback
		{
			public LocalPersistentPlayback(AudioCue cue, AudioSource source)
			{
				Cue = cue;
				Source = source;
			}

			public AudioCue Cue { get; set; }
			public AudioSource Source { get; }
			public Coroutine FadeRoutine { get; set; }
			public Coroutine AdvanceRoutine { get; set; }
			public int SourceVersion { get; set; }
		}
	}
}
