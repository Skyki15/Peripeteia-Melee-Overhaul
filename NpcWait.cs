using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Iskander has just reloaded his shotgun behind his cover (1.5.11, the user's wish, 2026-12-29): he keeps it in his hand. If she's coming
/// for him he aims at the place where she'll come out, and fires as soon as she shows herself; if she isn't, he puts it back at his
/// hip and comes out himself.
///
/// Whether she's coming, and where she'll come out, somebody else says every frame (Api.EnemyWaits: Enhanced Combat AI, which knows the
/// ways through the level). If nobody does, it goes back to his hip right away.
///
/// The rest of what he makes of her stays as it is with any shot of his (NpcAim): he doesn't fire into her guard, and if she comes round
/// the corner in a roll he fires right after it.
/// </summary>
internal static partial class NpcMelee
{
    private const float LurkLag = 0.06f;                          // his aim is where she was so long ago: he has been waiting for her
    private const float LurkReacts = 0.05f, LurkReactsMost = 0.1f; // seconds from seeing her to the trigger
    private const float LurkClose = 1.2f;                         // metres: nearer than that he needs the sword
    private const float LurkOff = 0.6f;                           // metres beside her: he has to turn to her first
    private const float LurkTurns = 0.5f;                         // seconds that he has to turn to her when she comes out somewhere else

    /// <summary>For other mods (Api.EnemyWaits).</summary>
    public static bool WaitsForHer(IntPtr enemy, Vector3 at)
    {
        if (!Plugin.Enabled.Value || !Men.TryGetValue(enemy, out var m) || m.Shot is not { Worn: true, Going: true } s || !(s.Load >= 0f || s.Lurks)) return false;
        s.WaitTill = Time.time + 0.25f;
        s.WaitAt = at;
        return true;
    }

    private static bool Asked(Man m, Shotgun s) => Time.time < s.WaitTill && ForHer(m);

    /// <summary>The barrels are shut and the gun is up.</summary>
    private static void BeginWait(Man m, Shotgun s)
    {
        s.Lurks = s.AtOnce = true;
        s.LurkAt = Time.time;
        s.Left = Math.Min(s.Loaded, UnityEngine.Random.value < BothBarrels ? 2 : 1);
        s.Fired = 0;
        s.Steady = 0f;
        s.Lost = LurkTurns;
        s.FireAt = -1f;
        s.Why = null;
        if (_shotLogs++ < ShotLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} keeps his shotgun up behind his cover, aimed at where she'll come out, {(s.WaitAt - m.Ec.transform.position).magnitude:F1} m away; she's {FarFrom(m):F1} m away.");
    }

    /// <summary>She hasn't come out yet, or it's no use any more. False: there she is (Judge).</summary>
    private static bool StillWaits(Man m, Shotgun s)
    {
        float now = Time.time;
        if (!s.Covered)
        {
            if (FarFrom(m) <= ShotMost) return false;
            PutAway(m, s, "she has come out too far away for it", true);
            return true;
        }
        s.FireAt = -1f;
        s.Steady = Math.Min(s.Steady, AimFirst);
        s.Lost = LurkTurns; // (so that she "has come out" as soon as he sees her)
        if (!Asked(m, s)) PutAway(m, s, $"she isn't coming, he has waited for {now - s.LurkAt:F1} s", false);
        else if (now - m.ShotAt < 0.3f && m.ShotAt > s.LurkAt && Hidden(m, s) <= 0f) PutAway(m, s, "she shoots at him, and he can't get her", true);
        return true;
    }

    /// <summary>His aim has got to her (she can come out somewhere else than he thought).</summary>
    private static bool OnHer(Man m, Shotgun s) => s.Fired > 0 || (s.At - ShotTarget(m)).sqrMagnitude < LurkOff * LurkOff;

    /// <summary>He's about to have it aimed, or has: even right next to him that's quicker than the sword. (Not if her guard is up.)</summary>
    private static bool AtTheReady(Man m, Shotgun s) =>
        s.Fired == 0 && (s.Lurks ? s.Covered || s.GuardAt < 0f || Time.time - s.GuardAt < SeesHerGuard : s.Load >= InAt && Asked(m, s));
}
