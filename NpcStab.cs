using System;
using UnityEngine;
using UnityEngine.AI;

namespace MeleeOverhaul;

/// <summary>
/// A swordsman's stab (1.5.11, the user's wish, 2026-12-29: her own with the Sabre as the model, ComboStab and StabDash): from a few
/// metres away he stops, draws the sword back in both hands with its point at her, and lunges, straight ahead over the ground.
///
/// He takes his time to draw back (the user's wish, 2026-12-30: 0.6 s; 0.3 s were too fast, 1 s too slow), then it
/// comes fast: the point gets to her 0.11 s into the lunge. Until that begins he turns after her, then its way stays. He lunges to where she'll be
/// if she goes on as she does, so running on in one direction doesn't save her; turning round, a step aside at the right moment or a
/// roll does, and her guard works as against a slash.
///
/// What holds his slashes back holds this back too (her loaded gun, her guard, a row of cuts of hers), and in the first half of
/// the drawing back his guard can still come up. To Enhanced Combat AI it's like a leap (State 5): it leaves him alone meanwhile.
/// </summary>
internal static partial class NpcMelee
{
    // Metres to the one he fights: his slashes reach up to the first (Duel.ChanceReach), the second is as far as the lunge gets to.
    private const float StabFrom = 3.4f, StabMost = 6.5f;
    private const float StabDash = 7f;    // metres he goes with it, at most (hers: 8)
    private const float StabStop = 1.7f;  // and he stops so far from her: the blade is half a metre through her then
    private const float StabMore = 1f;    // metres farther than to where she was, if she backs away
    private const float StabLevel = 1f;   // metres up or down
    private const float StabAngle = 40f, StabTurn = 45f; // degrees she may be to the side of him: when he begins, and when he lunges
    // Seconds: into the stance, all of the drawing back (hers 0.28 when she only taps it, 1 charged), the lunge (hers 0.2 to 0.28; the longer
    // the farther), its end held.
    private const float StabStance = 0.2f, StabCharge = 0.5f, StabThrust = 0.2f, StabThrustFar = 0.3f, StabHold = 0.4f;
    private const float StabMeets = 0.11f; // into the lunge its point gets to her
    private const float StabAgain = 5f, StabAgainMost = 9f; // seconds from one to the next
    // The drawing back goes on a little all the time, as hers does while she charges it.
    private const float DrawHand = 0.05f, DrawTwist = 7f, DrawLean = 3f;

    private static int _stabLogs;

    /// <summary>
    /// After the lunge: he stands there with the sword stretched out for StabHold, open to her (the user, 2026-12-31: 0.4 s, was 0.6), and
    /// so he does for MissHold at the end of a slash that has missed her. He neither walks nor turns, blocks nothing, bullets neither,
    /// and doesn't strike even if she misses him.
    /// </summary>
    public static bool Recovers(Man m) => m.On && m.Act == Act.Stance && m.T < 0f && m.Move != NpcMoves.Slam;

    private static bool Stabbing(Man m) => m.On && m.Move == NpcMoves.Stab && m.Act is Act.Wind or Act.Cut;

    // ------------------------------------------------------------------ when

    /// <summary>In Update, before the animation: begins one, and moves him along with it.</summary>
    private static void StabTick(Man m, float dt)
    {
        if (Stabbing(m))
        {
            m.Anim.SetBool("SHOTGUN", false); // (his script asks for it all the time)
            Halt(m);
            m.FightAt = Time.time;
            Watch(m, dt);
            if (m.Act == Act.Cut) Dash(m, dt);
            return;
        }
        if (Recovers(m))
        {
            m.Anim.SetBool("SHOTGUN", false);
            Halt(m);
            m.FightAt = Time.time;
            return;
        }
        if (!WantsStab(m)) return;
        DrawsBack(m);
        if (Pretends(m))
        {
            Feigns(m);
            return;
        }
        EnemyGuard.Strikes(m);
        if (_stabLogs++ < 30) Plugin.L.LogInfo($"{m.Ec.gameObject.name} draws back for a stab, {Distance(m):F1} m away.");
    }

    private static void DrawsBack(Man m)
    {
        if (!m.On) Take(m);
        m.Left = 0;
        m.Late = 0f;
        m.Back = m.Quick = false;
        m.Move = NpcMoves.Stab;
        m.StabAt = m.Ec.currentTarget.position;
        m.StabPace = Vector3.zero;
        Enter(m, Act.Wind);
        Halt(m);
    }

