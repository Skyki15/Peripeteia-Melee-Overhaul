using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// What a blade (any melee weapon, held, thrown or swung by somebody else) does to an NPC. The user's rule, 2026-12-30: always the weapon's
/// own damage, wherever it hits; twice that only if he hasn't detected her AND she hits him from behind. Nothing else.
///
/// The game (HitBox.dodmg, HealthScript.TakeDMG) kills whoever is hit in the head at once, and so it does when an arm or a leg has taken
/// more than it can; from behind it multiplies by the weapon's own bonus (5, the Bayonet 30), detected or not. All of that is gone. The
/// hit that uses up his health is the game's own again, so his head or his arm may still come off with it.
///
/// Bullets are Enhanced Combat AI's business (BulletDamage there has the same idea of "detected"), and with Iskander Headshots'.
/// </summary>
internal static class MeleeDamage
{
    public const int Ambush = 2;
    /// <summary>Degrees to either side of right behind him: as wide as in the game's own test.</summary>
    private const float Behind = 60f;
    /// <summary>So many seconds after he last knew of her, or was cut by her, he still counts as having detected her.</summary>
    public const float Remembers = 5f;

    private sealed class Mind
    {
        public float KnewAt = -99f;
        public int Frame = -1, Times = 1;
    }

    private static readonly Dictionary<int, Mind> Minds = new(); // by instance id: something new can get the address of something gone
    private static bool _own;       // a blow of this mod's own is landing (Deal)
    private static Vector3? _from;  // where it came from, if not from where she is now
    private static int _logs;

    /// <summary>A blow of this mod's own (the dash cut, the spin, the hook, an enemy's slash). What it did, with the bonus.</summary>
    /// <param name="from">where she struck from, if she has moved on since (the dash cut goes through people)</param>
    public static int Deal(HitBox part, HealthScript hs, int damage, Transform dealer, Vector3? at = null, Vector3? from = null)
    {
        _own = true;
        _from = from;
        try
        {
            int times = Bonus(hs, dealer);
            if (!Util.Alive(part)) hs.TakeDMG(false, damage * times, dealer, false, false);
            else if (at is { } point) part.dodmg(damage, dealer, false, false, point, false, true);
            else part.dodmg(damage, dealer, false, false, false, true);
            return damage * times;
        }
        finally
        {
            _own = false;
            _from = null;
        }
    }

    /// <summary>HitBox.dodmg prefix. False: it isn't a blade that hits him.</summary>
    /// <param name="extra">the weapon does more damage to limbs</param>
    /// <param name="stuns">it only knocks out</param>
    /// <param name="noHead">the game is to treat it like a hit to the body</param>
    public static bool Hit(HitBox part, ref int damage, Transform dealer, bool extra, bool stuns, ref bool noHead)
    {
        if (!Plugin.Enabled.Value || !Util.Alive(part)) return false;
        var hs = part.HPScript;
        if (!Util.Alive(hs) || hs.isPlayer || !Util.Alive(hs.enemyC)) return false;
        if (!_own && !Patches.BladeOn(hs.enemyC) && !BladeBlock.Held(dealer)) return false;
        if (hs.dead || damage <= 0) return true;

        int own = damage;
        damage *= Bonus(hs, dealer);
        int left = stuns ? hs.Conciousness : hs.HP;
        Tell(hs, own, damage, left, stuns, dealer);
        if (left <= damage) return true; // that's the end of him anyway

        noHead = true;
        int limb = extra ? damage * Headshots.LimbTimes : damage;
        if (part.HP <= limb) part.HP = limb + 1;
        return true;
    }

    /// <summary>HealthScript.TakeDelayedDMG prefix: the Electric Prod's way, past the hit box.</summary>
    public static void Delayed(HealthScript hs, ref bool head, ref int damage, Transform dealer, bool stuns)
    {
        if (!Plugin.Enabled.Value || damage <= 0 || !Util.Alive(hs) || hs.isPlayer || hs.dead || !Util.Alive(hs.enemyC) || !Patches.BladeOn(hs.enemyC)) return;
        int own = damage;
        head = false;
        damage *= Bonus(hs, dealer);
        Tell(hs, own, damage, stuns ? hs.Conciousness : hs.HP, stuns, dealer);
    }

