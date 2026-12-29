using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// A white trail behind the sabre while it strikes: a ribbon spanning the blade (from just above the guard to the
/// tip), recorded every frame at the blade's final place (after the body pose, the carry and dual wield) and kept
/// for TrailTime seconds in the world, fading with age and toward the guard. Between recorded frames the edges are
/// smoothed (Catmull-Rom), so a fast arc stays round. The same behind the blades of others who strike (Emit; NpcTrails).
///
/// HDRP renders only its own shaders, so the material is a copy of one of the game's own see-through materials
/// (HDRP/Unlit, else its particle shader graphs), turned white (brighter than white with TrailGlow above 1, so it
/// glows); the fade is drawn by a small gradient texture on the ribbon's UVs (x = age, y = along the blade) and by
/// the vertex colours, whichever the shader uses.
/// </summary>
internal static class Trail
{
    private struct Sample
    {
        public Vector3 Base, Tip;
        public float Time;
    }

    private const int MaxSamples = 64, MaxSub = 6;
    private const int MaxOthers = 12;
    private const float BaseAt = 0.12f; // where the ribbon starts along the blade (0 = hand, 1 = tip)

    /// <summary>One blade's ribbon.</summary>
    private sealed class Ribbon
    {
        public IntPtr Of; // whose blade (hers: zero)
        public readonly List<Sample> Samples = new();
        public GameObject Go;
        public Mesh Mesh;
        public MeshRenderer Renderer;

        public void Add(Vector3 from, Vector3 to, float now)
        {
            if (Samples.Count > 0 && Samples[Samples.Count - 1].Time >= now) Samples.RemoveAt(Samples.Count - 1); // (the game stands still)
            Samples.Add(new Sample { Base = from, Tip = to, Time = now });
            if (Samples.Count > MaxSamples) Samples.RemoveAt(0);
        }

        public void Hide()
        {
            Samples.Clear();
            if (Util.Alive(Renderer)) Renderer.enabled = false;
        }
    }

    private static readonly Ribbon Hers = new();
    private static readonly List<Ribbon> Others = new(); // (used again and again)
    private static Material _material;
    private static bool _usesTexture, _searched, _failed;
    private static float _nextSearch;

    // Scratch buffers for the mesh (resized when needed).
    private static Vector3[] _verts = Array.Empty<Vector3>();
    private static Vector2[] _uvs = Array.Empty<Vector2>();
    private static Color[] _colors = Array.Empty<Color>();
    private static int[] _tris = Array.Empty<int>();
    private static readonly List<Vector3> EdgeA = new(), EdgeB = new();
    private static readonly List<float> EdgeT = new();

    public static void Clear()
    {
        Hers.Hide();
        foreach (var r in Others) r.Hide();
    }

    /// <summary>
    /// Somebody else's blade strikes: where it is in this frame (its foot and its tip). Before Late; a strike is a new one
    /// after a pause.
    /// </summary>
    public static void Emit(IntPtr whose, Vector3 foot, Vector3 tip)
    {
        if (!Plugin.Enabled.Value || !Plugin.TrailEnabled.Value) return;
        Ribbon mine = null, free = null;
        foreach (var r in Others)
        {
            if (r.Samples.Count == 0) free = r;
            else if (r.Of == whose) mine = r;
        }
        if (mine is not null && Time.time - mine.Samples[mine.Samples.Count - 1].Time > 0.05f + Time.deltaTime) mine.Samples.Clear();
        if (mine is null && free is null)
        {
            if (Others.Count >= MaxOthers) return;
            Others.Add(free = new Ribbon());
        }
        mine ??= free;
        mine.Of = whose;
        mine.Add(foot, tip, Time.time);
    }

    /// <summary>That blade's trail is gone at once (it's put somewhere else).</summary>
    public static void Forget(IntPtr whose)
    {
        foreach (var r in Others)
            if (r.Of == whose && r.Samples.Count > 0) r.Hide();
    }

