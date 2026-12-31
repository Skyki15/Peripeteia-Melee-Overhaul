using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// A swordsman throws a grenade (1.5.8, the user's wish, 2026-12-26: Iskander carries them all over him). Whether, where to and
/// when is another mod's business, and the grenade too (Enhanced Combat AI, Api.EnemyThrows). From here comes his body: his left
/// hand lets go of the hilt, fetches one at his belt, goes back over his shoulder and throws, and takes hold of the hilt again;
/// the sword stays in his right hand. He does nothing else meanwhile: no slash, no guard, no shot, no leap.
/// </summary>
internal static partial class NpcMelee
{
    private const float ThrowThrough = 0.14f, ThrowBack = 0.42f; // seconds after he has let go of it: the arm swung through, the hand back on the hilt
    private const float FetchPart = 0.36f, LiftPart = 0.55f, CockPart = 0.8f; // of the time until then: the hand at his belt, before his shoulder, behind it
    private const float ThrowLeast = 0.4f;                       // seconds until he lets go, at least
    private const float ThrowSpace = 3.5f;                       // metres: somebody so near, and he takes the sword in both hands again
    private const float ArmHome = 0.2f;                          // seconds: a throw broken off

    /// <summary>His left arm off the sword.</summary>
    internal struct FreeArm
    {
        public float Off;       // 0: the hand is on the hilt .. 1: it's at At
        public Vector3 At;      // from his left shoulder, seen along the way he faces (for an arm of PoseArm)
        public Vector3 Pole;    // where the elbow goes
        public float Twist, Lean; // his chest, on top of the pose he's in
    }

    private static readonly FreeArm
        Fetch = new() { Off = 1f, At = new(0.12f, -0.4f, 0.2f), Pole = new(-0.75f, -0.35f, -0.35f), Twist = -14f, Lean = 3f },
        Lift = new() { Off = 1f, At = new(-0.1f, -0.02f, 0.26f), Pole = new(-0.8f, -0.45f, -0.1f), Twist = -32f, Lean = 0f },
        Cocked = new() { Off = 1f, At = new(-0.26f, 0.24f, -0.16f), Pole = new(-0.85f, -0.4f, 0.25f), Twist = -50f, Lean = -4f },
        LetGo = new() { Off = 1f, At = new(-0.02f, 0.36f, 0.38f), Pole = new(-0.85f, -0.45f, 0.1f), Twist = -14f, Lean = 7f },
        Swung = new() { Off = 1f, At = new(0.1f, -0.12f, 0.5f), Pole = new(-0.75f, -0.6f, -0.1f), Twist = 0f, Lean = 9f },
        Home = new() { Off = 0f, At = new(0.1f, -0.12f, 0.5f), Pole = new(-0.75f, -0.6f, -0.1f) };

    private static int _throwLogs;

    private static bool Throwing(Man m) => Time.time < m.ThrowAt + m.ThrowGo + ThrowBack;

    /// <summary>
    /// For other mods (Api.EnemyThrows): he begins to throw something to <paramref name="to"/> now and lets go of it in
    /// <paramref name="release"/> seconds; for <paramref name="noLeap"/> seconds he doesn't leap (into it). False: he can't just now.
    /// </summary>
    public static bool Throw(IntPtr enemy, Vector3 to, float release, float noLeap)
    {
        if (!Plugin.Enabled.Value || !Refs.InLevel || !Men.TryGetValue(enemy, out var m) || !m.Whole || m.Failed || !Holds(m)) return false;
        if (EditMove >= 0 && ReferenceEquals(m, EditMan)) return false;
        if (m.Leap is not null || m.Catches || Shaken(m) || Shooting(m) || Distance(m) < ThrowSpace) return false;
        if ((m.On && m.Act is not (Act.Stance or Act.Guard)) || m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash == GameShot) return false;
        if (m.Act == Act.Guard && Time.time < m.Until && !m.ForShots) return false; // (it's up against a blow)
        m.Until = Math.Min(m.Until, Time.time);
        m.ThrowAt = Time.time;
        m.ThrowGo = Math.Max(ThrowLeast, release);
        m.ThrowTo = to;
        m.ArmFrom = m.Arm;
        if (m.Arm.Off <= 0f) m.ArmFrom = Fetch with { Off = 0f, Twist = 0f, Lean = 0f };
        m.NoLeapTill = Math.Max(m.NoLeapTill, Time.time + noLeap);
        if (_throwLogs++ < 20)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} throws something, {(to - m.Ec.transform.position).magnitude:F0} m ({Doing(m)}; no leap for {noLeap:F1} s).");
        return true;
    }

    /// <summary>For other mods (Api.EnemyHoldsLeap): no leap for so many seconds from now on (0: he may).</summary>
    public static void HoldLeap(IntPtr enemy, float seconds)
    {
        if (Men.TryGetValue(enemy, out var m)) m.NoLeapTill = seconds > 0f ? Time.time + seconds : -10f;
    }

    /// <summary>Every frame: where his left arm is on its way.</summary>
    private static void MoveArm(Man m, float dt)
    {
        if (Throwing(m) && (Shaken(m) || m.Leap is not null || Distance(m) < ThrowSpace)) m.ThrowAt = -10f;
        if (Throwing(m))
        {
            m.Arm = ArmAt(m, Time.time - m.ThrowAt);
            return;
        }
        if (m.Arm.Off <= 0f) return;
        float to = Math.Max(0f, m.Arm.Off - dt / ArmHome), k = to / m.Arm.Off;
        m.Arm.Off = to;
        m.Arm.Twist *= k;
        m.Arm.Lean *= k;
    }

    private static FreeArm ArmAt(Man m, float t)
    {
        float go = m.ThrowGo, fetch = go * FetchPart, lift = go * LiftPart, cocked = go * CockPart;
        if (t < fetch) return Mix(m.ArmFrom, Fetch, Ease(t / fetch));
        float s;
        if (t < lift)
        {
            s = (t - fetch) / (lift - fetch);
            return Mix(Fetch, Lift, s * s);
        }
        if (t < cocked)
        {
            s = 1f - (t - lift) / (cocked - lift);
            return Mix(Lift, Cocked, 1f - Mathf.Pow(s, 1.5f));
        }
        if (t < go)
        {
            s = (t - cocked) / (go - cocked);
            return Mix(Cocked, LetGo, s * s);
        }
        if (t < go + ThrowThrough)
        {
            s = 1f - (t - go) / ThrowThrough;
            return Mix(LetGo, Swung, 1f - s * s);
        }
        return Mix(Swung, Home, Ease((t - go - ThrowThrough) / (ThrowBack - ThrowThrough)));
    }

    private static FreeArm Mix(in FreeArm a, in FreeArm b, float t) => new()
    {
        Off = Mathf.Lerp(a.Off, b.Off, t), At = Vector3.Slerp(a.At, b.At, t), Pole = Vector3.Slerp(a.Pole, b.Pole, t),
        Twist = Mathf.Lerp(a.Twist, b.Twist, t), Lean = Mathf.Lerp(a.Lean, b.Lean, t),
    };
}
