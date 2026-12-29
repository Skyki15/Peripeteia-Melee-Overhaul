using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The Katana editor's free camera (V; the user's wish, 2026-12-07), taken from the Weapon HUD Editor's outside view
/// (WeaponHudEditor\Outside.cs): the camera leaves where the game has it and circles the sword in her hand, so a pose
/// can be seen from the side or the front.
///
/// Right before drawing (Canvas.willRenderCanvases, after every script's LateUpdate) the camera is moved to the free
/// spot with its own field of view, and the first-person renderers (FirstPersonView shader: her arms, the weapon) get
/// the values that switch its squeeze off, so they're drawn where they really are. Right after drawing (the GUI pass;
/// the editor's next Update if that didn't run) the camera, its FOV, the shader globals and every property block are
/// put back as they were: the game never sees the camera anywhere else.
///
/// The spot is held in the camera's own frame (yaw, pitch, distance around a point at the sword), so it stays put
/// relative to her. Mouse not over the panel: middle drag turns around the point, Shift + middle drag slides it, the
/// wheel goes closer/further, W A S D and Q/E fly; Shift+V goes back to the start angle.
/// </summary>
internal static class FreeView
{
    public const float Fov = 50f;
    // Starts in front of her and a little to her right, looking back at her (yaw 180 = straight at her front).
    private const float StartYaw = -150f, StartPitch = 10f, StartDist = 1.6f;

    public static bool Available { get; set; }
    public static bool On { get; private set; }

    /// <summary>The free view is drawn (on, the editor open, and a spot worked out for a frame).</summary>
    public static bool Active => On && KatanaEditor.Open && _havePose;

    // (1.5.8) With an enemy's moves open: he faces her, so from her side, a little further off, all of him in the picture.
    private const float NpcYaw = 25f, NpcPitch = 5f, NpcDist = 3.2f;
    private static bool _npc;

    private static float _yaw = StartYaw, _pitch = StartPitch, _dist = StartDist;
    private static Vector3 _focus; // the point it circles, in the camera's frame
    private static bool _haveFocus;

    public static Vector3 ViewPos;
    public static Quaternion ViewRot = Quaternion.identity;
    private static bool _havePose;

    // the camera as the game had it, put back after drawing
    private static Camera _cam;
    private static Vector3 _savedPos;
    private static Quaternion _savedRot = Quaternion.identity;
    private static float _savedFov, _savedGlobalFov, _savedGlobalScale;
    private static bool _moved, _globalsSet;

    private sealed class Entry
    {
        public Renderer R;
        public MaterialPropertyBlock Saved, Work;
        public bool Set;
    }

    private static readonly List<Entry> Entries = new();
    private static readonly Dictionary<IntPtr, Entry> ByRenderer = new();
    private static readonly Dictionary<IntPtr, bool> FpvMaterial = new();
    private static float _nextScan;
    private static bool _logged;

    private static readonly int IdFov = Shader.PropertyToID("_FPV_FieldOfView");
    private static readonly int IdCalc = Shader.PropertyToID("_FPVCalculatedFoV");
    private static readonly int IdScale = Shader.PropertyToID("_FPV_Scale");

    // ------------------------------------------------------------------ on / off

    /// <summary>Switched on or off; the message to show.</summary>
    public static string Toggle()
    {
        if (On)
        {
            Off();
            return "View: the game's camera.";
        }
        if (!Available) return "The free view isn't available (see the log).";
        if (!SetFocus()) return "No camera found for the free view.";
        On = true;
        _havePose = false;
        _nextScan = 0f;
        return "Free view: middle drag turns, Shift + middle drag slides, wheel zooms, WASD/QE fly, Shift+V resets.";
    }

    /// <summary>The editor opens: on her, or on an enemy (the view starts anew when that changes).</summary>
    public static void Around(bool npc)
    {
        if (_npc == npc) return;
        _npc = npc;
        ToStart();
    }

    private static void ToStart()
    {
        _yaw = _npc ? NpcYaw : StartYaw;
        _pitch = _npc ? NpcPitch : StartPitch;
        _dist = _npc ? NpcDist : StartDist;
    }

    public static void Off()
    {
        Restore();
        On = false;
        _havePose = false;
    }

    /// <summary>Back to the start angle and distance, around the sword again.</summary>
    public static string Reset()
    {
        ToStart();
        if (!On) return Toggle();
        SetFocus();
        return "Free view: back to the start angle.";
    }

