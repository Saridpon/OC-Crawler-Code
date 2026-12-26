using System;
using UnityEngine;

// Add new cues at the end. Resources/Sounds stores the number.
public enum Cue
{
    TurnAlert, TurnWarning, Tick, Skip, Hit, Critical, Heal, Miss, Death, Buff, Debuff, Stun, Move,
    Victory, Defeat, Click, Grab, Drop, Ready, PlayerJoined, PlayerLeft, Event, Vote, Blessing, Revive,
    Walk, EnemyAttack, LastStand, LevelUp
}

[Serializable]
public class CueSound
{
    [HideInInspector] public string name;
    public Cue cue;
    [Tooltip("One of these is picked each time.")]
    public AudioClip[] clips;
    [Range(0,1)] public float volume = 1;
}

// Every sound that does not belong to one skill. Skill sounds live in their Skill VFX Data.
[CreateAssetMenu(fileName = "Sounds", menuName = "Combat/Sound Bank")]
public class SoundBank : ScriptableObject
{
    [Range(0,1)] public float volume = 1;
    public CueSound[] cues = Array.Empty<CueSound>();

    void OnValidate()
    {
        foreach (var entry in cues) entry.name = entry.cue.ToString();
    }
}
