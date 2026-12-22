using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MeleeOverhaul.Model;

/// <summary>
/// The own model of one of Melee Overhaul's items (Items: the Hook, the Katana), shown by Melee Overhaul itself (the
/// user's wish, 2026-11-29: Model Replacer is a tool for modders, not something players should need). The model
/// (Models\<Name>\model.glb in the source) and how it sits on the item (Models\<Name>\settings.txt: scale, offset,
/// rotation) are built into the DLL.
///
/// It's Model Replacer's way (its Replacer, Builder and glTF reader, brought over): as the item starts
/// (ItemInfo.onStart prefix), before the game gathers the item's renderers, the model's meshes go on an object under
/// the item (<see cref="HolderName"/>, placed by the settings) and the item's own meshes (the copied Sabre's) are
/// swapped for an empty mesh. So the game makes the first-person, camo and see-through versions of its materials, the
/// shadow copies, the inventory copy and the icon from the model by itself, as it does for its own items.
///
/// Model Replacer stays a modder's tool: if it shows a model of its own on the item (a folder of the item's name in
/// its Models folder), Melee Overhaul leaves the item to it, so it never gets two.
/// </summary>
internal sealed class CustomModel
{
    public readonly string HolderName;
    private const string ReplacerHolder = "ModelReplacer"; // Model Replacer's own object under an item it changed
    private readonly string ModelResource, SettingsResource;
    private readonly CustomItem _item; // null for a model that isn't an item's (the Katana's sheath)
    private readonly string _name;
    private string Label => _name + " model";

    public CustomModel(CustomItem item) : this(item.Name) => _item = item;

    /// <summary>A model of its own (Models/NAME/model.glb), not an item's: shown by the mod itself (Sheath).</summary>
    public CustomModel(string name)
    {
        _name = name;
        HolderName = "MeleeOverhaul." + name + "Model";
        ModelResource = name + "/model.glb";
        SettingsResource = name + "/settings.txt";
    }

    private bool _read, _shownReported, _replacerReported;
    private ModelEntry _entry;
    private BuiltMeshes _meshes;
    private BuiltMaterials _materials;
    private static Mesh _empty;

    private static Mesh Empty
    {
        get
        {
            if (!Util.Alive(_empty)) _empty = new Mesh { name = "MO empty", hideFlags = HideFlags.HideAndDontSave };
            return _empty;
        }
    }

    // ------------------------------------------------------------------ the model

    /// <summary>The model, read from the DLL once (null if it can't be).</summary>
    private ModelEntry Entry
    {
        get
        {
            if (_read) return _entry;
            _read = true;
            try
            {
                var t0 = DateTime.UtcNow;
                var bytes = Resource(ModelResource);
                if (bytes is null)
                {
                    Plugin.L.LogError($"{Label}: it isn't in the DLL, so it looks like the sabre.");
                    return null;
                }
                var scene = GltfReader.Load(bytes);
                var settingsText = Resource(SettingsResource);
                var settings = ReadSettings(settingsText is null ? "" : System.Text.Encoding.UTF8.GetString(settingsText));
                _entry = new ModelEntry { Name = _name, Scene = scene, Settings = settings };
                int tris = scene.Meshes.Sum(m => m.Primitives.Sum(p => p.Indices.Length / 3));
                Plugin.L.LogInfo($"{Label}: read ({scene.Nodes.Count} node(s), {scene.Meshes.Count} mesh(es), {tris} triangles, {scene.Materials.Count} material(s), " +
                                 $"{scene.Images.Count} image(s), {(DateTime.UtcNow - t0).TotalMilliseconds:0} ms); scale {settings.Scale.x:0.###}, offset " +
                                 $"({settings.Offset.x:0.###}, {settings.Offset.y:0.###}, {settings.Offset.z:0.###}).");
                foreach (var w in scene.Warnings) Plugin.L.LogWarning($"{Label}: {w}");
            }
            catch (Exception e)
            {
                _entry = null;
                Plugin.L.LogError($"{Label}: couldn't be read ({e.Message}), so it looks like the sabre.");
            }
            return _entry;
        }
    }

    private static byte[] Resource(string name)
    {
        using var s = typeof(Plugin).Assembly.GetManifestResourceStream(name);
        if (s is null) return null;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>The settings.txt lines Model Replacer reads for a model's place (offset, rotation, scale, emission).</summary>
    private ModelSettings ReadSettings(string text)
    {
        var s = new ModelSettings();
        foreach (var raw in text.Split('\n'))
        {
            string line = raw;
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line.Substring(0, hash);
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string val = line.Substring(eq + 1).Trim();
            try
            {
                switch (key)
                {
                    case "offset": s.Offset = Vec(val, 0f); break;
                    case "rotation": s.Rotation = Vec(val, 0f); break;
                    case "scale": s.Scale = Vec(val, 1f); break;
                    case "emission": s.Emission = Num(val); break;
                }
            }
            catch { Plugin.L.LogWarning($"{Label}: couldn't read the setting '{raw.Trim()}'."); }
        }
        return s;
    }

    private static float Num(string v) => float.Parse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static Vector3 Vec(string v, float fill)
    {
        var parts = v.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) { float f = Num(parts[0]); return new Vector3(f, f, f); }
        var r = new Vector3(fill, fill, fill);
        for (int i = 0; i < Math.Min(3, parts.Length); i++) r[i] = Num(parts[i]);
        return r;
    }

