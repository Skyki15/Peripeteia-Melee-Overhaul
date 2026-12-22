using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// A finger rig for Marie's gauntlet hands, made while the game runs.
///
/// Her hand meshes (Cube.003 right, Cube.001 left) are skinned to the hand bone only, and the rig's finger bones
/// (RFinger0..4 / LFinger0..4) sit centimetres away from the gauntlet's fingers, so bending them moves nothing (and
/// weighting the fingers to them makes the fingers fly off). This finds the gauntlet's own fingers in the mesh, puts
/// new joints at the gauntlet's knuckles (three per finger, two for the thumb) and moves the finger vertices onto them.
///
/// Plain Unity code except for MeshIO (the game's IL2CPP array wrappers): it works the same in the Unity editor.
///
/// How the fingers are found, in the hand bone's frame (+y runs from the wrist toward the finger tips, the way Blender
/// exports bones):
///  1. The vertices weighted to the hand bone alone are welded by position and linked by the mesh's edges.
///  2. Sweeping down from the finger tips toward the wrist, every finger grows as a piece of its own until, at the
///     knuckles, it touches a neighbour: that piece is the finger. The four biggest pieces are the fingers, the next
///     one the thumb.
///  3. A finger is three rings of four corners, highest first: the tip, the tip joint and the middle joint (the thumb
///     has the tip and one joint). The knuckle ring is the corners next to the lowest ring; they are shared with the
///     neighbouring fingers and stay on the hand.
///  4. Joints go to the middle of the knuckle ring and of the two lower rings. Each ring between two joints follows
///     both of them half and half, so the plates bend at the joint; the tip follows the last joint only.
///  5. The palm side is where the fingers already curl to (the model's fingers are slightly bent), and each finger
///     bends about the axis across it, so turning a joint by + closes the hand.
/// </summary>
public static class GauntletRig
{
    public const int JointCount = 14;

    /// <summary>Joints in order: 3 per finger (knuckle, middle joint, tip joint) from the index to the little finger, then the thumb's 2.</summary>
    public static readonly string[] JointNames =
    {
        "Index1", "Index2", "Index3", "Middle1", "Middle2", "Middle3", "Ring1", "Ring2", "Ring3",
        "Little1", "Little2", "Little3", "Thumb1", "Thumb2",
    };

    private static readonly string[] FingerNames = { "index", "middle", "ring", "little", "thumb" };

    /// <summary>The finger rig of one hand mesh, all in the hand bone's own frame.</summary>
    public sealed class Plan
    {
        /// <summary>Where each joint sits (hand bone frame).</summary>
        public readonly Vector3[] Pos = new Vector3[JointCount];

        /// <summary>Each joint's bend axis (hand bone frame): turning a joint by a positive angle about it closes the finger.</summary>
        public readonly Vector3[] Axis = new Vector3[JointCount];

        /// <summary>The joint each joint hangs from (-1: the hand).</summary>
        public readonly int[] Parent = new int[JointCount];

        /// <summary>Finger tips, index to little, then the thumb (hand bone frame).</summary>
        public readonly Vector3[] Tip = new Vector3[5];

        /// <summary>Toward the palm (hand bone frame).</summary>
        public Vector3 Palm;

        /// <summary>Per vertex: the joint it follows (-1: it keeps its own bones), the second joint (-1: none) and the first one's share.</summary>
        public int[] JointA, JointB;
        public float[] ShareA;

        /// <summary>How many vertices now follow a finger joint.</summary>
        public int Moved;

        /// <summary>A readable summary: joint places in centimetres, finger lengths.</summary>
        public string Report;
    }

