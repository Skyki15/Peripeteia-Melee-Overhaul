using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// (1.5.8) The parts of her body only the Sabre's stab poses (ComboStab): her feet out in a wide stride, her left hand on
/// the hilt under the right one, and, when the sabre stuck in a wall and left her hands, easing back out of the lunge.
/// </summary>
internal static partial class Swing
{
    private static float _stride, _both;      // 0..1: her feet out in the stride, her left hand on the hilt, now
    private static float _straight;           // 0..1: she leans straight ahead however she's turned
    private static float _walk;               // 0..1: she's walking (or in the air): her legs do as the game has them
    private static Vector3 _footL, _footR;    // the stride's feet, metres from her hips (x to her right, z forward)
    private static Vector3 _feetOut;          // degrees the right (x) and the left foot (y) are turned out there
    private static float _plant;              // 0..1: she's on the ground, the stride's feet stand on it
    private static float _groundL, _groundR;  // how high the ground is under each of them (world), NaN = not looked yet
    private static float _ankle = 0.205f;     // her ankles above the ground when she stands (metres; measured when she does)

    private const float StepLift = 0.05f;     // metres a foot is lifted on its way

    /// <summary>The time gone by since the last frame: game time, so slow motion slows her too; but the Melee Editor can stop
    /// that, and what's changed there has to show all the same.</summary>
    internal static float Dt => KatanaEditor.Open ? Time.unscaledDeltaTime : Time.deltaTime;

    // Her feet flat on the ground as she stands, in her own frame (z = the way she faces), from the game's standing clip.
    private static readonly Quaternion FlatL = new(0.8281f, -0.0283f, 0.0647f, 0.5561f), FlatR = new(0.8157f, 0.0105f, 0.1936f, 0.545f);

    private static void ResetStab()
    {
        _stride = _both = _straight = _walk = _plant = _letGo = 0f;
        _leftT = 1f;
        _groundL = _groundR = float.NaN;
    }

    /// <summary>
    /// How far she is in the stride and her left hand on the hilt: as the pose has it, but no faster than a quick step and
    /// a quick reach, however the pose ended (a guard, a cut, the sabre gone).
    /// </summary>
    private static void StabParts(bool driving)
    {
        float dt = Dt, stride = 0f, both = 0f;
        if (driving)
        {
            Combo.PoseStab(out stride, out var footL, out var footR, out var feetOut, out both, out _straight);
            if (stride > 0f)
            {
                _footL = footL;
                _footR = footR;
                _feetOut = feetOut;
                // Holding the stance (or on the way back) she walks as ever; the lunge itself is always the full stride.
                float want = Walking() ? 1f : 0f;
                _walk = _stride > 0.001f ? Mathf.MoveTowards(_walk, want, dt / 0.15f) : want;
                if (Combo.StabLegsFree) stride *= 1f - _walk;
            }
        }
        else if (_bodyOver && _stride > 0f) // (her legs in step with her arm going down; walking, she walks)
        {
            _walk = Mathf.MoveTowards(_walk, Walking() ? 1f : 0f, dt / 0.15f);
            stride = _stride0 * Over * (1f - _walk);
        }
        bool fresh = _stride <= 0.001f;
        _stride = Mathf.MoveTowards(_stride, stride, dt / (driving ? 0.12f : 0.2f));
        _both = Mathf.MoveTowards(_both, both, dt / 0.1f);
        if (fresh) _groundL = _groundR = float.NaN;
        float plant = Util.Alive(Refs.Movement) && !Refs.Movement.IsInAir ? 1f : 0f;
        _plant = fresh ? plant : Mathf.MoveTowards(_plant, plant, dt / 0.1f);
    }

    private static bool Walking()
    {
        var pm = Refs.Movement;
        if (!Util.Alive(pm)) return false;
        if (pm.IsInAir) return true;
        var cc = pm.attachedCC;
        return Util.Alive(cc) && Special.Flat(cc.velocity).sqrMagnitude > 0.25f; // (faster than 0.5 m/s)
    }

    /// <summary>Her feet out in the stride: the front one (the left) steps first, then the rear one.</summary>
    private static void Stride(Vector3 hips, Vector3 lFoot, Quaternion lFootRot, Vector3 rFoot, Quaternion rFootRot,
                               Vector3 up, Vector3 right, Vector3 forward)
    {
        float low = Math.Min(lFoot.y, rFoot.y);
        // Standing still, how high her ankles are above the ground: that's what they go by when she comes running.
        if (_plant >= 1f && _walk <= 0f && float.IsNaN(_groundL) && Under(lFoot, low, out float ground))
            _ankle = Mathf.Clamp(low - ground, 0.12f, 0.3f);
        var facing = Quaternion.LookRotation(forward, up);
        Step(_lThigh, _lShin, _lFoot, lFoot, lFootRot, hips + right * _footL.x + forward * _footL.z, facing * FlatL, -_feetOut.y,
             Mathf.Clamp01(_stride * 1.6f), low, ref _groundL, up, forward);
        Step(_rThigh, _rShin, _rFoot, rFoot, rFootRot, hips + right * _footR.x + forward * _footR.z, facing * FlatR, _feetOut.x,
             Mathf.Clamp01(_stride * 1.6f - 0.6f), low, ref _groundR, up, forward);
    }