    /// <summary>After everything has placed the sabre for this frame (CameraPivot.LateUpdate postfix, last).</summary>
    public static void Late(CameraPivot cp)
    {
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        float now = Time.time;
        float life = Math.Max(0.02f, Plugin.TrailTime.Value);

        var s = Refs.Shooter;
        var sabre = Block.DrawnSabre();
        var slot = cp.WeaponSlot;
        Vector3 tipLocal = default, handLocal = default;
        bool emit = Plugin.Enabled.Value && Plugin.TrailEnabled.Value && sabre is not null && Util.Alive(s) && !Combo.GameStab
                    && (s.isSwinging || Combo.Cutting || Combo.ParryCutting || Combo.SpecialCutting) && Util.Alive(slot) && Carry.TipInSlot(out tipLocal) && Carry.GripInSlot(out handLocal);
        if (emit)
        {
            var rot = slot.rotation;
            var tip = slot.position + rot * tipLocal;
            var hand = slot.position + rot * handLocal;
            Hers.Add(Vector3.Lerp(hand, tip, BaseAt), tip, now);
        }
        Show(Hers, now, life, sabre);
        foreach (var r in Others) Show(r, now, life, null);
    }

    private static void Show(Ribbon r, float now, float life, meleeWeapon sabre)
    {
        while (r.Samples.Count > 0 && now - r.Samples[0].Time > life) r.Samples.RemoveAt(0);
        if (r.Samples.Count < 2)
        {
            if (r.Renderer is not null && Util.Alive(r.Renderer)) r.Renderer.enabled = false;
            return;
        }
        if (Ready(r, sabre)) Build(r, now, life);
    }

    private static bool Ready(Ribbon r, meleeWeapon sabre)
    {
        if (!Util.Alive(_material))
        {
            if (_failed && Time.unscaledTime < _nextSearch) return false;
            _material = MakeMaterial();
            _failed = !Util.Alive(_material);
            if (_failed)
            {
                _nextSearch = Time.unscaledTime + 10f;
                return false;
            }
            if (Util.Alive(Hers.Renderer)) Hers.Renderer.sharedMaterial = _material;
            foreach (var o in Others)
                if (Util.Alive(o.Renderer)) o.Renderer.sharedMaterial = _material;
        }
        if (Util.Alive(r.Go) && Util.Alive(r.Mesh) && Util.Alive(r.Renderer)) return true;

        r.Go = new GameObject("MeleeOverhaul Trail");
        Object.DontDestroyOnLoad(r.Go);
        r.Go.hideFlags = HideFlags.HideAndDontSave;
        if (ReferenceEquals(r, Hers))
        {
            sabre ??= Block.DrawnSabre();
            if (Util.Alive(sabre)) r.Go.layer = sabre.gameObject.layer;
        }
        var filter = r.Go.AddComponent<MeshFilter>();
        r.Renderer = r.Go.AddComponent<MeshRenderer>();
        r.Renderer.sharedMaterial = _material;
        r.Renderer.shadowCastingMode = ShadowCastingMode.Off;
        r.Renderer.receiveShadows = false;
        r.Mesh = new Mesh { name = "MeleeOverhaul Trail" };
        r.Mesh.MarkDynamic();
        filter.sharedMesh = r.Mesh;
        return true;
    }

    // ------------------------------------------------------------------ the ribbon

