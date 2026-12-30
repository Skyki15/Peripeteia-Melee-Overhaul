using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// How a blow shakes Iskander (1.5.8). The game has everyone flinch who gets hurt, for damage / 30 seconds, 0.2 to 1.5
/// (EnemyController.tookDamage), and he can't block meanwhile. A cut of hers comes every 0.45 to 0.6 s, so the first one that got
/// through opened the way for the next two, and even one he had blocked for the one after it: she only had to cut on and on
/// (a test of 2026-12-28: 16 of 30 cuts met him flinching).
///
/// So ordinary blows of any blade don't shake him at all; he cries out and fights on, and so he does with the turns of the spin.
/// Her special attacks do shake him, if they get through: the hook on its cord, the knife's stab, and, not as long, the dash cut,
/// the jump attack and the Sabre's stab (the user, 2026-12-30: no stun from the spin, 1 s from the first two, 0.5 s from the stab). Then he's stunned: his slash breaks
/// off, and he neither strikes nor blocks; what she begins meanwhile doesn't stun him again, or she could go on like that for ever.
/// From explosions, fire and the like he flinches as in the game.
/// </summary>
internal static class Stagger
{
    public const float StunFor = 1.5f; // seconds: as long as the game's longest flinch
    public const float DashStunFor = 1f, StabStunFor = 0.5f, JumpStunFor = 1f; // the dash cut, the Sabre's stab, her jump attack
    private static int _logs;

    public enum Blow { Other, None, Light, Special }

    /// <summary>What he was doing when it hit him.</summary>
    public struct Was
    {
        public Blow Blow;
        public EnemyController.AIStatus Status;
        public float Hurt, Reaction;
        public bool Reacted;
    }

    /// <summary>EnemyController.tookDamage prefix.</summary>
    public static void Before(EnemyController ec, out Was was)
    {
        was = default;
        if (!Plugin.Enabled.Value) return;
        var man = NpcMelee.Known(ec);
        if (man is null) return;
        was.Blow = Patches.OnGuard ? Blow.None : man.CutFrame == Time.frameCount ? man.CutStuns > 0f ? Blow.Special : Blow.Light : Patches.InMelee ? Blow.Light : Blow.Other;
        was.Status = ec.status;
        was.Hurt = ec.HurtTimer;
        was.Reaction = ec.reactionTimer;
        was.Reacted = ec.playedReaction;
        if (was.Hurt > 0f || was.Blow is Blow.Other or Blow.Special) return;
        // On his guard, or he has only just cried out: the game leaves him alone while this timer runs.
        if (was.Blow == Blow.None || (was.Status == EnemyController.AIStatus.attacking && Time.time < man.CriesTill)) ec.HurtTimer = 0.001f;
    }

    /// <summary>EnemyController.tookDamage postfix.</summary>
    public static void After(EnemyController ec, in Was was)
    {
        if (was.Blow == Blow.Other || NpcMelee.Known(ec) is not { } man) return;
        if (was.Blow == Blow.Special)
        {
            if (Time.time < man.StunTill || ec.status != EnemyController.AIStatus.flinching) return; // (it isn't begun again)
            ec.HurtTimer = man.CutStuns;
            NpcMelee.Stun(man, man.CutStuns);
            if (_logs++ < 20) Plugin.L.LogInfo($"{ec.gameObject.name}: a special attack of hers stuns him for {man.CutStuns:0.0} s.");
            return;
        }
        if (was.Hurt > 0f) return; // he was flinching already, from something else: that goes on
        float flinch = ec.HurtTimer;
        ec.HurtTimer = 0f;
        // Somebody who wasn't in a fight yet: the game takes it from here as at the end of a flinch, and he turns on whoever it was.
        if (was.Status != EnemyController.AIStatus.attacking || ec.status != EnemyController.AIStatus.flinching) return;
        man.CriesTill = Time.time + flinch;
        ec.status = was.Status;
        ec.reactionTimer = was.Reaction;
        ec.playedReaction = was.Reacted;
    }
}
