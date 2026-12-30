using System;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.AI;

namespace MeleeOverhaul;

/// <summary>
/// A swordsman's leap (1.5.8, 2026-12-26): from 26 to 40 m away he
/// gathers himself, jumps high up and over to her with the sword over his head, and it comes down as he lands in front of her,
/// her own jump attack with the Sword of Stalingrad (Plunge). It is what closes the distance.
///
/// He flies to where she'll be when the sword comes down, until shortly before he lands; from then on the spot stays, and she has the
/// time to get away from it (a side step at the right moment, a roll). The blow goes through the ground there as well (Shock): the
/// blade alone is a hand wide, and in a fight of 2026-12-27 he leapt at her seven times and never touched her.
/// The way there has to be free (a ceiling makes it lower, never as low as her own jump), and he lands only on ground the game
/// lets enemies walk on. In the air his place is this arc's instead of the navmesh's (NavMeshAgent.updatePosition off, as Enhanced
/// Combat AI's CIA agent jumps); the place moves in Tick, before the animation, the sword and the body are posed in Late like
/// everything else he does.
/// </summary>
internal static partial class NpcMelee
{
    // Metres to her: he leaps from more than the first, and no farther than the second (the user's numbers, 2026-12-29; from
    // nearer he throws a grenade). When she isn't looking at him the third is enough, after a grenade of his as well.
    private const float LeapFrom = 26f, LeapMost = 40f, LeapUnseen = 10f;
    private const float InView = 75f, ViewSlack = 8f;   // degrees off the middle of her view: up to there she's looking at him
    private const float LookedAway = 0.3f;              // seconds that she has to look away (not just a glance round)
    private const float LeapHigh = 5f, LeapLow = 3f;    // metres up, and at least (she jumps 2.7 m)
    private const float FarHigh = 30f, HighMore = 0.1f; // a longer leap than that goes so much higher for each metre more
    private const float LandOff = 1.7f;                 // he lands so far from her: the blade reaches 2 m
    private const float FarFor = 0.1f;                  // seconds she has to be that far away (a sprint takes him 4.5 m nearer in half a second)
    private const float GatherTime = 0.28f;             // in the knees, the sword going up
    private const float SlamTime = 0.2f, SlamHold = 0.3f; // the cut (Combo.PlungeCut), and how long the sword stays on the ground
    private const float FollowPart = 0.85f, FollowSpeed = 16f; // so much of the way he flies after her, his landing place moving at most so fast (m/s)
    private const float SlamAt = 0.7f;   // of the cut: the blade meets the ground
    private const float SlamWide = 1.9f; // metres round where it does: whoever stands on the ground there gets it too
    private const float SlamStep = 0.9f; // her feet higher above the ground than that: it goes by below her
    private const float Wide = 0.35f, Tall = 1.75f, FeetUp = 0.2f; // his body in the air (metres, for somebody of size 1)

    /// <summary>One leap, from the moment he gathers himself until the sword has come down.</summary>
    internal sealed class Leap
    {
        public Vector3 From, To, Aimed;  // on the ground; where he meant to land when he took off
        public float Top, Seconds;       // the height he gets to (in the level), and his time in the air
        public float At, RootUp;         // seconds since he took off; his transform above his feet
        public Vector3 Her, Pace;        // where she was last frame, and how she runs (m/s)
        public bool Flying, Landed, Slammed;
        public bool Holds;          // he follows her no more: he keeps facing that way until the slam is over
        public Quaternion Facing;

        /// <summary>His feet, t seconds after he took off: up like a jump, and down faster and faster.</summary>
        public Vector3 Place(float t)
        {
            float s = Mathf.Clamp01(t / Seconds);
            var p = Vector3.Lerp(From, To, s);
            float u = s < 0.5f ? 1f - s * 2f : s * 2f - 1f;
            p.y = s < 0.5f ? Top - (Top - From.y) * u * u : Top - (Top - To.y) * Mathf.Pow(u, 2.2f);
            return p;
        }
    }

    private static bool Leaping(Man m) => m.Act is Act.Gather or Act.Air || (m.Act == Act.Cut && m.Move == NpcMoves.Slam);