    private static bool WantsStab(Man m)
    {
        if (!Plugin.Enabled.Value || m.Leap is not null || m.Catches || Time.time < m.NextStab || Throwing(m) || Shooting(m) || m.Arm.Off > 0f || Time.time < m.Until
            || Time.time < m.StunTill || Time.time < m.NoLeapTill || (m.On && (m.Act != Act.Stance || m.Wait > 0f))
            || (EditMove >= 0 && ReferenceEquals(m, EditMan)) || !InFight(m)) return false;
        float far = Distance(m);
        if (far < StabFrom || far > StabMost || !Ahead(m, StabAngle) || Shaken(m) || (FightsHer(m) && Refs.Health.dead)
            || EnemyGuard.HoldsBack(m) || Plays(m) || Duel.AtHerGuard(m) || Duel.InHerRow(m)
            || m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash == GameShot) return false;
        if (Open(m)) return true;
        m.NextStab = Time.time + 0.25f;
        return false;
    }

    /// <summary>Nothing between him and the one he fights, on level ground.</summary>
    private static bool Open(Man m, float most = 100f)
    {
        Vector3 him = m.Ec.transform.position, at = m.Ec.currentTarget.position;
        if (Math.Abs(at.y - him.y) > StabLevel || Blocked(m, him + Vector3.up * 0.3f, at)) return false;
        var way = at - him;
        way.y = 0f;
        float far = Math.Min(way.magnitude, most) - StabStop;
        return far <= 0f || Room(m, way.normalized, far) >= far - 0.1f;
    }

