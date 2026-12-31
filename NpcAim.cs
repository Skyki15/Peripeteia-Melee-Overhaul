using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// What Iskander does with his shotgun once it's aimed at her (1.5.11, the user's plan, 2026-12-29): he can fire at once, or keep her
/// waiting and see what she does.
///
/// - Her guard is up: no shot into it (it stops every pellet, and a perfect parry sends them back to him). If she holds it, he puts the
///   gun away at once and comes with the sword, even while he's still drawing it (the user's wish, 2026-12-29). If it's down again
///   before that, he fires.
/// - She side steps or rolls: not meanwhile, but right after it, while she can't dodge again yet (the mod Dodge).
/// - She runs from him, or for cover: at her back, as long as he sees her, and never at the wall she's behind. He keeps the gun on that
///   place for a moment, fires if she comes out, and else puts it away.
/// - She comes at him: before she's too close for it.
/// - She heals, is stunned or takes a loaded gun out: at once.
/// - Nothing of all that: he fires after HoldMost at the latest, or puts it away. Then it was a bluff.
///
/// Once he has made up his mind it takes him a moment to pull the trigger (Reacts), and in the last bit of that he can't take it back
/// (Commits). So a dodge or a guard at the right moment still saves her. Against anybody else he fires as soon as he has aimed.
/// </summary>
internal static partial class NpcMelee
{
    internal static float FiresAtOnce = 0.35f;                    // so often he fires as soon as he has aimed
    private const float HoldLeast = 0.8f, HoldMost = 2f;          // else he keeps it on her for so many seconds at most, before the first barrel
    private const float HoldAgain = 0.7f, HoldAgainMost = 1.6f;   // ... and before the second
    internal static float Bluffs = 0.4f;                          // and then so often he puts it away without a shot
    private const float Reacts = 0.12f, ReactsMost = 0.2f;        // seconds from a reason to fire to the trigger
    private const float Commits = 0.1f;                           // ... the last of which he can't take back
    private const float AimSoon = 0.15f, AimSoonAgain = 0.45f;    // for such a reason he aims no longer than that first
    private const float JustNow = 0.3f;                           // seconds that a reason counts
    private const float SeesHerGuard = 0.25f, GuardFor = 0.6f;    // seconds until he has seen her guard, and until he takes it that she holds it
    private const float StepTakes = 0.5f;                         // a dodge shorter than that was a side step
    private const float AfterStep = 0.22f, AfterStepMost = 0.32f; // seconds after one: a roll can't follow any more, and the next dodge can't yet
    private const float AfterRoll = 0.08f, AfterRollMost = 0.28f;
    private const float NearsFrom = 6f, NearsBy = 2.5f, NearHim = 4f; // she comes at him: metres, metres a second; so near she's at him anyway
    private const float RunsBy = 4f;                              // metres a second away from him
    private const float CoverIn = 0.4f, CoverBy = 3f;             // so many seconds on she'd be behind something, running so fast
    private const float HidBefore = 0.25f;                        // seconds that she must have been hidden, to come out
    private const float AimMost = 4f;                             // seconds: then he's had enough of it
    private const float SeesArmed = 0.2f, DrawnSoFar = 0.35f;     // she takes a gun out, and he hasn't got further than that: his guard is better
    private const float SeesCure = 0.25f, CureAgain = 4f;         // seconds until he has seen that she heals, and until he uses that again
    private const float CureShows = 0.8f;                         // ... that it shows after she has used the thing

    /// <summary>He begins a go with it (or to aim the second barrel): will he fire at once, and how long will he wait at most?</summary>
    private static void PlansShot(Man m, Shotgun s, bool again)
    {
        s.AtOnce = UnityEngine.Random.value < FiresAtOnce;
        s.HoldFor = again ? UnityEngine.Random.Range(HoldAgain, HoldAgainMost) : UnityEngine.Random.Range(HoldLeast, HoldMost);
        s.FireAt = -1f;
        s.Why = null;
        if (again) return;
        s.GuardAt = s.DodgeAt = s.DodgeOver = s.ArmedAt = -1f;
        s.GuardDown = s.BackAt = -10f;
        s.HerPace = Vector3.zero;
        if (Util.Alive(Refs.Movement)) s.HerAt = Refs.Movement.transform.position;
    }