    /// <summary>2 for a blow of hers from behind on someone who hasn't detected her, else 1.</summary>
    private static int Bonus(HealthScript hs, Transform dealer)
    {
        var ec = hs.enemyC;
        if (!Plugin.Enabled.Value || !Util.Alive(ec) || hs.dead || !Hers(dealer)) return 1;
        var mind = Of(ec);
        int frame = Time.frameCount;
        if (mind.Frame == frame) return mind.Times; // (the same blow, asked again)
        float now = Time.time;
        bool unseen = Hostile(ec) && !Knows(ec) && now - mind.KnewAt > Remembers;
        mind.Frame = frame;
        mind.Times = unseen && FromBehind(ec.transform) ? Ambush : 1;
        mind.KnewAt = now; // he does now
        return mind.Times;
    }

    private static Mind Of(EnemyController ec)
    {
        int id = ec.GetInstanceID();
        if (Minds.TryGetValue(id, out var mind)) return mind;
        if (Minds.Count > 500) Minds.Clear();
        return Minds[id] = new Mind();
    }

    /// <summary>EnemyController.Update postfix: does he know of her right now?</summary>
    public static void After(EnemyController ec)
    {
        if (Knows(ec)) Of(ec).KnewAt = Time.time;
    }

    /// <summary>He's fighting her, or about to: from a suspicion of 0.6 on he's sure of her. Not while he fights someone else.</summary>
    private static bool Knows(EnemyController ec)
    {
        if (ec.suspicionLevel < 0.6f && ec.status is not (EnemyController.AIStatus.attacking or EnemyController.AIStatus.sniping)) return false;
        var target = ec.currentTarget;
        return !Util.Alive(target) || Hers(target) || NpcMelee.Whom(target) is not { dead: false };
    }

    /// <summary>The game's own test (AIController.checkCone): people who aren't after her have nothing to detect.</summary>
    private static bool Hostile(EnemyController ec)
    {
        if (!ec.friendly || ec.squadHatesPlayer) return true;
        var zones = ec.hostileZones;
        return zones is not null && zones.Count > 0;
    }

    private static bool Hers(Transform t)
    {
        if (!Util.Alive(t) || !Util.Alive(Refs.Movement)) return false;
        var her = Refs.Movement.transform;
        return t.Pointer == her.Pointer || Util.IsUnder(t, her) || Util.IsUnder(her, t);
    }

    /// <summary>She's behind him, within 60 degrees to either side. (The game compares where the two look; a spin or a hook looks anywhere.)</summary>
    private static bool FromBehind(Transform him)
    {
        var her = Refs.Movement.transform;
        var to = (_from ?? her.position) - him.position;
        var ahead = him.forward;
        to.y = ahead.y = 0f;
        if (to.sqrMagnitude < 0.01f) // right on top of him
        {
            to = -her.forward;
            to.y = 0f;
        }
        return Vector3.Angle(-ahead, to) < Behind;
    }

    private static void Tell(HealthScript hs, int own, int damage, int left, bool stuns, Transform dealer)
    {
        if (_logs >= 100) return;
        _logs++;
        bool hers = Hers(dealer);
        string why = !hers ? "someone else's blade" : damage > own ? "from behind, he hadn't detected her" : "hers";
        Plugin.L.LogInfo($"[melee damage] {hs.gameObject.name}: {own} x{(own > 0 ? damage / own : 1)} = {damage} ({why}), " +
                         $"{(stuns ? "consciousness" : "health")} {left} -> {Math.Max(0, left - damage)}{(_logs == 100 ? " (no more of these lines)" : "")}.");
    }
}
