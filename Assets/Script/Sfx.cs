using System;
using System.Collections.Generic;
using UnityEngine;

// Presentation only. Picks with UnityEngine.Random, never with MatchRandom.
public static class Sfx
{
    static AudioSource speaker;
    static SoundBank bank;
    static readonly Dictionary<AudioClip,float> last = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Clear() { speaker = null; bank = null; last.Clear(); }

    static bool Ready()
    {
        if (!Application.isPlaying) return false;
        if (speaker) return bank;
        speaker = new GameObject("Sound").AddComponent<AudioSource>();
        speaker.playOnAwake = false;
        UnityEngine.Object.DontDestroyOnLoad(speaker.gameObject);
        bank = Resources.Load<SoundBank>("Sounds");
        return bank;
    }

    public static void Play(Cue cue)
    {
        if (!Ready()) return;
        var entry = Array.Find(bank.cues,c => c.cue == cue);
        if (entry == null || entry.clips.Length == 0) return;
        Play(entry.clips[UnityEngine.Random.Range(0,entry.clips.Length)],entry.volume);
    }

    // A returning player replays old turns at high speed, so those stay silent.
    public static void Play(AudioClip clip, float volume)
    {
        if (!clip || CrawlerRoom.CatchingUp || !Ready()) return;
        // An area attack starts the same sound for every target at once.
        if (last.TryGetValue(clip,out float at) && Time.unscaledTime - at < .06f) return;
        last[clip] = Time.unscaledTime;
        speaker.PlayOneShot(clip,volume * bank.volume);
    }
}
