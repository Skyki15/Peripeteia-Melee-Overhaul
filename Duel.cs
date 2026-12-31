using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// What Iskander makes of what she does, blade against blade (1.5.8, the user's wish, 2026-12-28): a duel, not dice.
///
/// - Her guard is up: he doesn't begin another row of slashes into it. He waits (Enhanced Combat AI takes him round her
///   meanwhile), and if she still holds it he comes with a late slash: he winds up, stops for LateBy, and only then cuts, so a
///   parry at the usual moment comes too early. After a perfect parry of hers he may do that too. It's always late by the
///   same time, so she can learn it.
/// - Her swing is over and hasn't touched him: he strikes at once, even if she could still shoot (EnemyGuard.HoldsBack; until
///   2026-12-30 that kept him behind his guard, a metre in front of her gun).
/// - He has thrown her blow back, so she can't block for a moment (Stunned): he answers with a slash, always a quick one, never a late
///   one (the user's wish, 2026-12-30), or with his thrust (NpcBack), and a perfect parry of hers before that is forgotten.
/// - Cut after cut: he blocks more and more of them, and the fourth he throws back (a perfect block), until she leaves off for a
///   moment or parries him. He doesn't begin to strike into such a row, but as soon as it's over.
/// - She charges the Sabre's stab in front of him: he gets his guard ready. (That he always blocks it, and parries the
///   spin, is EnemyGuard's.)
///
/// He needs a moment to see each of these, and now and then he doesn't. Only against her, and only his own rows: one that has
/// begun goes on whatever she does (the user's rule: a parry stops nobody).
/// </summary>
internal static class Duel
{
    // Her guard.
    private const float SeesGuard = 0.25f;            // seconds until he has seen it
    private const float WaitLeast = 1f, WaitMost = 2.2f; // then he waits so long, and strikes late
    private const float GuardFar = 6f;                // metres
    public const float LateBy = 0.4f;                 // seconds: the late slash stands still so long before it cuts
    private const float LateAfterParry = 0.5f, Remembers = 8f; // so often he does it after a perfect parry of hers, for so many seconds

    // Her misses.
    private const float SeesMiss = 0.1f;              // seconds after the end of her swing
    private const float ChanceFor = 0.7f;             // seconds: then it's too late for it
    private const float ChanceFar = 4.5f;             // metres to her: farther away there's nothing to strike at
    public const float ChanceReach = 3.3f;            // ... and from here he begins that slash (he steps in with it)

    private const float Slips = 0.2f;                 // so often he doesn't see her guard, or her miss

    // Cut after cut.
    private const float Forgets = 1.5f;               // seconds without an attack of hers
    private const float Learns = 0.2f;                // the first one he blocks so much less often than EnemyBlockChance, from the third on so much more
    private const int Knows = 4;                      // from this one on he throws it back
    private const float RowGap = 0.75f;               // seconds from cut to cut: so long he waits whether another one comes

    // The Sabre's stab, while she charges it.
    private const float ChargeFar = 4.5f, ChargeSight = 40f; // metres; degrees she may look past him
    private const float SeesCharge = 0.05f, ChargeWait = 1f; // seconds until his guard comes up, and until he has waited long enough

    private static int _logs;

    /// <summary>Every frame, before he does anything.</summary>
    public static void Watch(NpcMelee.Man man)
    {
        float now = Time.time;
        if (!Plugin.Enabled.Value || !NpcMelee.FightsHer(man) || !NpcMelee.InFight(man))
        {
            man.GuardAt = man.ChargeAt = -1f;
            man.Judges = false;
            return;
        }
        var to = man.Ec.transform.position - Refs.Movement.transform.position;
        to.y = 0f;
        float far = to.magnitude, past = far < 0.01f ? 0f : Vector3.Angle(Special.ViewForward(Refs.Movement), to);

        // Her guard, as far as it would stop him.
        if (!Block.Blocking || far > GuardFar || past > Plugin.BlockAngle.Value) man.GuardAt = -1f;
        else if (man.GuardAt < 0f)
        {
            man.GuardAt = now;
            man.GuardSeen = UnityEngine.Random.value >= Slips;
            man.LateAt = now + SeesGuard + UnityEngine.Random.Range(WaitLeast, WaitMost);
        }

        // Her swing is over: has it met him?
        if (man.Judges && EnemyGuard.SwingOver())
        {
            if (man.OverAt < 0f) man.OverAt = now;
            if (man.Touched || Stunned.Now) man.Judges = false;
            else if (now - man.OverAt >= SeesMiss)
            {
                man.Judges = false;
                if ((man.Act is NpcMelee.Act.Stance or NpcMelee.Act.Guard || NpcMelee.Faking(man)) && far <= ChanceFar && !Block.Blocking && !NpcMelee.Shaken(man) && UnityEngine.Random.value >= Slips)
                {
                    man.ChanceTill = now + ChanceFor;
                    man.Until = Math.Min(man.Until, now);
                    Say(man, $"she has missed him, {far:F1} m away: he strikes at once");
                }
            }
        }

        // The stab: his guard is up when it comes, but he doesn't stand there for as long as she likes.
        if (!Attack.StabHeld || far > ChargeFar || past > ChargeSight) man.ChargeAt = -1f;
        else
        {
            if (man.ChargeAt < 0f) man.ChargeAt = now;
            float held = now - man.ChargeAt;
            if (held >= SeesCharge && held < SeesCharge + ChargeWait && EnemyGuard.Ready(man))
            {
                man.Until = Math.Max(man.Until, now + 0.1f);
                man.ForShots = false;
            }
        }
    }

