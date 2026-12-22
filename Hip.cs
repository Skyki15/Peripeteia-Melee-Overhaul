using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// 1.34.0 (the user's wish): the Sabre and the hook hang at her left hip, bare through her belt, while they're in her
/// inventory but not in her hands, the way the Katana's sheath stays on her. (The game does hang a put-away
/// weapon on her itself, WeaponPickup.holsterSlots; found 1.5.7, so this can be switched off: Plugin.WeaponsOnBody.)
/// This is a copy of the item's own meshes (its world materials), placed every frame after the animation
/// (CameraPivot.LateUpdate postfix, after the sheath) at her hips bone, turned with her body, on her body's layer.
///
/// Where it hangs is counted like the sheath's: Place = where the hilt end (a fifth of the way up from the grip end) is,
/// metres from her hips bone in her body's frame (x right, y up, z forward); Turn = degrees from pointing straight
/// back: X tilts it down, Y swings it out, Z turns it round its length. Set in the Sabre / Hook editor ("At her hip").
/// </summary>
internal static class Hip
{
    internal static readonly Vector3 SabrePlaceDefault = new(-0.16f, 0.12f, 0.10f), SabreTurnDefault = new(60f, 10f, 0f);
    internal static readonly Vector3 HookPlaceDefault = new(-0.17f, 0.10f, 0.04f), HookTurnDefault = new(70f, 15f, 0f);
    internal static Vector3 SabrePlace = SabrePlaceDefault, SabreTurn = SabreTurnDefault;
    internal static Vector3 HookPlace = HookPlaceDefault, HookTurn = HookTurnDefault;
    // (1.35.0) The Sword of Stalingrad on her back: hilt end above her right shoulder, the blade down to her left, flat
    // against her back. Place counts from her chest bone, Turn the same way as at the hip (Y 90 = along her back).
    internal static readonly Vector3 StalPlaceDefault = new(0.1505f, 0.4563f, -0.0669f), // (1.40.2, the user's; 0.12, 0.15, -0.17 before)
                                     StalTurnDefault = new(60f, 90f, 0f);
    internal static Vector3 StalPlace = StalPlaceDefault, StalTurn = StalTurnDefault;

    private sealed class Copy
    {
        public string Name;
        public GameObject Root;
        public IntPtr Source;
        public Vector3 Hilt;                       // the hilt end's point in the item's space
        public Quaternion Frame = Quaternion.identity; // item space: y along it toward the far end, z across (its width)
        public ItemInfo Item;                      // the item in her inventory it copies (or null)
        public IntPtr Failed;                      // an item that had nothing to copy (not tried again)
        public bool Logged;
        public readonly List<GameObject> Parts = new(); // the item's own meshes (1.5.1: hidden while it's in her hands)
        public GameObject Scabbard;                // (1.5.1) the Stalingrad's scabbard round its blade
        public bool PartsShown = true;
    }

    // (1.5.1, the user's find 2026-12-11) The Sword of Stalingrad goes on her back in the game's own red scabbard, the
    // one Iskander Dzhugashvili wears ('scabbard' mesh, 'swordofstalingrad' material; the game's sword prefabs
    // "swordofstalingradnpctest" and "Sword of Stalingrad Fix" carry it, switched off, round their blade: offset along
    // the sword mesh's x, same turn, 1.022 times its size). Borrowed from the loaded prefab at run time, nothing shipped.
    // While the sword is in her hands the empty scabbard stays on her back.
    private static Mesh _scabMesh;
    private static Il2CppReferenceArray<Material> _scabMats;
    private static Vector3 _scabPos = new(0.007693f, 0f, -0.000083f), _scabScale = Vector3.one * 1.022032f;
    private static Quaternion _scabRot = Quaternion.identity;
    private static string _scabFrom;
    private static bool _scabMissLogged;

    private static readonly Copy SabreCopy = new() { Name = "Sabre" }, HookCopy = new() { Name = "Hook" },
                                 StalCopy = new() { Name = "Stalingrad" };
    private static float _nextScan;
    private static IntPtr _animPtr;
    private static Transform _hips, _body, _chest;
    private static int _layer = -1;

    /// <summary>The copy for that editor move (Sabre / hook at her hip, Stalingrad on her back) is showing now.</summary>
    public static bool Showing(int move)
    {
        var c = move == Combo.HookHip ? HookCopy : move == Combo.StalBack ? StalCopy : SabreCopy;
        return Util.Alive(c.Root) && c.Root.activeSelf;
    }

