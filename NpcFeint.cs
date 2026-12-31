using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Iskander's feints (1.5.13, the user's wish, 2026-12-30: mind games against a sabre in one hand and a gun in the other): he begins
/// a slash, his stab or the draw of his shotgun just as if he meant it, and breaks it off before it can do anything.
///
/// - What sets it apart from the real thing is only that he knows it: his guard comes up at any moment of it. So her shot into the
///   opening ends on his sword and is gone, and so does a dash cut or a stab. (In a real one he can't any more from the middle of the
///   wind-up on: NpcMelee.Exposed.)
/// - She falls for it with her guard or a dodge: he comes at once, for real. A dodge he waits out first, a guard pressed too early is no
///   perfect block any more by then. Not while she could still shoot him for it.
/// - She begins to reload during it: then it is a real one.
/// - She does nothing: back into his guard, and a moment later the next one, real or not. Never more than FakeMost feints in a row.
///
/// Three ways lead here. Whenever he's about to attack he may only pretend to (Pretends). While he has to wait for her gun to be
/// empty (EnemyGuard.HoldsBack), or can't draw his shotgun because she has a gun out, he tempts her to shoot (Tempts). And with a blade
/// and a loaded gun in her hands it's a guessing game with rules of its own (NpcGuess).
///
/// Only against her, and only when she looks at him. His leap and his grenades are never feints.
/// </summary>
internal static partial class NpcMelee
{
    internal static float Feints = 1f;                     // times the chances below (the bench: 0 = he means everything he does)
    private const float FakeChance = 0.3f;                 // so often an attack is one
    private const float FakeParried = 0.45f;               // ... after a perfect parry of hers
    private const float FakeArmed = 0.5f;                  // ... while she has a loaded gun out
    private const float FakeAgain = 0.2f;                  // ... right after a feint
    private const float FakeInRow = 0.6f;                  // times that for the second and third slash of a row
    private const int FakeMost = 2;                        // feints in a row
    private const float ParriedFor = 8f;                   // seconds that he remembers that parry
    private const float FakeTo = 0.7f, FakeToMost = 1f;    // so far into the wind-up he breaks it off
    private const float DrawsTo = 0.5f, DrawsToMost = 1f;  // ... and the shotgun is so far out (0 at his hip .. 1 aimed)
    private const float GuardLess = 0.25f, GuardLessMost = 0.45f, GuardMore = 0.35f, GuardMoreMost = 0.6f; // seconds his guard is up after it; with a loaded gun before him
    private const float RaiseCalm = 0.24f;                 // seconds that guard takes to come up (RaiseTime as soon as she shoots or strikes; it counts from the start)
    private const float BiteFor = 0.35f, BiteChance = 0.7f; // seconds after it: so long she can still fall for it; and so long he has then for the real one
    private const float StabSoon = 1f, StabSoonMost = 2.5f, ShotSoon = 1f, ShotSoonMost = 2.5f; // seconds until the real one may come if she hasn't

    // Tempting her to shoot.
    private const float TemptQuiet = 0.6f;                 // seconds without a shot of hers (not into a burst)
    private const float TemptAgain = 1.5f, TemptAgainMost = 3f, TemptDraw = 5f, TemptDrawMost = 9f; // from one to the next; after one with the shotgun

    private const int FeintLogs = 150;
    private static int _feintLogs;

    /// <summary>He only pretends to strike or to stab.</summary>
    private static bool FakesBlade(Man m) => m.On && m.Fakes && m.Act == Act.Wind;
    /// <summary>... or to draw his shotgun.</summary>
    private static bool FakesShot(Man m) => m.Shot is { Worn: true, Going: true, Fake: true };

    /// <summary>He's in the middle of a feint, so his guard can come up at any time.</summary>
    public static bool Faking(Man m) => FakesBlade(m) || FakesShot(m);

