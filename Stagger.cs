using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// How her blows shake her enemies (1.5.8: Iskander; 1.5.13: everyone). The game has everyone flinch who gets hurt, for damage / 30 seconds, 0.2 to 1.5
/// (EnemyController.tookDamage), and he can't block meanwhile. A cut of hers comes every 0.45 to 0.6 s, so the first one that got
/// through opened the way for the next two, and even one he had blocked for the one after it: she only had to cut on and on
/// (a test of 2026-12-28: 16 of 30 cuts met him flinching).
///
/// So ordinary blows of any blade, but for the slashes of the Sword of Stalingrad (HeavyStunFor), don't shake him at all; he cries out and fights on, and so he does with the turns of the spin.
/// Her special attacks do shake him, if they get through: the hook on its cord, and, not as long, the dash cut, the jump attack, the
/// Sabre's stab and the Bayonet's (the user, 2026-12-30: no stun from the spin, 1 s from the first two, 0.5 s and 0.2 s from the stabs). Then he's stunned: his slash breaks
/// off, and he neither strikes nor blocks; what she begins meanwhile doesn't stun him again, or she could go on like that for ever.
/// From explosions, fire and the like he flinches as in the game.
///
/// Everybody else the same way (the user's wish, 2026-12-30): what she does with any blade or club in her hand doesn't shake them, but her
/// special attacks stun them for as long as him, and the slashes of the Sword of Stalingrad for a moment (HeavyStunFor). Only what she does: the blades of others shake them as in the game, and so does
/// everything that isn't a blade. (Bullets are the business of Enhanced Combat AI.) Machines never flinch in the game, and not here.
/// </summary>
internal static class Stagger
{
    public const float StunFor = 1.5f; // seconds: as long as the game's longest flinch
    public const float DashStunFor = 1f, StabStunFor = 0.5f, KnifeStunFor = 0.2f, JumpStunFor = 1f; // the dash cut, the Sabre's stab, the Bayonet's, her jump attack
    public const float HeavyStunFor = 0.1f; // an ordinary slash of the Sword of Stalingrad (Iskander too: the user, 2026-12-30)
    private static int _logs, _slashLogs, _foeLogs, _foeCries;

    /// <summary>Somebody other than Iskander whom she has struck.</summary>
    public sealed class Foe
    {
        public EnemyController Ec;
        public int CutFrame = -1;     // when a blow of hers last landed on him ...
        public float CutStuns;        // ... and for how many seconds that one stuns him
        public float CriesTill = -10f, StunTill = -10f;
    }

    private static readonly Dictionary<IntPtr, Foe> Foes = new();

    public enum Blow { Other, None, Light, Special }

    /// <summary>What he was doing when it hit him.</summary>
    public struct Was
    {
        public Blow Blow;
        public EnemyController.AIStatus Status;
        public float Hurt, Reaction;
        public bool Reacted;
        public Foe Foe; // null: Iskander
    }

    private static Foe Of(EnemyController ec)
    {
        if (Foes.TryGetValue(ec.Pointer, out var foe) && Util.Alive(foe.Ec)) return foe;
        if (Foes.Count >= 100) Foes.Clear(); // those of levels long gone
        return Foes[ec.Pointer] = new Foe { Ec = ec };
    }

    /// <summary>A blow of hers lands on somebody other than Iskander, now (EnemyGuard.Meets).</summary>
    /// <param name="stuns">for so many seconds it stuns him; 0: an ordinary one</param>
    /// <param name="began">when she began it: one begun while he was stunned doesn't stun him again</param>
    public static void Lands(HealthScript hs, float stuns, float began)
    {
        var ec = hs.enemyC;
        if (!Util.Alive(ec)) return;
        var foe = Of(ec);
        foe.CutFrame = Time.frameCount;
        foe.CutStuns = began < foe.StunTill ? 0f : stuns;
    }