    /// <summary>The point to circle: the weapon slot (the sword in her hand), else in front of the camera.</summary>
    private static bool SetFocus()
    {
        var cam = GameCamera();
        if (cam is null) return false;
        var t = cam.transform;
        Vector3 at = t.position + t.rotation * new Vector3(0f, -0.2f, 1f);
        try
        {
            var cp = Refs.Cam;
            var slot = Util.Alive(cp) ? cp.WeaponSlot : null;
            if (Util.Alive(slot)) at = slot.position;
            if (_npc && NpcMelee.EditMiddle is { } him) at = him;
        }
        catch (Exception e) { Util.Warn("free-view-focus", e); }
        var local = Quaternion.Inverse(t.rotation) * (at - t.position);
        if (local.magnitude > (_npc ? 20f : 6f)) local = new Vector3(0f, -0.2f, 1f);
        _focus = local;
        _haveFocus = true;
        return true;
    }

    private static Camera GameCamera()
    {
        Camera cam = null;
        try { if (Util.Alive(Refs.Cam)) cam = Refs.Cam.AttachedCam; }
        catch { }
        if (!Util.Alive(cam)) cam = Camera.main;
        return Util.Alive(cam) ? cam : null;
    }

    // ------------------------------------------------------------------ mouse and keys (the editor's Update)

    /// <summary>Middle drag: turn around the point; with Shift, slide it (d: pixels on a 1080p screen, y down).</summary>
    public static void Drag(Vector2 d, bool slide)
    {
        if (!On) return;
        if (slide)
        {
            float m = 2f * _dist * Mathf.Tan(0.5f * Fov * Mathf.Deg2Rad) / 1080f;
            _focus += Quaternion.Euler(_pitch, _yaw, 0f) * new Vector3(-d.x * m, d.y * m, 0f);
            return;
        }
        _yaw += d.x * 0.25f;
        _pitch = Mathf.Clamp(_pitch + d.y * 0.25f, -89f, 89f);
    }

    public static void Zoom(float wheel)
    {
        if (!On || wheel == 0f) return;
        _dist = Mathf.Clamp(_dist * Mathf.Pow(0.87f, wheel), 0.2f, 8f);
    }

    /// <summary>W A S D / Q E: the point (and the camera with it) flies along this view; Shift x4.</summary>
    public static void Fly(bool shift)
    {
        if (!On) return;
        var m = Vector3.zero;
        if (Input.GetKey(KeyCode.W)) m.z += 1f;
        if (Input.GetKey(KeyCode.S)) m.z -= 1f;
        if (Input.GetKey(KeyCode.D)) m.x += 1f;
        if (Input.GetKey(KeyCode.A)) m.x -= 1f;
        if (Input.GetKey(KeyCode.E)) m.y += 1f;
        if (Input.GetKey(KeyCode.Q)) m.y -= 1f;
        if (m == Vector3.zero) return;
        float step = 1f * (shift ? 4f : 1f) * Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        _focus += Quaternion.Euler(_pitch, _yaw, 0f) * m.normalized * step;
        if (_focus.magnitude > 20f) _focus = _focus.normalized * 20f;
    }

    // ------------------------------------------------------------------ drawing

    /// <summary>Canvas.willRenderCanvases: the camera to the free spot, the first-person squeeze off.</summary>
    public static void BeforeRender()
    {
        if (_moved) Restore();
        if (!On || !KatanaEditor.Open) return;
        var cam = GameCamera();
        if (cam is null) return;
        var t = cam.transform;
        if (!_haveFocus) SetFocus();
        var r = Quaternion.Euler(_pitch, _yaw, 0f);
        ViewRot = t.rotation * r;
        ViewPos = t.position + t.rotation * (_focus + r * new Vector3(0f, 0f, -_dist));
        _havePose = true;

        _cam = cam;
        _savedPos = t.localPosition;
        _savedRot = t.localRotation;
        _savedFov = cam.fieldOfView;
        _moved = true;
        t.position = ViewPos;
        t.rotation = ViewRot;
        cam.fieldOfView = Fov;
        Unsqueeze();
        if (!_logged)
        {
            _logged = true;
            Plugin.L.LogInfo($"Melee editor free view: first frame drawn, {Entries.Count} first-person renderer(s) unsqueezed, " +
                             $"camera '{cam.name}' FOV {_savedFov:F1} -> {Fov}.");
        }
    }