    // ------------------------------------------------------------------ when

    private static int _leapLogs, _noLeapLogs;
    private static float _noLeapSaid = -10f;

    /// <summary>In Update: she's far away and he could leap at her; the game's own shot waits for it then (his script asks for it all the time).</summary>
    private static bool WantsLeap(Man m)
    {
        if (!Plugin.Enabled.Value || !m.Whole || m.Leap is not null || m.Act is Act.Wind or Act.Cut || Throwing(m) || Shooting(m) || Time.time < m.NoLeapTill
            || !Fighting(m) || (Time.time < m.Until && !m.ForShots) || EnemyGuard.LeapWaits(m) > 0f)
        {
            m.FarAt = -1f;
            return false;
        }
        float far = Distance(m);
        if (far <= FromFor(m) || far > LeapMost)
        {
            m.FarAt = -1f;
            return false;
        }
        if (m.FarAt < 0f) m.FarAt = Time.time;
        if (Time.time < m.NextLeap) return false;
        m.Anim.SetBool("SHOTGUN", false); // (once it has begun he has to finish it)
        return Time.time >= m.FarAt + FarFor;
    }

    /// <summary>
    /// For other mods (Api.EnemyLeap): he has a leap, from more than <paramref name="from"/> metres away, in
    /// <paramref name="wait"/> seconds at the earliest. False: he has none, or there's no room for one here.
    /// </summary>
    public static bool Leaps(IntPtr enemy, out float from, out float wait)
    {
        from = LeapFrom;
        wait = 0f;
        if (!Plugin.Enabled.Value || !Men.TryGetValue(enemy, out var m) || !m.Whole || m.Failed || !Holds(m)) return false;
        from = FromFor(m);
        if (Time.time < m.NoRoomTill || (Util.Alive(m.Ec.currentTarget) && !IsHer(m.Ec.currentTarget))) return false; // (he only leaps at her)
        wait = Math.Max(EnemyGuard.LeapWaits(m), Math.Max(m.NextLeap, m.NoLeapTill) - Time.time);
        return true;
    }

    /// <summary>He leaps at her once she's farther away than that.</summary>
    private static float FromFor(Man m) => Unseen(m) ? LeapUnseen : LeapFrom;

    /// <summary>She isn't looking his way, and not just for a moment. (Her view is the camera's, in third person as well: the user's choice.)</summary>
    private static bool Unseen(Man m)
    {
        if (m.LookFrame != Time.frameCount)
        {
            m.LookFrame = Time.frameCount;
            var ahead = Special.ViewForward(Refs.Movement);
            var to = m.Ec.transform.position - Refs.Movement.transform.position;
            ahead.y = to.y = 0f;
            // (Looking straight up or down doesn't say which way: as before.)
            if (ahead.sqrMagnitude > 0.01f && to.sqrMagnitude > 0.01f)
            {
                bool looks = Vector3.Angle(ahead, to) < InView + (m.AwaySince < 0f ? ViewSlack : -ViewSlack);
                if (looks) m.AwaySince = -1f;
                else if (m.AwaySince < 0f) m.AwaySince = Time.time;
            }
        }
        return m.AwaySince >= 0f && Time.time - m.AwaySince >= LookedAway;
    }

    /// <summary>He's fighting her (or running up to her: his own script has him "flee" then).</summary>
    private static bool Fighting(Man m)
    {
        var target = m.Ec.currentTarget;
        return Util.Alive(target) && !Refs.Health.dead && IsHer(target) && InFight(m);
    }

    /// <summary>It's her he fights, not another NPC.</summary>
    internal static bool FightsHer(Man m) => Util.Alive(m.Ec.currentTarget) && IsHer(m.Ec.currentTarget);

    /// <summary>It's her, or a point on her that he aims at.</summary>
    private static bool IsHer(Transform target)
    {
        var her = Refs.Movement.transform;
        if (target.Pointer == her.Pointer || Util.IsUnder(target, her)) return true;
        return (target.position - her.position).sqrMagnitude <= 4f && Whom(target) is null;
    }