    /// <summary>Every frame from the moment he reaches for it: her guard, her dodges, her gun and how she runs.</summary>
    private static void WatchHer(Man m, Shotgun s, float dt)
    {
        float now = Time.time;
        var at = Refs.Movement.transform.position;
        var step = (at - s.HerAt) / dt;
        step.y = 0f;
        s.HerAt = at;
        s.HerPace = Vector3.Lerp(s.HerPace, Vector3.ClampMagnitude(step, 15f), Math.Min(1f, dt * 12f));

        if (GuardsAt(m))
        {
            if (s.GuardAt < 0f) s.GuardAt = now;
        }
        else
        {
            if (s.GuardAt >= 0f && now - s.GuardAt >= SeesHerGuard) s.GuardDown = now;
            s.GuardAt = -1f;
        }

        if (DodgeLink.Dodging)
        {
            if (s.DodgeAt < 0f) s.DodgeAt = now;
            s.DodgeOver = -1f;
        }
        else if (s.DodgeAt >= 0f)
        {
            s.Rolled = now - s.DodgeAt >= StepTakes;
            s.DodgeOver = now;
            s.DodgeAt = -1f;
        }

        if (!EnemyGuard.Armed() || Unseen(m)) s.ArmedAt = -1f;
        else if (s.ArmedAt < 0f) s.ArmedAt = now;
    }

    /// <summary>Her guard is up, and it would stop what comes from him.</summary>
    private static bool GuardsAt(Man m)
    {
        if (!Block.Blocking) return false;
        var to = m.Ec.transform.position - Refs.Movement.transform.position;
        to.y = 0f;
        return to.sqrMagnitude < 0.01f || Vector3.Angle(Special.ViewForward(Refs.Movement), to) <= Plugin.BlockAngle.Value;
    }

    /// <summary>He has it aimed at her, with a barrel still to fire: now, later or not at all.</summary>
    private static void Judge(Man m, Shotgun s, float dt)
    {
        float now = Time.time;
        if (!Aimed(m, s) || (s.Lurks && !OnHer(m, s)) || !FreeShot(m, ShotTarget(m)))
        {
            s.FireAt = -1f;
            if ((s.Lost += dt) > LostMost) PutAway(m, s, "she's behind something", s.Fired > 0);
            return;
        }
        if (s.Lost > HidBefore) s.BackAt = now;
        s.Lost = 0f;
        if (s.Steady > AimMost && s.FireAt < 0f)
        {
            PutAway(m, s, "he's had enough of it", true);
            return;
        }

        bool dodges = s.DodgeAt >= 0f, guards = s.GuardAt >= 0f && now - s.GuardAt >= SeesHerGuard;
        if (s.FireAt >= 0f)
        {
            if (now >= s.FireAt - Commits || (!dodges && !guards))
            {
                if (now >= s.FireAt) PullsTrigger(m, s);
                return;
            }
            s.FireAt = -1f; // (he sees it in time)
        }
        if (dodges || guards) s.AtOnce = false;
        if (dodges) return;
        if (guards)
        {
            if (now - Math.Max(s.GuardAt, s.BackAt) >= GuardFor) PutAway(m, s, "she keeps her guard up", true);
            return;
        }
        float speed = Speed(m, NpcMoves.Shotgun);
        if (s.Steady < (s.Fired > 0 ? AimSoonAgain : AimSoon) / speed) return;
        if (s.Fired > 0 && s.ArmedAt >= 0f)
        {
            PutAway(m, s, "she has a gun out", true);
            return;
        }

        string why = Reason(m, s, out float after);
        if (why is null)
        {
            if (s.AtOnce)
            {
                if (s.Steady < (s.Fired > 0 ? AimAgain : AimFirst) / speed) return;
                (why, after) = ("at once", 0f);
            }
            else if (s.Steady < s.HoldFor) return;
            else if (s.Fired == 0 && UnityEngine.Random.value < Bluffs)
            {
                PutAway(m, s, "it was a bluff", false);
                return;
            }
            else (why, after) = ("she has done nothing", UnityEngine.Random.Range(Reacts, ReactsMost));
        }
        s.Why = why;
        s.FireAt = now + after;
        if (after <= 0f) PullsTrigger(m, s);
    }