    /// <summary>EnemyController.tookDamage prefix.</summary>
    /// <param name="dealer">whose doing it is</param>
    public static void Before(EnemyController ec, Transform dealer, out Was was)
    {
        was = default;
        if (!Plugin.Enabled.Value) return;
        var man = NpcMelee.Known(ec);
        if (man is null || (man.CutFrame != Time.frameCount && Foes.TryGetValue(ec.Pointer, out var foe) && foe.CutFrame == Time.frameCount)) // (or he has lost his sword)
        {
            BeforeFoe(ec, dealer, ref was);
            return;
        }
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
        if (was.Blow == Blow.Other) return;
        if (was.Foe is not null)
        {
            AfterFoe(ec, was.Foe, was);
            return;
        }
        if (NpcMelee.Known(ec) is not { } man) return;
        if (was.Blow == Blow.Special)
        {
            if (Time.time < man.StunTill || ec.status != EnemyController.AIStatus.flinching) return; // (it isn't begun again)
            bool slash = man.CutStuns <= HeavyStunFor;
            ec.HurtTimer = Math.Max(was.Hurt, man.CutStuns); // (a longer flinch, from a blast, isn't cut short)
            NpcMelee.Stun(man, man.CutStuns);
            if (slash ? _slashLogs++ < 10 : _logs++ < 20)
                Plugin.L.LogInfo($"{ec.gameObject.name}: {(slash ? "a slash of her Sword of Stalingrad" : "a special attack of hers")} stuns him for {man.CutStuns:0.0} s.");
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

    private static void BeforeFoe(EnemyController ec, Transform dealer, ref Was was)
    {
        // (A blade in the hand of somebody who is no enemy, or that has left it: hers. The game asks the same of him.)
        if (Util.Alive(dealer) && Util.Alive(dealer.GetComponent<EnemyController>())) return;
        bool cut = Foes.TryGetValue(ec.Pointer, out var foe) && foe.CutFrame == Time.frameCount;
        if (!cut && !Patches.BladeOn(ec)) return;
        was.Foe = foe = Of(ec);
        was.Blow = cut && foe.CutStuns > 0f ? Blow.Special : Blow.Light;
        was.Status = ec.status;
        was.Hurt = ec.HurtTimer;
        was.Reaction = ec.reactionTimer;
        was.Reacted = ec.playedReaction;
        if (was.Hurt <= 0f && was.Blow == Blow.Light && Time.time < foe.CriesTill && GoesOn(ec, was.Status)) ec.HurtTimer = 0.001f; // (he has only just cried out)
    }

    private static void AfterFoe(EnemyController ec, Foe foe, in Was was)
    {
        bool flinches = ec.status == EnemyController.AIStatus.flinching; // (not a machine, nor one of her own side)
        if (was.Blow == Blow.Special)
        {
            if (!flinches) return;
            ec.HurtTimer = Math.Max(was.Hurt, foe.CutStuns); // (a longer flinch, from a blast, isn't cut short)
            foe.StunTill = Time.time + ec.HurtTimer;
            if (_foeLogs++ < 30) Plugin.L.LogInfo($"{ec.gameObject.name}: {(foe.CutStuns <= HeavyStunFor ? "a slash of her Sword of Stalingrad" : "a special attack of hers")} stuns him for {ec.HurtTimer:0.0} s, was {was.Status}.");
            return;
        }
        if (was.Hurt > 0f) return; // he was flinching already, from something else, or he's stunned: that goes on
        float flinch = ec.HurtTimer;
        ec.HurtTimer = 0f;
        // Somebody who wasn't in a fight yet, or is on fire: the game takes it from here as at the end of a flinch (he turns on her, or panics).
        bool on = GoesOn(ec, was.Status);
        if (flinches && _foeCries++ < 10) Plugin.L.LogInfo($"{ec.gameObject.name}: an ordinary blow of hers doesn't stun him ({flinch:0.0} s in the game itself), {(on ? "he fights on" : "he turns on her")}, was {was.Status}.");
        if (!flinches || !on) return;
        foe.CriesTill = Time.time + flinch;
        ec.status = was.Status;
        ec.reactionTimer = was.Reaction;
        ec.playedReaction = was.Reacted;
        if (was.Status == EnemyController.AIStatus.sniping && Util.Alive(ec.anim)) ec.anim.SetBool(ec.crouchHash, true); // (a flinch makes him get up)
    }

    /// <summary>Does he go on with what he was doing, if the blow doesn't shake him?</summary>
    private static bool GoesOn(EnemyController ec, EnemyController.AIStatus status)
    {
        if (status is EnemyController.AIStatus.shaking or EnemyController.AIStatus.panic) return true;
        if (status is not (EnemyController.AIStatus.attacking or EnemyController.AIStatus.sniping)) return false;
        var hp = ec.health;
        return !Util.Alive(hp) || !hp.onFire;
    }
}
