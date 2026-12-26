using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Kills that give her energy back (1.5.8, the user's wishes): an enemy killed by the bullet of a perfect parry
/// (2026-12-25, Parry.Reflect) or by the Sword of Stalingrad (2026-12-26: its slashes and the jump attack, which are the
/// game's own melee hit, and its spin, Special.Cut).
///
/// Watch, then the game does the damage, telling who is hurt (Strikes, from the damage hooks), then Stop and Pay: the
/// game marks someone dead inside the hit itself, so whoever the blow killed is dead by then.
/// </summary>
internal static class KillEnergy
{
    /// <summary>Someone the blow hit: noted just before it hurts him, paid for if it has killed him.</summary>
    private struct Struck
    {
        public HealthScript Who;
        public bool Head;  // where it hit him first
        public bool Enemy; // an enemy, and alive until now
    }

    private static readonly List<Struck> Hits = new();
    private static Transform _shooter; // who fired the bullet, if it's one

    /// <summary>A blow that counts is landing (inside the game's shotData, melee hit or limb damage).</summary>
    public static bool Watching { get; private set; }

    public static void Watch(Transform shooter = null)
    {
        Hits.Clear();
        _shooter = shooter;
        Watching = true;
    }

    public static void Stop() => Watching = false;

    // ------------------------------------------------------------------ the Sword of Stalingrad

    private static bool _sword;

    /// <summary>Before the game's melee hit: hers, with the sword of Stalingrad?</summary>
    public static void SwordHits(meleeWeapon m)
    {
        _sword = false;
        if (!Plugin.Enabled.Value) return;
        var drawn = Block.DrawnSabre();
        if (drawn is null || drawn.Pointer != m.Pointer || !Block.IsSlashOnly(drawn)) return;
        _sword = true;
        Watch();
    }

    /// <summary>After it.</summary>
    public static void SwordDone()
    {
        if (!_sword) return;
        _sword = false;
        Stop();
        PaySword();
    }

    public static void PaySword() => Pay("Sword of Stalingrad", Plugin.StalingradKill.Value, Plugin.StalingradKill.Value);

    // ------------------------------------------------------------------ who was hit, and the pay

    /// <summary>
    /// The blow is about to hurt <paramref name="hs"/> (Patches.HitBoxPrefix; Patches.DamagePrefix for those
    /// without hit boxes). <paramref name="head"/> is the hit box's own mark, not the headshot flag of HealthScript.TakeDMG:
    /// the game sets that one for an arm or a leg that is shot off too.
    /// </summary>
    public static void Strikes(HealthScript hs, bool head)
    {
        if (!Watching || !Util.Alive(hs)) return;
        foreach (var h in Hits)
            if (h.Who.Pointer == hs.Pointer) return;
        Hits.Add(new Struck { Who = hs, Head = head, Enemy = !hs.dead && IsEnemy(hs) });
    }

    /// <summary>
    /// Whoever fired at her, and everyone who attacks her on sight: the game's own test (AIController.checkCone). People
    /// she can talk to are friendly until they turn on her. Cameras and crates have health too, but aren't anybody.
    /// </summary>
    private static bool IsEnemy(HealthScript hs)
    {
        if (hs.isPlayer) return false;
        var ec = hs.enemyC;
        if (!Util.Alive(ec)) return hs.enemy;
        if (!ec.friendly || ec.squadHatesPlayer) return true;
        if (Util.Alive(_shooter) && ec.transform.Pointer == _shooter.Pointer) return true;
        var zones = ec.hostileZones;
        return zones is not null && zones.Count > 0;
    }

    /// <summary>Whoever the blow killed is dead by now: <paramref name="body"/> or <paramref name="head"/> percent of the full bar each.</summary>
    public static void Pay(string what, float body, float head)
    {
        foreach (var h in Hits)
        {
            if (!h.Enemy || !Util.Alive(h.Who) || !h.Who.dead) continue;
            float percent = h.Head ? head : body;
            var augs = Refs.Augs;
            if (percent <= 0f || !Util.Alive(augs)) continue;
            float before = augs.EnergyAmount;
            // The game's own way, as with its batteries: never more than the full bar, and the bar shows it at once.
            augs.ChangeEnergyAmount(augs.MaxEnergyAmount * percent / 100f);
            Plugin.L.LogInfo($"{what} kill ({(h.Head ? "head" : "body")}): {percent:0.#}% energy back, " +
                             $"{before:0.#} -> {augs.EnergyAmount:0.#} of {augs.MaxEnergyAmount:0.#}.");
        }
        Hits.Clear();
    }
}