    /// <summary>
    /// Works out the finger rig of a hand mesh. <paramref name="toHand"/> is the hand bone's bind pose (mesh space to the
    /// hand bone's frame), <paramref name="handBone"/> its index in the mesh's bones. Returns null (with the reason in
    /// <paramref name="why"/>) when the mesh isn't a hand like Marie's.
    /// </summary>
    public static Plan Analyse(Vector3[] verts, BoneWeight[] weights, Matrix4x4 toHand, int handBone, List<int[]> triangles, out string why)
    {
        why = null;
        int n = verts.Length;
        if (weights is null || weights.Length != n)
        {
            why = "the mesh has no bone weights";
            return null;
        }

        // 1. Hand-only vertices, in the hand's frame, welded by position.
        var p = new Vector3[n];
        var rep = new int[n];
        int pure = 0;
        var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var hi = -lo;
        for (int i = 0; i < n; i++)
        {
            p[i] = toHand.MultiplyPoint3x4(verts[i]);
            rep[i] = -1;
            if (WeightOn(weights[i], handBone) < 0.99f) continue;
            rep[i] = i;
            pure++;
            lo = Vector3.Min(lo, p[i]);
            hi = Vector3.Max(hi, p[i]);
        }
        if (pure < 60)
        {
            why = $"only {pure} vertices follow the hand bone alone";
            return null;
        }
        float step = Math.Max((hi - lo).magnitude * 1e-4f, 1e-9f);
        var keyed = new Dictionary<(long, long, long), int>();
        for (int i = 0; i < n; i++)
        {
            if (rep[i] < 0) continue;
            var key = ((long)Math.Round(p[i].x / step), (long)Math.Round(p[i].y / step), (long)Math.Round(p[i].z / step));
            if (keyed.TryGetValue(key, out int r)) rep[i] = r;
            else keyed[key] = i;
        }
        var adj = new Dictionary<int, HashSet<int>>();
        foreach (var r in keyed.Values) adj[r] = new HashSet<int>();
        foreach (var tri in triangles)
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                Link(rep, adj, tri[k], tri[k + 1]);
                Link(rep, adj, tri[k + 1], tri[k + 2]);
                Link(rep, adj, tri[k + 2], tri[k]);
            }

        // 2. Sweep from the tips down; a piece is remembered when it first touches another one.
        var order = keyed.Values.OrderByDescending(r => p[r].y).ToList();
        var up = new Dictionary<int, int>();
        var members = new Dictionary<int, List<int>>();
        var tips = new Dictionary<int, List<int>>();
        var pieces = new Dictionary<int, List<int>>();
        int Root(int x)
        {
            while (up[x] != x)
            {
                up[x] = up[up[x]];
                x = up[x];
            }
            return x;
        }
        foreach (int r in order)
        {
            up[r] = r;
            members[r] = new List<int> { r };
            tips[r] = new List<int>();
            var roots = new HashSet<int>();
            foreach (int q in adj[r])
                if (up.ContainsKey(q) && q != r) roots.Add(Root(q));
            roots.Remove(r);
            if (roots.Count == 0) tips[r].Add(r);
            if (roots.Count >= 2)
                foreach (int x in roots)
                    if (tips[x].Count == 1 && !pieces.ContainsKey(tips[x][0]))
                        pieces[tips[x][0]] = new List<int>(members[x]);
            foreach (int x in roots)
            {
                int a = Root(r), b = Root(x);
                if (a == b) continue;
                up[b] = a;
                members[a].AddRange(members[b]);
                tips[a].AddRange(tips[b]);
            }
        }
        var found = pieces.Values.Where(s => s.Count >= 8).OrderByDescending(s => s.Count).ToList();
        string sizes = string.Join(", ", pieces.Values.Select(s => s.Count).OrderByDescending(c => c));
        if (found.Count < 5 || found[3].Count < 12)
        {
            why = $"the fingers weren't found (pieces of {sizes} corners; needs 4 of 12 or more and a thumb of 8 or more)";
            return null;
        }
        foreach (var s in found) s.Sort((a, b) => p[b].y.CompareTo(p[a].y));
        var fingers = found.GetRange(0, 4);
        var thumb = found[4];

        // 3. Rings.
        var tTip = thumb.GetRange(0, 4);
        var tMid = thumb.GetRange(4, 4);
        var tBase = RingBelow(tMid, new HashSet<int>(thumb.Take(8)), adj);
        if (tBase.Count < 2)
        {
            why = "the thumb's base wasn't found";
            return null;
        }
        Vector3 t0 = Centre(p, tBase), t1 = Centre(p, tMid), tEnd = Centre(p, tTip);

