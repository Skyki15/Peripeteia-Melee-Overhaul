using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// He learns the trick "stab, side step, roll" (1.5.14, the user's wish, 2026-12-31). A fight was won with nothing else: whatever he answered came
/// while she was still dodging, and nothing hits her then. The dodge stays as safe as it was; only doing the same thing again and again isn't.
///
/// The first time she gets away with it. When she comes at him with the Sabre's stab and dodges right after it a second time in a row
/// (TrickKnown), he expects it: no answer into her dodge, he runs after her, and draws his sword back while she rolls. He lunges once she's back on
/// her feet (UpLeast): the mod Dodge doesn't let her dodge again so soon (0.4 s), but she can block or parry, and he stands open after it as
/// after any stab of his. If she'll be too far away for that he takes his shotgun, and fires right after her roll (NpcAim).
/// If she runs on once she's up, so that his blade wouldn't get to her, he doesn't lunge at all and has his guard again (Arrives; the user's
/// wish, 2026-12-31): backwards out of the roll she got away from every one of them, and he stood open to her next stab. That's the moment for a
/// grenade then (Flees, the user's idea): Enhanced Combat AI throws it.
/// If she only steps aside, stays where she is or hasn't done it for TrickLasts, it's as it always was.
///
/// Not while she has a loaded gun in her hands: he'd run into it with his sword drawn back.
/// Whether she dodges the mod Dodge tells (DodgeLink); without it there's no trick to learn.
/// </summary>
internal static partial class NpcMelee
{
    internal static bool Learns = true;        // (the bench: false = he never expects it)
    private const int TrickKnown = 2;          // from this time in a row on he expects it
    private const float TrickWithin = 1.2f;    // seconds from the beginning of her stab to that of her dodge
    private const float TrickLasts = 8f;       // seconds: then he has forgotten it
    private const float LooksFirst = 0.3f;     // seconds that his guard stays up after he has thrown her blow back, if he expects it: does she dodge?
    // What he sees of her dodge. A roll begins in a side step (0.32 s) or up to 0.2 s after it, and takes 0.8 s (the mod Dodge).
    private const float RollAfter = 0.24f;     // seconds after a side step: then no roll follows any more
    private const float RollSure = 0.4f;       // she has dodged on for longer than a side step takes: it's the roll
    private const float RollFor = 0.8f, StepRoll = 1f; // seconds a roll takes, and one out of a step together with that
    private const float DrawsAt = 0.28f;       // so far into a roll of its own he draws back (one out of a step: at RollSure)
    private const float UpLeast = 0.02f, UpMost = 0.12f; // seconds from her getting up to his lunge
    private const float GuardFirst = 0.1f;     // seconds after her stun: not before she could have her guard up
    private const float CatchDash = 8f;        // metres he lunges then, at most (as far as her own stab)
    private const float CatchAngle = 120f;     // degrees she may be to the side of him as he draws back: he turns after her while he does (she may roll past him)
    private const float SeesFor = 0.08f;       // seconds he looks where she runs once she's up, if it depends on that whether he gets to her
    private const float SureWithin = 6.5f;     // metres: nearer it doesn't
    private const float RunsMore = 1.1f;       // she may still be getting faster
    private const float BladeOut = 3.1f, BladeWide = 0.45f; // metres: how far before him the lunge gets her, and to the side of his way
    private const float FleesFrom = 8f, FleesAt = 2f, FleesFor = 0.6f; // metres from him, m/s away from him, seconds since she got up: a grenade (not after his shotgun as well)
    internal static bool LooksOn = true;       // (the bench: false = he lunges anyway)
    private const float SlowsBy = 1.6f;        // the end of a roll: she goes on for her speed x the time left / this

    private static int _catchLogs;

    /// <summary>She comes at him with the Sabre's stab (EnemyGuard).</summary>
    public static void SheStabs(Man m) => m.HerStabAt = Time.time;

