using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// His body in a pose, the way hers is posed in a cut (Swing.PoseBody): the hips turn a share of the way and carry his weight,
/// the feet stay where the animation has them, the back turns the rest and leans, the head goes on looking where it looks as
/// far as a neck turns, the sword goes where the pose has it, and both arms are bent to reach its hilt.
/// </summary>
internal static partial class NpcMelee
{
    private const float HipShare = 0.4f;  // (Combo.HipShare)
    private const float PoseArm = 0.593f; // the arm (metres, shoulder to wrist) the poses are counted for: hers
    // Where his elbows go from the line shoulder to hand, in his turned chest (the left arm's the other way round).
    private const float RollRight = 0f, RollLeft = 120f; // degrees: about the middle of what his hands are rolled in the moves
    private static readonly Vector3 ElbowSide = new(0.55f, -0.8f, -0.25f);

    /// <summary>A pose on its way, seen along the way he faces (X right, Y up, Z ahead).</summary>
    internal struct Shape
    {
        public Vector3 Hand;       // from his right shoulder (for an arm of PoseArm)
        public Vector3 Blade;      // where the blade points
        public float Roll;         // and how far the sword is turned about it (degrees; see Turned)
        public float Twist, Lean;  // his chest
        public Vector3 Weight;     // his hips ahead, down, right
        public Vector3 Elbows;     // the right and the left elbow swung out
        public float Aim;          // the whole strike tipped down (degrees)
        public float Stride;       // how far his feet are in their own places (0 where the animation has them .. 1)
        public Vector3 FootL, FootR, FeetOut; // those (NpcMoves.Pose)
        public float Tilt;         // the blade tipped toward his knuckles in his fists (degrees)
    }

    internal struct Saved
    {
        public Transform T;
        public Vector3 Pos, SetPos;
        public Quaternion Rot, SetRot;
    }

    internal sealed class Body
    {
        public Transform Hips, Neck, Head;
        public bool NeckPosed;   // the neck is a bone of the animation's own (Iskander's isn't: it just sits between chest and head)
        public Transform[] Back; // from the hips up
        public Transform RUpper, RLower, RHand, LUpper, LLower, LHand;
        public Transform RThigh, RShin, RFoot, LThigh, LShin, LFoot;
        public Transform RGrab, LGrab; // on the sword
        public Quaternion RightHand, LeftHand;
        public bool Learned;
        public float RRoll = float.NaN, LRoll = float.NaN; // how far his hands are rolled against his forearms
        public float Gaze = float.NaN;                     // how far to the side he looks (degrees, from the way his feet face)
        public float GameRoll = float.NaN;                 // the sword's roll in the game's animation, counted on from the last frame's
        public readonly List<Saved> Changed = new(); // what this frame's pose changed, to take back out
    }

    // ------------------------------------------------------------------ poses

    private static Shape ShapeOf(NpcMoves.Fighter who, NpcMoves.Pose[] keys, int k, float aim)
    {
        var p = keys[k];
        float roll = RollOf(keys[0].Blade, NpcMoves.EdgeWay(keys, 0));
        for (int i = 1; i <= k; i++) roll += Mathf.DeltaAngle(roll, RollOf(keys[i].Blade, NpcMoves.EdgeWay(keys, i))); // (on from pose to pose)
        return new Shape
        {
            Hand = Quaternion.AngleAxis(p.Twist, Vector3.up) * p.Hand, Blade = p.Blade, Roll = roll,
            Twist = p.Twist, Lean = p.Lean, Weight = p.Weight, Elbows = p.Elbows, Aim = aim,
            Stride = p.Stride ? 1f : 0f, FootL = p.FootL, FootR = p.FootR, FeetOut = p.FeetOut, Tilt = p.Tilt,
        };
    }

    /// <summary>
    /// How far the edge is turned about the blade: from where it would face with the sword tipped there straight from upright,
    /// the edge ahead. Between two slashes the sword is turned over, about half a turn, and the shortest way from one pose to the
    /// other is now this way round, now that, and may wring his arms. Counted like this (a move's first pose between half a turn
    /// back and half a turn on, the others on from there) the straight way from number to number is the one his arms can go.
    /// </summary>
    private static float RollOf(Vector3 blade, Vector3 edge) =>
        Vector3.SignedAngle(Quaternion.FromToRotation(Vector3.up, blade) * Vector3.forward, edge, blade);

    /// <summary>The sword's own frame with the blade there and rolled so far.</summary>
    private static Quaternion Turned(NpcMoves.Fighter who, Vector3 blade, float roll) =>
        Quaternion.AngleAxis(roll, blade) * Quaternion.FromToRotation(Vector3.up, blade) * Quaternion.Inverse(Quaternion.LookRotation(who.Edge, who.Along));