    /// <summary>CameraPivot.LateUpdate postfix (after the sheath).</summary>
    public static void Late(CameraPivot cp)
    {
        bool on = Plugin.Enabled.Value && Refs.InLevel && !Refs.Health.dead && Body();
        if (on && Time.unscaledTime >= _nextScan)
        {
            _nextScan = Time.unscaledTime + 0.15f;
            Scan(cp);
        }
        if (on) LearnChest();
        var slot = Util.Alive(cp) ? cp.WeaponSlot : null;
        // (1.5.7) Switched off: none of them, but for the one the editor is on.
        bool worn = Plugin.WeaponsOnBody.Value;
        Show(SabreCopy, on && (worn || Combo.EditAttack == Combo.SabreHip), SabrePlace, SabreTurn, Combo.SabreHip, slot, _hips);
        Show(HookCopy, on && (worn || Combo.EditAttack == Combo.HookHip), HookPlace, HookTurn, Combo.HookHip, slot, _hips);
        // On her back: not in first person (it would only poke into the view), unless the editor shows it there.
        bool fp = Util.Alive(cp) && cp.isInFirstPerson && Combo.EditAttack != Combo.StalBack;
        Show(StalCopy, on && !fp && (worn || Combo.EditAttack == Combo.StalBack), StalPlace, StalTurn, Combo.StalBack, slot, _chest);
    }

    private static void Show(Copy c, bool on, Vector3 place, Vector3 turn, int editMove, Transform slot, Transform anchor)
    {
        bool show = on && c.Item is not null && Util.Alive(c.Item) && c.Item.Pointer != c.Failed && Util.Alive(anchor);
        // Drawn since the last look: gone from her hip at once (unless the editor shows it there). The Stalingrad's
        // scabbard stays on her back, empty (1.5.1).
        bool drawn = show && Combo.EditAttack != editMove && Util.Alive(slot) && c.Item.gameObject.activeInHierarchy
                     && Util.IsUnder(c.Item.transform, slot);
        if (drawn && c != StalCopy) show = false;
        if (show && (!Util.Alive(c.Root) || c.Source != c.Item.Pointer))
        {
            show = Build(c);
            if (!show) c.Failed = c.Item.Pointer;
        }
        if (show && drawn && !Util.Alive(c.Scabbard)) show = false;
        if (!show)
        {
            if (Util.Alive(c.Root) && c.Root.activeSelf) c.Root.SetActive(false);
            return;
        }
        if (!c.Root.activeSelf) c.Root.SetActive(true);
        if (c.PartsShown == drawn)
        {
            foreach (var p in c.Parts)
                if (Util.Alive(p)) p.SetActive(!drawn);
            c.PartsShown = !drawn;
        }
        Pose(c.Hilt, c.Frame, place, turn, anchor, out var pos, out var rot, out _, out _, c == StalCopy);
        c.Root.transform.SetPositionAndRotation(pos, rot);
    }

    // (1.39.5) On her back the sword goes with her chest bone (crouched, running, leaning, the upper body following the
    // view), not only her heading: the chest's turn taken back by how it sits on her body when she stands still upright
    // (learnt then, _chestRest), so its place and turn read as before while she stands.
    private static Quaternion _chestRest = Quaternion.identity;
    private static bool _haveChestRest, _chestLogged;
    private static Vector3 _lastBodyPos;

    private static void LearnChest()
    {
        if (!Util.Alive(_body) || !Util.Alive(_chest)) return;
        var p = _body.position;
        float speed = Time.deltaTime > 1e-5f ? (p - _lastBodyPos).magnitude / Time.deltaTime : 0f;
        _lastBodyPos = p;
        var move = Refs.Movement;
        if (!Util.Alive(move) || move.isCrouched || move.IsSprinting || speed > 0.3f || Combo.Driving) return;
        var rel = Quaternion.Inverse(_body.rotation) * _chest.rotation;
        _chestRest = _haveChestRest ? Quaternion.Slerp(_chestRest, rel, Math.Min(1f, Time.deltaTime * 3f)) : rel;
        _haveChestRest = true;
        if (_chestLogged) return;
        _chestLogged = true;
        Plugin.L.LogInfo("Hip: her chest standing upright noted; the Sword of Stalingrad on her back follows her chest from now on.");
    }