    /// <summary>How many metres he can go that way over the game's ground, up to <paramref name="far"/>.</summary>
    private static float Room(Man m, Vector3 way, float far)
    {
        var agent = m.Ec.agent;
        if (!Util.Alive(agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return 0f;
        var root = m.Ec.transform.position;
        if (!NavMesh.SamplePosition(root + Vector3.down * (agent.baseOffset * Size(m)), out NavMeshHit under, 1f, agent.areaMask)) return 0f;
        if (!NavMesh.Raycast(under.position, under.position + way * far, out NavMeshHit edge, agent.areaMask)) return far;
        var to = edge.position - under.position;
        to.y = 0f;
        return to.magnitude;
    }

    // ------------------------------------------------------------------ the drawing back

    /// <summary>How the one he fights runs.</summary>
    private static void Watch(Man m, float dt)
    {
        var target = m.Ec.currentTarget;
        if (!Util.Alive(target) || dt <= 0f) return;
        var step = (target.position - m.StabAt) / dt;
        step.y = 0f;
        m.StabAt = target.position;
        m.StabPace = Vector3.Lerp(m.StabPace, Vector3.ClampMagnitude(step, 11f), Math.Min(1f, dt * 12f));
    }

    /// <summary>From him to where the one he fights will be when the point gets there, over the ground.</summary>
    private static Vector3 ToStab(Man m)
    {
        var to = m.Ec.currentTarget.position - m.Ec.transform.position + m.StabPace * (StabMeets / Speed(m));
        to.y = 0f;
        return to;
    }

    /// <summary>His feet and all of him after her while he draws back, and the way he lunges then.</summary>
    private static void FaceStab(Man m)
    {
        if (m.Act != Act.Wind)
        {
            var way = Quaternion.LookRotation(m.StabWay);
            m.Ec.transform.rotation = Quaternion.RotateTowards(m.Ec.transform.rotation, way, 720f * Time.deltaTime);
            m.Ec.YRotation = way.eulerAngles.y;
            return;
        }
        if (!Util.Alive(m.Ec.currentTarget)) return;
        var to = ToStab(m);
        if (to.sqrMagnitude < 0.01f) return;
        var there = Quaternion.LookRotation(to); // (the game turns him there as well, but never all the way)
        m.Ec.transform.rotation = Quaternion.RotateTowards(m.Ec.transform.rotation, there, 270f * Time.deltaTime);
        m.Ec.YRotation = there.eulerAngles.y;
    }

    /// <summary>The stance, <paramref name="t"/> seconds into the drawing back.</summary>
    private static Shape DrawnBack(Man m, in Shape from, float t, float aim)
    {
        var stance = ShapeOf(m.Who, m.Who.Moves[NpcMoves.Stab], 0, aim);
        float more = Mathf.Clamp01(t * Math.Clamp(m.Who.Speed[NpcMoves.Stab], 0.25f, 3f) / StabCharge);
        stance.Hand.z -= DrawHand * more;
        stance.Twist += DrawTwist * more;
        stance.Lean -= DrawLean * more;
        return Blend(from, stance, Ease(Math.Min(1f, t / Math.Max(StabStance, Math.Abs(stance.Roll - from.Roll) / 550f))));
    }

    private static Shape DrawBack(Man m, float dt)
    {
        float time = StabCharge / Speed(m);
        m.T = Math.Min(1f, m.T + dt / time);
        AimAt(m);
        var now = DrawnBack(m, m.From, m.T * time, m.Aim * 0.5f);
        if (m.Fakes && EnemyGuard.SheLoads(m)) m.Fakes = false; // (now he can: he goes through with it)
        if (m.Fakes && !Shaken(m) && Util.Alive(m.Ec.currentTarget) && (m.T >= m.FakeTo || Duel.HasChance(m)))
        {
            m.Now = now;
            Relents(m);
            return now;
        }
        if ((m.T < 1f || (m.Catches && Bides(m))) && !Shaken(m) && Util.Alive(m.Ec.currentTarget)) return now;
        m.Now = now;
        if (m.T < 1f || !Util.Alive(m.Ec.currentTarget) || !Goes(m))
        {
            m.NextStab = Time.time + 2f;
            m.Catches = false;
            Enter(m, Act.Stance);
            m.Wait = 0.2f;
            return now;
        }
        Enter(m, Act.Cut);
        m.Catches = false;
        m.NextStab = Time.time + StabAgain; // (she may stun him in the middle of it)
        CutStarts(m);
        Sound(m, SwingSounds.Pick() ?? m.Whoosh);
        return now;
    }

    internal static bool Reckons; // (the bench: whether he thought the last one would get to her)

    /// <summary>He lunges now: which way, and how far. False: she's too far away or behind something by now, or not before him.</summary>
    private static bool Goes(Man m)
    {
        var to = ToStab(m);
        float far = to.magnitude, most = m.Catches ? CatchDash : StabDash;
        Vector3 him = m.Ec.transform.position, at = m.Ec.currentTarget.position, ahead = m.Ec.transform.forward;
        ahead.y = 0f;
        string why = far - StabStop > most + 0.5f ? "too far away by now" : Math.Abs(at.y - him.y) > StabLevel + 0.5f ? "above or below him by now"
                   : far > 0.5f && Vector3.Angle(to, ahead) > StabTurn ? "not before him any more" : Blocked(m, him + Vector3.up * 0.3f, at) ? "behind something by now" : null;
        if (why is not null)
        {
            if (_stabLogs++ < 30) Plugin.L.LogInfo($"{m.Ec.gameObject.name} doesn't stab after all: she's {why} ({far:F1} m away).");
            return false;
        }
        m.StabWay = far > 0.5f ? to / far : ahead.normalized;
        m.StabFar = Room(m, m.StabWay, Mathf.Clamp(far - StabStop + StabMore, StabMore, most));
        Reckons = !m.Catches || Arrives(m);
        if (!m.Catches || !LooksOn || Reckons) return true;
        if (_catchLogs++ < 40) Plugin.L.LogInfo($"{m.Ec.gameObject.name} holds his stab back: she runs on, he wouldn't get to her ({far:F1} m away). His guard is free again.");
        return false;
    }

    // ------------------------------------------------------------------ the lunge

    /// <summary>How far it is out, t (0..1) of its time: fast out, slowing into the stretch (hers: Combo.StabOut).</summary>
    private static float StabOut(float t) => 1f - MathF.Pow(1f - t, 2.2f);

    /// <summary>He goes along with it over the ground the game lets him walk on, and not into anybody.</summary>
    private static void Dash(Man m, float dt)
    {
        var agent = m.Ec.agent;
        if (!Util.Alive(agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        float way = m.StabFar * (StabOut(Math.Min(1f, m.T + dt / LungeTime(m))) - StabOut(m.T));
        var target = m.Ec.currentTarget;
        if (Util.Alive(target))
        {
            var to = target.position - m.Ec.transform.position;
            to.y = 0f;
            float along = Vector3.Dot(to, m.StabWay);
            if (along > 0f && (to - m.StabWay * along).magnitude < 1f) way = Math.Min(way, along - StabStop);
        }
        if (way > 0f) agent.Move(m.StabWay * way);
    }

    /// <summary>Seconds the lunge takes.</summary>
    private static float LungeTime(Man m) => Mathf.Lerp(StabThrust, StabThrustFar, m.StabFar / StabDash) / Speed(m);

    private static Shape Lunge(Man m, float t) => Blend(m.From, ShapeOf(m.Who, m.Who.Moves[NpcMoves.Stab], 1, m.Aim * 0.7f), StabOut(t)); // (leaning into it he is lower than when he aimed)

    private static Shape Thrust(Man m, float dt)
    {
        m.T = Math.Min(1f, m.T + dt / LungeTime(m));
        if (m.T < 0.5f) AimAt(m);
        m.Now = Lunge(m, m.T);
        if (m.T < 1f) return m.Now;
        m.NextStab = Time.time + UnityEngine.Random.Range(StabAgain, StabAgainMost);
        Enter(m, Act.Stance);
        m.T = -StabHold / BackTime;
        m.Wait = StabHold + UnityEngine.Random.Range(0.5f, 0.9f);
        return m.Now;
    }
}