    /// <summary>The last time she dodged right after her stab.</summary>
    private static bool Expects(Man m) => Learns && m.Tricks >= TrickKnown - 1 && Time.time - m.TrickAt < TrickLasts;

    /// <summary>In Update: how she dodges, whether that's the trick, and what he does about it.</summary>
    private static void CatchTick(Man m, float dt)
    {
        float now = Time.time;
        bool dodges = DodgeLink.Dodging, begins = dodges && m.DodgeAt < 0f;
        if (begins)
        {
            m.RollOnly = now - m.DodgeOver <= RollAfter;
            m.DodgeAt = now;
        }
        else if (!dodges && m.DodgeAt >= 0f)
        {
            m.Rolled = m.RollOnly || now - m.DodgeAt > RollSure;
            m.DodgeAt = -1f;
            m.DodgeOver = now;
            m.UpFrom = Refs.Movement.transform.position;
        }
        if (m.HerStabAt >= 0f)
        {
            if (begins)
            {
                m.HerStabAt = -1f;
                m.Tricks = now - m.TrickAt < TrickLasts ? m.Tricks + 1 : 1;
                m.TrickAt = now;
                if (Learns && m.Tricks >= TrickKnown) GoesAfter(m);
            }
            else if (now - m.HerStabAt > TrickWithin) // (she has stayed)
            {
                m.HerStabAt = -1f;
                m.Tricks = 0;
            }
        }
        if (!m.Catches) return;
        var at = Refs.Movement.transform.position;
        if (dt > 0f)
        {
            var step = (at - m.TrickFrom) / dt;
            step.y = 0f;
            m.TrickPace = Vector3.Lerp(m.TrickPace, Vector3.ClampMagnitude(step, 16f), Math.Min(1f, dt * 20f));
        }
        m.TrickFrom = at;
        if (!Stabbing(m)) Catch(m, at);
    }