    /// <summary>(1.39.5) Canvas.willRenderCanvases: the sword on her back put on her chest once more, after everything has moved her.</summary>
    public static void BeforeRender()
    {
        var c = StalCopy;
        if (!Util.Alive(c.Root) || !c.Root.activeSelf || !Util.Alive(_chest) || !Util.Alive(_body)) return;
        Pose(c.Hilt, c.Frame, StalPlace, StalTurn, _chest, out var pos, out var rot, out _, out _, true);
        c.Root.transform.SetPositionAndRotation(pos, rot);
    }

    /// <summary>The item's place and turn hanging on her now (its hilt point and frame), her body and which way it points.</summary>
    private static void Pose(Vector3 hiltLocal, Quaternion frame, Vector3 place, Vector3 turn, Transform anchor, out Vector3 pos,
                             out Quaternion rot, out Quaternion body, out Vector3 tipward, bool onChest = false)
    {
        body = onChest && _haveChestRest ? _chest.rotation * Quaternion.Inverse(_chestRest) : Swing.HipTurn * _body.rotation;
        var local = Sheath.LocalTurnOf(turn);
        rot = body * local * Quaternion.Inverse(frame);
        pos = anchor.position + body * place - rot * hiltLocal;
        tipward = body * local * Vector3.up;
    }

    /// <summary>Which Sabre and hook in her inventory aren't in her hands (twice a second).</summary>
    private static void Scan(CameraPivot cp)
    {
        ItemInfo sabre = null, hook = null, stal = null;
        bool stalHeld = false;
        try
        {
            var slot = Util.Alive(cp) ? cp.WeaponSlot : null;
            var inv = Refs.Inventory;
            var bar = Hotbar(inv);
            if (Util.Alive(inv) && inv.itemsInInventory is { } items)
                foreach (var info in items)
                {
                    if (!Util.Alive(info)) continue;
                    var melee = info.GetComponentInChildren<meleeWeapon>(true);
                    if (!Util.Alive(melee)) continue;
                    // In her hands: on the weapon slot and showing (the editor's "At her hip" shows it there anyway).
                    bool inHand = Util.Alive(slot) && info.gameObject.activeInHierarchy && Util.IsUnder(info.transform, slot);
                    // (1.36.0, the user's wish) Only what's on her quickslots (1-0) hangs on her body.
                    if (!inHand && !bar.Contains(info.Pointer)) continue;
                    if (Block.IsHook(melee))
                    {
                        if (hook is null && (!inHand || Combo.EditAttack == Combo.HookHip)) hook = info;
                    }
                    else if (Block.IsRealSabre(melee)) // (1.36.1: only the four: Katana (sheath), Sabre, hook, Stalingrad)
                    {
                        if (sabre is null && (!inHand || Combo.EditAttack == Combo.SabreHip)) sabre = info;
                    }
                    else if (Block.IsSlashOnly(melee))
                    {
                        // (1.5.1) In her hands too: its empty scabbard stays on her back. One not in her hands comes first.
                        if (stal is null || (stalHeld && !inHand)) { stal = info; stalHeld = inHand; }
                    }
                }
        }
        catch (Exception e) { Util.Warn("hip-scan", e); }
        SabreCopy.Item = sabre;
        HookCopy.Item = hook;
        StalCopy.Item = stal;
    }

    private static readonly HashSet<IntPtr> _bar = new();

    /// <summary>The items on her quickslots (the 1-0 bar: Inventory3D.hotSlots, each HotSlot.attachedItem).</summary>
    internal static HashSet<IntPtr> Hotbar(Inventory3D inv)
    {
        _bar.Clear();
        try
        {
            var slots = Util.Alive(inv) ? inv.hotSlots : null;
            var list = Util.Alive(slots) ? slots.hotSlots : null;
            if (list is null) return _bar;
            for (int i = 0; i < list.Length; i++)
            {
                var s = list[i];
                if (!Util.Alive(s)) continue;
                var item = s.attachedItem;
                if (Util.Alive(item)) _bar.Add(item.Pointer);
            }
        }
        catch (Exception e) { Util.Warn("hotbar", e); }
        return _bar;
    }

    /// <summary>Forces a fresh look at her inventory next frame (the editor picked or left "At her hip").</summary>
    public static void Rescan() => _nextScan = 0f;