    /// <summary>What she does that makes him fire now, and in how many seconds he does (null: nothing).</summary>
    private static string Reason(Man m, Shotgun s, out float after)
    {
        float now = Time.time;
        after = UnityEngine.Random.Range(Reacts, ReactsMost);
        if (s.DodgeOver >= 0f)
        {
            float since = now - s.DodgeOver;
            s.DodgeOver = -1f;
            if (since < JustNow)
            {
                after = Math.Max(0.02f, (s.Rolled ? UnityEngine.Random.Range(AfterRoll, AfterRollMost) : UnityEngine.Random.Range(AfterStep, AfterStepMost)) - since);
                return s.Rolled ? "right after her roll" : "right after her side step";
            }
        }
        if (s.Lurks && s.Fired == 0 && now - s.BackAt < JustNow) // (he has been waiting for just that)
        {
            after = UnityEngine.Random.Range(LurkReacts, LurkReactsMost);
            return "she has come out";
        }
        if (Stunned.Now) return "she's stunned";
        float cure = CureAt();
        if (cure >= 0f && now - cure >= SeesCure) return "she heals";
        if (s.ArmedAt >= 0f) return "she takes a gun out";
        if (now - s.GuardDown < JustNow) return "her guard is down";
        if (now - s.BackAt < JustNow) return "she has come out";
        var to = m.Ec.transform.position - Refs.Movement.transform.position;
        to.y = 0f;
        float far = to.magnitude, nears = far < 0.01f ? 0f : Vector3.Dot(s.HerPace, to) / far;
        if (far < NearHim || (far < NearsFrom && nears > NearsBy)) return "she comes at him";
        if (nears < -RunsBy) return "she runs from him";
        if (now >= s.NextWay && s.HerPace.sqrMagnitude > CoverBy * CoverBy)
        {
            s.NextWay = now + 0.08f;
            if (Blocked(m, m.Ec.transform.position + Vector3.up * (0.45f * Size(m)), ShotTarget(m) + s.HerPace * CoverIn)) return "she runs for cover";
        }
        return null;
    }

    private static void PullsTrigger(Man m, Shotgun s)
    {
        s.Due = true;
        s.Left--;
        s.Steady = s.Lost = 0f;
        string why = s.Why;
        PlansShot(m, s, true);
        s.Why = why; // (for the log)
    }

    // ------------------------------------------------------------------ she heals

    private static int _cureFrame = -1, _cureLogs;
    private static IntPtr _inHand;
    private static ConsumableItem _cure;
    private static cigarette _smoke;
    private static float _cureAt = -1f;

    /// <summary>
    /// Since when she has had something in her hands that does her good (a fuse, a medkit, food, a cigarette): there's no weapon in them then.
    /// -1: she hasn't.
    /// </summary>
    private static float CureAt()
    {
        if (_cureFrame == Time.frameCount) return _cureAt;
        _cureFrame = Time.frameCount;
        var held = Util.Alive(Refs.Shooter) ? Refs.Shooter.currentlyHeld : null;
        if (!Util.Alive(held) || !held.gameObject.activeInHierarchy)
        {
            _inHand = IntPtr.Zero;
            _cure = null;
            _smoke = null;
        }
        else if (held.Pointer != _inHand)
        {
            _inHand = held.Pointer;
            _cure = held.GetComponent<ConsumableItem>();
            _smoke = held.GetComponent<cigarette>();
            _cureAt = -1f;
        }
        bool has = Util.Alive(_smoke) ? !_smoke.usedUp : Util.Alive(_cure) && !_cure.usedUp && Cures(_cure);
        if (!has && Time.time >= _usedAt + CureShows) _cureAt = -1f;
        else if (_cureAt < 0f) _cureAt = has ? Time.time : _usedAt;
        return _cureAt;
    }

    private static bool Cures(ConsumableItem item) => !item.isquestitem && (item.isHealth || item.isEnergy || item.isBattery || item.islargeBattery);

    private static float _usedAt = -99f;

    /// <summary>She has used something: out of her hand, or straight out of the inventory with nothing in her hand (ConsumableItem.use).</summary>
    internal static void SheUsed(ConsumableItem item)
    {
        if (Util.Alive(item) && Cures(item)) _usedAt = Time.time;
    }

    /// <summary>She heals before his eyes (she did that right in front of him, again and again, and he let her).</summary>
    private static bool Heals(Man m)
    {
        float cure = CureAt();
        return cure >= 0f && Time.time - cure >= SeesCure && FightsHer(m) && InFight(m) && !Refs.Health.dead
               && !Blocked(m, m.Ec.transform.position + Vector3.up * (0.45f * Size(m)), ShotTarget(m));
    }

    /// <summary>In Update: that's the moment for his stab or his shotgun, however long ago the last one was.</summary>
    private static void SeesHerHeal(Man m)
    {
        float now = Time.time;
        if (now < m.CureSeen + CureAgain || CureAt() < 0f || !Heals(m)) return;
        m.CureSeen = now;
        m.NextStab = Math.Min(m.NextStab, now);
        if (m.Shot is { } s) s.Next = Math.Min(s.Next, now);
        if (m.On && m.Act == Act.Stance) m.Wait = Math.Min(m.Wait, 0.1f);
        if (_cureLogs++ < 30) Plugin.L.LogInfo($"{m.Ec.gameObject.name} sees her heal ({(Util.Alive(_cure) || Util.Alive(_smoke) ? Refs.Shooter.currentlyHeld.gameObject.name : "used up, or out of the inventory")}), {Distance(m):F1} m away ({Doing(m)}).");
    }
}