    /// <summary>He's fighting somebody, her or anyone else.</summary>
    internal static bool InFight(Man m) =>
        Util.Alive(m.Ec.currentTarget)
        && (m.Ec.status == EnemyController.AIStatus.attacking || (m.Ec.status == EnemyController.AIStatus.fleeing && m.Anim.GetBool("RUN")));

    /// <summary>He needs his guard for so many seconds: a leap he was about to make he doesn't. (In the air already: too late for that.)</summary>
    public static void StayDown(Man m, float seconds)
    {
        if (m.Leap is { Flying: false, Landed: false }) m.Leap = null;
        m.NextLeap = Math.Max(m.NextLeap, Time.time + seconds);
    }

    /// <summary>In Update, before the animation: begins a leap, and moves him through the air.</summary>
    private static void LeapTick(Man m, float dt)
    {
        if (m.Leap is { } leap)
        {
            Halt(m);
            if (leap.Flying) Fly(m, leap, dt);
            return;
        }
        if (!WantsLeap(m)) return;
        if (Shaken(m) || m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash == GameShot || !Plan(m, out leap)) return;
        if (!m.On) Take(m);
        m.Leap = leap;
        m.Left = 0;
        m.Back = false;
        Enter(m, Act.Gather);
        Halt(m);
    }

    private static bool NoLeap(Man m, string why, bool room = false)
    {
        m.NextLeap = Time.time + 0.15f;
        if (!room) m.NoRoomTill = Time.time + 2.5f;
        if (_noLeapLogs < 20 && Time.time - _noLeapSaid > 5f)
        {
            _noLeapLogs++;
            _noLeapSaid = Time.time;
            Plugin.L.LogInfo($"{m.Ec.gameObject.name}: she's {Distance(m):F0} m away, but he can't leap at her: {why}.");
        }
        return false;
    }

    // ------------------------------------------------------------------ where to

    private static readonly float[] LandAngles = { 0f, 30f, -30f, 60f, -60f };

