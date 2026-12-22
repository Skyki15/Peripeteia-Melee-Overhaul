using System;
using System.Diagnostics;
using System.Text;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// [Debug] Profile: how much frame time each of the mod's hooks takes, written to the log every 5 seconds
/// (milliseconds per frame on average and in the worst frame, calls per frame), with the game's own frame times,
/// how many frames were spikes (over twice the average) and how many garbage collections ran.
/// </summary>
internal static class Prof
{
    public const int Bind = 0, Pose = 1, UpdatePost = 2, LatePre = 3, Swing = 4, Carry = 5, Dual = 6, Trail = 7,
        Tick = 8, IK = 9, Hits = 10, Move = 11, Count = 12;

    private static readonly string[] Names =
        { "keys", "pose", "update-post", "late-pre", "swing", "carry", "dual", "trail", "tick", "hand-IK", "hits", "movement" };

    private static readonly long[] Frame = new long[Count], Total = new long[Count], Worst = new long[Count];
    private static readonly int[] Calls = new int[Count];
    private static int _frame = -1, _frames, _spikes, _gc0;
    private static float _since, _sumDt, _maxDt;
    private static readonly float[] Dts = new float[1024];

    public static bool On => Plugin.Profile.Value;

    public static long Start() => On ? Stopwatch.GetTimestamp() : 0L;

    public static void Stop(int section, long start)
    {
        if (start == 0L) return;
        Roll();
        Frame[section] += Stopwatch.GetTimestamp() - start;
        Calls[section]++;
    }

    /// <summary>Closes the last frame's numbers when a new frame starts; writes the report every 5 s.</summary>
    private static void Roll()
    {
        int f = Time.frameCount;
        if (f == _frame) return;
        _frame = f;
        for (int i = 0; i < Count; i++)
        {
            Total[i] += Frame[i];
            if (Frame[i] > Worst[i]) Worst[i] = Frame[i];
            Frame[i] = 0;
        }
        float dt = Time.unscaledDeltaTime;
        if (_frames < Dts.Length) Dts[_frames] = dt;
        _frames++;
        _sumDt += dt;
        if (dt > _maxDt) _maxDt = dt;
        _since += dt;
        if (_since < 5f) return;

        double ms = 1000.0 / Stopwatch.Frequency;
        float avg = _sumDt / Math.Max(1, _frames);
        int n = Math.Min(_frames, Dts.Length);
        for (int i = 0; i < n; i++)
            if (Dts[i] > avg * 2f) _spikes++;
        int gc = GC.CollectionCount(0);
        var sb = new StringBuilder();
        sb.Append($"Profile: {_frames} frames, {1f / Math.Max(1e-4f, avg):F0} fps average, worst frame {_maxDt * 1000f:F1} ms, " +
                  $"{_spikes} spikes (over {avg * 2000f:F1} ms), {gc - _gc0} managed GCs. Mod per frame (avg / worst ms, calls):");
        for (int i = 0; i < Count; i++)
        {
            if (Total[i] == 0 && Calls[i] == 0) continue;
            sb.Append($" {Names[i]} {Total[i] * ms / Math.Max(1, _frames):F3}/{Worst[i] * ms:F2} ({Calls[i] / (float)Math.Max(1, _frames):F0})");
        }
        Plugin.L.LogInfo(sb.ToString());
        Array.Clear(Total, 0, Count);
        Array.Clear(Worst, 0, Count);
        Array.Clear(Calls, 0, Count);
        _frames = _spikes = 0;
        _since = _sumDt = _maxDt = 0f;
        _gc0 = gc;
    }
}