        var rings = new List<(List<int> r0, List<int> r1, List<int> r2, List<int> tip, Vector3 c0, Vector3 c1, Vector3 c2, Vector3 end)>();
        foreach (var s in fingers)
        {
            var tip = s.GetRange(0, 4);
            var r2 = s.GetRange(4, 4);
            var r1 = s.GetRange(8, 4);
            var r0 = RingBelow(r1, new HashSet<int>(s.Take(12)), adj);
            if (r0.Count < 2)
            {
                why = "a finger's knuckle wasn't found";
                return null;
            }
            rings.Add((r0, r1, r2, tip, Centre(p, r0), Centre(p, r1), Centre(p, r2), Centre(p, tip)));
        }
        // Index first: the finger whose knuckle is nearest the thumb's base, then outward.
        rings.Sort((a, b) => (a.c0 - t0).sqrMagnitude.CompareTo((b.c0 - t0).sqrMagnitude));

        // Each ring must be small next to the gap to the next one, or these aren't finger segments.
        foreach (var f in rings)
        {
            if (!Compact(p, f.r1, f.c1, f.c2) || !Compact(p, f.r2, f.c2, f.end) || !Compact(p, f.tip, f.end, f.c2))
            {
                why = "a finger's rings don't look like finger segments";
                return null;
            }
        }
        if (!Compact(p, tMid, t1, tEnd) || !Compact(p, tTip, tEnd, t1))
        {
            why = "the thumb's rings don't look like finger segments";
            return null;
        }

        // 5. The palm side: where the fingers curl to (away from the line of their first segment).
        var palm = Vector3.zero;
        foreach (var f in rings)
        {
            var u = (f.c1 - f.c0).normalized;
            var v = f.end - f.c0;
            palm += v - u * Vector3.Dot(v, u);
        }
        if (palm.magnitude < 1e-6f)
        {
            why = "the fingers are dead straight, so the palm side can't be told";
            return null;
        }
        palm.Normalize();

        // 4. Joints and weights.
        var plan = new Plan { Palm = palm };
        var jointOf = new Dictionary<int, (int a, int b, float share)>();
        for (int fi = 0; fi < 4; fi++)
        {
            var f = rings[fi];
            int j = fi * 3;
            plan.Pos[j] = f.c0;
            plan.Pos[j + 1] = f.c1;
            plan.Pos[j + 2] = f.c2;
            plan.Parent[j] = -1;
            plan.Parent[j + 1] = j;
            plan.Parent[j + 2] = j + 1;
            plan.Tip[fi] = f.end;
            var axis = Vector3.Cross((f.end - f.c0).normalized, palm).normalized;
            plan.Axis[j] = plan.Axis[j + 1] = plan.Axis[j + 2] = axis;
            foreach (int r in f.r1) jointOf[r] = (j, j + 1, 0.5f);
            foreach (int r in f.r2) jointOf[r] = (j + 1, j + 2, 0.5f);
            foreach (int r in f.tip) jointOf[r] = (j + 2, -1, 1f);
        }
        plan.Pos[12] = t0;
        plan.Pos[13] = t1;
        plan.Parent[12] = -1;
        plan.Parent[13] = 12;
        plan.Tip[4] = tEnd;
        // The thumb closes across the palm toward the middle finger's middle joint.
        var thumbAxis = Vector3.Cross((tEnd - t0).normalized, (rings[1].c1 - t0).normalized).normalized;
        plan.Axis[12] = plan.Axis[13] = thumbAxis;
        foreach (int r in tMid) jointOf[r] = (12, 13, 0.5f);
        foreach (int r in tTip) jointOf[r] = (13, -1, 1f);

        plan.JointA = new int[n];
        plan.JointB = new int[n];
        plan.ShareA = new float[n];
        for (int i = 0; i < n; i++)
        {
            plan.JointA[i] = plan.JointB[i] = -1;
            if (rep[i] < 0 || !jointOf.TryGetValue(rep[i], out var w)) continue;
            plan.JointA[i] = w.a;
            plan.JointB[i] = w.b;
            plan.ShareA[i] = w.share;
            plan.Moved++;
        }