    /// <summary>The leap from where he stands to where she is now; false: there's none.</summary>
    private static bool Plan(Man m, out Leap leap)
    {
        leap = null;
        var agent = m.Ec.agent;
        if (!Util.Alive(agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return NoLeap(m, "he isn't on the game's ground");
        if (!Util.Alive(m.Ik.animator) || !m.Ik.animator.enabled) return NoLeap(m, "his animation is off");
        var root = m.Ec.transform.position;
        float size = Size(m);
        if (!NavMesh.SamplePosition(root + Vector3.down * (agent.baseOffset * size), out NavMeshHit under, 1f, agent.areaMask))
            return NoLeap(m, "there's no ground under him");
        if (!HerFeet(m, out var her)) return NoLeap(m, "there's no ground under her");
        var from = under.position;
        if (Blocked(m, from + Vector3.up * (1.6f * size), her + Vector3.up * 1.3f)) return NoLeap(m, "he doesn't see her", true);
        if (!LandAt(m, from, her, out var to)) return NoLeap(m, "no place to land in front of her");
        float up = to.y - from.y;
        if (up > 4f || up < -10f) return NoLeap(m, $"she's {Math.Abs(up):F0} m {(up > 0f ? "above" : "below")} him");

        var way = to - from;
        way.y = 0f;
        leap = new Leap
        {
            From = from, To = to, Aimed = to, Her = her, RootUp = root.y - from.y,
            Seconds = 1f + 0.025f * Math.Max(0f, way.magnitude - 8f),
        };
        for (float high = LeapHigh + HighMore * Math.Max(0f, way.magnitude - FarHigh); high >= LeapLow - 0.01f; high -= 0.5f)
        {
            leap.Top = Math.Max(from.y, to.y) + high;
            if (Free(m, leap, 0f)) return true;
        }
        leap = null;
        return NoLeap(m, "something is in the way, or the ceiling is too low");
    }

    /// <summary>The ground below her (she may be in the middle of a jump of her own).</summary>
    private static bool HerFeet(Man m, out Vector3 feet)
    {
        feet = default;
        if (!Her(out var low, out _, out _)) return false;
        if (!Down(m, low + Vector3.up * 0.3f, 6f, out var hit)) return false;
        feet = hit.point;
        return true;
    }

    /// <summary>A place in front of her that enemies can stand on, on the side he comes from.</summary>
    private static bool LandAt(Man m, Vector3 from, Vector3 her, out Vector3 to)
    {
        to = default;
        var back = from - her;
        back.y = 0f;
        if (back.sqrMagnitude < 0.01f) return false;
        back.Normalize();
        foreach (float angle in LandAngles)
        {
            var want = her + Quaternion.AngleAxis(angle, Vector3.up) * back * LandOff;
            if (!NavMesh.SamplePosition(want, out NavMeshHit hit, 1.2f, m.Ec.agent.areaMask)) continue;
            var off = hit.position - her;
            float down = off.y;
            off.y = 0f;
            if (off.magnitude < LandOff - 0.5f || off.magnitude > LandOff + 0.3f || Math.Abs(down) > 1f) continue;
            if (Blocked(m, hit.position + Vector3.up * 1.2f, her + Vector3.up * 1.2f)) continue; // (a wall between them)
            if (!Joined(hit.position, her, m.Ec.agent.areaMask)) continue;
            to = hit.position;
            return true;
        }
        return false;
    }

    private static NavMeshPath _way;

    /// <summary>There's a way to her from there (not on the far side of a fence, on a piece of ground of its own).</summary>
    private static bool Joined(Vector3 land, Vector3 her, int mask)
    {
        if (!NavMesh.SamplePosition(her, out NavMeshHit at, 1f, mask)) return true; // (she's standing on something)
        if (!NavMesh.Raycast(land, at.position, out _, mask)) return true;
        _way ??= new NavMeshPath();
        return NavMesh.CalculatePath(land, at.position, mask, _way) && _way.status == NavMeshPathStatus.PathComplete;
    }

    private static float Size(Man m) => m.Ec.transform.lossyScale.y is var y and > 0.5f and < 3f ? y : 1f;

    /// <summary>Nothing in his way through the air, from t seconds after he takes off.</summary>
    private static bool Free(Man m, Leap leap, float t)
    {
        float size = Size(m), length = (leap.To - leap.From).magnitude + 2f * (leap.Top - Math.Min(leap.From.y, leap.To.y));
        float step = Math.Max(0.01f, leap.Seconds * Mathf.Clamp(length / 100f, 0.4f, 0.65f) / length); // (he's 0.7 m wide)
        for (t += step; t < leap.Seconds; t += step)
        {
            var p = leap.Place(t);
            Vector3 low = p + Vector3.up * (FeetUp + Wide), high = p + Vector3.up * (Tall * size - Wide);
            if (Physics.CheckCapsule(low, high, Wide, Solid(m), QueryTriggerInteraction.Ignore) && Walls(low, high)) return false;
        }
        return true;
    }

    /// <summary>What was touched there is part of the level, not somebody, or something loose that he knocks away.</summary>
    private static bool Walls(Vector3 low, Vector3 high)
    {
        foreach (var col in Physics.OverlapCapsule(low, high, Wide, _solid, QueryTriggerInteraction.Ignore))
            if (Util.Alive(col) && !Loose(col)) return true;
        return false;
    }

    private static bool Loose(Collider col)
    {
        var body = col.attachedRigidbody;
        if (Util.Alive(body) && !body.isKinematic) return true;
        return Util.IsUnder(col.transform, Refs.Movement.transform) || Util.Alive(col.GetComponentInParent<HealthScript>());
    }

    private static bool Blocked(Man m, Vector3 a, Vector3 b)
    {
        var way = b - a;
        float far = way.magnitude;
        way /= Math.Max(far, 0.01f);
        for (int i = 0; i < 4 && far > 0.05f; i++)
        {
            if (!Physics.Raycast(a, way, out RaycastHit hit, far, Solid(m), QueryTriggerInteraction.Ignore)) return false;
            if (!Util.Alive(hit.collider) || !Loose(hit.collider)) return true;
            a = hit.point + way * 0.05f;
            far -= hit.distance + 0.05f;
        }
        return false;
    }

    private static bool Down(Man m, Vector3 from, float reach, out RaycastHit hit)
    {
        for (int i = 0; i < 4 && reach > 0.02f; i++)
        {
            if (!Physics.Raycast(from, Vector3.down, out hit, reach, Solid(m), QueryTriggerInteraction.Ignore)) return false;
            if (Util.Alive(hit.collider) && !Loose(hit.collider)) return true;
            reach -= hit.distance + 0.02f;
            from = hit.point + Vector3.down * 0.02f;
        }
        hit = default;
        return false;
    }

    private static int _solid;

    /// <summary>The layers nobody gets through: those that block the game's enemies' sight, without the ones people are on, and glass.</summary>
    private static int Solid(Man m)
    {
        if (_solid != 0) return _solid;
        var senses = m.Ec.AIC;
        int sight = Util.Alive(senses) ? senses.raycastLayers.value : 0, people = 1 << m.Ec.gameObject.layer | 1 << Refs.Movement.gameObject.layer, glass = 0;
        if (sight == 0) sight = Physics.DefaultRaycastLayers;
        for (int i = 1; i < 32; i++)
        {
            var name = LayerMask.LayerToName(i)?.ToLowerInvariant();
            if (string.IsNullOrEmpty(name)) continue;
            if (name.StartsWith("ai", StringComparison.Ordinal) || name.Contains("player") || name.Contains("gore") || name.Contains("thrown")
                || name.Contains("ragdoll") || name.Contains("ignore raycast")) people |= 1 << i;
            else if (name.Contains("glass") || name.Contains("walkable") || name.Contains("transparent")) glass |= 1 << i;
        }
        _solid = sight & ~(people & ~1) | glass;
        return _solid;
    }

    // ------------------------------------------------------------------ in the air

    /// <summary>He has gathered himself: off he goes, to where she is by now. False: there's no way any more.</summary>
    private static bool TakeOff(Man m)
    {
        if (!Plan(m, out var leap))
        {
            m.Leap = null;
            return false;
        }
        m.Leap = leap;
        leap.Flying = true;
        m.Ec.agent.updatePosition = false;
        Airborne(m, true);
        if (_leapLogs++ < 30)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} leaps at her from {Distance(m):F1} m away: {leap.Top - Math.Max(leap.From.y, leap.To.y):F1} m high, {leap.Seconds:F2} s in the air.");
        return true;
    }

    private static void Fly(Man m, Leap leap, float dt)
    {
        leap.At += dt;
        m.FightAt = Time.time;
        // (The way into the jump, in case the animator didn't take being told: left on, it would start over and over.)
        if (leap.At > 0.15f && Util.Alive(m.Ec.anim)) m.Ec.anim.SetBool("Jumping", false);
        if (leap.At < leap.Seconds * FollowPart && HerFeet(m, out var her))
        {
            if (dt > 0f) leap.Pace = Vector3.Lerp(leap.Pace, Vector3.ClampMagnitude((her - leap.Her) / dt, 11f), Math.Min(1f, dt * 12f));
            leap.Her = her;
            var ahead = leap.Pace * (leap.Seconds - leap.At + SlamTime * SlamAt);
            ahead.y = 0f;
            if (LandAt(m, leap.From, her + ahead, out var to) || LandAt(m, leap.From, her, out to)) Follow(m, leap, to, dt);
        }
        if (!leap.Holds && leap.At >= leap.Seconds * FollowPart)
        {
            leap.Holds = true;
            leap.Facing = m.Ec.transform.rotation;
        }
        if (leap.At < leap.Seconds)
        {
            m.Ec.transform.position = leap.Place(leap.At) + Vector3.up * leap.RootUp;
            return;
        }
        Touchdown(m, leap);
    }

    /// <summary>His landing place goes along with her, if the way there is free.</summary>
    private static void Follow(Man m, Leap leap, Vector3 to, float dt)
    {
        var before = leap.To;
        leap.To = Vector3.MoveTowards(before, to, FollowSpeed * dt);
        if (leap.To.y > leap.Top - 1f || !Free(m, leap, leap.At)) leap.To = before;
    }

    /// <summary>Back on the ground: he's the navmesh's again, and the game looks for his way from there.</summary>
    private static void Touchdown(Man m, Leap leap)
    {
        leap.Flying = false;
        leap.Landed = true;
        Airborne(m, false);
        var up = Vector3.up * leap.RootUp;
        var agent = m.Ec.agent;
        m.Ec.transform.position = leap.To + up;
        if (!Util.Alive(agent)) return;
        if (agent.isActiveAndEnabled)
        {
            agent.Warp(leap.To + up); // (puts his transform right there, and looks for the navmesh below)
            if (!agent.isOnNavMesh)
            {
                Plugin.L.LogWarning($"{m.Ec.gameObject.name} couldn't land at {leap.To}: back to where he jumped off.");
                agent.Warp(leap.From + up);
            }
        }
        agent.updatePosition = true;
        m.Ec.sampledPosition = new Vector3(0f, -9999f, 0f); // (it only looks for a way again when he's sent somewhere else)
    }

    /// <summary>The leap is over before its end: he was killed or knocked out in the air (the game has switched his navigation off then), or lost his sword.</summary>
    private static void EndLeap(Man m)
    {
        var leap = m.Leap;
        m.Leap = null;
        if (leap is null || !leap.Flying || !Util.Alive(m.Ec)) return;
        if (Util.Alive(m.Hp) && !m.Hp.dead && !m.Hp.unconcious && !m.Hp.fallen)
        {
            Touchdown(m, leap);
            return;
        }
        Airborne(m, false);
        var agent = m.Ec.agent;
        if (!Util.Alive(agent)) return;
        var at = m.Ec.transform.position;
        agent.updatePosition = true;
        m.Ec.transform.position = at;
    }

    private static void Halt(Man m)
    {
        var agent = m.Ec.agent;
        if (!Util.Alive(agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        agent.speed = 0f;
        agent.velocity = Vector3.zero;
    }

    private delegate byte StateThere(IntPtr animator, int layer, int state);
    private static StateThere _hasState; // (Animator.HasState: BepInEx's wrapper of it may say yes for no)
    private static readonly int JumpState = Animator.StringToHash("LegLayer.New State"), StandState = Animator.StringToHash("LegLayer.Blend Tree");

    /// <summary>His legs: the enemies' animator has a jump that nothing in the game uses (Enhanced Combat AI's agent does).</summary>
    private static void Airborne(Man m, bool on)
    {
        var anim = m.Ec.anim;
        if (!Util.Alive(anim)) return;
        anim.SetBool("Jumping", on);
        anim.SetBool("InAir", on);
        if (!anim.isActiveAndEnabled || anim.layerCount < 2) return;
        _hasState ??= IL2CPP.ResolveICall<StateThere>("UnityEngine.Animator::HasState");
        int state = on ? JumpState : StandState;
        if (_hasState(anim.Pointer, 1, state) != 0) anim.CrossFadeInFixedTime(state, on ? 0.06f : 0.1f, 1, on ? 0.12f : 0f);
    }

    // ------------------------------------------------------------------ his poses in it

    /// <summary>In his knees, the sword on its way up over his head.</summary>
    private static Shape Gathered(Man m)
    {
        var shape = ShapeOf(m.Who, m.Who.Moves[NpcMoves.Slam], 0, 0f);
        shape.Weight.y += 0.3f;
        shape.Lean += 14f;
        return shape;
    }

    private static Shape Gather(Man m, float dt)
    {
        m.T = Math.Min(1f, m.T + dt / GatherTime);
        var now = Blend(m.From, Gathered(m), Ease(m.T));
        if (m.T < 1f) return now;
        m.Now = now;
        if (TakeOff(m)) Enter(m, Act.Air);
        else Enter(m, Act.Stance);
        return now;
    }

    private static Shape InAir(Man m, float dt)
    {
        m.T = Math.Min(1f, m.T + dt / 0.15f);
        var now = Blend(m.From, ShapeOf(m.Who, m.Who.Moves[NpcMoves.Slam], 0, 0f), Ease(m.T));
        if (m.Leap is { Flying: true }) return now;
        // He has landed: down it comes.
        m.Now = now;
        m.Aim = 0f;
        m.Move = NpcMoves.Slam;
        m.Row = m.Left = 1;
        Enter(m, Act.Cut);
        CutStarts(m);
        Sound(m, SwingSounds.Pick() ?? m.Whoosh);
        var hb = m.Ec.hitBoxes;
        if (Util.Alive(hb) && Util.Alive(hb.audio) && Util.Alive(hb.thud)) hb.audio.PlayOneShot(hb.thud, 0.8f); // (his weight)
        return now;
    }

    /// <summary>The blade meets the ground: the same burst as hers (Plunge.Slam).</summary>
    private static void SlamDown(Man m)
    {
        var leap = m.Leap;
        if (leap is null || leap.Slammed) return;
        leap.Slammed = true;
        try
        {
            var ahead = m.Ec.transform.forward;
            ahead.y = 0f;
            ahead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : Vector3.forward;
            var tip = m.Root.TransformPoint(m.Who.Pommel + m.Who.Along * m.Who.Length);
            var feet = leap.To;
            string what = "nothing";
            if (Down(m, new Vector3(tip.x, Math.Max(tip.y, feet.y) + 0.6f, tip.z), 2.5f, out var hit) || Down(m, feet + ahead * 1.2f + Vector3.up, 3f, out hit))
            {
                var impact = Plunge.Burst(hit, ahead, out what);
                Sound(m, impact);
                Shock(m, hit.point);
            }
            if (_leapLogs <= 30)
                Plugin.L.LogInfo($"{m.Ec.gameObject.name} lands {Distance(m):F1} m from her, {(leap.To - leap.Aimed).magnitude:F1} m from where he first aimed; the slam on {what} {(m.Dodged ? "is dodged" : m.Struck ? "gets her" : "misses her")}.");
        }
        catch (Exception e) { Util.Warn("npc-slam", e); }
    }

    /// <summary>The blow through the ground: whoever stands near where the blade came down and hasn't been met by it gets the same, once.</summary>
    private static void Shock(Man m, Vector3 at)
    {
        if (!m.Struck && Her(out var low, out var high, out float radius) && Shaken(m, at, low + Vector3.down * radius, (low + high) * 0.5f))
            Hurt(m, low);
        foreach (var col in Physics.OverlapSphere(at, SlamWide + 0.3f, 1 << 18, QueryTriggerInteraction.Ignore))
        {
            if (!Util.Alive(col)) continue;
            var hs = col.GetComponentInParent<HealthScript>();
            if (!Util.Alive(hs) || hs.isPlayer || hs.dead || hs.Pointer == m.Hp.Pointer || m.Others.Contains(hs.Pointer) || Friends(m, hs)) continue;
            var body = col.bounds;
            if (Shaken(m, at, body.center + Vector3.down * body.extents.y, body.center)) HurtOther(m, hs, body.center);
        }
    }

    /// <summary>The ground shakes under those feet: near enough, not in the air, and no wall in between.</summary>
    private static bool Shaken(Man m, Vector3 at, Vector3 feet, Vector3 middle)
    {
        var to = feet - at;
        float up = to.y;
        to.y = 0f;
        return to.magnitude <= SlamWide && up < SlamStep && up > -SlamStep && !Blocked(m, at + Vector3.up * 0.5f, middle);
    }

    /// <summary>The slam's cut is over: the sword stays down a moment (her chance), and it takes him a while until he strikes or leaps again.</summary>
    private static void AfterSlam(Man m)
    {
        SlamDown(m);
        m.Leap = null;
        m.NextLeap = Time.time + UnityEngine.Random.Range(3f, 5f);
        Enter(m, Act.Stance);
        m.T = -SlamHold / BackTime;
        m.Wait = SlamHold + UnityEngine.Random.Range(0.5f, 0.9f);
    }
}