    /// <summary>From one pose to another: the hand swings round his shoulder, the blade turns evenly (as Combo.Blend).</summary>
    private static Shape Blend(in Shape a, in Shape b, float t)
    {
        float feet = a.Stride <= 0f ? 1f : b.Stride <= 0f ? 0f : t; // (a pose without places for his feet has none to mix in)
        return new Shape
        {
            Hand = Vector3.Slerp(a.Hand, b.Hand, t),
            Blade = Vector3.Slerp(a.Blade, b.Blade, t),
            Roll = Mathf.Lerp(a.Roll, b.Roll, t),
            Twist = Mathf.Lerp(a.Twist, b.Twist, t),
            Lean = Mathf.Lerp(a.Lean, b.Lean, t),
            Weight = Vector3.Lerp(a.Weight, b.Weight, t),
            Elbows = Vector3.Lerp(a.Elbows, b.Elbows, t),
            Aim = Mathf.Lerp(a.Aim, b.Aim, t),
            Tilt = Mathf.Lerp(a.Tilt, b.Tilt, t),
            Stride = Mathf.Lerp(a.Stride, b.Stride, t),
            FootL = Vector3.Lerp(a.FootL, b.FootL, feet),
            FootR = Vector3.Lerp(a.FootR, b.FootR, feet),
            FeetOut = Vector3.Lerp(a.FeetOut, b.FeetOut, feet),
        };
    }

    // ------------------------------------------------------------------ his skeleton

    private static bool _noBones;

