using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// A bigger hitbox for the drawn sabre. Its hits come from its own collider (meleeWeapon.attachedCollider) through
/// its rigidbody: BecomeSharp turns the body's collisions on and puts the object on the hitting layer, NotSharp
/// back. A second, larger BoxCollider is added to the same object, so it goes on and off and changes layer with the
/// blade and its contacts reach the game's OnCollisionEnter like the blade's own. It reaches further past the tip
/// (HitboxLength) and is at least HitboxWidth across. It's removed when the sabre leaves her hand, so a dropped or
/// thrown sabre is the game's own again.
///
/// A gun's bayonet (in its bayonet fire mode) gets the same, sized in metres: [General] BayonetReach past its tip
/// and at least BayonetWidth across (a bayonet is only about 20 cm, so a share of its length would add nothing).
/// </summary>
internal static class Reach
{
    private static BoxCollider _box;
    private static Collider _source;
    private static IntPtr _for;
    private static float _length, _width;

    /// <summary>The melee weapon in her hands: the sabre or two-handed sword, else a gun's bayonet in bayonet mode.</summary>
    private static meleeWeapon Current(out bool bayonet)
    {
        var sabre = Block.DrawnSabre();
        bayonet = sabre is null;
        return sabre ?? Bayonet.ActiveMelee();
    }

    // The Hook's box is its own size along it (Items.Hook.FitCollider fits its collider to the model): no added length,
    // only the width (the user's wish, 2026-11-29: the sabre's 1.5 m box reached far past the 46 cm hook).
    private static bool _hook;
    private static float WantLength(bool bayonet) => bayonet ? Plugin.BayonetReach.Value : _hook ? 1f : Plugin.HitboxLength.Value;
    private static float WantWidth(bool bayonet) => bayonet ? Plugin.BayonetWidth.Value : Plugin.HitboxWidth.Value;

    public static void Tick()
    {
        var sabre = Current(out bool bayonet);
        _hook = !bayonet && Block.IsHook(sabre);
        bool bigger = (bayonet ? WantLength(true) > 0.001f : WantLength(false) > 1.001f) || WantWidth(bayonet) > 0.001f;
        bool want = sabre is not null && Plugin.Enabled.Value && bigger;
        if (!want)
        {
            Remove();
            return;
        }
        if (Util.Alive(_box) && _for == sabre.Pointer && Math.Abs(_length - WantLength(bayonet)) < 1e-4f
            && Math.Abs(_width - WantWidth(bayonet)) < 1e-4f)
        {
            // The Sabre's stab (1.5.8) has the game's own blade: it would stick in a wall half a blade early.
            bool stab = !bayonet && Attack.Stabbing;
            if (stab != _plain)
            {
                _plain = stab;
                if (Util.Alive(_rb)) _rb.collisionDetectionMode = stab ? _rbMode : CollisionDetectionMode.ContinuousSpeculative;
            }
            bool on = !stab && (!Util.Alive(_source) || _source.enabled);
            if (_box.enabled != on) _box.enabled = on;
            if (bayonet && WatchFold())
            {
                // It folded or unfolded and the tip is the other end: build it again that way round.
                int keep = _tipSign;
                Remove();
                _forceSign = keep;
                Make(sabre, true);
                _forceSign = 0;
            }
            return;
        }
        Remove();
        Make(sabre, bayonet);
    }

    // The bayonet's two ends (in its own frame) and how far each was from the gun's centre when the box was made.
    private static Transform _bayT;
    private static Vector3 _plusEnd, _minusEnd;
    private static float _plus0, _minus0;
    private static int _tipSign, _forceSign;
    private static bool _settled; // the tip was seen swing out: no more watching

    /// <summary>
    /// A folding bayonet swings about its base: the end whose distance from the gun's centre changes is the tip,
    /// the one that stays is the hinge. Returns true when that shows the box was made toward the wrong end.
    /// </summary>
    private static bool WatchFold()
    {
        if (_settled || !Util.Alive(_bayT)) return false;
        var gun = Refs.Shooter?.AttachedGun;
        if (!Util.Alive(gun)) return false;
        var from = gun.transform.position;
        float plus = (_bayT.TransformPoint(_plusEnd) - from).magnitude, minus = (_bayT.TransformPoint(_minusEnd) - from).magnitude;
        float dPlus = Math.Abs(plus - _plus0), dMinus = Math.Abs(minus - _minus0);
        int tip;
        if (dPlus > 0.15f && dMinus < 0.06f) tip = 1;
        else if (dMinus > 0.15f && dPlus < 0.06f) tip = -1;
        else return false;
        _settled = true;
        if (tip == _tipSign) return false;
        Plugin.L.LogInfo($"Bayonet hitbox: the bayonet swung on its hinge; its tip is the other end, so the box is made again.");
        _tipSign = tip;
        return true;
    }

    // The sabre's physics body: continuous collision while it's in her hand (put back after).
    private static Rigidbody _rb;
    private static CollisionDetectionMode _rbMode;
    private static bool _plain; // the added box is off and the body as the game has it, for the Sabre's stab

