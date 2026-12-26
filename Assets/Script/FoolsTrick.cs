using UnityEngine;

public enum TrickEvent { Nothing, SnakeEyes, ChaosJackpot, LuckySeven, DoubleTrouble }

[System.Serializable]
public class FoolsTrickRules
{
    [Header("Chaos Jackpot (222, 333, 444): everyone gets both")]
    [Tooltip("Its kind and effect are used. Strength and length come from the fields below, so the shared asset stays as it is.")]
    public StatusEffectData vulnerable;
    [Tooltip("Also used by Lucky Seven.")]
    public StatusEffectData damageBuff;
    [Tooltip("Damage taken. 1.5 is +50%.")]
    [Min(1)] public float chaosVulnerableMultiplier = 1.5f;
    [Tooltip("Damage dealt. 1.5 is +50%.")]
    [Min(1)] public float chaosDamageMultiplier = 1.5f;
    [Tooltip("Upcoming turns of each affected unit. For the roller, the turn of the roll comes on top.")]
    [Min(1)] public int chaosTurns = 3;

    [Header("Lucky Seven (total 7): the user")]
    [Min(1)] public float jackpotMultiplier = 2f;
    [Tooltip("Upcoming turns of the user, on top of the turn of the roll.")]
    [Min(1)] public int jackpotTurns = 2;

    [Header("Double Trouble (one pair)")]
    [Tooltip("Seconds between the chosen skill and its repeat.")]
    [Min(0)] public float secondDelay = .3f;
    [Tooltip("Colour of the second, spectral copy. Alpha is how strongly it covers the original colours.")]
    public Color spectralTint = new(.62f, .3f, 1, .8f);

    [Header("Animation (visual only)")]
    public DiceRollData dice;
    [Tooltip("Execute plays in the middle of the battlefield, Impact on each unit the event reached. Cast Time is the wait before the effects apply, Travel Time the wait after.")]
    public SkillVFXData snakeEyesVfx;
    public SkillVFXData chaosVfx, luckySevenVfx, doubleTroubleVfx, nothingVfx;

    public SkillVFXData Vfx(TrickEvent result) => result switch
    {
        TrickEvent.SnakeEyes => snakeEyesVfx,
        TrickEvent.ChaosJackpot => chaosVfx,
        TrickEvent.LuckySeven => luckySevenVfx,
        TrickEvent.DoubleTrouble => doubleTroubleVfx,
        _ => nothingVfx
    };

    public string Summary() =>
        "\n111: everyone spins Fate Roulette" +
        $"\n222, 333, 444: everyone takes x{chaosVulnerableMultiplier:0.##} and deals x{chaosDamageMultiplier:0.##} damage ({chaosTurns}T)" +
        $"\nTotal 7: deal x{jackpotMultiplier:0.##} damage ({jackpotTurns}T, plus this one)" +
        "\nOne pair: a single target skill used this turn repeats on another random target on that side" +
        "\nAnything else: nothing. Luck never changes these dice.";
}

// Dice rules only. No visuals and no combat state.
public static class FoolsTrick
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Battle console: the next roll. The draws still happen.
    public static int[] Forced;
#endif

    // Straight from MatchRandom, never through Luck, so no RNG modifier can reach these dice.
    public static int[] Roll()
    {
        var dice = new int[3];
        for (int i = 0; i < 3; i++) dice[i] = MatchRandom.Range(1, 5);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Forced != null) dice = Forced;
        Forced = null;
#endif
        return dice;
    }

    // First match wins, in this order.
    public static TrickEvent Resolve(int a, int b, int c)
    {
        if (a == 1 && b == 1 && c == 1) return TrickEvent.SnakeEyes;
        if (a == b && b == c) return TrickEvent.ChaosJackpot;
        if (a + b + c == 7) return TrickEvent.LuckySeven;
        if (a == b || b == c || a == c) return TrickEvent.DoubleTrouble;
        return TrickEvent.Nothing;
    }

    public static string Name(TrickEvent result) => result switch
    {
        TrickEvent.SnakeEyes => "Snake Eyes of Fate",
        TrickEvent.ChaosJackpot => "Chaos Jackpot",
        TrickEvent.LuckySeven => "Lucky Seven",
        TrickEvent.DoubleTrouble => "Double Trouble",
        _ => "Nothing happens"
    };
}