    /// <summary>
    /// One foot <paramref name="w"/> of the way to its place in the stride, flat on the ground there: the game may have her
    /// running on, a foot up in the air half the time. In the air it stays as high as the game has it. The knee goes over
    /// the foot: with a wide step it would else bend the wrong way. (<paramref name="outward"/>: degrees to her right.)
    /// </summary>
    private static void Step(Transform thigh, Transform shin, Transform foot, Vector3 was, Quaternion wasRot, Vector3 place,
                             Quaternion flat, float outward, float w, float low, ref float ground, Vector3 up, Vector3 forward)
    {
        float level = low - _ankle; // (where there's no ground, or it's much higher or lower: as if it went on level)
        if (_plant > 0f && Under(place, low, out float y) && Math.Abs(y - level) < 0.3f) level = y;
        ground = float.IsNaN(ground) ? level : Mathf.MoveTowards(ground, level, Dt * 4f);
        place.y = Mathf.Lerp(was.y, ground + _ankle, _plant);
        var goal = Vector3.Lerp(was, place, w);
        goal.y += StepLift * Mathf.Sin(Mathf.PI * w);
        // Further out than her leg is long: as far as it goes at that height, not up in the air.
        Vector3 asked = goal, hip = thigh.position;
        float leg = (shin.position - hip).magnitude + (foot.position - shin.position).magnitude - 2e-3f, drop = hip.y - goal.y;
        var way = new Vector3(goal.x - hip.x, 0f, goal.z - hip.z);
        float most = leg * leg - drop * drop;
        if (most > 0f && way.sqrMagnitude > most) goal = hip + way.normalized * MathF.Sqrt(most) - Vector3.up * drop;
        Reach(thigh, shin, foot, goal, Quaternion.AngleAxis(outward * w, up) * Quaternion.Slerp(wasRot, flat, w * _plant),
              Quaternion.AngleAxis(outward * 0.7f * w, up) * forward, 0.3f + 4f * w);
        _footShort = Math.Max(_footShort, (foot.position - asked).magnitude);
    }

    /// <summary>How high the ground is under a place, looked for from a bit above her feet (<paramref name="low"/>).</summary>
    private static bool Under(Vector3 place, float low, out float y)
    {
        y = 0f;
        var pm = Refs.Movement;
        place.y = low + 0.35f;
        if (!Util.Alive(pm) || !Plunge.Ground(pm, place, 1f, out var hit)) return false;
        y = hit.point.y;
        return true;
    }

    /// <summary>
    /// The side of its line to <paramref name="to"/> (where the hand goes this frame) an elbow goes to in the stab: the pose's
    /// (<paramref name="hint"/>, with the hand in its place at <paramref name="goal"/>, swung round by <paramref name="swivel"/>
    /// degrees), as far as her hands are on the hilt; before and after that, evenly from and to where the game has it. Both
    /// are taken along to that line and the elbow swings round it from the one to the other, past the outside of her body and
    /// no faster than ElbowSpeed: with her hand far over on the other side it would else flip over from one frame to the next.
    /// </summary>
    private static Vector3 StabElbow(bool left, Transform upper, Transform lower, Transform hand, Vector3 goal, Vector3 to, Vector3 hint, float swivel)
    {
        var a = upper.position;
        Vector3 had = hand.position - a, line = goal - a, now = to - a, axis = now.normalized;
        var was = Quaternion.FromToRotation(had, now) * Vector3.ProjectOnPlane(lower.position - a, had);
        var pose = Quaternion.FromToRotation(line, now) * (Quaternion.AngleAxis(swivel, line.normalized) * Vector3.ProjectOnPlane(hint, line));
        float outside = left ? -1f : 1f, angle = Vector3.SignedAngle(was, pose, now);
        if (angle * outside < -90f) angle += 360f * outside;
        var side = Quaternion.AngleAxis(-angle * (1f - _both), axis) * pose;

        int i = left ? 1 : 0;
        if (Time.frameCount - ElbowFrame[i] <= 1)
        {
            var last = Quaternion.FromToRotation(ElbowLine[i], now) * ElbowSide[i];
            float off = Vector3.SignedAngle(last, side, now), most = ElbowSpeed * Dt;
            if (Math.Abs(off) > most) side = Quaternion.AngleAxis(Mathf.Clamp(off, -most, most), axis) * last;
        }
        ElbowFrame[i] = Time.frameCount;
        ElbowLine[i] = now;
        ElbowSide[i] = side;
        return side;
    }

