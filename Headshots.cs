using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Iskander doesn't die of a single bullet to the head (the user's wish, 2026-12-30: one shell from a metre away ended the fight with
/// 720 of his 900 health left). The game (HitBox.dodmg, HealthScript.TakeDMG) kills whoever is hit in the head at once, however much
/// health he has; and so it does when an arm or a leg has taken more than it can and comes off.
///
/// With him a hit to the head counts double instead, and his limbs hold as long as he lives. The hit that uses up his health is the
/// game's own again, so his head or his arm may still come off with it. (Blades never count more there: MeleeDamage. With Enhanced
/// Combat AI its BulletDamage comes first, for everyone.)
/// </summary>
internal static class Headshots
{
    public const int Times = 2;
    public const int LimbTimes = 5; // the game counts so much more against the limb itself with guns made for that (Shoot.ExtraLimbDmg)
    private static int _logs, _frame = -1;

    /// <summary>HitBox.dodmg prefix, once it's clear whether his guard takes part of it.</summary>
    /// <param name="extra">the gun does more damage to limbs</param>
    /// <param name="stuns">it only knocks out (rubber bullets and the like)</param>
    /// <param name="noHead">the game is to treat it like a hit to the body</param>
    public static void Soften(HitBox part, ref int damage, bool extra, bool stuns, ref bool noHead)
    {
        if (!Plugin.Enabled.Value || damage <= 0 || !Util.Alive(part)) return;
        var hs = part.HPScript;
        if (!Util.Alive(hs) || hs.isPlayer || hs.dead || !Util.Alive(hs.enemyC)) return;
        if ((NpcMelee.Find(hs) ?? NpcMelee.Known(hs.enemyC)) is null) return;
        bool head = part.head && !noHead;
        if (head) damage *= Times;
        int left = stuns ? hs.Conciousness : hs.HP;
        if (left <= damage) return; // that's the end of him anyway
        if (head)
        {
            noHead = true;
            if (_frame != Time.frameCount && _logs++ < 20) // (once for all the pellets of a shot)
                Plugin.L.LogInfo($"{hs.gameObject.name}: a hit to the head, {damage} damage instead of death (health {left}).");
            _frame = Time.frameCount;
        }
        int limb = extra ? damage * LimbTimes : damage;
        if (part.HP <= limb) part.HP = limb + 1;
    }
}
