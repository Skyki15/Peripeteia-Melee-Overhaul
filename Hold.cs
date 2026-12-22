using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// A hand's pose from points that don't depend on how the rig's bones are oriented: the wrist (hand bone) and the
/// bases of the index and little fingers. The finger chains (children of the hand bone that have children) are found
/// by shape: the thumb is the base that sits apart from the other four, the index finger is the one
/// nearest the thumb, the little finger the farthest. The finger bases move rigidly with the hand bone (curling the
/// fingers only turns them), so these points always give the hand's real pose.
/// </summary>
internal static class HandShape
{
    private struct Found
    {
        public Transform Index, Little;
        public List<Transform> Fingers; // index .. little (base joints)
        public bool Ok;
    }

    private static readonly Dictionary<IntPtr, Found> Cache = new();

    public static bool Points(Transform hand, out Vector3 wrist, out Vector3 index, out Vector3 little)
    {
        wrist = index = little = default;
        if (!Get(hand, out var f)) return false;
        wrist = hand.position;
        index = f.Index.position;
        little = f.Little.position;
        return true;
    }

    /// <summary>
    /// Where a bar held in this LEFT hand's fist runs: its centre (<paramref name="palmToCentre"/> from the knuckle line
    /// toward the palm, a little back toward the wrist) and the hand's turn as (forward = wrist to knuckles, up = along
    /// the bar from the little finger's knuckle toward the index finger's).
    /// </summary>
    public static void LeftFist(Vector3 wrist, Vector3 index, Vector3 little, float palmToCentre, out Vector3 centre, out Quaternion turn)
    {
        var knuckles = (index + little) * 0.5f;
        var forward = (knuckles - wrist).normalized;
        var up = index - little;
        up = (up - forward * Vector3.Dot(up, forward)).normalized;
        var palm = Vector3.Cross(forward, -up); // a left hand's palm side (for a right hand it would be the back)
        centre = knuckles + palm * palmToCentre - forward * 0.01f;
        turn = Quaternion.LookRotation(forward, up);
    }

    /// <summary>The finger joints in the hand's own frame (x across toward the index, y out of the back, z toward the
    /// knuckles), for the log: shows how far the fingers are curled.</summary>
    public static string DescribeFingers(Transform hand)
    {
        if (!Get(hand, out var f)) return Util.Alive(hand) ? $"'{hand.name}': fingers not found" : "no hand";
        var w = hand.position;
        var knuckles = (f.Index.position + f.Little.position) * 0.5f;
        var forward = (knuckles - w).normalized;
        var across = f.Index.position - f.Little.position;
        across = (across - forward * Vector3.Dot(across, forward)).normalized;
        var inv = Quaternion.Inverse(Quaternion.LookRotation(forward, Vector3.Cross(forward, across)));
        var sb = new StringBuilder($"'{hand.name}' fingers (hand frame, from the wrist):");
        foreach (var b in f.Fingers)
        {
            sb.Append($" {b.name}");
            var t = b;
            for (int j = 0; j < 4 && Util.Alive(t); j++, t = t.childCount > 0 ? t.GetChild(0) : null)
                sb.Append(' ').Append(Dual.V(inv * (t.position - w)));
        }
        return sb.ToString();
    }

    private static bool Get(Transform hand, out Found f)
    {
        f = default;
        if (!Util.Alive(hand)) return false;
        if (!Cache.TryGetValue(hand.Pointer, out f) || (f.Ok && (!Util.Alive(f.Index) || !Util.Alive(f.Little))))
        {
            f = Find(hand);
            Cache[hand.Pointer] = f;
        }
        return f.Ok;
    }

    private static Found Find(Transform hand)
    {
        var bases = new List<Transform>();
        for (int i = 0; i < hand.childCount; i++)
        {
            var c = hand.GetChild(i);
            if (c.childCount > 0) bases.Add(c);
        }
        if (bases.Count < 5) return default; // without a thumb the index can't be told from the little finger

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
        if (bases.Count > 4) bases.RemoveRange(4, bases.Count - 4);
        return new Found { Index = bases[0], Little = bases[3], Fingers = bases, Ok = true };
    }
}
