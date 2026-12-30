using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Iskander walks about with the shotgun in his hand (1.5.11, the user's wish, 2026-12-29). Where to, Enhanced Combat AI says (nearer to
/// her, then round her); without it the game's own script does, which has him run up to her.
///
/// The game's own walk is 1 m/s, a stroll. Its walking animation keeps up with 2 m/s, but EnemyController.Update mixes the legs of a run
/// into it from 1.01 m/s on (0.5 + 0.5 x speed / agentSpeed in the blend, where 0.5 is a walk and 1 a run). So right after it, before the
/// animation, his pace is set and his legs go back to walking.
/// </summary>
internal static partial class NpcMelee
{
    private const float WalkPace = 2f;    // metres a second with the gun in his hand
    private const float Brakes = 25f;     // m/s per second: he slows down to that
    private const float WalkLegs = 0.5f;  // where the walk is in the animation's blend
    private const float LegsSlow = 10f;   // per second: out of a run his legs get there as fast as he slows down

    private static int _tick, _walkTick = -1; // counts Tick; the last one in which somebody walked like that

    /// <summary>In Update: this frame he walks with it.</summary>
    private static void Walks(Man m, Shotgun s)
    {
        var agent = m.Ec.agent;
        if (!Util.Alive(agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        if (s.WalkTick != _tick - 1) s.Legs = Math.Max(WalkLegs, m.Ec.setspeedVec.magnitude); // (he begins)
        s.WalkTick = _walkTick = _tick;
        s.Pace = Mathf.MoveTowards(s.Pace, WalkPace, Brakes * Time.deltaTime);
        s.Legs = Mathf.Lerp(s.Legs, WalkLegs, 1f - Mathf.Exp(-LegsSlow * Time.deltaTime));
        if (agent.speed > s.Pace) agent.speed = s.Pace;
        var v = agent.velocity;
        if (v.sqrMagnitude > s.Pace * s.Pace) agent.velocity = v.normalized * s.Pace;
    }

    /// <summary>Right after the game's own update of an enemy (EnemyController.Update, which may come before or after Tick).</summary>
    internal static void AfterGame(EnemyController ec)
    {
        if (_walkTick != _tick || !Men.TryGetValue(ec.Pointer, out var m) || m.Shot is not { } s || s.WalkTick != _tick) return;
        var agent = ec.agent;
        if (!Util.Alive(agent) || !agent.isActiveAndEnabled) return;
        if (ec.agentSpeed > 0.01f) agent.speed = s.Pace; // (0: he's to stand still)
        var legs = ec.setspeedVec;
        if (legs.sqrMagnitude <= s.Legs * s.Legs) return;
        legs = legs.normalized * s.Legs;
        ec.setspeedVec = ec.prevsetspeed = legs;
        var anim = ec.anim; // (m.Anim is the sword's)
        if (!Util.Alive(anim)) return;
        anim.SetFloat(ec.vertHash, legs.x);
        anim.SetFloat(ec.horHash, legs.y);
    }
}
