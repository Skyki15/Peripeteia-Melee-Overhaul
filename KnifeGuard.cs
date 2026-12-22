using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// With a knife drawn her left hand comes up as a guard, after the user's reference picture: open, raised in front
/// of her at the lower left, the palm toward the front and a little inward, the fingers up. After the animation
/// (CameraPivot.LateUpdate postfix, after the sabre code has posed her right arm), the left arm is bent to reach that
/// point (two-bone IK from the shoulder) and the hand turned there. It eases in when the knife comes out and back
/// down when it's put away. (Her left arm is otherwise relaxed while a one-handed blade is drawn, Patches.)
/// </summary>
internal static class KnifeGuard
{
    private static float _w; // 0 = her own pose, 1 = the guard

    // Where the hand goes, from her left shoulder, in her facing (x toward her middle, y up, z forward), metres.
    private static readonly Vector3 HandFromShoulder = new(0.13f, -0.24f, 0.36f);
    // Which way the fingers point and the palm faces, in her facing (x right, y up, z forward).
    private static readonly Vector3 Fingers = new(0.2f, 0.8f, 0.55f);
    private static readonly Vector3 Palm = new(0.45f, -0.05f, 0.9f);

    public static void Late(CameraPivot cp)
    {
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        bool want = Plugin.Enabled.Value && Plugin.KnifeGuardHand.Value && Block.KnifeDrawn && !Refs.Health.dead && !Refs.Busy();
        _w = Mathf.MoveTowards(_w, want ? 1f : 0f, Time.deltaTime / 0.25f);
        if (_w <= 0.001f) return;
        if (!Carry.LeftArmBones(out var upper, out var lower, out var hand)) return;
        var ik = Carry.PlayerIK;
        if (Util.Alive(ik) && (ik.leftGrab || ik.Shimmy)) return; // grabbing or climbing: the game's hand

        var cam = Util.Alive(cp.AttachedCam) ? cp.AttachedCam.transform : Camera.main?.transform;
        if (cam is null || !Util.Alive(cam)) return;
        var f = new Vector3(cam.forward.x, 0f, cam.forward.z);
        if (f.sqrMagnitude < 1e-4f) f = Refs.Movement.transform.forward;
        var yaw = Quaternion.LookRotation(f.normalized, Vector3.up);
        float w = Mathf.SmoothStep(0f, 1f, _w);

        // The arm: the hand to its point, the elbow down and out to her left.
        var target = upper.position + yaw * HandFromShoulder;
        var goal = Vector3.Lerp(hand.position, target, w);
        var handRot = hand.rotation;
        Reach(upper, lower, hand, goal, yaw * new Vector3(-0.6f, -1f, 0f));

        // The hand: fingers up, palm forward (from its own wrist and knuckles, whatever the bone axes are).
        hand.rotation = handRot;
        if (HandShape.Points(hand, out var wrist, out var index, out var little))
        {
            var fwd = ((index + little) * 0.5f - wrist).normalized;
            var up = index - little;
            up = (up - fwd * Vector3.Dot(up, fwd)).normalized;
            var palm = Vector3.Cross(fwd, -up); // a left hand's palm side
            if (fwd.sqrMagnitude > 0.5f && palm.sqrMagnitude > 0.5f)
            {
                var now = Quaternion.LookRotation(fwd, palm);
                var wantRot = Quaternion.LookRotation(yaw * Fingers, yaw * Palm);
                var turn = wantRot * Quaternion.Inverse(now);
                hand.rotation = Quaternion.Slerp(Quaternion.identity, turn, w) * hand.rotation;
            }
        }
    }

    /// <summary>Two-bone IK: the elbow bends (toward <paramref name="hint"/>) so the wrist lands on the target.</summary>
    private static void Reach(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint)
    {
        var a = upper.position;
        float la = (lower.position - a).magnitude, lb = (end.position - lower.position).magnitude;
        var to = target - a;
        float dist = to.magnitude;
        if (la < 1e-3f || lb < 1e-3f || dist < 1e-4f) return;
        var dir = to / dist;
        dist = Mathf.Clamp(dist, Math.Abs(la - lb) + 1e-3f, la + lb - 1e-3f);
        var pole = Vector3.ProjectOnPlane(lower.position - a, dir);
        if (pole.sqrMagnitude > 1e-8f) pole.Normalize();
        var lean = Vector3.ProjectOnPlane(hint, dir);
        if (lean.sqrMagnitude > 1e-8f) pole += lean.normalized * 0.6f;
        if (pole.sqrMagnitude < 1e-8f) return;
        pole.Normalize();
        float x = (la * la - lb * lb + dist * dist) / (2f * dist);
        var mid = a + dir * x + pole * MathF.Sqrt(Math.Max(0f, la * la - x * x));
        upper.rotation = Quaternion.FromToRotation(lower.position - a, mid - a) * upper.rotation;
        var e = lower.position;
        lower.rotation = Quaternion.FromToRotation(end.position - e, a + dir * dist - e) * lower.rotation;
    }
}