    private static void Build(Ribbon r, float now, float life)
    {
        var samples = r.Samples;
        // Smoothed edges: each recorded step split by how far the tip turned.
        EdgeA.Clear();
        EdgeB.Clear();
        EdgeT.Clear();
        int n = samples.Count;
        for (int i = 0; i < n - 1; i++)
        {
            var p0 = samples[Math.Max(0, i - 1)];
            var p1 = samples[i];
            var p2 = samples[i + 1];
            var p3 = samples[Math.Min(n - 1, i + 2)];
            float angle = Vector3.Angle(p1.Tip - p1.Base, p2.Tip - p2.Base);
            float move = (p2.Tip - p1.Tip).magnitude;
            int sub = Math.Clamp((int)Math.Max(angle / 6f, move / 0.08f), 1, MaxSub);
            for (int k = 0; k < sub; k++)
            {
                float t = k / (float)sub;
                EdgeA.Add(CatmullRom(p0.Base, p1.Base, p2.Base, p3.Base, t));
                EdgeB.Add(CatmullRom(p0.Tip, p1.Tip, p2.Tip, p3.Tip, t));
                EdgeT.Add(Mathf.Lerp(p1.Time, p2.Time, t));
            }
        }
        EdgeA.Add(samples[n - 1].Base);
        EdgeB.Add(samples[n - 1].Tip);
        EdgeT.Add(samples[n - 1].Time);

        int m = EdgeA.Count;
        int vc = m * 2, tc = (m - 1) * 12;
        if (_verts.Length != vc)
        {
            _verts = new Vector3[vc];
            _uvs = new Vector2[vc];
            _colors = new Color[vc];
        }
        if (_tris.Length != tc) _tris = new int[tc];

        float opacity = Math.Clamp(Plugin.TrailOpacity.Value, 0f, 1f);
        for (int j = 0; j < m; j++)
        {
            float age = Math.Clamp((now - EdgeT[j]) / life, 0f, 1f);
            float fade = (1f - age) * (1f - age);
            _verts[j * 2] = EdgeA[j];
            _verts[j * 2 + 1] = EdgeB[j];
            _uvs[j * 2] = new Vector2(age, 0f);
            _uvs[j * 2 + 1] = new Vector2(age, 1f);
            // Without the texture the vertex colours carry the fade (soft toward the guard, strong at the tip).
            float a = _usesTexture ? 1f : fade * opacity;
            _colors[j * 2] = new Color(1f, 1f, 1f, _usesTexture ? 1f : 0f);
            _colors[j * 2 + 1] = new Color(1f, 1f, 1f, a);
        }
        for (int j = 0, t = 0; j < m - 1; j++)
        {
            int a = j * 2, b = a + 1, c = a + 2, d = a + 3;
            // Both sides, so it shows whichever way it faces.
            _tris[t++] = a; _tris[t++] = b; _tris[t++] = c;
            _tris[t++] = c; _tris[t++] = b; _tris[t++] = d;
            _tris[t++] = a; _tris[t++] = c; _tris[t++] = b;
            _tris[t++] = c; _tris[t++] = d; _tris[t++] = b;
        }

        r.Mesh.Clear();
        r.Mesh.vertices = _verts;
        r.Mesh.uv = _uvs;
        r.Mesh.colors = _colors;
        r.Mesh.triangles = _tris;
        r.Mesh.RecalculateBounds();
        r.Go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Tint(_material, opacity);
        r.Renderer.enabled = true;
    }

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }

    // ------------------------------------------------------------------ the material

    private static string[] _colorProps = Array.Empty<string>(), _glowProps = Array.Empty<string>();
    private static float _lastOpacity = -1f, _lastGlow = -1f;

    private static Material _source; // the game's material the trail is copied from
    private static Texture2D _white;

    /// <summary>A plain see-through colour from the same game material as the trail (for the hitbox view).</summary>
    public static Material Tinted(Color c)
    {
        if (!Util.Alive(_source)) MakeMaterial();
        if (!Util.Alive(_source)) return null;
        var m = new Material(_source) { name = "MeleeOverhaul Hitbox", hideFlags = HideFlags.HideAndDontSave };
        if (!Util.Alive(_white))
        {
            _white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
        }
        foreach (var p in TextureSlots)
            if (m.HasProperty(p)) m.SetTexture(p, _white);
        foreach (var p in ColorSlots)
            if (m.HasProperty(p)) m.SetColor(p, c);
        if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 0f);
        m.DisableKeyword("_ALPHATEST_ON");
        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
        return m;
    }

    private static readonly string[] TextureSlots = { "_UnlitColorMap", "_BaseColorMap", "_MainTex", "_BaseMap" };
    private static readonly string[] ColorSlots = { "_UnlitColor", "_BaseColor", "_Color" };

    private static Material MakeMaterial()
    {
        Material best = null;
        int bestScore = 0;
        string bestShader = null;
        var counts = new Dictionary<string, int>();
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>()))
        {
            var mat = obj?.TryCast<Material>();
            if (!Util.Alive(mat) || !Util.Alive(mat.shader)) continue;
            string name = mat.shader.name ?? "";
            int score = Score(name, mat);
            if (score <= 0) continue;
            counts[name] = counts.TryGetValue(name, out int c) ? c + 1 : 1;
            if (score > bestScore)
            {
                best = mat;
                bestScore = score;
                bestShader = name;
            }
        }
        if (!_searched)
        {
            _searched = true;
            var found = new List<string>();
            foreach (var kv in counts) found.Add($"{kv.Key} x{kv.Value}");
            Plugin.L.LogInfo($"Sabre trail: effect materials loaded: {(found.Count > 0 ? string.Join(", ", found) : "none")}.");
        }
        if (best is null)
        {
            Plugin.L.LogWarning("Sabre trail: no usable effect material loaded yet (will look again).");
            return null;
        }

        _source = best;
        var m = new Material(best) { name = "MeleeOverhaul Trail" };
        m.hideFlags = HideFlags.HideAndDontSave;
        bool hdrpUnlit = bestShader == "HDRP/Unlit";

        // Ask the shader for its own property names: every picture slot gets the white gradient, every colour slot
        // white (glow slots the glow).
        var colors = new List<string>();
        var glows = new List<string>();
        var textures = new List<string>();
        var all = new List<string>();
        var shader = m.shader;
        int count;
        try { count = shader.GetPropertyCount(); }
        catch { count = 0; }
        Texture2D gradient = null;
        for (int i = 0; i < count; i++)
        {
            string p = shader.GetPropertyName(i);
            var type = shader.GetPropertyType(i);
            all.Add($"{p}:{type}");
            if (type == ShaderPropertyType.Texture)
            {
                if (hdrpUnlit ? p != "_UnlitColorMap" : Skip(p)) continue;
                gradient ??= Gradient();
                m.SetTexture(p, gradient);
                textures.Add(p);
            }
            else if (type == ShaderPropertyType.Color)
            {
                if (p.IndexOf("Emiss", StringComparison.OrdinalIgnoreCase) >= 0) glows.Add(p);
                else if (!hdrpUnlit || p == "_UnlitColor") colors.Add(p);
            }
        }
        if (hdrpUnlit)
        {
            // A plain see-through white: no cut-out edges, no flat glow over the whole ribbon.
            if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 0f);
            m.DisableKeyword("_ALPHATEST_ON");
            foreach (var p in glows) m.SetColor(p, Color.black);
            glows.Clear();
        }
        _usesTexture = textures.Count > 0;
        _colorProps = colors.ToArray();
        _glowProps = glows.ToArray();
        _lastOpacity = _lastGlow = -1f;
        Tint(m, Math.Clamp(Plugin.TrailOpacity.Value, 0f, 1f));
        Plugin.L.LogInfo($"Sabre trail: using a copy of '{best.name}' ({bestShader}, queue {best.renderQueue}); " +
                         $"colour {Join(colors)}, glow {Join(glows)}, gradient on {Join(textures)}. Shader properties: {Join(all)}.");
        return m;
    }

    private static string Join(List<string> l) => l.Count > 0 ? string.Join("/", l) : "none";

    private static bool Skip(string texture)
    {
        foreach (var bad in new[] { "Normal", "Distort", "Noise", "Depth", "Mask", "Flow" })
            if (texture.IndexOf(bad, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static void Tint(Material m, float opacity)
    {
        float glow = Math.Max(0f, Plugin.TrailGlow.Value);
        if (Math.Abs(opacity - _lastOpacity) < 0.001f && Math.Abs(glow - _lastGlow) < 0.001f) return;
        _lastOpacity = opacity;
        _lastGlow = glow;
        // Brightness above 1 makes the white brighter than plain white (HDR), so it glows.
        float bright = Math.Max(1f, glow);
        var c = new Color(bright, bright, bright, _usesTexture ? opacity : 1f);
        foreach (var p in _colorProps) m.SetColor(p, c);
        foreach (var p in _glowProps) m.SetColor(p, Color.white * glow);
    }

    private static int Score(string shader, Material mat)
    {
        if (shader == "HDRP/Unlit" && mat.renderQueue >= 3000)
            return mat.HasProperty("_BlendMode") && mat.GetFloat("_BlendMode") < 0.5f ? 6 : 5; // alpha blended first
        if (shader == "Shader Graphs/ParticleUnlit") return 3;
        if (shader == "Shader Graphs/ParticleUnlitWithEmission") return 2;
        if (shader == "Shader Graphs/Standard Vertex Color") return 1;
        return 0;
    }

    /// <summary>White, fading with age (x) and toward the guard (y).</summary>
    private static Texture2D Gradient()
    {
        const int w = 32, h = 16;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
        };
        for (int x = 0; x < w; x++)
        for (int y = 0; y < h; y++)
        {
            float age = x / (float)(w - 1), along = y / (float)(h - 1);
            float a = (1f - age) * (1f - age) * Mathf.SmoothStep(0f, 1f, along / 0.45f);
            t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        t.Apply();
        return t;
    }
}