    private static void Unsqueeze()
    {
        if (Time.unscaledTime >= _nextScan) Scan();
        try
        {
            _savedGlobalFov = Shader.GetGlobalFloat(IdFov);
            _savedGlobalScale = Shader.GetGlobalFloat(IdScale);
            Shader.SetGlobalFloat(IdFov, Fov);
            Shader.SetGlobalFloat(IdScale, 1f);
            _globalsSet = true;
        }
        catch (Exception e) { Util.Warn("free-view-globals", e); }
        foreach (var e in Entries)
        {
            e.Set = false;
            try
            {
                if (!Util.Alive(e.R)) continue;
                e.R.GetPropertyBlock(e.Saved);
                e.R.GetPropertyBlock(e.Work);
                e.Work.SetFloat(IdFov, Fov);
                e.Work.SetFloat(IdCalc, 100f);
                e.Work.SetFloat(IdScale, 1f);
                e.R.SetPropertyBlock(e.Work);
                e.Set = true;
            }
            catch (Exception ex) { Util.Warn("free-view-unsqueeze", ex); }
        }
    }

    /// <summary>Her renderers and the camera pivot's (the weapon slot) that use the FirstPersonView shader.</summary>
    private static void Scan()
    {
        _nextScan = Time.unscaledTime + 1f;
        var seen = new HashSet<IntPtr>();
        var roots = new List<Transform>();
        try { if (Util.Alive(Refs.Movement)) roots.Add(Refs.Movement.transform); } catch { }
        try { if (Util.Alive(Refs.Cam)) roots.Add(Refs.Cam.transform); } catch { }
        var keep = new List<Entry>();
        foreach (var root in roots)
        {
            try
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!Util.Alive(r) || !seen.Add(r.Pointer) || !UsesFpv(r)) continue;
                    if (!ByRenderer.TryGetValue(r.Pointer, out var e))
                    {
                        e = new Entry { R = r, Saved = new MaterialPropertyBlock(), Work = new MaterialPropertyBlock() };
                        ByRenderer[r.Pointer] = e;
                    }
                    keep.Add(e);
                }
            }
            catch (Exception ex) { Util.Warn("free-view-scan", ex); }
        }
        Entries.Clear();
        Entries.AddRange(keep);
        if (ByRenderer.Count > Entries.Count + 200)
        {
            ByRenderer.Clear();
            foreach (var e in Entries) ByRenderer[e.R.Pointer] = e;
        }
    }

    private static bool UsesFpv(Renderer r)
    {
        var mats = r.sharedMaterials;
        if (mats is null) return false;
        foreach (var m in mats)
        {
            if (m is null || !Util.Alive(m)) continue;
            if (!FpvMaterial.TryGetValue(m.Pointer, out bool fpv))
            {
                string n = "";
                try { var s = m.shader; if (Util.Alive(s)) n = s.name ?? ""; } catch { }
                fpv = n.IndexOf("FPV", StringComparison.OrdinalIgnoreCase) >= 0;
                if (FpvMaterial.Count > 4000) FpvMaterial.Clear();
                FpvMaterial[m.Pointer] = fpv;
            }
            if (fpv) return true;
        }
        return false;
    }

    /// <summary>After drawing: the camera, its FOV, the globals and the property blocks as they were.</summary>
    public static void Restore()
    {
        if (!_moved) return;
        _moved = false;
        try
        {
            if (Util.Alive(_cam))
            {
                var t = _cam.transform;
                t.localPosition = _savedPos;
                t.localRotation = _savedRot;
                _cam.fieldOfView = _savedFov;
            }
        }
        catch (Exception e) { Util.Warn("free-view-camera", e); }
        if (_globalsSet)
        {
            _globalsSet = false;
            try
            {
                Shader.SetGlobalFloat(IdFov, _savedGlobalFov);
                Shader.SetGlobalFloat(IdScale, _savedGlobalScale);
            }
            catch (Exception e) { Util.Warn("free-view-globals", e); }
        }
        foreach (var e in Entries)
        {
            if (!e.Set) continue;
            e.Set = false;
            try { if (Util.Alive(e.R)) e.R.SetPropertyBlock(e.Saved); }
            catch (Exception ex) { Util.Warn("free-view-restore", ex); }
        }
    }
}