    /// <summary>The model's meshes (built once).</summary>
    private BuiltMeshes Meshes
    {
        get
        {
            if (_meshes is not null && _meshes.Groups.All(g => Util.Alive(g.Mesh))) return _meshes;
            var e = Entry;
            if (e is null) return null;
            try { _meshes = Builder.BuildMeshes(e); }
            catch (Exception ex)
            {
                _meshes = null;
                Util.Warn(_name + "-model-meshes", ex);
            }
            return _meshes;
        }
    }

    /// <summary>
    /// The model's materials (built once, the first time the item shows up in a level: they're copies of a game
    /// material, so the game's materials have to be loaded).
    /// </summary>
    private BuiltMaterials Materials(Transform item)
    {
        if (_materials is not null && _materials.Materials.All(Util.Alive)) return _materials;
        var e = Entry;
        var meshes = Meshes;
        if (e is null || meshes is null) return null;
        try { _materials = Builder.BuildMaterials(e, TemplateOf(item), meshes.SubCount); }
        catch (Exception ex)
        {
            _materials = null;
            Util.Warn(_name + "-model-materials", ex);
        }
        return _materials;
    }

    /// <summary>The item's own material: copied only if there's no HDRP/Lit shader at all.</summary>
    private static Material TemplateOf(Transform root)
    {
        if (root is null || !Util.Alive(root)) return null;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!Util.Alive(r) || InOtherItem(r.transform, root)) continue;
            if (r.TryCast<MeshRenderer>() is null && r.TryCast<SkinnedMeshRenderer>() is null) continue;
            var m = r.sharedMaterial;
            if (Util.Alive(m)) return m;
        }
        return null;
    }

    // ------------------------------------------------------------------ the item starting

    /// <summary>ItemInfo.onStart prefix (before its first start): the item gets its model.</summary>
    public void BeforeStart(ItemInfo item)
    {
        if (!Util.Alive(item) || _item is null || !_item.Is(item)) return;
        var root = item.transform;
        if (HasModel(root)) return; // a copy that already shows a model (ours, or Model Replacer's)
        if (ReplacerParts(item.gameObject) is { Count: > 0 })
        {
            if (!_replacerReported)
            {
                _replacerReported = true;
                Plugin.L.LogInfo($"{Label}: Model Replacer has a model of its own for it, so it shows that one.");
            }
            return;
        }
        var meshes = Meshes;
        var mats = Materials(root);
        if (meshes is null || mats is null) return;
        Attach(item, meshes, mats);
    }

    private bool HasModel(Transform root)
    {
        var ours = root.Find(HolderName);
        if (ours is not null && Util.Alive(ours)) return true;
        var theirs = root.Find(ReplacerHolder);
        return theirs is not null && Util.Alive(theirs);
    }

    private void Attach(ItemInfo item, BuiltMeshes meshes, BuiltMaterials mats)
    {
        var root = item.transform;
        var s = Entry.Settings;
        var holder = new GameObject(HolderName) { layer = item.gameObject.layer };
        holder.transform.SetParent(root, false);
        holder.transform.localPosition = s.Offset;
        holder.transform.localRotation = Quaternion.Euler(s.Rotation);
        holder.transform.localScale = s.Scale;

        int renderers = 0;
        foreach (var g in meshes.Groups)
        {
            var go = holder;
            if (g.Anchor is not null)
            {
                // (Our models have no parts that follow the item's parts: anything named so stays with the model.)
                go = new GameObject("MO_" + Builder.GameSafe(g.Anchor)) { layer = holder.layer };
                go.transform.SetParent(holder.transform, false);
            }
            go.AddComponent<MeshFilter>().sharedMesh = g.Mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats.Materials;
            renderers++;
        }
        int hidden = HideOriginals(root, holder.transform);
        if (_shownReported) return;
        _shownReported = true;
        Plugin.L.LogInfo($"{Label}: '{item.gameObject.name}' shows it ({renderers} renderer(s), {hidden} of the sabre's part(s) hidden).");
    }

    /// <summary>The item's own meshes swapped for an empty one (its shadow copies come out empty too); skinned ones off.</summary>
    private int HideOriginals(Transform root, Transform holder)
    {
        int n = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!Util.Alive(r)) continue;
            var t = r.transform;
            if (Util.IsUnder(t, holder) || Functional(t.name) || InOtherItem(t, root)) continue;
            if (r.TryCast<MeshRenderer>() is not null)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!Util.Alive(mf)) continue;
                var mesh = mf.sharedMesh;
                if (!Util.Alive(mesh) || mesh.Pointer == Empty.Pointer) continue;
                mf.sharedMesh = Empty;
                n++;
            }
            else if (r.TryCast<SkinnedMeshRenderer>() is { } smr && !smr.forceRenderingOff)
            {
                smr.forceRenderingOff = true;
                n++;
            }
        }
        return n;
    }

    private static bool InOtherItem(Transform t, Transform root)
    {
        for (var p = t; p is not null && Util.Alive(p) && p.Pointer != root.Pointer; p = p.parent)
            if (p.GetComponent<ItemInfo>() is { } ii && Util.Alive(ii)) return true;
        return false;
    }

    private static bool Functional(string name) =>
        name == "ShadowCopy" || name.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0
        || name.IndexOf("SightPoint", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0;

    // ------------------------------------------------------------------ the model's parts, for the rest of the mod

    /// <summary>
    /// The meshes the item shows with Melee Overhaul's model, each with its materials and its place in the item's own
    /// space (for the flying hook and the Cheat Menu's preview, Api.PreviewParts). Null if it isn't this item or there's
    /// no model.
    /// </summary>
    public List<(Mesh mesh, Material[] materials, Vector3 pos, Quaternion rot, Vector3 scale)> PreviewParts(GameObject item)
    {
        if (!Util.Alive(item) || _item is null || !_item.Is(item.GetComponent<ItemInfo>())) return null;
        return Parts(item.transform);
    }

    /// <summary>
    /// The model's meshes with their materials and places (null without a model). The materials are copies of a game
    /// material, taken from the renderers under materialSource if there's no HDRP/Lit one to copy.
    /// </summary>
    public List<(Mesh mesh, Material[] materials, Vector3 pos, Quaternion rot, Vector3 scale)> Parts(Transform materialSource)
    {
        var meshes = Meshes;
        var mats = Materials(materialSource);
        if (meshes is null || mats is null) return null;
        var s = Entry.Settings;
        var rot = Quaternion.Euler(s.Rotation);
        var list = new List<(Mesh, Material[], Vector3, Quaternion, Vector3)>();
        foreach (var g in meshes.Groups) list.Add((g.Mesh, mats.Materials, s.Offset, rot, s.Scale));
        return list;
    }

    /// <summary>The model the item shows: Model Replacer's if it has one of its own for it, else Melee Overhaul's.</summary>
    public List<(Mesh mesh, Material[] materials, Vector3 pos, Quaternion rot, Vector3 scale)> PartsFor(GameObject item)
    {
        var theirs = ReplacerParts(item);
        return theirs is { Count: > 0 } ? theirs : PreviewParts(item);
    }

    /// <summary>
    /// The shown model's box in the item's own space (for a fitted collider). Melee Overhaul's model needs only its
    /// meshes for this, so it works before any level is loaded (the template is made in the main menu).
    /// </summary>
    public bool Bounds(GameObject item, out Vector3 min, out Vector3 max)
    {
        min = max = default;
        if (!Util.Alive(item)) return false;
        var parts = new List<(Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale)>();
        var theirs = ReplacerParts(item);
        if (theirs is { Count: > 0 })
            foreach (var p in theirs) parts.Add((p.mesh, p.pos, p.rot, p.scale));
        else
        {
            if (_item is null || !_item.Is(item.GetComponent<ItemInfo>())) return false;
            var meshes = Meshes;
            if (meshes is null) return false;
            var s = Entry.Settings;
            var rot = Quaternion.Euler(s.Rotation);
            foreach (var g in meshes.Groups) parts.Add((g.Mesh, s.Offset, rot, s.Scale));
        }
        bool any = false;
        foreach (var (mesh, pos, rot, scale) in parts)
        {
            if (!Util.Alive(mesh)) continue;
            var b = mesh.bounds;
            var m = Matrix4x4.TRS(pos, rot, scale);
            for (int i = 0; i < 8; i++)
            {
                var c = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!any) { min = max = c; any = true; }
                else { min = Vector3.Min(min, c); max = Vector3.Max(max, c); }
            }
        }
        return any;
    }

    // ------------------------------------------------------------------ Model Replacer, if a modder has it

    private static System.Reflection.MethodInfo _mrParts;
    private static bool _mrLooked;

    /// <summary>Model Replacer's model of this item, if it's installed and has one (its public ModelReplacer.Api.PreviewParts, found by name).</summary>
    internal static List<(Mesh mesh, Material[] materials, Vector3 pos, Quaternion rot, Vector3 scale)> ReplacerParts(GameObject item)
    {
        if (!_mrLooked)
        {
            _mrLooked = true;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name != "ModelReplacer") continue;
                _mrParts = asm.GetType("ModelReplacer.Api")?.GetMethod("PreviewParts",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                break;
            }
        }
        if (_mrParts is null || !Util.Alive(item)) return null;
        try { return _mrParts.Invoke(null, new object[] { item }) as List<(Mesh, Material[], Vector3, Quaternion, Vector3)>; }
        catch (Exception e)
        {
            Util.Warn("model-replacer", e);
            return null;
        }
    }
}