    /// <summary>She has a gun that she could shoot him with now, and looks at him.</summary>
    private static bool Threatened(Man m) => EnemyGuard.HoldsBack(m) || (EnemyGuard.Armed() && !Unseen(m));

    /// <summary>He's about to attack her: does he only pretend to?</summary>
    /// <param name="times">... that much less often</param>
    private static bool Pretends(Man m, float times = 1f)
    {
        if (Feints <= 0f || !FightsHer(m)) return false;
        float chance = m.FakeRow > 0 ? FakeAgain : Threatened(m) ? FakeArmed : Time.time - m.ParriedAt < ParriedFor ? FakeParried : FakeChance;
        // (These are moments to strike, not to play.)
        bool now = Duel.HasChance(m) || m.Catches || Stunned.Now || EnemyGuard.SheLoads(m) || CureAt() >= 0f || Unseen(m) || Refs.Health.dead;
        if (now || m.FakeRow >= FakeMost || UnityEngine.Random.value >= chance * times * Feints)
        {
            m.FakeRow = 0;
            return false;
        }
        m.FakeRow++;
        return true;
    }

    /// <summary>The slash or the stab he has just begun to wind up for is a feint.</summary>
    private static void Feigns(Man m)
    {
        m.Fakes = true;
        m.FakeTo = UnityEngine.Random.Range(FakeTo, FakeToMost);
        m.Late = 0f;
        m.Quick = m.Back = false;
        BeginsFeint(m);
        if (_feintLogs++ < FeintLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} feints a {(m.Move == NpcMoves.Stab ? "stab" : "slash")}, {Distance(m):F1} m away{(Threatened(m) ? ", before her loaded gun" : "")}.");
    }

    private static void BeginsFeint(Man m)
    {
        m.FakedAt = Time.time;
        m.BiteTill = -10f;
        m.Evades = m.Taps = false;
        m.ShotsTill = Math.Min(m.ShotsTill, Time.time); // (his guard is down now: with her next shot he makes up his mind again)
    }

    /// <summary>In Update: has she fallen for the last one? Or is it time to tempt her to shoot?</summary>
    private static void FeintTick(Man m)
    {
        if (Feints <= 0f || !Plugin.Enabled.Value) return;
        float now = Time.time;
        Settles(m);
        bool plays = Plays(m);
        if (!plays) m.PunishAt = -10f;
        if (DodgeLink.Dodging && (Faking(m) || now < m.BiteTill))
        {
            m.Evades = true;
            m.BiteTill = Math.Max(m.BiteTill, now + BiteFor);
        }
        if (m.GuardAt >= m.FakedAt && (Faking(m) || now < m.BiteTill)) m.Taps = true; // (she may have let go of it again by the time he's done)
        if (Faking(m)) return;
        if (now < m.BiteTill && (m.Evades ? !DodgeLink.Dodging : m.Taps))
        {
            if (plays) StrikesBack(m, m.Evades ? "she has dodged his feint" : "she has put her guard up for his feint");
            else FellForIt(m);
        }
        else if (plays) Guesses(m);
        else Tempts(m);
    }

    /// <summary>He means it now, and at once.</summary>
    private static void FellForIt(Man m)
    {
        float now = Time.time;
        m.BiteTill = -10f;
        if (EnemyGuard.HoldsBack(m) || !FightsHer(m) || !InFight(m) || Shaken(m) || now < m.StunTill || (now < m.Until && !m.ForShots)) return;
        m.Until = Math.Min(m.Until, now);
        m.ChanceTill = now + BiteChance;
        m.NextStab = Math.Min(m.NextStab, now);
        if (m.Shot is { } s) s.Next = Math.Min(s.Next, now);
        if (_feintLogs++ < FeintLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name}: she has fallen for his feint ({(m.Evades ? "dodged it" : "put her guard up")}), {Distance(m):F1} m away: now he means it.");
    }

