using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// The line a bullet leaves when it glances off the blade (a ricochet) or is sent back (a perfect parry): a thin
/// amber streak from the blade to where the bullet went, fading out over FadeTime, like the lines of the ricochets in
/// Madness Combat 9.5 (the user's reference clip, 2026-11-29). It was warm white like those at first; the user wanted
/// it the colour of the guns' own tracers, so it now is (see Amber).
///
/// The enemy gun's own tracer (Shoot.trailManager, EffectPoolManager.next) wasn't enough: it's a bullet-length dash
/// that shows for a frame or two, and it comes from the gun's own small pool, which the gun's next shots take back.
/// In the user's videos no ricochet could be seen, although the log showed every one of them fired.
///
/// Each streak is a thin stretched cube (no collider) with its own copy of the see-through unlit material the hitbox
/// view uses (Trail.Tinted), so it can fade on its own. A small pool is reused, oldest first.
/// </summary>
internal static class Streaks
{
    private const float FadeTime = 0.25f, Width = 0.02f, MaxLength = 60f;
    private const int PoolSize = 16;

    /// <summary>
    /// The guns' tracer colour. In the user's video the game's tracers show as about (212, 188, 85) on screen (the
    /// level's grading tones everything green), and our first warm white (1, 0.94, 0.75) showed as (225, 221, 202).
    /// Through the same exposure and tone mapping this colour comes out at about (225, 195, 75): the tracers' amber,
    /// a touch more orange. It is darker than the white, so the streak is a little wider (2 cm, was 1.5).
    /// </summary>
    private static readonly Color Amber = new(1f, 0.74f, 0.32f, 1f);
    private static readonly string[] ColorSlots = { "_UnlitColor", "_BaseColor", "_Color" };

    private sealed class Streak
    {
        public GameObject Go;
        public Material Mat;
        public float Start;
        public float Length;
    }

    private static readonly List<Streak> Pool = new();
    private static int _next;
    private static bool _failed, _reported;

    /// <summary>A streak from <paramref name="from"/> (the blade) to <paramref name="to"/> (where the bullet went).</summary>
    public static void Spawn(Vector3 from, Vector3 to)
    {
        if (_failed) return;
        var d = to - from;
        float len = d.magnitude;
        if (len < 0.05f) return;
        if (len > MaxLength)
        {
            d = d / len * MaxLength;
            len = MaxLength;
        }
        var s = Take();
        if (s is null) return;
        var t = s.Go.transform;
        t.SetPositionAndRotation(from + d * 0.5f, Quaternion.LookRotation(d));
        t.localScale = new Vector3(Width, Width, len);
        s.Length = len;
        s.Start = Time.time; // game time: in slow motion it lingers as long as everything else
        SetAlpha(s, 1f);
        if (!s.Go.activeSelf) s.Go.SetActive(true);
        if (!_reported)
        {
            _reported = true;
            Plugin.L.LogInfo($"Ricochet streaks: amber like the guns' tracers, drawn with a copy of '{s.Mat.name}' ({s.Mat.shader?.name}), {Width * 100f:0.#} cm wide, fading in {FadeTime:0.##} s.");
        }
    }

    /// <summary>Every frame: the streaks fade and thin out, then hide.</summary>
    public static void Tick()
    {
        foreach (var s in Pool)
        {
            if (!Util.Alive(s.Go) || !s.Go.activeSelf) continue;
            float k = (Time.time - s.Start) / FadeTime;
            if (k >= 1f || k < 0f)
            {
                s.Go.SetActive(false);
                continue;
            }
            float left = 1f - k;
            SetAlpha(s, left * left);
            float w = Width * (0.4f + 0.6f * left);
            s.Go.transform.localScale = new Vector3(w, w, s.Length);
        }
    }

    /// <summary>A streak to use: a new one while the pool fills, then the oldest.</summary>
    private static Streak Take()
    {
        if (Pool.Count < PoolSize)
        {
            var made = Make();
            if (made is null) return null;
            Pool.Add(made);
            return made;
        }
        int i = _next++ % Pool.Count;
        var s = Pool[i];
        if (Util.Alive(s.Go) && Util.Alive(s.Mat)) return s;
        var fresh = Make();
        if (fresh is not null) Pool[i] = fresh;
        return fresh;
    }

    private static Streak Make()
    {
        try
        {
            var mat = Trail.Tinted(Amber);
            if (mat is null || !Util.Alive(mat))
            {
                _failed = true;
                Plugin.L.LogWarning("Ricochet streaks: no see-through material to draw them with; ricochets fly unseen.");
                return null;
            }
            mat.name = "MeleeOverhaul Ricochet Streak";
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "MeleeOverhaul Ricochet Streak";
            go.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(go);
            var col = go.GetComponent<Collider>();
            if (Util.Alive(col)) Object.Destroy(col); // just a picture: nothing to hit
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            return new Streak { Go = go, Mat = mat };
        }
        catch (Exception e)
        {
            _failed = true;
            Util.Warn("ricochet-streak", e);
            return null;
        }
    }

    private static void SetAlpha(Streak s, float a)
    {
        var c = new Color(Amber.r, Amber.g, Amber.b, Amber.a * a);
        foreach (var p in ColorSlots)
            if (s.Mat.HasProperty(p)) s.Mat.SetColor(p, c);
    }
}