    private static bool Body()
    {
        var ik = Carry.PlayerIK;
        var anim = Util.Alive(ik) ? ik.animator : null;
        if (!Util.Alive(anim) || !anim.isHuman) return false;
        if (anim.Pointer != _animPtr || !Util.Alive(_hips))
        {
            _animPtr = anim.Pointer;
            _hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            if (!Util.Alive(_chest)) _chest = anim.GetBoneTransform(HumanBodyBones.Spine);
            if (!Util.Alive(_chest)) _chest = _hips;
            _body = anim.transform;
            _layer = -1;
            foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!Util.Alive(r) || !r.enabled || r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                _layer = r.gameObject.layer;
                break;
            }
            if (_layer < 0) _layer = anim.gameObject.layer;
            foreach (var c in new[] { SabreCopy, HookCopy, StalCopy })
                if (Util.Alive(c.Root)) SetLayer(c.Root.transform, _layer);
        }
        return Util.Alive(_hips) && Util.Alive(_body);
    }

    /// <summary>A copy of the item's meshes, with its world materials, in the item's own space.</summary>
    private static bool Build(Copy c)
    {
        if (Util.Alive(c.Root)) Object.Destroy(c.Root);
        c.Root = null;
        c.Parts.Clear();
        c.Scabbard = null;
        c.PartsShown = true;
        c.Source = c.Item.Pointer;
        var item = c.Item.transform;
        var world = WorldMaterials(c.Item);
        var root = new GameObject("MeleeOverhaul.Hip" + c.Name);
        Object.DontDestroyOnLoad(root);
        var inv = Quaternion.Inverse(item.rotation);
        Vector3 min = new(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
        int n = 0;
        var block = new MaterialPropertyBlock();
        foreach (var mf in item.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!Util.Alive(mf) || !Util.Alive(mf.sharedMesh) || mf.sharedMesh.vertexCount == 0) continue;
            var r = mf.GetComponent<MeshRenderer>();
            if (!Util.Alive(r) || !r.enabled || !mf.gameObject.activeSelf || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
            string name = mf.gameObject.name;
            if (name.Contains("ShadowCopy") || name.Contains("Laser")) continue;
            var t = mf.transform;
            var go = new GameObject($"{c.Name}Part{n}");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = inv * (t.position - item.position);
            go.transform.localRotation = inv * t.rotation;
            var ls = item.lossyScale;
            go.transform.localScale = new Vector3(t.lossyScale.x / Safe(ls.x), t.lossyScale.y / Safe(ls.y), t.lossyScale.z / Safe(ls.z));
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = world.TryGetValue(r.Pointer, out var mats) ? mats : r.sharedMaterials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            r.GetPropertyBlock(block);
            mr.SetPropertyBlock(block);
            c.Parts.Add(go);
            // Its corners in the item's space, for its length and width.
            var b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = go.transform.localPosition + go.transform.localRotation * Vector3.Scale(go.transform.localScale, corner);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            n++;
        }
        if (n == 0)
        {
            Object.Destroy(root);
            if (!c.Logged) Plugin.L.LogWarning($"{Where(c)}: the {c.Name.ToLowerInvariant()} has no meshes to copy.");
            c.Logged = true;
            return false;
        }
        // Along its longest side, from the end nearer the item's own origin (where the game holds it) to the far end;
        // its second longest side is its width.
        var size = max - min;
        int along = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
        int across = Second(along);
        var center = (min + max) * 0.5f;
        var dir = Axis(along);
        float half = size[along] * 0.5f;
        if ((center + dir * half).sqrMagnitude < (center - dir * half).sqrMagnitude) dir = -dir; // (the near end is the hilt)
        c.Hilt = center - dir * half + dir * (size[along] * 0.2f);
        c.Frame = Quaternion.LookRotation(Axis(across), dir);
        if (c == StalCopy) AddScabbard(c, root);
        SetLayer(root.transform, _layer);
        c.Root = root;
        if (!c.Logged)
        {
            c.Logged = true;
            Plugin.L.LogInfo($"{Where(c)}: the {c.Name.ToLowerInvariant()} ('{c.Item.gameObject.name}') copied, {n} part(s), " +
                             $"{size[along]:0.00} m long along its {"xyz"[along]} axis.");
        }
        return true;

        int Second(int skip)
        {
            int best = -1;
            for (int i = 0; i < 3; i++)
                if (i != skip && (best < 0 || size[i] > size[best])) best = i;
            return best;
        }
    }

    /// <summary>(1.5.1) The game's scabbard round the copied sword's blade, as its own prefabs have it.</summary>
    private static void AddScabbard(Copy c, GameObject root)
    {
        try
        {
            if (!FindScabbard()) return;
            // The sword's own mesh among the copied parts ('sword'; else the biggest).
            GameObject sword = null;
            float best = -1f;
            foreach (var p in c.Parts)
            {
                var mf = p.GetComponent<MeshFilter>();
                var mesh = Util.Alive(mf) ? mf.sharedMesh : null;
                if (!Util.Alive(mesh)) continue;
                if (mesh.name == "sword") { sword = p; break; }
                float size = Vector3.Scale(mesh.bounds.size, p.transform.localScale).magnitude;
                if (size > best) { best = size; sword = p; }
            }
            if (sword is null) return;
            var st = sword.transform;
            var go = new GameObject("StalingradScabbard");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = st.localPosition + st.localRotation * Vector3.Scale(st.localScale, _scabPos);
            go.transform.localRotation = st.localRotation * _scabRot;
            go.transform.localScale = Vector3.Scale(st.localScale, _scabScale);
            go.AddComponent<MeshFilter>().sharedMesh = _scabMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = _scabMats;
            mr.shadowCastingMode = ShadowCastingMode.On;
            c.Scabbard = go;
            Plugin.L.LogInfo($"On her back: the Sword of Stalingrad in the game's scabbard (from '{_scabFrom}'), round its part " +
                             $"'{sword.GetComponent<MeshFilter>().sharedMesh.name}': {_scabPos.x:0.000000}, {_scabPos.y:0.000000}, {_scabPos.z:0.000000} along it, " +
                             $"{_scabScale.x:0.000}x its size.");
        }
        catch (Exception e) { Util.Warn("stalingrad-scabbard", e); }
    }

    /// <summary>The game's Stalingrad scabbard (mesh and materials) and where it sits on the sword, from a loaded prefab.</summary>
    private static bool FindScabbard()
    {
        if (Util.Alive(_scabMesh) && _scabMats is not null) return true;
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<MeshFilter>()))
        {
            var mf = obj?.TryCast<MeshFilter>();
            if (!Util.Alive(mf) || mf.gameObject.name != "scabbard") continue;
            var mesh = mf.sharedMesh;
            if (!Util.Alive(mesh) || mesh.name != "scabbard") continue;
            var r = mf.GetComponent<MeshRenderer>();
            var mats = Util.Alive(r) ? r.sharedMaterials : null;
            if (mats is null || mats.Length == 0 || !Util.Alive(mats[0])) continue;
            var t = mf.transform;
            var parent = t.parent;
            var sword = Util.Alive(parent) ? parent.Find("sword") : null;
            if (!Util.Alive(sword)) continue;
            // (Iskander's own hangs empty on his back, turned its own way: only one sitting round its sword will do.)
            if (Quaternion.Angle(t.localRotation, sword.localRotation) > 5f) continue;
            var ss = sword.localScale;
            var inv = Quaternion.Inverse(sword.localRotation);
            _scabPos = Vector3.Scale(inv * (t.localPosition - sword.localPosition), new Vector3(1f / Safe(ss.x), 1f / Safe(ss.y), 1f / Safe(ss.z)));
            _scabRot = inv * t.localRotation;
            _scabScale = new Vector3(t.localScale.x / Safe(ss.x), t.localScale.y / Safe(ss.y), t.localScale.z / Safe(ss.z));
            _scabMesh = mesh;
            _scabMats = mats;
            _scabFrom = t.root.name;
            return true;
        }
        if (!_scabMissLogged)
        {
            _scabMissLogged = true;
            Plugin.L.LogWarning("On her back: the game's Stalingrad scabbard isn't loaded, so the sword hangs bare.");
        }
        return false;
    }

    private static string Where(Copy c) => c == StalCopy ? "On her back" : "At her hip";

    private static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
    private static float Safe(float v) => Math.Abs(v) < 1e-6f ? 1f : v;

    /// <summary>The item's own (world, not first-person) materials per renderer, as the game keeps them.</summary>
    private static Dictionary<IntPtr, Il2CppReferenceArray<Material>> WorldMaterials(ItemInfo info)
    {
        var map = new Dictionary<IntPtr, Il2CppReferenceArray<Material>>();
        try
        {
            var list = info.originalMaterials;
            if (list is null) return map;
            for (int i = 0; i < list.Count; i++)
            {
                var rm = list[i];
                if (rm is null || !Util.Alive(rm.assignedRenderer) || rm.materials is null || rm.materials.Length == 0) continue;
                map[rm.assignedRenderer.Pointer] = rm.materials;
            }
        }
        catch (Exception e) { Util.Warn("hip-materials", e); }
        return map;
    }

    private static void SetLayer(Transform t, int layer)
    {
        if (layer < 0 || !Util.Alive(t)) return;
        t.gameObject.layer = layer;
        for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
    }
}
