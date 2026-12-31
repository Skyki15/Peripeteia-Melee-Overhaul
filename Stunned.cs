using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// An enemy swordsman blocks her blow perfectly (EnemyGuard): it bounces off (Combo.Bounced), and for a moment she can
/// neither attack nor block nor shoot the pistol in her left hand, while he strikes back at once (1.5.8, the user's wish,
/// 2026-12-26). She can still walk, jump and dodge. It never happens the other way round: her perfect parries don't stun
/// anybody (the user's rule). In game time, as his slashes are.
///
/// Not for the hook thrown on its cord (HookCord): that bounces off far away from her hands.
/// </summary>
internal static class Stunned
{
    private static float _at = -100f;
    private static int _logs;

    /// <summary>Seconds since her last blow bounced off (game time).</summary>
    public static float Since => Time.time - _at;

    /// <summary>She can't attack or block just now.</summary>
    public static bool Now => Since < Plugin.StunTime.Value;

    /// <summary>His guard has just stopped her blow perfectly.</summary>
    /// <param name="with">for the log, if it isn't one of the mod's own moves</param>
    public static void By(HealthScript hs, string with = null)
    {
        if (Now) return; // (one blow can touch him many times)
        _at = Time.time;
        string what = with ?? Special.Now switch
        {
            Special.Kind.Dash => "dash cut", Special.Kind.Spin => "spin cut", _ => Combo.GameStab ? "stab" : "cut",
        };
        Combo.Bounced();
        Special.Stop("bounced off his guard");
        Plunge.Reset();
        // The game's own strike is over: its blade hurts nobody any more, and the game ends it at its next step.
        var s = Refs.Shooter;
        if (Util.Alive(s) && s.isSwinging && Block.DrawnSabre() is { } sabre) sabre.NotSharp();
        var man = NpcMelee.Find(hs);
        if (man is not null) NpcMelee.StrikeBack(man);
        if (_logs++ < 15)
            Plugin.L.LogInfo($"Her {what} bounces off {hs.gameObject.name}'s guard: no attack or block for {Plugin.StunTime.Value:0.0} s.");
    }

    public static void Reset() => _at = -100f;
}
