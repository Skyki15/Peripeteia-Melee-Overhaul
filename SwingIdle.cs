using System;
using UnityEngine;

namespace MeleeOverhaul;

internal static partial class Swing
{
    private static bool _idleLogged;

    /// <summary>
    /// CameraPivot.LateUpdate postfix, after the carry: the Katana in its sheath, her hands free, each hand goes where
    /// the Katana editor put it (KatanaHands: in her body's frame from her hips bone, turned from the game's own hand,
    /// as much as its blend says), e.g. her left hand resting on the sheath. Nothing while the blends are 0.
    /// </summary>
    public static void IdleHands(CameraPivot cp)
    {
        float wr = KatanaHands.IdleRightBlend, wl = KatanaHands.IdleLeftBlend;
        if (wr <= 0f && wl <= 0f) return;
        if (!Plugin.Enabled.Value || !Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        if (!Block.KatanaInHand || !Iai.Sheathed || Combo.Driving || Block.Blocking || Special.Now != Special.Kind.None) return;
        // As far as her arms are let go of the armed pose (they hang once it's sheathed).
        float relaxed = Patches.Relaxed;
        if (relaxed <= 0.001f || !Bones() || !Util.Alive(_hips)) return;
        Quaternion body;
        var b = Sheath.BodyRotation;
        if (b is not null) body = b.Value;
        else if (!Carry.BodyFrame(out body)) return;
        var up = Vector3.up;
        var right = body * Vector3.right;
        try
        {
            if (wr > 0f) IdleHand(_upperArm, _lowerArm, _hand, KatanaHands.IdleRight, KatanaHands.IdleRightTurn, wr * relaxed,
                                   body, -up + right * 0.5f, KatanaHands.IdleRightElbow);
            if (wl > 0f && Carry.LeftArmBones(out var lu, out var ll, out var lh))
                IdleLeftOnSheath(lu, ll, lh, wl * relaxed, body, -up - right * 0.5f);
            if (!_idleLogged)
            {
                _idleLogged = true;
                Plugin.L.LogInfo($"Katana sheathed idle: hands placed (right {wr:F2} at {V(KatanaHands.IdleRight)}, " +
                                 $"left {wl:F2} at {V(KatanaHands.IdleLeft)}).");
            }
        }
        finally { Seal(); }
    }

    private static Quaternion _leftBase = Quaternion.identity; // her left hand's own turn on the sheath, in her body
    private static bool _haveLeftBase, _leftBaseLogged;

    /// <summary>
    /// The sheathed idle's left hand (1.18.0): where the Katana editor puts it, but counted from the sheath
    /// (Sheath.LeftGrip), so it stays on it while a pose's move of the sheath eases back. Resting there, her hand's own
    /// turn is noted for the one-handed moves, which hold the sheath the same way (LeftFree).
    /// </summary>
    private static void IdleLeftOnSheath(Transform upper, Transform lower, Transform hand, float w, Quaternion body, Vector3 hint)
    {
        if (!Util.Alive(upper) || !Util.Alive(lower) || !Util.Alive(hand)) return;
        w = Math.Clamp(w, 0f, 1f);
        var hb = Sheath.HipBody;
        if (hb is not null)
        {
            var inBody = Quaternion.Inverse(hb.Value) * hand.rotation;
            if (Sheath.LeftGrip(inBody, Vector3.zero, Vector3.zero, out var pos, out var rot, out _))
            {
                if (w >= 0.99f) NoteLeftBase(inBody);
                Reach(upper, lower, hand, Vector3.Lerp(hand.position, pos, w), Quaternion.Slerp(hand.rotation, rot, w), hint, 1f,
                      -KatanaHands.IdleLeftElbow * w);
                return;
            }
        }
        IdleHand(upper, lower, hand, KatanaHands.IdleLeft, KatanaHands.IdleLeftTurn, w, body, hint, -KatanaHands.IdleLeftElbow);
    }

    /// <summary>Her left hand's own turn while it rests on the sheath (the game's, in her body; smoothed over walking).</summary>
    private static void NoteLeftBase(Quaternion inBody)
    {
        _leftBase = _haveLeftBase ? Quaternion.Slerp(_leftBase, inBody, 1f - MathF.Exp(-Time.deltaTime * 3f)) : inBody;
        if (!_haveLeftBase && !_leftBaseLogged)
        {
            _leftBaseLogged = true;
            Plugin.L.LogInfo("Katana: her left hand's hold on the sheath noted (in the one-handed moves it stays on the sheath).");
        }
        _haveLeftBase = true;
    }

    private static void IdleHand(Transform upper, Transform lower, Transform hand, Vector3 place, Vector3 turn, float w,
                                 Quaternion body, Vector3 elbowHint, float swivel)
    {
        if (!Util.Alive(upper) || !Util.Alive(lower) || !Util.Alive(hand)) return;
        w = Math.Clamp(w, 0f, 1f);
        var target = Vector3.Lerp(hand.position, _hips.position + body * place, w);
        var turned = body * Quaternion.Euler(turn) * Quaternion.Inverse(body) * hand.rotation;
        var rot = Quaternion.Slerp(hand.rotation, turned, w);
        Reach(upper, lower, hand, target, rot, elbowHint, 1f, swivel * w);
    }
}