    public static void Remove()
    {
        _plain = false;
        _bayT = null;
        _settled = false;
        Hide();
        if (Util.Alive(_rb)) _rb.collisionDetectionMode = _rbMode;
        _rb = null;
        if (Util.Alive(_box)) Object.Destroy(_box);
        _box = null;
        _source = null;
        _for = IntPtr.Zero;
    }

    // ------------------------------------------------------------------ [Debug] ShowHitbox

    private static GameObject _view;
    private static MeshRenderer _viewRenderer;
    private static Material _idle, _live;

    /// <summary>
    /// Draws the hitbox as a see-through red box (the added one, or the blade's own collider if none was added):
    /// faint while the blade can't hit, bright while it's sharp (the game has its collisions on).
    /// </summary>
    /// <summary>CameraPivot.LateUpdate postfix, last: where the hitbox is once everything has placed the sabre.</summary>
    public static void Late()
    {
        try { Show(Current(out _)); }
        catch (Exception e) { Util.Warn("hitbox-view", e); }
    }

    private static void Show(meleeWeapon sabre)
    {
        if (!Plugin.ShowHitbox.Value || sabre is null)
        {
            Hide();
            return;
        }
        Collider shown = Util.Alive(_box) && _for == sabre.Pointer ? _box : sabre.attachedCollider;
        if (!Util.Alive(shown))
        {
            Hide();
            return;
        }
        if (!Util.Alive(_view))
        {
            _idle ??= Trail.Tinted(new Color(1f, 0.15f, 0.1f, 0.18f));
            _live ??= Trail.Tinted(new Color(1f, 0.2f, 0.1f, 0.55f));
            if (!Util.Alive(_idle) || !Util.Alive(_live)) return;
            _view = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _view.name = "MeleeOverhaul Hitbox View";
            var own = _view.GetComponent<Collider>();
            if (Util.Alive(own)) Object.Destroy(own); // just a picture: nothing to hit
            _viewRenderer = _view.GetComponent<MeshRenderer>();
            _viewRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _viewRenderer.receiveShadows = false;
        }

        // The box in the collider's own frame.
        var t = shown.transform;
        Vector3 center, size;
        var box = shown.TryCast<BoxCollider>();
        var capsule = box is null ? shown.TryCast<CapsuleCollider>() : null;
        if (box is not null)
        {
            center = box.center;
            size = box.size;
        }
        else if (capsule is not null)
        {
            center = capsule.center;
            size = Vector3.one * (capsule.radius * 2f);
            size[Math.Clamp(capsule.direction, 0, 2)] = Math.Max(capsule.height, capsule.radius * 2f);
        }
        else
        {
            var b = shown.bounds; // world box (a mesh collider)
            _view.transform.SetPositionAndRotation(b.center, Quaternion.identity);
            _view.transform.localScale = b.size;
            Tint(sabre);
            return;
        }
        var v = _view.transform;
        v.SetPositionAndRotation(t.TransformPoint(center), t.rotation);
        v.localScale = Vector3.Scale(size, t.lossyScale);
        _view.layer = 0;
        Tint(sabre);
    }

    private static void Tint(meleeWeapon sabre)
    {
        var rb = sabre.attachedRb;
        bool sharp = Util.Alive(rb) && rb.detectCollisions;
        var m = sharp ? _live : _idle;
        if (_viewRenderer.sharedMaterial is null || _viewRenderer.sharedMaterial.Pointer != m.Pointer) _viewRenderer.sharedMaterial = m;
        if (!_view.activeSelf) _view.SetActive(true);
    }

    private static void Hide()
    {
        if (Util.Alive(_view) && _view.activeSelf) _view.SetActive(false);
    }