        var sb = new StringBuilder();
        sb.Append($"{keyed.Count} corners on the hand alone, finger pieces {sizes}; palm side {V(palm, 1f)}; ");
        sb.Append("joints (cm, hand bone frame)");
        for (int fi = 0; fi < 4; fi++)
        {
            var f = rings[fi];
            sb.Append($"; {FingerNames[fi]} {V(f.c0)} {V(f.c1)} {V(f.c2)} tip {V(f.end)}, segments {L(f.c1 - f.c0)}/{L(f.c2 - f.c1)}/{L(f.end - f.c2)}");
        }
        sb.Append($"; thumb {V(t0)} {V(t1)} tip {V(tEnd)}, segments {L(t1 - t0)}/{L(tEnd - t1)}");
        plan.Report = sb.ToString();
        return plan;
    }

    /// <summary>One hand's joints, as made by <see cref="MakeJoints"/>.</summary>
    public sealed class HandRig
    {
        public Transform Hand;
        public readonly Transform[] Joints = new Transform[JointCount];
        public readonly Quaternion[] Rest = new Quaternion[JointCount];

        /// <summary>Bend axis of each joint in its own frame (positive angles close the finger).</summary>
        public readonly Vector3[] Axis = new Vector3[JointCount];

        /// <summary>Bind poses of the joints for meshes bound the way the analysed mesh is.</summary>
        public readonly Matrix4x4[] Bind = new Matrix4x4[JointCount];

        /// <summary>Current bend of each joint (degrees).</summary>
        public readonly float[] Angle = new float[JointCount];

        public bool Alive
        {
            get
            {
                if (Hand == null) return false;
                foreach (var j in Joints)
                    if (j == null) return false;
                return true;
            }
        }

        /// <summary>Bends joint <paramref name="j"/> to <paramref name="degrees"/> from the model's own pose.</summary>
        public void Bend(int j, float degrees)
        {
            Angle[j] = degrees;
            Joints[j].localRotation = Rest[j] * Quaternion.AngleAxis(degrees, Axis[j]);
        }
    }

    /// <summary>
    /// Makes the joints under <paramref name="hand"/>: each finger's first joint hangs from <paramref name="chainParents"/>
    /// (index, middle, ring, little, thumb; things that move rigidly with the hand, such as the rig's own finger bases;
    /// null = the hand), the others from the joint before. <paramref name="handBind"/> is the hand bone's bind pose in
    /// the analysed mesh.
    /// </summary>
    public static HandRig MakeJoints(Plan plan, Transform hand, Transform[] chainParents, Matrix4x4 handBind, string prefix)
    {
        var rig = new HandRig { Hand = hand };
        for (int j = 0; j < JointCount; j++)
        {
            int chain = j < 12 ? j / 3 : 4;
            Transform parent = plan.Parent[j] >= 0 ? rig.Joints[plan.Parent[j]]
                : chainParents is not null && chain < chainParents.Length && chainParents[chain] != null ? chainParents[chain] : hand;
            var t = new GameObject(prefix + JointNames[j]).transform;
            t.SetParent(parent, false);
            t.position = hand.TransformPoint(plan.Pos[j]);
            t.rotation = hand.rotation; // at rest every joint is turned like the hand, so the plan's axes hold in its frame
            rig.Joints[j] = t;
            rig.Rest[j] = t.localRotation;
            rig.Axis[j] = plan.Axis[j];
        }
        // Bind pose of a joint = (the joint in the hand's frame)^-1 * the hand's bind pose.
        var handFromWorld = hand.worldToLocalMatrix;
        for (int j = 0; j < JointCount; j++)
            rig.Bind[j] = (handFromWorld * rig.Joints[j].localToWorldMatrix).inverse * handBind;
        return rig;
    }

    /// <summary>
    /// A copy of <paramref name="source"/> whose finger vertices follow the joints. The joints' bones are added after the
    /// mesh's own (<paramref name="boneCount"/> of them), in <see cref="JointNames"/> order.
    /// </summary>
    public static Mesh RiggedCopy(Mesh source, Plan plan, HandRig rig, BoneWeight[] weights, Matrix4x4[] bindposes)
    {
        int boneCount = bindposes.Length;
        var copy = MeshIO.Copy(source);
        copy.name = source.name + " (fingers)";
        var w = (BoneWeight[])weights.Clone();
        for (int i = 0; i < w.Length; i++)
        {
            int a = plan.JointA[i];
            if (a < 0) continue;
            int b = plan.JointB[i];
            float share = b < 0 ? 1f : plan.ShareA[i];
            w[i] = new BoneWeight
            {
                boneIndex0 = boneCount + a,
                weight0 = share,
                boneIndex1 = b < 0 ? 0 : boneCount + b,
                weight1 = b < 0 ? 0f : 1f - share,
            };
        }
        var bind = new Matrix4x4[boneCount + JointCount];
        Array.Copy(bindposes, bind, boneCount);
        Array.Copy(rig.Bind, 0, bind, boneCount, JointCount);
        MeshIO.SetBindposes(copy, bind); // first, so the new weights never point past the bind poses
        MeshIO.SetWeights(copy, w);
        return copy;
    }

    /// <summary>
    /// The rig's own finger bases (children of the hand that have children), as index, middle, ring, little, thumb:
    /// the thumb is the base farthest from the others, the index the one nearest the thumb. Null if there aren't five.
    /// </summary>
    public static Transform[] FingerBases(Transform hand)
    {
        var bases = new List<Transform>();
        for (int i = 0; i < hand.childCount; i++)
        {
            var c = hand.GetChild(i);
            if (c.childCount > 0) bases.Add(c);
        }
        if (bases.Count != 5) return null;
        Transform thumb = null;
        float worst = -1f;
        foreach (var b in bases)
        {
            float sum = 0f;
            foreach (var o in bases) sum += (o.position - b.position).magnitude;
            if (sum > worst)
            {
                worst = sum;
                thumb = b;
            }
        }
        bases.Remove(thumb);
        var tp = thumb.position;
        bases.Sort((a, b) => (a.position - tp).sqrMagnitude.CompareTo((b.position - tp).sqrMagnitude));
        bases.Add(thumb);
        return bases.ToArray();
    }

    // ------------------------------------------------------------------ helpers

    private static float WeightOn(BoneWeight w, int bone)
    {
        float s = 0f;
        if (w.boneIndex0 == bone) s += w.weight0;
        if (w.boneIndex1 == bone) s += w.weight1;
        if (w.boneIndex2 == bone) s += w.weight2;
        if (w.boneIndex3 == bone) s += w.weight3;
        return s;
    }

    private static void Link(int[] rep, Dictionary<int, HashSet<int>> adj, int a, int b)
    {
        if (a < 0 || b < 0 || a >= rep.Length || b >= rep.Length) return;
        int ra = rep[a], rb = rep[b];
        if (ra < 0 || rb < 0 || ra == rb) return;
        adj[ra].Add(rb);
        adj[rb].Add(ra);
    }

    /// <summary>The corners next to <paramref name="ring"/> that aren't in <paramref name="above"/>.</summary>
    private static List<int> RingBelow(List<int> ring, HashSet<int> above, Dictionary<int, HashSet<int>> adj)
    {
        var s = new HashSet<int>();
        foreach (int r in ring)
            foreach (int q in adj[r])
                if (!above.Contains(q)) s.Add(q);
        return s.ToList();
    }

    private static Vector3 Centre(Vector3[] p, List<int> ring)
    {
        var c = Vector3.zero;
        foreach (int r in ring) c += p[r];
        return c / ring.Count;
    }

    /// <summary>The ring's corners lie close round its centre, compared with the gap to the next ring.</summary>
    private static bool Compact(Vector3[] p, List<int> ring, Vector3 centre, Vector3 next)
    {
        float gap = (next - centre).magnitude;
        if (gap <= 1e-6f) return false;
        foreach (int r in ring)
            if ((p[r] - centre).magnitude > 0.75f * gap) return false;
        return true;
    }

    private static string V(Vector3 v, float scale = 100f) =>
        string.Format(CultureInfo.InvariantCulture, "({0:0.0#},{1:0.0#},{2:0.0#})", v.x * scale, v.y * scale, v.z * scale);

    private static string L(Vector3 v) => (v.magnitude * 100f).ToString("0.0", CultureInfo.InvariantCulture);
}
