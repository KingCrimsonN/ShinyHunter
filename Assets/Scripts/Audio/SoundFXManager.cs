using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Plays one-shot sound effects at a position. Sources are pooled copies of Sound Object: one is placed, played and
/// reused once its sound is over, instead of an AudioSource object being created and destroyed for every sound
/// (that was a spike on every capture-wheel press, footstep, UI click...).
///
/// Persistent, so the pool outlives scenes; a Single scene load stops what is still playing, as the old per-sound
/// objects were destroyed with their scene.
/// </summary>
public class SoundFXManager : MonoBehaviour
{
    // singleton instance
    public static SoundFXManager instance;

    [Tooltip("Audio Source prefab every pooled source is copied from (spatial blend, mixer group, etc.).")]
    [SerializeField] private AudioSource soundObject;
    [Tooltip("Sources made up front. More are added when this many play at once.")]
    [SerializeField, Min(0)] private int prewarmCount = 8;

    private class Voice
    {
        public AudioSource source;
        /// <summary>Game time (like the Destroy delay it replaces) after which a sound still playing is cut.</summary>
        public float stopAt;
        /// <summary>Frame it was last started on - a clip still loading may not report isPlaying yet.</summary>
        public int playedFrame = -1;
        public bool IsFree => !source.isPlaying && playedFrame != Time.frameCount;
    }

    private readonly List<Voice> voices = new List<Voice>();

    // Since it's a singleton, we have to check if there's already an object on the scene
    void Awake()
    {
        if (instance != null)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);

        if (soundObject == null) { Debug.LogWarning("SoundFXManager: no Sound Object assigned - sounds won't play.", this); return; }
        for (int i = 0; i < prewarmCount; i++) CreateVoice();
    }

    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    void Update()
    {
        // A "duration" shorter than the clip cuts it - the source must be stopped, not just marked free.
        float now = Time.time;
        foreach (var voice in voices)
            if (voice.stopAt <= now && voice.source.isPlaying) voice.source.Stop();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (instance != this || mode != LoadSceneMode.Single) return;
        foreach (var voice in voices)
        {
            voice.source.Stop();
        }
    }

    // Play a singular sound
    public void PlaySoundFX(AudioClip audioClip, Transform spawnTransform, float volume)
    {
        if (audioClip != null) Play(audioClip, spawnTransform, volume, audioClip.length);
    }

    public void PlaySoundFX(AudioClip audioClip, Transform spawnTransform, float volume, float duration)
    {
        if (audioClip != null) Play(audioClip, spawnTransform, volume, duration);
    }

    // Play a random sound from array
    public void PlayRandomSoundFX(AudioClip[] audioClips, Transform spawnTransform, float volume)
    {
        if (audioClips == null || audioClips.Length == 0) return;
        PlaySoundFX(audioClips[Random.Range(0, audioClips.Length)], spawnTransform, volume);
    }

    private void Play(AudioClip clip, Transform spawnTransform, float volume, float duration)
    {
        if (soundObject == null) return;
        var voice = FreeVoice();
        var source = voice.source;
        if (spawnTransform != null) source.transform.position = spawnTransform.position;
        source.clip = clip;
        source.volume = volume;
        source.Play();
        voice.stopAt = Time.time + duration;
        voice.playedFrame = Time.frameCount;
    }

    private Voice FreeVoice()
    {
        foreach (var voice in voices)
            if (voice.IsFree) return voice;
        return CreateVoice();
    }

    private Voice CreateVoice()
    {
        var source = Instantiate(soundObject, transform);
        source.playOnAwake = false;
        source.name = soundObject.name + " " + voices.Count;
        var voice = new Voice { source = source };
        voices.Add(voice);
        return voice;
    }
}