    /// <summary>There she goes again: he breaks off what he has only just begun, and runs after her.</summary>
    private static void GoesAfter(Man m)
    {
        if (!MayCatch(m)) return;
        m.Catches = true;
        m.CatchShot = false;
        m.TrickFrom = Refs.Movement.transform.position;
        m.TrickPace = Vector3.zero;
        m.Back = m.Thrust = false;
        m.ChanceTill = -10f;
        m.Until = Math.Min(m.Until, Time.time);
        if (m.On && m.Act == Act.Wind && (m.T < 0.5f || m.Fakes))
        {
            m.Late = 0f;
            m.Left = 0;
            Enter(m, Act.Stance);
            m.Wait = 0f;
        }
        if (_catchLogs++ < 40)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name}: a stab, and she dodges at once, for the {(m.Tricks == 2 ? "2nd" : m.Tricks == 3 ? "3rd" : $"{m.Tricks}th")} time in a row: he goes after her ({Doing(m)}).");
    }

    private static bool MayCatch(Man m) =>
        Plugin.Enabled.Value && FightsHer(m) && (InFight(m) || m.Ec.status == EnemyController.AIStatus.flinching) && !Refs.Health.dead // (her stab may have hit him)
        && m.Leap is null && !Throwing(m) && !Shooting(m) && !EnemyGuard.Armed() && !(EditMove >= 0 && ReferenceEquals(m, EditMan));

    /// <summary>Every frame until he draws back or takes the shotgun.</summary>
    private static void Catch(Man m, Vector3 at)
    {
        float now = Time.time;
        if (!MayCatch(m))
        {
            m.Catches = false;
            return;
        }
        bool dodges = m.DodgeAt >= 0f;
        if (!dodges)
        {
            if (!m.Rolled && now - m.DodgeOver <= RollAfter) return; // (the roll may still come)
            LetsBe(m, m.Rolled ? "he wasn't there in time" : "she has only stepped aside");
            return;
        }
        float on = now - m.DodgeAt;
        if (on < (m.RollOnly ? 0f : RollSure) || !Idle(m) || (m.On && m.Act == Act.Guard)) return;
        // Where she'll get up.
        float left = Math.Max(0f, (m.RollOnly ? RollFor : StepRoll) - on);
        var to = at + m.TrickPace * (left / SlowsBy) - m.Ec.transform.position;
        to.y = 0f;
        float far = to.magnitude;
        if (far > StabStop + CatchDash || !Open(m, StabStop + CatchDash))
        {
            m.CatchShot = true; // (ShotTick, in this frame, if he has a shell for it and nothing is in the way)
            m.Wait = 0f;
            if (m.Shot is { } s) s.Next = Math.Min(s.Next, now);
            return;
        }
        m.CatchShot = false;
        if ((m.RollOnly && on < DrawsAt) || !m.On || m.W < 1f || far < ThrustLeast || !Ahead(m, CatchAngle)) return;
        m.CatchAfter = UnityEngine.Random.Range(UpLeast, UpMost);
        DrawsBack(m);
        EnemyGuard.Strikes(m);
        if (_catchLogs++ < 40)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} draws back for a stab while she rolls, {Distance(m):F1} m away: he waits for her to get up, about {far:F1} m from him.");
    }

    /// <summary>Drawn back he holds it until she's on her feet again, and could have her guard up.</summary>
    private static bool Bides(Man m)
    {
        float now = Time.time;
        if (m.DodgeAt >= 0f) return now - m.DodgeAt < StepRoll + 0.6f;
        float after = LooksOn && Distance(m) > SureWithin ? Math.Max(m.CatchAfter, SeesFor) : m.CatchAfter;
        return now < m.DodgeOver + after || Stunned.Since < Plugin.StunTime.Value + GuardFirst;
    }

    /// <summary>The lunge he's about to begin (StabWay, StabFar) gets to her, if she goes on as she has since she got up.</summary>
    private static bool Arrives(Man m)
    {
        var her = Refs.Movement.transform.position;
        float time = LungeTime(m);
        var pace = SinceUp(m, her) * RunsMore;
        var to = her - m.Ec.transform.position;
        to.y = 0f;
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f;
            var off = to + pace * (t * time);
            float along = Vector3.Dot(off, m.StabWay);
            if (along < (m.StabFar + BladeOut) * StabOut(t) && (off - m.StabWay * along).magnitude < BladeWide) return true;
        }
        return false;
    }

    /// <summary>How she has run since she got up from her last dodge (m/s).</summary>
    private static Vector3 SinceUp(Man m, Vector3 her)
    {
        float since = Time.time - m.DodgeOver;
        if (since < 0.01f) return Vector3.zero;
        var pace = (her - m.UpFrom) / since;
        pace.y = 0f;
        return Vector3.ClampMagnitude(pace, 10f);
    }

    /// <summary>She's up after her trick and runs away from him, out of his reach. (Api.EnemySees: she can't stab him just now, so he may throw something.)</summary>
    private static bool Flees(Man m)
    {
        float since = Time.time - m.DodgeOver;
        if (!Learns || m.Tricks < TrickKnown || !m.Rolled || m.DodgeAt >= 0f || since < SeesFor || since > FleesFor || m.DodgeOver - m.TrickAt > 2f
            || m.Catches || Stabbing(m) || !MayCatch(m) || Distance(m) < FleesFrom) return false;
        var her = Refs.Movement.transform.position;
        var to = her - m.Ec.transform.position;
        to.y = 0f;
        return Vector3.Dot(SinceUp(m, her), to.normalized) > FleesAt;
    }

    private static void LetsBe(Man m, string why)
    {
        m.Catches = false;
        if (Distance(m) <= Duel.ChanceFar) m.ChanceTill = Time.time + Duel.ChanceFor; // (near by the slash is as good)
        if (_catchLogs++ < 40) Plugin.L.LogInfo($"{m.Ec.gameObject.name} lets it be: {why}, {Distance(m):F1} m away ({Doing(m)}).");
    }
}