    private const float ElbowSpeed = 1500f; // degrees per second
    private static readonly int[] ElbowFrame = { -9, -9 }; // the right and the left elbow: when they were last placed, on which line and side
    private static readonly Vector3[] ElbowLine = new Vector3[2], ElbowSide = new Vector3[2];

    private const float ElbowHeld = 50f; // (Reach's hint weight: the elbow goes where the hint says)
    private const float LeftArc = 0.2f, LeftAside = 0.12f; // metres her left hand goes out in front and to the side on its way

    /// <summary>Her left hand onto the Sabre's hilt, as far as the stab has it there; its elbow out, or up when raised.</summary>
    private static void LeftOnSabre(Transform slot, Vector3 up, Vector3 cRight, Vector3 cForward)
    {
        if (!Carry.LeftArmBones(out var upper, out var lower, out var hand)) return;
        Combo.LeftOnHilt(out var pos, out var rot);
        var goal = slot.position + slot.rotation * pos;
        float raised = Mathf.Clamp01((goal.y - upper.position.y) / 0.25f);
        var hint = Vector3.Lerp(-up - cRight * 0.6f, -cRight + up * 0.3f + cForward * 0.2f, raised);
        var from = hand.position;
        var to = Vector3.Lerp(from, goal, _both) + (cForward * LeftArc - cRight * LeftAside) * Combo.Arc((goal - from).magnitude, _both);
        hint = StabElbow(true, upper, lower, hand, goal, to, hint, -Combo.LeftElbow);
        Reach(upper, lower, hand, to, Quaternion.Slerp(hand.rotation, slot.rotation * rot, _both), hint, ElbowHeld);
        _leftShort = (hand.position - to).magnitude;
        _leftHiltFrame = Time.frameCount;
        _leftHiltWeight = _both;
    }

    // ------------------------------------------------------------------ after it

    private static float _leftShort, _footShort; // for the log: how far her left hand and a foot fell short (metres)

    // Her arms as the stab had them (the right one's three bones, then the left one's; their own turns), to ease them
    // down from there when the sabre is gone from one frame to the next.
    private static readonly Transform[] ArmBones = new Transform[6];
    private static readonly Quaternion[] ArmTurns = new Quaternion[6];
    private static float _letGo;               // 1 while the stab poses her, then down to 0 once the sabre is gone
    private const float LetGoTime = 0.3f;      // seconds (game time)
    private static int _letGoLogs;

    /// <summary>Place, last: what's needed should the sabre leave her hands in the next frame; and the log.</summary>
    private static void AfterStab(Transform slot, Transform camT, Vector3 eye)
    {
        if (!Combo.StabPosed) return;
        ArmBones[0] = _upperArm;
        ArmBones[1] = _lowerArm;
        ArmBones[2] = _hand;
        Carry.LeftArmBones(out ArmBones[3], out ArmBones[4], out ArmBones[5]);
        for (int i = 0; i < 6; i++)
            if (Util.Alive(ArmBones[i])) ArmTurns[i] = ArmBones[i].localRotation;
        _letGo = 1f;

        if (Combo.ReportStab(out var how) && camT is not null && Carry.TipInSlot(out var tip))
            Plugin.L.LogInfo($"Sabre stab pose ({how}): the tip {Vector3.Dot(slot.position + slot.rotation * tip - eye, camT.forward):F2} m " +
                             $"ahead of her eye, short of their places: right hand {_rightShort * 100f:F0} cm, left hand {_leftShort * 100f:F0} cm, " +
                             $"feet {_footShort * 100f:F0} cm.");
        _footShort = 0f;
    }

    /// <summary>
    /// No sabre in her hands: true while she eases back out of its stab (it stuck in a wall, or she let go of it), her body
    /// as after any move and her arms from where they held it; false when there is nothing to ease.
    /// </summary>
    private static bool LetGo(CameraPivot cp, Transform slot)
    {
        if (_letGo <= 0f || !Util.Alive(slot) || !Bones() || Refs.Health.dead) return false;
        if (_letGo >= 1f && _letGoLogs++ < 5) Plugin.L.LogInfo("Sabre stab: the sabre left her hands, she eases back out of the lunge.");
        _letGo = Mathf.MoveTowards(_letGo, 0f, Time.deltaTime / LetGoTime);
        if (_letGo <= 0f) return false;
        try
        {
            EaseBack();
            StabParts(false);
            var up = Vector3.up;
            var right = FlatRight(cp, slot.parent, out var camT);
            PoseBody(cp, camT, up, right, Vector3.Cross(right, up), false, out _);
            float w = Mathf.SmoothStep(0f, 1f, _letGo);
            for (int i = 0; i < 6; i++)
            {
                var bone = ArmBones[i];
                if (!Util.Alive(bone)) continue;
                Remember(bone);
                bone.localRotation = Quaternion.Slerp(bone.localRotation, ArmTurns[i], w);
            }
        }
        finally { Seal(); }
        return true;
    }
}
