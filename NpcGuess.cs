using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The guessing game (1.5.13, the user's wish, 2026-12-30): she has a blade in one hand and a loaded gun in the other, so waiting for her
/// to reload gets Iskander nowhere (she blocks and shoots at the same time). Now he comes for her all the same, and each time she has to
/// guess whether he means it.
///
/// - He raises his sword, draws it back for the stab or grabs his shotgun: as likely as not a feint (NpcFeint). Up to the moment when it
///   shows, both look the same.
/// - He means it: he can't take it back any more. Her shot gets through, breaks the attack off, and for OpenFor he has no guard (Caught), or
///   until he has taken OpenTakes: one shell, or a few bullets of a pistol.
/// - He means it, and she waits: once he cuts it's too late for a shot, the blade is before him (Sweeps). She may block or dodge it; past
///   her he's open (MissHold), and a shot then is worth as much.
/// - A feint, and she shoots: it ends on his sword, and he strikes back at once. So he does when she dodges it, blocks too early or swings at it
///   and misses. That slash comes straight out of his guard, and bullets don't stop it. Two if she has her guard up, which takes half of each off.
/// - A feint, and she waits: nothing.
///
/// He learns (Shoots): whoever shoots at every raised sword, or dodges or blocks at once, gets more feints, whoever waits gets more real ones.
/// So she can lead him on.
///
/// Only then, and only while she looks at him. With a gun alone he waits behind his guard until she has to reload (EnemyGuard.HoldsBack),
/// with a blade alone it's a duel (Duel): the user's rules for these stay as they are.
/// </summary>
internal static partial class NpcMelee
{
    private const float GuessLeast = 0.25f, GuessMost = 0.75f;      // so often it's a feint if she always waits, and if she never does
    private const float LearnsBy = 0.3f;                           // so much of what he thinks of her comes from the last time
    // Seconds from the beginning of one to the next: with a slash, with the stab, with the shotgun. (The same whether he means it or not.)
    private const float SlashAgain = 2.2f, SlashAgainMost = 3.6f, ThrustAgain = 2.4f, ThrustAgainMost = 4f, PullAgain = 3f, PullAgainMost = 5f;
    private const float WindGuess = 0.55f;                         // seconds he raises his sword for (WindFirst else): she needs the time to make up her mind
    private const float RoundQuiet = 0.35f;                        // seconds since her last shot (not into a burst)
    private const float OpenFor = 0.5f, AfterHit = 1.2f;           // seconds without a guard when she has caught him; until the next one
    private const int OpenTakes = 150;                             // ... damage, then it comes up all the same
    private const float BackSoon = 0.2f;                           // seconds from her wasted shot to his slash: a second one right after it is wasted too
    private const float PullHolds = 0.7f;                          // a feint with the shotgun may last so much longer than drawing it (parts of DrawTime)

    /// <summary>A blade in her right hand, a loaded gun in her left, and he has her before him: that's when they play.</summary>
    public static bool Plays(Man m) =>
        Feints > 0f && Plugin.Enabled.Value && Dual.Left == 1 && FightsHer(m) && InFight(m) && !Refs.Health.dead && !Stunned.Now && !Unseen(m);

    /// <summary>Her bullets don't get past his blade now: he cuts or lunges at her, or strikes back out of his guard.</summary>
    public static bool Sweeps(Man m) => m.On && m.Real && (m.Act == Act.Cut || (m.Act == Act.Wind && m.Quick));

    private static bool Bluffing(Man m) => UnityEngine.Random.value < Mathf.Lerp(GuessLeast, GuessMost, m.Shoots);

    /// <summary>In Update (FeintTick): what came of the last one.</summary>
    private static void Settles(Man m)
    {
        if (m.OpenHp > 0 && m.OpenHp - m.Hp.HP >= OpenTakes) // (the shell that caught him: another one right behind it is on his guard)
        {
            m.ShotsTill = m.OpenTill = Math.Min(m.OpenTill, Time.time);
            m.OpenHp = 0;
        }
        else if (Time.time >= m.OpenTill) m.OpenHp = 0;
        if (m.RoundAt > 0f && (DodgeLink.Dodging || m.GuardAt >= m.RoundAt)) m.Hasty = true;
        if (m.RoundAt < 0f || (m.On && m.Act == Act.Wind) || m.Shot is { Going: true, Fired: 0 }) return;
        float now = Time.time;
        bool shot = m.ShotAt >= m.RoundAt, early = shot || m.Hasty;
        if (m.RoundFake && !shot && now < m.BiteTill) return; // (she may be a little late)
        m.RoundAt = -10f;
        m.Shoots = Mathf.Lerp(m.Shoots, early ? 1f : 0f, LearnsBy);
        if (m.RoundFake && shot) m.PunishAt = m.ShotAt + BackSoon;
    }

    /// <summary>In Update (FeintTick), while they play: the next one, for real or not.</summary>
    private static void Guesses(Man m)
    {
        float now = Time.time;
        if (m.PunishAt > 0f)
        {
            if (now >= m.PunishAt) StrikesBack(m, "she has shot into his feint");
            return;
        }
        if (now < m.NextFake || now < m.ShotAt + RoundQuiet || !Idle(m) || Duel.HasChance(m) || Duel.InHerRow(m) || DodgeLink.Dodging) return;
        m.NextFake = now + 0.25f; // (nothing fits: he looks again then)
        float far = Distance(m);
        bool fake = Bluffing(m);
        if (ShowsGun(m, far) && (far > StabMost || UnityEngine.Random.value < 0.5f))
        {
            fake |= m.Shot.Loaded <= 0 || GuardsAt(m); // (her blade would stop it all)
            m.Until = Math.Min(m.Until, now);
            Draws(m, m.Shot, false, fake);
            m.Shot.Real = !fake;
            m.Shot.AtOnce = true;
            float lasts = UnityEngine.Random.Range(DrawsTo, 1f + PullHolds);
            m.Shot.FakeOut = Math.Min(1f, lasts);
            m.Shot.FakeHold = Math.Max(0f, lasts - 1f) * DrawTime;
            m.Shot.NextTempt = now + UnityEngine.Random.Range(TemptDraw, TemptDrawMost);
            Begins(m, fake, "the draw of his shotgun");
            m.NextFake = now + UnityEngine.Random.Range(PullAgain, PullAgainMost);
        }
        else if (far <= Duel.ChanceReach && m.On && m.W >= 1f && Ahead(m, StartAngle))
        {
            m.Until = Math.Min(m.Until, now);
            m.Row = m.Left = 1; // (each one is a guess of its own)
            m.Move = NpcMoves.Slash1;
            m.Late = 0f;
            m.Back = m.Quick = false;
            Enter(m, Act.Wind);
            Means(m, fake);
            m.NextFake = now + UnityEngine.Random.Range(SlashAgain, SlashAgainMost);
        }
        else if (far >= StabFrom && far <= StabMost && Ahead(m, StabAngle) && Open(m))
        {
            m.Until = Math.Min(m.Until, now);
            DrawsBack(m);
            Means(m, fake);
            m.NextFake = now + UnityEngine.Random.Range(ThrustAgain, ThrustAgainMost);
        }
    }

    /// <summary>The slash or the stab he has just begun to wind up for.</summary>
    private static void Means(Man m, bool fake)
    {
        if (fake) Feigns(m);
        else m.Real = true;
        Begins(m, fake, m.Move == NpcMoves.Stab ? "his stab" : "his slash");
    }

    private static void Begins(Man m, bool fake, string what)
    {
        m.RoundAt = Time.time;
        m.RoundFake = fake;
        m.Hasty = m.Waited = false;
        if (!fake && _feintLogs++ < FeintLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} means it: {what}, {Distance(m):F1} m away, before her loaded gun (he thinks she falls for {m.Shoots * 100f:F0} % of them).");
    }

    /// <summary>She has guessed wrong: a fast slash straight out of his guard, no feint.</summary>
    private static void StrikesBack(Man m, string why)
    {
        float now = Time.time, far = Distance(m);
        m.PunishAt = m.BiteTill = m.ChanceTill = -10f;
        bool can = Idle(m) && m.On && m.W >= 1f && far <= Duel.ChanceReach && Ahead(m, StartAngle);
        if (_feintLogs++ < FeintLogs) Plugin.L.LogInfo($"{m.Ec.gameObject.name}: {why}, {far:F1} m away: {(can ? "he strikes back" : far > Duel.ChanceReach ? "too far away to strike back" : "he can't strike back now")}.");
        if (!can) return;
        m.Until = Math.Min(m.Until, now);
        m.Row = m.Left = Block.Blocking ? 2 : 1;
        m.Move = NpcMoves.Slash1;
        m.Late = 0f;
        m.Back = m.Waited = false;
        m.Quick = true;
        Enter(m, Act.Wind);
        m.Real = true;
        m.NextFake = Math.Max(m.NextFake, now + UnityEngine.Random.Range(SlashAgain, SlashAgainMost));
    }

    /// <summary>A bullet of hers has got through to him (EnemyGuard.Stops). In the middle of an attack that he meant: it's over, and he stands there open.</summary>
    public static void Caught(Man m)
    {
        float now = Time.time;
        string what;
        if (m.Shot is { Worn: true, Going: true, Real: true, Fired: 0 } s)
        {
            what = "the draw of his shotgun";
            s.Real = false;
            PutAway(m, s, "she has shot him first", true);
        }
        else if (m.On && m.Real && m.Act == Act.Wind && !m.Quick)
        {
            what = m.Move == NpcMoves.Stab ? "his stab" : "his slash";
            Enter(m, Act.Stance);
            m.Left = 0;
            m.Wait = 0f;
        }
        else if (Recovers(m) && Plays(m))
        {
            what = "the opening after his miss";
            m.T = 0f; // (that's over with it)
        }
        else return;
        m.Until = Math.Min(m.Until, now);
        m.ShotsTill = m.OpenTill = now + OpenFor; // (all pellets of this shot, and whatever comes right after it)
        m.OpenHp = m.Hp.HP;
        m.NextFake = Math.Max(m.NextFake, now + AfterHit);
        if (_feintLogs++ < FeintLogs) Plugin.L.LogInfo($"{m.Ec.gameObject.name}: her shot has caught him in {what}, {Distance(m):F1} m away: no guard for a moment (health {m.Hp.HP} before it).");
    }
}