    /// <summary>Her guard is up and he has seen it: he doesn't begin to strike now. (But he plays on: with a gun in the other hand she may hold it for ever.)</summary>
    public static bool AtHerGuard(NpcMelee.Man man) =>
        man.GuardAt >= 0f && man.GuardSeen && Time.time >= man.GuardAt + SeesGuard && Time.time < man.LateAt && !HasChance(man) && !NpcMelee.Plays(man);

    /// <summary>She's in the middle of a row of cuts: he doesn't begin to strike into it, that would only open him to the next one.</summary>
    public static bool InHerRow(NpcMelee.Man man) => man.Cuts >= 2 && Time.time - man.CutsAt < RowGap && !HasChance(man);

    /// <summary>She has just swung past him, or fallen for a feint of his.</summary>
    public static bool HasChance(NpcMelee.Man man) => Time.time < man.ChanceTill;

    /// <summary>He begins a row of slashes: how long the first one stands still before it cuts, and whether it's one that has to be quick.</summary>
    public static float Begins(NpcMelee.Man man, out bool quick)
    {
        float now = Time.time;
        quick = HasChance(man) || (Stunned.Now && NpcMelee.FightsHer(man));
        man.ChanceTill = -10f;
        bool guard = man.GuardAt >= 0f && man.GuardSeen && now >= man.LateAt;
        if (guard || (man.GuardAt >= 0f && !man.GuardSeen))
        {
            man.GuardSeen = true; // (he strikes into it now, so by the next time he knows)
            man.LateAt = now + 1.5f + UnityEngine.Random.Range(WaitLeast, WaitMost);
        }
        if (quick || !(guard || (now - man.ParriedAt < Remembers && UnityEngine.Random.value < LateAfterParry))) return 0f;
        Say(man, guard ? "she holds her guard: a late slash" : "she has parried him: a late slash");
        return LateBy;
    }

    /// <summary>An attack of hers comes: how likely he blocks it.</summary>
    public static float BlockChance(NpcMelee.Man man, bool next)
    {
        float now = Time.time, usual = Plugin.EnemyBlockChance.Value;
        if (!next)
        {
            man.Cuts = now - man.CutsAt < Forgets ? man.Cuts + 1 : 1;
            man.CutsAt = now;
        }
        return usual <= 0f ? 0f : Mathf.Clamp01(usual + Learns * (Math.Clamp(man.Cuts, 1, 3) - 2) + (usual >= 1f ? Learns : 0f));
    }

    /// <summary>She has cut on and on, so he knows when the next one comes: he throws it back, if he can block at all.</summary>
    public static bool KnowsHer(NpcMelee.Man man) => man.Cuts >= Knows && Plugin.EnemyBlockChance.Value > 0f && Plugin.EnemyPerfectChance.Value > 0f;

    /// <summary>He has thrown a blow of hers back: she's stunned, and it all begins again.</summary>
    public static void ThrownBack(NpcMelee.Man man)
    {
        man.Cuts = 0;
        man.CutsAt = man.ParriedAt = -10f;
    }

    /// <summary>She has met his slash with a perfect parry.</summary>
    public static void Parried(NpcMelee.Man man)
    {
        man.ParriedAt = Time.time;
        man.Cuts = 0;
        man.CutsAt = -10f;
    }

    private static void Say(NpcMelee.Man man, string what)
    {
        if (_logs++ < 40) Plugin.L.LogInfo($"{man.Ec.gameObject.name}: {what} ({NpcMelee.Doing(man)}).");
    }
}
