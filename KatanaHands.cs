using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Her hands on the Katana, set with the Katana editor (the user's wish, 2026-12-07, 1.10.0):
///  - the grip: where each hand holds the hilt, slid and turned from where the game's grip puts it. Counted in the
///    sword's own frame (Combo.SwordFrame): X across the flat, Y along the blade toward the tip, Z toward the edge.
///    The right hand: Combo places the sword so the hand stays where a pose puts it (the sword slides through it),
///    Swing turns the hand. The left hand: Swing.LeftOnHilt.
///  - the sheathed idle (the Katana in its sheath, her hands free): where each hand goes, in her body's frame from her
///    hips bone (X to her right, Y up, Z forward), its turn from how the game's animation has it, and how much of it
///    (0 = the game's own arms, 1 = all the way there). Swing.IdleHands.
/// </summary>
internal static class KatanaHands
{
    // The defaults are the user's, set with the Katana editor (hardcoded 2026-12-07, 1.12.2).
    public static readonly Vector3 RightSlideDefault = new(-0.0065f, -0.0281f, -0.0042f), RightTurnDefault = new(21.25f, -12.25f, 0f);
    public static readonly Vector3 LeftSlideDefault = new(-0.0125f, -0.0708f, 0.0046f), LeftTurnDefault = new(-12.75f, -17.5f, 8.25f);
    public static Vector3 RightSlide = RightSlideDefault, RightTurn = RightTurnDefault, LeftSlide = LeftSlideDefault, LeftTurn = LeftTurnDefault;

    // Sheathed idle: the right hand by her right hip, the left one on the sheath; both on (1).
    public static readonly Vector3 IdleRightDefault = new(0.2285f, 0.1112f, 0.0858f), IdleRightTurnDefault = new(-57.25f, -38f, 32.25f);
    public static readonly Vector3 IdleLeftDefault = new(-0.1926f, 0.2199f, 0.2012f), IdleLeftTurnDefault = new(48f, -42.25f, -18f);
    public const float IdleBlendDefault = 1f;
    public static Vector3 IdleRight = IdleRightDefault, IdleLeft = IdleLeftDefault;
    public static Vector3 IdleRightTurn = IdleRightTurnDefault, IdleLeftTurn = IdleLeftTurnDefault;
    // 1.24.1 (the user's wish): her right arm hangs as the game has it while the Katana is sheathed (its hand place is
    // kept, switched off: "How much" 0); was 1.
    public const float IdleRightBlendDefault = 0f;
    public static float IdleRightBlend = IdleRightBlendDefault, IdleLeftBlend = IdleBlendDefault;

    // The elbows (1.11.0): degrees each elbow swings round the line from her shoulder to her hand, from where the
    // mod's arm IK puts it (+ = out and up, away from her body; - = tucked in). On the hilt, and sheathed idle.
    public const float IdleRightElbowDefault = -39.25f, IdleLeftElbowDefault = -37.25f;
    public static float RightElbow, LeftElbow, IdleRightElbow = IdleRightElbowDefault, IdleLeftElbow = IdleLeftElbowDefault;

    // The fingers (1.11.0, Fingers.cs): how far each closes, 0 = open (as the game made the hand) .. 1 = a tight fist.
    // Index, middle, ring, little, thumb. On the hilt, and sheathed idle.
    public static readonly float[] RightGripCurlDefault = { 0.65f, 0.65f, 0.65f, 0.54f, 0.54f };
    public static readonly float[] LeftGripCurlDefault = { 0.55f, 0.55f, 0.55f, 0.46f, 0.46f };
    public static readonly float[] RightIdleCurlDefault = { 0f, 0f, 0f, 0f, 0f };
    public static readonly float[] LeftIdleCurlDefault = { 0.535f, 0.535f, 0.535f, 0.48f, 0.48f };
    public static readonly float[] RightGripCurl = (float[])RightGripCurlDefault.Clone(), LeftGripCurl = (float[])LeftGripCurlDefault.Clone();
    public static readonly float[] RightIdleCurl = (float[])RightIdleCurlDefault.Clone(), LeftIdleCurl = (float[])LeftIdleCurlDefault.Clone();

    public static float[] CurlDefaultOf(bool left, bool grip) =>
        grip ? (left ? LeftGripCurlDefault : RightGripCurlDefault) : (left ? LeftIdleCurlDefault : RightIdleCurlDefault);

    public static float[] CurlOf(bool left, bool grip) => grip ? (left ? LeftGripCurl : RightGripCurl) : (left ? LeftIdleCurl : RightIdleCurl);

    public static void Curls(bool left, bool grip, float[] into) => Array.Copy(CurlOf(left, grip), into, 5);

    /// <summary>Fingers row 0 (index, middle, ring) or 1 (little, thumb) of a hand as numbers.</summary>
    public static Vector3 CurlRow(float[] c, int part) => part == 0 ? new Vector3(c[0], c[1], c[2]) : new Vector3(c[3], c[4], 0f);

    public static void SetCurlRow(float[] c, int part, Vector3 v)
    {
        if (part == 0)
        {
            c[0] = v.x;
            c[1] = v.y;
            c[2] = v.z;
        }
        else
        {
            c[3] = v.x;
            c[4] = v.y;
        }
    }

    /// <summary>A turn in the sword's frame, as a turn in the slot's frame.</summary>
    private static Quaternion InSlot(Vector3 euler)
    {
        var b = Combo.SwordFrame;
        return b * Quaternion.Euler(euler) * Quaternion.Inverse(b);
    }

    /// <summary>The right hand's slide, in the slot's frame (Combo keeps the hand there, the sword moves).</summary>
    public static Vector3 RightOffsetInSlot => Combo.SwordFrame * RightSlide;

    /// <summary>
    /// The remembered grip (the slot relative to the hand bone: Carry.Grip) with her right hand slid and turned on
    /// the hilt.
    /// </summary>
    public static void AdjustRight(ref Vector3 gripPos, ref Quaternion gripRot)
    {
        Combo.PoseHands(out var poseTurn, out _, out _); // (the pose's own turn, 1.14.0)
        if (RightSlide == Vector3.zero && RightTurn == Vector3.zero && poseTurn == Vector3.zero) return;
        // The hand in the slot's frame, moved, then back to the slot in the hand's frame.
        var handRot = Quaternion.Inverse(gripRot);
        var handPos = -(handRot * gripPos);
        handPos += RightOffsetInSlot;
        handRot = InSlot(poseTurn) * InSlot(RightTurn) * handRot;
        gripRot = Quaternion.Inverse(handRot);
        gripPos = -(gripRot * handPos);
    }

    /// <summary>The left hand on the hilt (in the slot's frame), slid and turned.</summary>
    public static void AdjustLeft(ref Vector3 pos, ref Quaternion rot)
    {
        Combo.PoseHands(out _, out var posePlace, out var poseTurn); // (the pose's own, 1.14.0)
        if (LeftSlide == Vector3.zero && LeftTurn == Vector3.zero && posePlace == Vector3.zero && poseTurn == Vector3.zero) return;
        pos += Combo.SwordFrame * (LeftSlide + posePlace);
        rot = InSlot(poseTurn) * InSlot(LeftTurn) * rot;
    }
}