    /// <summary>The wind-up has gone far enough: he takes it back.</summary>
    private static void Relents(Man m)
    {
        bool stab = m.Move == NpcMoves.Stab;
        Enter(m, Act.Stance);
        m.Left = 0;
        if (stab) m.NextStab = Time.time + UnityEngine.Random.Range(StabSoon, StabSoonMost);
        if (Duel.HasChance(m)) return; // (she has struck at it and missed him: he comes right away)
        AfterFeint(m);
    }

    /// <summary>His guard comes up after a feint, and nothing has come at him yet.</summary>
    private static bool Calm(Man m) => m.ForShots && Time.time - m.CalmAt < 0.5f && m.ShotAt < m.CalmAt;

    private static void AfterFeint(Man m)
    {
        float now = Time.time;
        m.BiteTill = now + BiteFor;
        if (now < m.Until) return; // (it's up already, for a reason of its own)
        m.Until = now + (Threatened(m) ? UnityEngine.Random.Range(GuardMore, GuardMoreMost) : UnityEngine.Random.Range(GuardLess, GuardLessMost));
        m.ForShots = true;
        m.CalmAt = now;
    }

    /// <summary>He has nothing else to do just now, but for a guard that's only up against her bullets.</summary>
    private static bool Idle(Man m)
    {
        float now = Time.time;
        return !(now < m.OpenTill || now < m.StunTill || (now < m.Until && !m.ForShots) || m.Leap is not null || Throwing(m) || Shooting(m)
                 || m.Arm.Off > 0f || Shaken(m) || Recovers(m) || (m.On && m.Act is not (Act.Stance or Act.Guard))
                 || (EditMove >= 0 && ReferenceEquals(m, EditMan)) || m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash == GameShot);
    }

    /// <summary>From here he could grab his shotgun before her eyes.</summary>
    private static bool ShowsGun(Man m, float far) =>
        far >= ShotShown && far <= ShotMost && m.Shot is { Worn: true } s && s.Gun.started && Time.time >= s.NextTempt && Ahead(m, ShotAngle) && !LeapsRather(m) && FreeShot(m, ShotTarget(m));

    /// <summary>
    /// She could shoot him, so he waits; and meanwhile he shows her an opening that is none: near by with a slash, a few metres away
    /// with the stab, farther away with a grab for his shotgun.
    /// </summary>
    private static void Tempts(Man m)
    {
        float now = Time.time;
        if (now < m.NextFake || !FightsHer(m) || !InFight(m) || Refs.Health.dead || Stunned.Now) return;
        bool holds = EnemyGuard.HoldsBack(m);
        if (!holds && !(EnemyGuard.Armed() && !Unseen(m))) return;
        if (now < m.ShotAt + TemptQuiet || !Idle(m) || Duel.HasChance(m) || Duel.InHerRow(m)) return;
        m.NextFake = now + 0.25f; // (nothing fits: he looks again then)
        float far = Distance(m);
        if (ShowsGun(m, far) && (far > StabMost || !holds || UnityEngine.Random.value < 0.5f))
        {
            m.Until = Math.Min(m.Until, now);
            Draws(m, m.Shot, false, true);
            m.Shot.NextTempt = now + UnityEngine.Random.Range(TemptDraw, TemptDrawMost);
        }
        else if (!holds) return; // (then he may strike for real as well: Pretends)
        else if (far <= Duel.ChanceReach && m.On && m.W >= 1f && Ahead(m, StartAngle))
        {
            m.Until = Math.Min(m.Until, now);
            m.Row = m.Left = 1;
            m.Move = NpcMoves.Slash1;
            Enter(m, Act.Wind);
            Feigns(m);
        }
        else if (far >= StabFrom && far <= StabMost && Ahead(m, StabAngle) && Open(m))
        {
            m.Until = Math.Min(m.Until, now);
            DrawsBack(m);
            Feigns(m);
        }
        else return;
        m.NextFake = now + UnityEngine.Random.Range(TemptAgain, TemptAgainMost);
    }
}
