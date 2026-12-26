using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;

public enum Instinct { Hunt, Toll, Ram, Plague, Kindle, Tribute, Web, Execute, Curse, Stagger, Mend }
public enum Reward { Heal, Study, Recruit, Bless }
public enum Boon { Health, Power, Crit, Accuracy, Speed, Protection }
[Serializable] public class Monster
{
    public string name;
    public Instinct instinct;
    public bool isBoss;
    [Tooltip("Additional headroom for tall sprites in world units before enemy scaling.")]
    [Min(0)] public float extraHeadroom;
    [TextArea(6, 24)] public string description;
    public Sprite idle, action;
    [Min(1)] public int health = 40, power = 9;
    [Header("Ranks")]
    [Tooltip("Ranks this enemy fights from. Anywhere else it spends its turn walking back. None = every rank.")]
    public SwapRanks stand;
    [Tooltip("Hero ranks its attacks reach. With nobody there it hits anyone for half damage. None = every rank.")]
    public SwapRanks reach;
    [Tooltip("Chance to change rank after an attack, in percent.")]
    [Range(0,100)] public int roam;
    [Header("Statuses")]
    [Tooltip("One of these goes on the hero that was hit.")]
    public StatusEffectData[] curses = Array.Empty<StatusEffectData>();
    [Range(0,100)] public int curseChance = 100;
    [Tooltip("When this enemy dies, every living teammate gets one of these.")]
    public StatusEffectData[] deathBuffs = Array.Empty<StatusEffectData>();
    [Header("Mend only")]
    [Tooltip("Own turns between two revivals.")]
    [Min(1)] public int reviveEvery = 4;
    [Min(0)] public int maxRevives = 2;
    [Tooltip("Optional. Replaces the common enemy attack sound.")]
    public AudioClip sound;
}
[Serializable] public class Blessing
{
    public string name;
    public Boon boon;
    [Tooltip("Percent of the current value for Health and Power, points for the others.")]
    [Min(1)] public int amount = 5;
    [Tooltip("Highest value a hero can reach this way. 0 = no limit. Not used by Health and Power.")]
    [Min(0)] public int limit;
}
[Serializable] public class Formation
{
    public string name;
    [Tooltip("Monster names from front to back, up to four.")]
    public string[] ranks;
}
[Serializable] public class Discovery
{
    public string name;
    [TextArea] public string story;
    public Reward reward;
    [Tooltip("Optional model to replace the procedural object. Pivot at ground level.")]
    public GameObject prop;
    public Color lightColor = Color.white;
    [Min(0)] public int weight;
    [Range(1,100)] public int healPercent;
}

[CreateAssetMenu(menuName="Combat/Endless Run")]
public class EndlessData : ScriptableObject
{
    public CharacterDatabase roster;
    [HideInInspector] public Texture2D backdrop; // Legacy data, now on the BattleBackdrop material.
    [Range(.15f,1)] public float spriteAmbient = .56f;
    [Tooltip("Lit material of the 3D event props and stand-ins. Unity's default one is pink in a build.")]
    public Material propMaterial;
    [HideInInspector] public float backdropBrightness = .42f;
    public Monster[] monsters;
    public Formation[] encounters, bosses;
    public Discovery[] events;
    [Tooltip("What a Bless event can give. It lasts for the rest of the run.")]
    public Blessing[] blessings = Array.Empty<Blessing>();
    [Header("Hero growth per level (0.05 = 5% of the level 1 value)")]
    [Min(0)] public float skillGrowth = .06f;
    [Min(0)] public float hpGrowth = .05f;
    [Header("Hero XP, given to every survivor of a won fight")]
    [Min(0)] public int winXP = 10;
    [Min(0)] public int bossXP = 25;
    [Tooltip("XP needed to go from level 1 to level 2.")]
    [Min(1)] public int firstLevelXP = 15;
    [Tooltip("Extra XP needed for each level after that.")]
    [Min(0)] public int extraXPPerLevel = 5;
    [Min(1)] public int maxLevel = 20;
    [Header("Enemy health and power gained per victory")]
    [Min(0)] public float enemyGrowth = .035f;
    [Range(0,100)] public int bossRecovery = 35;

    public int XPToNext(int level) => firstLevelXP + extraXPPerLevel * (level - 1);

    public bool Valid(Formation group) => group?.ranks != null && group.ranks.Length is > 0 and <= 4 &&
        group.ranks.All(id => monsters.Any(m => m.name == id));
}

public class Descent
{
    readonly System.Random rng;
    readonly Queue<Formation> normal = new(), bosses = new();
    public int Wins { get; private set; }
    public int Cycle { get; private set; } = 1;
    public int UntilEvent { get; private set; }
    public bool IsBoss => UntilEvent == -1;
    public Descent(System.Random random)
    {
        rng = random;
        UntilEvent = rng.Next(2,4);
    }
    public bool Victory()
    {
        Wins++;
        if (IsBoss)
        {
            Cycle++;
            UntilEvent = rng.Next(2,4);
        }
        else UntilEvent--;
        return UntilEvent == 0;
    }
    public Formation Draw(IEnumerable<Formation> groups)
    {
        var bag = IsBoss ? bosses : normal;
        if (bag.Count == 0)
            foreach (var group in groups.OrderBy(_ => rng.Next())) bag.Enqueue(group);
        return bag.Dequeue();
    }
    public Discovery Roll(IEnumerable<Discovery> events, bool vacancy, bool canStudy, bool canBless)
    {
        var pool = events.Where(e => e.weight > 0 && (vacancy || e.reward != Reward.Recruit)
            && (canStudy || e.reward != Reward.Study)
            && (canBless || e.reward != Reward.Bless)).ToArray();
        int roll = rng.Next(pool.Sum(e => e.weight));
        return pool.FirstOrDefault(e => (roll -= e.weight) < 0);
    }
}