    /// <summary>His bones hang on each other (a simplified skeleton's stand-ins all hang side by side on his animator).</summary>
    private static bool IsWhole(Animator anim)
    {
        Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips), hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        return Util.Alive(hips) && Util.Alive(hand) && Util.IsUnder(hand, hips);
    }

    /// <summary>
    /// His simplified skeleton made a whole one, step by step as in HealthScript.FallDown: the stand-ins stay the same objects
    /// (his hit boxes and the sword hang on them) and move to their places in it. The game's rescaleBones gives them the size
    /// they had; it goes through them with the upper chest last, after the arms that hang on it, so it takes two rounds.
    /// </summary>
    private static void MakeWhole(Man m)
    {
        if (!Util.Alive(m.Ik) || !Util.Alive(m.Hp.hitboxes)) return; // (he has only just appeared: the game hasn't noted his bones' sizes yet)
        var anim = m.Ik.animator;
        if (!Util.Alive(anim) || !anim.isHuman || !anim.enabled) return; // (far away the game switches it off)
        m.Bones = null;
        if (IsWhole(anim))
        {
            m.Whole = true;
            return;
        }
        string before = Sizes(anim);
        AnimatorUtility.DeoptimizeTransformHierarchy(anim.gameObject);
        anim.Update(0f);
        m.Hp.rescaleBones();
        m.Hp.rescaleBones();
        m.Whole = IsWhole(anim);
        m.Failed = !m.Whole;
        Plugin.L.LogInfo($"{m.Ec.gameObject.name}: {(m.Whole ? "has a whole skeleton now, so he can be posed" : "his skeleton stays simplified, he keeps the game's swings")} " +
                         $"(before: {before}; now: {Sizes(anim)}).");
    }

    /// <summary>For the log: bones' sizes and how far his right hand is from his hips.</summary>
    private static string Sizes(Animator anim)
    {
        Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips), arm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm),
                  hand = anim.GetBoneTransform(HumanBodyBones.RightHand), foot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        if (!Util.Alive(hips) || !Util.Alive(arm) || !Util.Alive(hand)) return "no bones";
        return $"hips {hips.lossyScale.x:F2}, arm {arm.lossyScale.x:F2}, hand {hand.lossyScale.x:F2}, shoulder to hand " +
               $"{(hand.position - arm.position).magnitude:F2} m, hips to hand {(hand.position - hips.position).magnitude:F2} m, feet {(Util.Alive(foot) ? "yes" : "no")}";
    }

    private static bool Skeleton(Man m)
    {
        var b = m.Bones;
        if (b is not null && Util.Alive(b.Hips) && Util.Alive(b.RHand) && Util.Alive(b.RGrab) && Util.Alive(b.LGrab)) return true;
        if (!Util.Alive(m.Ik)) return false;
        var anim = m.Ik.animator;
        if (!Util.Alive(anim) || !anim.isHuman) return false;
        Transform Bone(HumanBodyBones k)
        {
            var t = anim.GetBoneTransform(k);
            return Util.Alive(t) ? t : null;
        }
        b = new Body
        {
            Hips = Bone(HumanBodyBones.Hips), Neck = Bone(HumanBodyBones.Neck), Head = Bone(HumanBodyBones.Head),
            RUpper = Bone(HumanBodyBones.RightUpperArm), RLower = Bone(HumanBodyBones.RightLowerArm), RHand = Bone(HumanBodyBones.RightHand),
            LUpper = Bone(HumanBodyBones.LeftUpperArm), LLower = Bone(HumanBodyBones.LeftLowerArm), LHand = Bone(HumanBodyBones.LeftHand),
            RThigh = Bone(HumanBodyBones.RightUpperLeg), RShin = Bone(HumanBodyBones.RightLowerLeg), RFoot = Bone(HumanBodyBones.RightFoot),
            LThigh = Bone(HumanBodyBones.LeftUpperLeg), LShin = Bone(HumanBodyBones.LeftLowerLeg), LFoot = Bone(HumanBodyBones.LeftFoot),
            RGrab = Util.Alive(m.Ik.rightHandObj) ? m.Ik.rightHandObj : null, LGrab = Util.Alive(m.Ik.leftHandObj) ? m.Ik.leftHandObj : null,
            RightHand = m.Who.RightHand, LeftHand = m.Who.LeftHand,
        };
        var back = new List<Transform>();
        foreach (var k in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            if (Bone(k) is { } t) back.Add(t);
        b.Back = back.ToArray();
        b.NeckPosed = b.Neck is not null;
        if (b.Neck is null && b.Head is not null && b.Back.Length > 0 && Util.Alive(b.Head.parent) && b.Head.parent.Pointer != b.Back[^1].Pointer
            && Util.IsUnder(b.Head.parent, b.Back[^1])) b.Neck = b.Head.parent;
        // (The points on the sword its hands go to: the IK's own, else by their names.)
        if (b.RGrab is null || !Util.IsUnder(b.RGrab, m.Root)) b.RGrab = Child(m.Root, "GrabPoint") ?? b.RGrab;
        if (b.LGrab is null || !Util.IsUnder(b.LGrab, m.Root)) b.LGrab = Child(m.Root, "LeftGrab") ?? b.LGrab;
        bool all = b.Hips is not null && b.RUpper is not null && b.RLower is not null && b.RHand is not null && b.LUpper is not null
                   && b.LLower is not null && b.LHand is not null && b.Back.Length > 0 && b.RGrab is not null && b.LGrab is not null;
        if (!all)
        {
            if (!_noBones) Plugin.L.LogWarning($"{m.Ec.gameObject.name}: his skeleton or the hands' places on his sword weren't found; he keeps the game's swings.");
            _noBones = true;
            return false;
        }
        m.Bones = b;
        return true;
    }

    private static Transform Child(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (Util.Alive(t) && t.name == name) return t;
        return null;
    }

    /// <summary>
    /// How the game's IK has his hands turned on the grab points, looked at while he stands with the sword at rest: NpcMoves'
    /// numbers were worked out from the model, these are the real ones.
    /// </summary>
    private static void Learn(Man m)
    {
        if (m.Bones is { Learned: true } || !Skeleton(m)) return;
        var b = m.Bones;
        if (Shaken(m) || Time.timeScale <= 0f || m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash != Rest) return;
        if ((b.RGrab.position - b.RHand.position).magnitude > 0.05f || (b.LGrab.position - b.LHand.position).magnitude > 0.05f) return;
        b.Learned = true;
        var right = Quaternion.Inverse(b.RGrab.rotation) * b.RHand.rotation;
        var left = Quaternion.Inverse(b.LGrab.rotation) * b.LHand.rotation;
        float offR = Quaternion.Angle(right, m.Who.RightHand), offL = Quaternion.Angle(left, m.Who.LeftHand);
        if (offR < 25f) b.RightHand = right;
        if (offL < 25f) b.LeftHand = left;
        Plugin.L.LogInfo($"{m.Ec.gameObject.name}: his hands on the sword are {offR:F1} and {offL:F1} degrees off the worked-out ones; {Measures(m)}.");
    }

    /// <summary>For the log: his size, and the sword's.</summary>
    private static string Measures(Man m)
    {
        if (!Skeleton(m)) return "no skeleton";
        var b = m.Bones;
        return $"arm {ArmLength(b):F2} m, sword scale {m.Root.lossyScale.x:F2}, hands {(b.RGrab.position - b.RHand.position).magnitude * 100f:F0} and " +
               $"{(b.LGrab.position - b.LHand.position).magnitude * 100f:F0} cm off it";
    }

    private static float ArmLength(Body b) =>
        (b.RLower.position - b.RUpper.position).magnitude + (b.RHand.position - b.RLower.position).magnitude;

    // ------------------------------------------------------------------ taking changes back out

    /// <summary>The bones as the animation had them (it writes them anew every frame, but not while time stands still or he's out of sight).</summary>
    private static void Restore(Man m)
    {
        if (m.Bones is null) return;
        var list = m.Bones.Changed;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var s = list[i];
            if (!Util.Alive(s.T)) continue;
            if ((s.T.localPosition - s.SetPos).sqrMagnitude < 1e-10f) s.T.localPosition = s.Pos;
            if (Same(s.T.localRotation, s.SetRot)) s.T.localRotation = s.Rot;
        }
        list.Clear();
    }

    private static bool Same(Quaternion a, Quaternion b) => Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w) > 0.999999f;

    private static void Remember(Body b, Transform t)
    {
        foreach (var s in b.Changed)
            if (s.T.Pointer == t.Pointer) return;
        b.Changed.Add(new Saved { T = t, Pos = t.localPosition, Rot = t.localRotation });
    }

    /// <summary>How the changed bones stand now, to know them again next time.</summary>
    private static void Seal(Body b)
    {
        for (int i = 0; i < b.Changed.Count; i++)
        {
            var s = b.Changed[i];
            s.SetPos = s.T.localPosition;
            s.SetRot = s.T.localRotation;
            b.Changed[i] = s;
        }
    }

    // ------------------------------------------------------------------ the pose on his body

    private static Quaternion Face(Man m)
    {
        var ahead = m.Ec.transform.forward;
        ahead.y = 0f;
        return ahead.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(ahead.normalized, Vector3.up) : m.Ec.transform.rotation;
    }

    /// <summary>
    /// Puts him into <paramref name="shape"/>, <paramref name="w"/> (0..1) of the way from what the game's animation has him do.
    /// </summary>
    private static bool Pose(Man m, Shape shape, float w)
    {
        if (!Skeleton(m)) return false;
        var b = m.Bones;
        var root = m.Root;
        Vector3 up = Vector3.up;
        var face = Face(m);
        var back = Quaternion.Inverse(face);
        float arm = ArmLength(b), k = arm / PoseArm;
        float leftArm = (b.LLower.position - b.LUpper.position).magnitude + (b.LHand.position - b.LLower.position).magnitude;

        // How the animation has him: his chest's turn, and the sword in his hands.
        root.localPosition = m.AnimPos;
        root.localRotation = m.AnimRot;
        var unturn = Quaternion.Inverse(root.rotation);
        Vector3 rightAt = unturn * (b.RGrab.position - root.position), leftAt = unturn * (b.LGrab.position - root.position);
        Quaternion rightTurn = unturn * b.RGrab.rotation, leftTurn = unturn * b.LGrab.rotation;
        var across = back * (b.RUpper.position - b.LUpper.position);
        float chestNow = Mathf.Atan2(-across.z, across.x) * Mathf.Rad2Deg;
        if (w < 1f)
        {
            var blade = (back * (root.rotation * m.Who.Along)).normalized;
            float roll = RollOf(blade, back * (root.rotation * m.Who.Edge));
            if (float.IsNaN(b.GameRoll)) b.GameRoll = shape.Roll + Mathf.DeltaAngle(shape.Roll, roll);
            else b.GameRoll += Mathf.DeltaAngle(b.GameRoll, roll);
            var game = new Shape { Hand = back * (b.RGrab.position - b.RUpper.position) / k, Blade = blade, Roll = roll, Twist = chestNow };
            float to = b.GameRoll + Mathf.DeltaAngle(b.GameRoll, shape.Roll);
            shape = Blend(game, shape, w);
            shape.Roll = Mathf.Lerp(b.GameRoll, to, w);
        }
        shape.Twist += m.Arm.Twist; // (a throw: NpcThrow)
        shape.Lean += m.Arm.Lean;
        float off = m.Arm.Off, gun = 0f, gunElbow = 0f;
        if (m.Shot is { Off: > 0f } shot) // (his shotgun: NpcShotgun)
        {
            gun = Ease(shot.Off);
            ShotBody(m, shot, ref shape, out gunElbow);
        }
        else shot = null;
        float free = Math.Max(off, gun); // (his left hand off the hilt)
        Vector3 elbowR = Elbow(b.RUpper, b.RLower, b.RHand), elbowL = Elbow(b.LUpper, b.LLower, b.LHand); // (from the game's IK)

        if (shape.Tilt != 0f)
        {
            Tip(m, shape.Tilt, ref rightAt, ref rightTurn);
            Tip(m, shape.Tilt, ref leftAt, ref leftTurn);
        }

        // 1. The hips: their share of the turn, and his weight; the feet back where they were.
        float turn = Mathf.DeltaAngle(chestNow, shape.Twist), hip = turn * HipShare;
        bool legs = b.RThigh is not null && b.RShin is not null && b.RFoot is not null && b.LThigh is not null && b.LShin is not null && b.LFoot is not null;
        Vector3 rf = default, lf = default, rk = default, lk = default;
        Quaternion rfq = default, lfq = default, look = default;
        float looks = 0f;
        if (legs)
        {
            rf = b.RFoot.position;
            lf = b.LFoot.position;
            rfq = b.RFoot.rotation;
            lfq = b.LFoot.rotation;
            rk = Elbow(b.RThigh, b.RShin, b.RFoot) + face * Vector3.forward * 0.3f;
            lk = Elbow(b.LThigh, b.LShin, b.LFoot) + face * Vector3.forward * 0.3f;
        }
        if (b.Head is not null)
        {
            look = b.Head.rotation;
            looks = Sideways(Quaternion.Inverse(b.Back[^1].rotation) * look);
        }
        var hipQ = Quaternion.AngleAxis(hip, up);
        var middle = b.Hips.position;
        Remember(b, b.Hips);
        b.Hips.position += face * new Vector3(shape.Weight.z, -shape.Weight.y, shape.Weight.x) * k;
        b.Hips.rotation = hipQ * b.Hips.rotation;
        if (legs && shape.Stride > 0.001f)
        {
            float low = Math.Min(rf.y, lf.y); // (on the ground: at a run the other one is up in the air)
            Step(b, b.LThigh, b.LShin, b.LFoot, lf, lfq, lk, middle + face * shape.FootL * k, low, face, m.Who.LeftFlat, -shape.FeetOut.y, Mathf.Clamp01(shape.Stride * 1.6f));
            Step(b, b.RThigh, b.RShin, b.RFoot, rf, rfq, rk, middle + face * shape.FootR * k, low, face, m.Who.RightFlat, shape.FeetOut.x, Mathf.Clamp01(shape.Stride * 1.6f - 0.6f));
        }
        else if (legs)
        {
            float none = 0f;
            Limb(b, b.RThigh, b.RShin, b.RFoot, rf, rfq, rk, 0f, null, ref none, 0f);
            Limb(b, b.LThigh, b.LShin, b.LFoot, lf, lfq, lk, 0f, null, ref none, 0f);
        }

        // 2. The back: the rest of the turn, and leaning (a little more when he strikes down at her).
        float rest = turn - hip, lean = shape.Lean + shape.Aim * 0.3f;
        for (int i = 0; i < b.Back.Length; i++)
        {
            var q = Quaternion.AngleAxis(rest / b.Back.Length, up) * Quaternion.AngleAxis(lean / b.Back.Length, face * Vector3.right);
            Remember(b, b.Back[i]);
            b.Back[i].rotation = q * b.Back[i].rotation;
        }
        if (b.Head is not null) TurnHead(b, look, looks, chestNow, turn, w);

        // 3. The sword: the hand from his shoulder, no farther than both arms reach.
        var strike = face * Quaternion.AngleAxis(shape.Aim, Vector3.right);
        var turned = strike * Turned(m.Who, shape.Blade, shape.Roll);
        Vector3 shoulder = b.RUpper.position, other = b.LUpper.position;
        var hand = shoulder + strike * shape.Hand * k;
        Kick(m, face, ref hand, ref turned);
        float reachR = arm * 0.985f, reachL = leftArm * 0.985f;
        for (int i = 0; i < 4; i++)
        {
            var far = hand - shoulder;
            if (far.magnitude > reachR) hand = shoulder + far.normalized * reachR;
            var left = hand + turned * (leftAt - rightAt) - other;
            if (left.magnitude <= reachL + free) break; // (off the hilt it doesn't hold him back)
            if (i < 3) hand -= left.normalized * (left.magnitude - reachL - free);
        }
        root.rotation = turned;
        root.position = hand - turned * rightAt;
        m.ShownPos = root.localPosition; // (as they read back: a turn is made unit length)
        m.ShownRot = root.localRotation;
        m.Shown = true;

        // 4. The arms, to where the hilt is now.
        var chest = face * Quaternion.AngleAxis(shape.Twist, up);
        Vector3 poleR = chest * ElbowSide, poleL = chest * new Vector3(-ElbowSide.x, ElbowSide.y, ElbowSide.z);
        if (w < 1f)
        {
            poleR = Vector3.Slerp(elbowR, poleR, w);
            poleL = Vector3.Slerp(elbowL, poleL, w);
        }
        Limb(b, b.RUpper, b.RLower, b.RHand, root.position + turned * rightAt, turned * rightTurn * b.RightHand, poleR, shape.Elbows.x, m.Who.RightRest, ref b.RRoll, RollRight);
        var leftTo = root.position + turned * leftAt;
        if (off > 0f)
        {
            leftTo = Vector3.Lerp(leftTo, b.LUpper.position + face * m.Arm.At * k, off);
            poleL = Vector3.Slerp(poleL, face * m.Arm.Pole, off);
        }
        var leftQ = turned * leftTurn * b.LeftHand;
        float loose = off;
        if (gun > 0f)
        {
            ShotHand(m, shot, face, k, out var gunAt, out var gunTurn, out var gunPole);
            leftTo = Over(leftTo, b.LUpper.position + face * ReachBy * k, gunAt, gun); // (round his belly, not through it)
            leftQ = Quaternion.Slerp(leftQ, gunTurn, gun);
            poleL = Vector3.Slerp(poleL, gunPole, gun);
            loose = Math.Max(loose, 2f * gun * (1f - gun)); // (on its way from the one to the other)
        }
        Limb(b, b.LUpper, b.LLower, b.LHand, leftTo, leftQ, poleL, -shape.Elbows.y * (1f - off) - gunElbow, m.Who.LeftRest, ref b.LRoll, RollLeft, loose);
        Seal(b);
        return true;
    }

    /// <summary>
    /// A hand turned on the hilt, so that the blade is tipped toward its knuckles and the wrist bends less when both point ahead: about
    /// the middle of the fist, where the hilt goes through it. (Both in the sword's frame, in metres of the level.)
    /// </summary>
    private static void Tip(Man m, float tilt, ref Vector3 at, ref Quaternion turn)
    {
        var end = m.Who.Pommel * m.Root.lossyScale.x;
        var fist = end + m.Who.Along * Vector3.Dot(at - end, m.Who.Along);
        var axis = Vector3.Cross(at - fist, -m.Who.Along);
        if (axis.sqrMagnitude < 1e-8f) return;
        var q = Quaternion.AngleAxis(tilt, axis.normalized);
        at = fist + q * (at - fist);
        turn = q * turn;
    }

    private const float StepLift = 0.07f; // metres a foot is lifted on its way

    /// <summary>
    /// One foot <paramref name="w"/> of the way from where the animation has it to its place in the stride (her Swing.Step): flat on
    /// the ground, the knee over it. The left one steps first. <paramref name="outward"/>: degrees to his right.
    /// </summary>
    private static void Step(Body b, Transform thigh, Transform shin, Transform foot, Vector3 was, Quaternion wasTurn, Vector3 wasKnee,
                             Vector3 place, float low, Quaternion face, Quaternion flat, float outward, float w)
    {
        place.y = low;
        var goal = Vector3.Lerp(was, place, w);
        goal.y += StepLift * Mathf.Sin(Mathf.PI * w);
        // Farther out than his leg is long: as far as it goes at that height, not up in the air.
        var hip = thigh.position;
        float leg = ((shin.position - hip).magnitude + (foot.position - shin.position).magnitude) * 0.998f, drop = hip.y - goal.y;
        var way = new Vector3(goal.x - hip.x, 0f, goal.z - hip.z);
        float most = leg * leg - drop * drop;
        if (most > 0f && way.sqrMagnitude > most) goal = hip + way.normalized * MathF.Sqrt(most) - Vector3.up * drop;
        var knee = Vector3.Slerp(wasKnee, face * Quaternion.AngleAxis(outward * 0.7f, Vector3.up) * Vector3.forward, w);
        float none = 0f;
        Limb(b, thigh, shin, foot, goal, Quaternion.Slerp(wasTurn, face * Quaternion.AngleAxis(outward, Vector3.up) * flat, w), knee, 0f, null, ref none, 0f);
    }

    private const float HeadFree = 50f, HeadMost = 70f; // degrees his head turns on his chest: as he likes, and at most
    private const float NeckShare = 0.4f;               // of it the neck's
    private const float HeadLevel = 25f;                // his chest bent this far, he still holds his head level
    private const float GazeSpeed = 500f;               // degrees a second his eyes go after her (she runs round him at 160)

    /// <summary>
    /// His head, after his chest has been turned under it. The game has him look at her (the head alone, straight at her), and a
    /// wound-up slash turns his chest up to 80 degrees away: left as it was, his head was screwed round on his neck, twice as far
    /// when his feet weren't turned to her either. So it looks after her only as far as a neck goes, and the neck takes its share.
    /// <paramref name="look"/>: the head before, turned <paramref name="looks"/> degrees on his chest, which faced
    /// <paramref name="chest"/> then and has turned by <paramref name="turn"/> since. (Out of a flinch the game has him look at
    /// her again from one frame to the next: not that fast.)
    /// </summary>
    private static void TurnHead(Body b, Quaternion look, float looks, float chest, float turn, float w)
    {
        float most = GazeSpeed * Time.deltaTime, gaze = chest + looks;
        b.Gaze = float.IsNaN(b.Gaze) ? gaze : b.Gaze + Mathf.Clamp(Mathf.DeltaAngle(b.Gaze, gaze), -most, most);

        // Upright he turns it level; bent over by a blow, about his neck.
        Vector3 up = Vector3.up, spine = b.Back[^1].rotation * up;
        float bent = Vector3.Angle(up, spine);
        var axis = bent <= HeadLevel ? up : Vector3.Slerp(up, spine, (bent - HeadLevel) / bent).normalized;
        float to = Mathf.DeltaAngle(chest + turn, b.Gaze);
        to = Mathf.Lerp(to, HeadTurn(to), w);
        if (b.Neck is not null)
        {
            Remember(b, b.Neck);
            b.Neck.rotation = Quaternion.AngleAxis((b.NeckPosed ? to - looks : to) * NeckShare * w, axis) * b.Neck.rotation;
        }
        Remember(b, b.Head);
        b.Head.rotation = Quaternion.AngleAxis(to - looks, axis) * Quaternion.AngleAxis(turn, up) * look;
    }

    /// <summary>How far he turns his head to see something so many degrees to the side of his chest (behind him he gives up).</summary>
    private static float HeadTurn(float side)
    {
        float far = Math.Abs(side), most = HeadMost - HeadFree;
        float to = far <= HeadFree ? far : HeadFree + most * (1f - Mathf.Exp((HeadFree - far) / most));
        return Math.Sign(side) * to * Mathf.Clamp01((180f - far) / 40f);
    }

    /// <summary>The part of a turn that goes about the upright (degrees). (The bones of their backs and heads stand upright, facing ahead.)</summary>
    private static float Sideways(Quaternion q) => Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(q.y, q.w) * Mathf.Rad2Deg);

    /// <summary>The jolt of a blow on his guard: it gives way a little, a perfect block strikes out.</summary>
    private static void Kick(Man m, Quaternion face, ref Vector3 hand, ref Quaternion turned)
    {
        float since = Time.time - m.KickAt;
        if (since > 0.22f) return;
        float a = Mathf.Clamp01(1f - since / 0.22f);
        a *= a * Mathf.Clamp01(since / 0.035f);
        hand += face * (m.KickOut ? new Vector3(-0.03f, 0.03f, 0.1f) : new Vector3(0f, -0.02f, -0.07f)) * a;
        turned = Quaternion.AngleAxis((m.KickOut ? 24f : -9f) * a, face * Vector3.right) * turned;
    }

    /// <summary>Which side of the line from end to end the middle joint is on (length 1).</summary>
    private static Vector3 Elbow(Transform upper, Transform lower, Transform end)
    {
        var a = upper.position;
        return Vector3.ProjectOnPlane(lower.position - a, end.position - a).normalized;
    }

    /// <summary>
    /// Bends an arm or a leg so that its end is at <paramref name="target"/>, turned as <paramref name="turn"/>: the middle
    /// joint opened or closed about its own hinge, the limb swung there as a whole, and turned about the line from end to end
    /// until the joint is on the side of <paramref name="pole"/> (and <paramref name="swivel"/> degrees on). With
    /// <paramref name="rest"/> (how the hand sits on an unturned forearm) the forearm takes half of the hand's roll, as Unity's own.
    /// That roll is counted on from the last frame's (<paramref name="rolled"/>): half of it, past half a turn, would throw the
    /// forearm over to the other side at once. <paramref name="middle"/>: about where that arm's roll usually is.
    /// <paramref name="loose"/> (0..1): the hand holds on to nothing and just sits on its forearm.
    /// </summary>
    private static void Limb(Body b, Transform upper, Transform lower, Transform end, Vector3 target, Quaternion turn, Vector3 pole, float swivel, Quaternion? rest,
                             ref float rolled, float middle, float loose = 0f)
    {
        Remember(b, upper);
        Remember(b, lower);
        Remember(b, end);
        var a = upper.position;
        Vector3 u = a - lower.position, v = end.position - lower.position;
        float la = u.magnitude, lb = v.magnitude;
        var to = target - a;
        if (la < 1e-3f || lb < 1e-3f || to.sqrMagnitude < 1e-6f) return;
        float far = Mathf.Clamp(to.magnitude, Math.Abs(la - lb) + 1e-3f, la + lb - 1e-3f);
        float open = Mathf.Acos(Mathf.Clamp((la * la + lb * lb - far * far) / (2f * la * lb), -1f, 1f)) * Mathf.Rad2Deg;
        var hinge = Vector3.Cross(u, v);
        if (hinge.sqrMagnitude < 1e-8f) hinge = Vector3.Cross(pole, to);
        if (hinge.sqrMagnitude < 1e-8f) return;
        lower.rotation = Quaternion.AngleAxis(open - Vector3.Angle(u, v), hinge.normalized) * lower.rotation;
        upper.rotation = Quaternion.FromToRotation(end.position - a, to) * upper.rotation;
        var along = to.normalized;
        Vector3 has = Vector3.ProjectOnPlane(lower.position - a, along), want = Vector3.ProjectOnPlane(pole, along);
        if (has.sqrMagnitude > 1e-8f && want.sqrMagnitude > 1e-8f)
            upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(has, want, along) + swivel, along) * upper.rotation;
        if (rest is { } r)
        {
            if (loose > 0f) turn = Quaternion.Slerp(turn, lower.rotation * r, loose);
            var fore = (end.position - lower.position).normalized;
            var roll = turn * Quaternion.Inverse(lower.rotation * r);
            float angle = 2f * Mathf.Atan2(roll.x * fore.x + roll.y * fore.y + roll.z * fore.z, roll.w) * Mathf.Rad2Deg;
            if (loose > 0.5f) { } // (not held by anything: it keeps its number for when it is again)
            else if (float.IsNaN(rolled))
                rolled = middle + Mathf.DeltaAngle(middle, angle);
            else rolled += Mathf.DeltaAngle(rolled, angle);
            if (Math.Abs(rolled - middle) > 240f) rolled = middle + Mathf.DeltaAngle(middle, rolled); // (wrung round: never by his own moves)
            if (!float.IsNaN(rolled)) lower.rotation = Quaternion.AngleAxis(rolled * 0.5f * (1f - loose), fore) * lower.rotation;
        }
        end.rotation = turn;
    }

    // ------------------------------------------------------------------ the Melee Editor

    /// <summary>Whom the editor has open, and which of the fighters' moves (KatanaMoves' numbers; -1 = none), which pose of it.</summary>
    public static Man EditMan { get; private set; }
    public static int EditMove = -1, EditKey;
    /// <summary>Seconds into playing the move, or -1.</summary>
    public static float EditPlay = -1f;
    private const float PlaySpeed = 0.5f;

    public static bool EditShows => EditMan is not null && Util.Alive(EditMan.Ec) && Holds(EditMan);

    /// <summary>The swordsman she looks at (within 12 m, near the middle of the screen), for the editor to open; null without one.</summary>
    public static Man LookedAt()
    {
        var cam = Camera.main;
        if (!Refs.InLevel || !Util.Alive(cam)) return null;
        try { Scan(); }
        catch (Exception e) { Util.Warn("npc-scan", e); }
        var eye = cam.transform;
        Man best = null;
        float least = 20f;
        foreach (var m in Men.Values)
        {
            if (!m.Whole || !Holds(m)) continue;
            var to = m.Ec.transform.position + Vector3.up * 1.2f - eye.position;
            float off = to.magnitude > 12f ? 180f : Vector3.Angle(to, eye.forward);
            if (off >= least) continue;
            least = off;
            best = m;
        }
        return best;
    }

    public static void EditOpen(Man m, int move, int key)
    {
        EditMan = m;
        EditMove = move;
        EditKey = key;
        EditPlay = -1f;
    }

    public static void EditClose()
    {
        EditMan = null;
        EditMove = -1;
        EditPlay = -1f;
    }

    /// <summary>The way he faces, which his poses are seen along (null: he isn't there).</summary>
    public static Quaternion? EditFace => EditShows ? Face(EditMan) : null;

    /// <summary>His turned chest in pose k, which its hand place is counted in (the way he faces, with his shotgun).</summary>
    public static Quaternion? EditChest(int move, int k) =>
        EditFace is not { } face ? null
        : NpcMoves.Shoots(move) ? face : face * Quaternion.AngleAxis(NpcMoves.Get(move, k, KatanaMoves.Kind.Body, false).x, Vector3.up);

    /// <summary>The middle of his chest, for the free view to go round.</summary>
    public static Vector3? EditMiddle => EditShows && EditMan.Bones is { } b && Util.Alive(b.RUpper)
        ? (b.RUpper.position + b.LUpper.position) * 0.5f - Vector3.up * 0.15f : EditShows ? EditMan.Ec.transform.position + Vector3.up * 1.3f : null;

    private static Shape Edited(Man m)
    {
        int move = NpcMoves.Of(EditMove, out _);
        var keys = m.Who.Moves[move];
        if (move is NpcMoves.Shotgun or NpcMoves.Reload)
        {
            if (EditPlay >= 0f) EditPlay += Time.unscaledDeltaTime;
            bool Show(float t) => move == NpcMoves.Reload ? EditLoad(m, EditKey, t) : EditShot(m, EditKey, t);
            if (!Show(EditPlay >= 0f ? EditPlay * PlaySpeed : -1f))
            {
                EditPlay = -1f;
                Show(-1f);
            }
            return ShapeOf(m.Who, m.Who.Moves[NpcMoves.Stance], 0, 0f);
        }
        if (m.Shot is not null) Stops(m);
        if (EditPlay >= 0f)
        {
            EditPlay += Time.unscaledDeltaTime;
            if (Played(m, move, EditPlay * PlaySpeed, out var shape)) return shape;
            EditPlay = -1f;
        }
        return ShapeOf(m.Who, keys, Math.Clamp(EditKey, 0, keys.Length - 1), 0f);
    }

    /// <summary>The move from his stance and back into it, t seconds in; false when it's over.</summary>
    private static bool Played(Man m, int move, float t, out Shape shape)
    {
        var keys = m.Who.Moves[move];
        var stance = ShapeOf(m.Who, m.Who.Moves[NpcMoves.Stance], 0, 0f);
        shape = stance;
        bool slash = move <= NpcMoves.Slash2, slam = move == NpcMoves.Slam, stab = move == NpcMoves.Stab;
        float speed = slash || stab ? Math.Clamp(m.Who.Speed[move], 0.25f, 3f) : 1f;
        float wind = slash ? WindFirst / speed : stab ? StabCharge / speed : RaiseTime * 2f, cut = slash ? CutTime / speed : stab ? StabThrust / speed : slam ? SlamTime : 0.5f,
              stay = slash ? 0.05f : slam ? SlamHold : stab ? StabHold : 0f;
        t -= 0.1f;
        if (t < 0f) return true;
        var first = ShapeOf(m.Who, keys, 0, 0f);
        if (stab && t < wind) shape = DrawnBack(m, stance, t, 0f);
        else if (t < wind) shape = Blend(stance, first, Ease(t / wind));
        else if ((t -= wind) < cut)
        {
            m.From = first;
            m.Aim = 0f;
            if (stab) m.From = DrawnBack(m, stance, wind, 0f);
            shape = slash || slam ? Strike(m, keys, t / cut) : stab ? Lunge(m, t / cut) : first;
        }
        else if ((t -= cut) < stay + BackTime) shape = Blend(ShapeOf(m.Who, keys, keys.Length - 1, 0f), stance, Ease((t - stay) / BackTime));
        else return false;
        return true;
    }
}