    private static void Make(meleeWeapon sabre, bool bayonet)
    {
        _for = sabre.Pointer;
        string what = bayonet ? "Bayonet" : "Sabre";

        // The cut moves the tip about 40 cm per physics step: with the game's per-step collisions it jumps past
        // whoever it should hit. Continuous (speculative) collision catches fast and turning sweeps.
        var rb = sabre.attachedRb;
        if (Util.Alive(rb) && Plugin.ContinuousHits.Value)
        {
            _rb = rb;
            _rbMode = rb.collisionDetectionMode;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Plugin.L.LogInfo($"{what} body: was {_rbMode}, now ContinuousSpeculative (kinematic {rb.isKinematic}, " +
                             $"interpolation {rb.interpolation}, mass {rb.mass:F2}).");
        }
        _length = WantLength(bayonet);
        _width = WantWidth(bayonet);
        if (_hook)
        {
            // A Hook made before its template was fitted (or from a save) still has the sabre's long collider.
            try
            {
                string fit = Items.Hook.FitCollider(sabre.gameObject);
                if (fit is not null) Plugin.L.LogInfo($"Hook: {fit}.");
            }
            catch (Exception e) { Util.Warn("hook-collider", e); }
        }
        var col = sabre.attachedCollider;
        if (!Util.Alive(col))
        {
            Plugin.L.LogWarning($"{what} hitbox: it has no collider of its own; left as it is.");
            return;
        }
        var t = col.transform;

        // The blade's own collider as a box in its object's frame.
        Bounds b;
        string kind;
        var box = col.TryCast<BoxCollider>();
        var capsule = box is null ? col.TryCast<CapsuleCollider>() : null;
        var mesh = box is null && capsule is null ? col.TryCast<MeshCollider>() : null;
        if (box is not null)
        {
            b = new Bounds(box.center, box.size);
            kind = "box";
        }
        else if (capsule is not null)
        {
            var size = Vector3.one * (capsule.radius * 2f);
            size[Math.Clamp(capsule.direction, 0, 2)] = Math.Max(capsule.height, capsule.radius * 2f);
            b = new Bounds(capsule.center, size);
            kind = "capsule";
        }
        else if (mesh is not null && Util.Alive(mesh.sharedMesh))
        {
            b = mesh.sharedMesh.bounds;
            kind = "mesh";
        }
        else
        {
            Plugin.L.LogWarning($"{what} hitbox: its collider is a {col.GetIl2CppType().Name}; left as it is.");
            return;
        }

        // In metres: the longest side is the blade; it grows toward the tip.
        var s = t.lossyScale;
        var scale = new Vector3(Math.Max(1e-4f, Math.Abs(s.x)), Math.Max(1e-4f, Math.Abs(s.y)), Math.Max(1e-4f, Math.Abs(s.z)));
        var metres = Vector3.Scale(b.size, scale);
        int axis = metres.x >= metres.y && metres.x >= metres.z ? 0 : metres.y >= metres.z ? 1 : 2;
        float sign = 1f;
        var slot = Refs.Cam?.WeaponSlot;
        if (bayonet)
        {
            // The tip is the end farther from the bayonet's own pivot. The SKS bayonet folds: it swings about a hinge
            // at its base (its object's origin), and right after a load it is still folded back along the barrel, so
            // anything measured in the world (her body, the gun's centre, the view) picked the base end then. In the
            // bayonet's own frame folding changes nothing, so this holds in every pose.
            float local = b.center[axis];
            if (_forceSign != 0) sign = _forceSign;
            else if (Math.Abs(local) * scale[axis] > 0.02f) sign = local >= 0f ? 1f : -1f;
            else
            {
                // Pivot in its middle (a fixed bayonet): the end farther from the gun's centre.
                var gun = Refs.Shooter?.AttachedGun;
                var from = Util.Alive(gun) ? gun.transform.position : Refs.Movement.transform.position;
                var end = b.center;
                end[axis] += b.extents[axis];
                var other = b.center;
                other[axis] -= b.extents[axis];
                sign = (t.TransformPoint(end) - from).sqrMagnitude >= (t.TransformPoint(other) - from).sqrMagnitude ? 1f : -1f;
            }
            Plugin.L.LogInfo($"Bayonet hitbox: tip end {(sign > 0 ? "+" : "-")}{"xyz"[axis]} of '{t.name}' " +
                             $"(its collider's middle is {local * scale[axis]:F2} m along it from its pivot).");
        }
        else if (Util.Alive(slot) && Carry.TipInSlot(out var tipLocal))
        {
            var tip = t.InverseTransformPoint(slot.position + slot.rotation * tipLocal);
            sign = tip[axis] >= b.center[axis] ? 1f : -1f;
        }
        var center = b.center;
        var newSize = b.size;
        float extra = bayonet ? Math.Max(0f, _length) : metres[axis] * (Math.Max(1f, _length) - 1f);
        newSize[axis] = (metres[axis] + extra) / scale[axis];
        center[axis] += sign * extra * 0.5f / scale[axis];
        for (int i = 0; i < 3; i++)
            if (i != axis) newSize[i] = Math.Max(metres[i], _width) / scale[i];

        _box = col.gameObject.AddComponent<BoxCollider>();
        _box.center = center;
        _box.size = newSize;
        _box.isTrigger = col.isTrigger;
        _box.sharedMaterial = col.sharedMaterial;
        _box.enabled = col.enabled;
        _source = col;
        if (bayonet)
        {
            // Watched from now on (WatchFold): which end swings relative to the gun.
            _bayT = t;
            _plusEnd = b.center;
            _plusEnd[axis] += b.extents[axis];
            _minusEnd = b.center;
            _minusEnd[axis] -= b.extents[axis];
            var gunNow = Refs.Shooter?.AttachedGun;
            var fromNow = Util.Alive(gunNow) ? gunNow.transform.position : t.position;
            _plus0 = (t.TransformPoint(_plusEnd) - fromNow).magnitude;
            _minus0 = (t.TransformPoint(_minusEnd) - fromNow).magnitude;
            _tipSign = sign > 0f ? 1 : -1;
            _settled = _forceSign != 0;
        }
        var final = Vector3.Scale(newSize, scale);
        Plugin.L.LogInfo($"{what} hitbox: its own {kind} collider is {metres.x:F2} x {metres.y:F2} x {metres.z:F2} m; " +
                         $"added a box of {final.x:F2} x {final.y:F2} x {final.z:F2} m on '{col.gameObject.name}'.");
    }
}
