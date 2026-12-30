using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// Melee Overhaul's own weapons: the Hook (2026-11-29; it came first from the Custom Items mod) and the Katana
/// (2026-12-06). Each is a copy of the game's Sabre (how it's picked up, held, carried and used) with its own name,
/// price, save number and model.
/// </summary>
internal static class Items
{
    public static readonly CustomItem Hook = new("Hook", 100, "A heavy iron hook on a wrapped handle.", fitCollider: true);

    // The Katana: Colorado Stark's model (OpenGameArt, CC0), its guard where the sabre's is. It keeps the sabre's
    // collider: the two are about as long (1.0 m and 1.14 m), so the sabre's reach and hitbox fit it.
    public static readonly CustomItem Katana = new("Katana", 150, "A curved, single-edged sword with a wrapped handle.", fitCollider: false);

    public static readonly CustomItem[] All = { Hook, Katana };

    /// <summary>Twice a second until they're made: makes the items as soon as the Sabre is loaded.</summary>
    public static void Tick()
    {
        foreach (var item in All) item.Tick();
    }

    /// <summary>AbstractSaveHandler.GeneratePrefabLookup postfix: every item into the save handler's prefab lookup.</summary>
    public static void Register(AbstractSaveHandler h)
    {
        foreach (var item in All) item.Register(h);
    }

    /// <summary>ItemInfo.onStart prefix (before its first start): one of our items gets its model.</summary>
    public static void BeforeStart(ItemInfo ii)
    {
        foreach (var item in All)
            if (item.Is(ii)) { item.Model.BeforeStart(ii); return; }
    }

    /// <summary>The item of ours this is (by name or save number), or null.</summary>
    public static CustomItem Of(ItemInfo ii)
    {
        foreach (var item in All)
            if (item.Is(ii)) return item;
        return null;
    }
}

/// <summary>
/// One of Melee Overhaul's own weapons: a copy of the game's Sabre with its own name, price and save number.
///
/// The copy is a template kept in a hidden, inactive holder for the rest of the game (it never wakes up: no
/// Awake/Start, nothing registers it in a level); spawning one copies it, the way the game copies its own prefabs.
/// Its save component carries the item's own number, and the save handlers' prefab lookups get the template under
/// that number (AbstractSaveHandler.GeneratePrefabLookup postfix), so the item in a save is made again when it loads.
/// The holder's name is the one the Cheat Menu lists items under.
///
/// Its look: its own model, built into the DLL and shown by Melee Overhaul itself (Model.CustomModel; Model Replacer
/// isn't needed, and a model of its own for the item takes over).
/// </summary>
internal sealed class CustomItem
{
    private const string BaseItem = "Sabre", BasePrefab = "sabre1"; // the game item it's a copy of
    public const string HolderName = "CustomItems.Templates";        // the Cheat Menu lists the items under it
    private static GameObject _holder;                               // shared by all our items

    public readonly string Name;
    private readonly int _price;
    private readonly string _description;
    private readonly bool _fitCollider;

    /// <summary>
    /// Its number in the saves, from its name (FNV-1a; for the Hook the one the Custom Items mod gave it, 937034, so a
    /// save made with that Hook still loads it).
    /// </summary>
    public readonly int SaveId;

    public readonly Model.CustomModel Model;

    private GameObject _template;
    private int _frame;
    private bool _clash, _elsewhere;
    private readonly HashSet<string> _loggedLookups = new();

    public CustomItem(string name, int price, string description, bool fitCollider)
    {
        Name = name;
        _price = price;
        _description = description;
        _fitCollider = fitCollider;
        SaveId = StableId(name);
        Model = new Model.CustomModel(this);
    }

    public void Tick()
    {
        if (_elsewhere || Util.Alive(_template) || ++_frame % 30 != 0) return;
        CreateFrom(LoadedPrefabs(), "the loaded items");
    }

    private static int StableId(string folder)
    {
        uint h = 2166136261;
        foreach (char c in folder.Trim().ToLowerInvariant())
        {
            h ^= c;
            h *= 16777619;
        }
        return 900000 + (int)(h % 90000u);
    }

    /// <summary>The game's item prefabs in memory (assets: not in a scene, not inside another object).</summary>
    internal static List<GameObject> LoadedPrefabs()
    {
        var list = new List<GameObject>();
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<ItemInfo>()))
        {
            var ii = obj?.TryCast<ItemInfo>();
            if (!Util.Alive(ii)) continue;
            var go = ii.gameObject;
            if (go.scene.IsValid() || ii.transform.parent != null) continue;
            list.Add(go);
        }
        return list;
    }

    private void CreateFrom(List<GameObject> prefabs, string where)
    {
        if (_elsewhere || Util.Alive(_template)) return;
        if (MadeElsewhere())
        {
            _elsewhere = true;
            Plugin.L.LogInfo($"{Name}: the Custom Items mod already makes a {Name} (its Items\\{Name} folder), so Melee Overhaul doesn't make a second one.");
            return;
        }
        GameObject basePrefab = null;
        foreach (var go in prefabs)
        {
            if (!Util.Alive(go)) continue;
            var ii = go.GetComponent<ItemInfo>();
            if (Util.Alive(ii) && string.Equals((ii.ItemName ?? "").Trim(), BaseItem, StringComparison.OrdinalIgnoreCase)) { basePrefab = go; break; }
            if (basePrefab is null && string.Equals(go.name, BasePrefab, StringComparison.OrdinalIgnoreCase)) basePrefab = go;
        }
        if (basePrefab is null) return;
        Create(basePrefab, where);
    }

    /// <summary>Another template of this item under a holder of the Cheat Menu's name (the Custom Items mod's own).</summary>
    private bool MadeElsewhere() => OtherTemplate() is not null;

    private ItemInfo OtherTemplate()
    {
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<ItemInfo>()))
        {
            var ii = obj?.TryCast<ItemInfo>();
            if (!Util.Alive(ii)) continue;
            var p = ii.transform.parent;
            if (p is null || !Util.Alive(p) || p.parent != null || p.name != HolderName) continue;
            if (Util.Alive(_holder) && p.Pointer == _holder.transform.Pointer) continue;
            if (string.Equals((ii.ItemName ?? "").Trim(), Name, StringComparison.OrdinalIgnoreCase)) return ii;
        }
        return null;
    }

    /// <summary>The item's template, to copy one from: Melee Overhaul's own, else the Custom Items mod's (null if neither is made yet).</summary>
    public ItemInfo Template
    {
        get
        {
            if (Util.Alive(_template)) return _template.GetComponent<ItemInfo>();
            return _elsewhere ? OtherTemplate() : null;
        }
    }

    /// <summary>A template (under a holder of the Cheat Menu's name), not an item in the game.</summary>
    public static bool IsTemplate(Transform t)
    {
        var root = Util.Alive(t) ? t.root : null;
        return root is not null && root.name == HolderName;
    }

    /// <summary>
    /// The item's collider made to fit its model (the Hook: its hitbox was the sabre's, 1.2 m long, for a 46 cm hook;
    /// the user's wish, 2026-11-29). The collider it hits with, lies on the floor with and is picked up by is the copied
    /// Sabre's box; this sets that box to the model's own box (CustomModel.Bounds, in the item's space), every side at
    /// least MinSide. Only for items that ask for it. Returns what changed for the log, or null if nothing did.
    /// </summary>
    public string FitCollider(GameObject item)
    {
        if (!_fitCollider || !Util.Alive(item) || !Model.Bounds(item, out var min, out var max)) return null;

        var mw = item.GetComponent<meleeWeapon>();
        var box = Util.Alive(mw) && Util.Alive(mw.attachedCollider) ? mw.attachedCollider.TryCast<BoxCollider>() : null;
        if (box is null || !Util.Alive(box)) box = item.GetComponent<BoxCollider>();
        if (box is null || !Util.Alive(box)) return null;

        // The model's box (item space) in the collider's own frame (it's on the item itself, or on one of its parts).
        var root = item.transform;
        var t = box.transform;
        bool first = true;
        Vector3 lo = default, hi = default;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
            var p = t == root ? corner : t.InverseTransformPoint(root.TransformPoint(corner));
            if (first) { lo = hi = p; first = false; }
            else { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        }
        var size = hi - lo;
        var s = t.lossyScale;
        for (int i = 0; i < 3; i++)
        {
            float k = Math.Max(1e-4f, Math.Abs(s[i]));
            size[i] = Math.Max(size[i], MinSide / k);
        }
        var center = (lo + hi) * 0.5f;
        if ((box.size - size).sqrMagnitude < 1e-6f && (box.center - center).sqrMagnitude < 1e-6f) return null;
        var was = Vector3.Scale(box.size, s);
        box.center = center;
        box.size = size;
        var now = Vector3.Scale(size, s);
        return $"its collider fitted to the model: {was.x:F2} x {was.y:F2} x {was.z:F2} m -> {now.x:F2} x {now.y:F2} x {now.z:F2} m";
    }

    private const float MinSide = 0.06f;

    /// <summary>This item is this one of ours: its name, or its save number.</summary>
    public bool Is(ItemInfo ii)
    {
        if (!Util.Alive(ii)) return false;
        if (string.Equals((ii.ItemName ?? "").Trim(), Name, StringComparison.OrdinalIgnoreCase)) return true;
        var save = ii.GetComponent<SaveSystemComponent>();
        return Util.Alive(save) && save.prefabID == SaveId;
    }

    private void Create(GameObject basePrefab, string where)
    {
        if (!Util.Alive(_holder))
        {
            _holder = new GameObject(HolderName);
            _holder.SetActive(false); // the templates under it never wake up: they're only copied
            Object.DontDestroyOnLoad(_holder);
        }
        var copy = Object.Instantiate(basePrefab.Cast<Object>(), _holder.transform)?.TryCast<GameObject>();
        if (copy is null)
        {
            Plugin.L.LogWarning($"{Name}: copying '{basePrefab.name}' failed.");
            return;
        }
        copy.name = Name; // spawned ones are "<Name>(Clone)": the saves (and Model Replacer, for a modder's model) go by this name
        var ii = copy.GetComponent<ItemInfo>();
        if (Util.Alive(ii))
        {
            ii.ItemName = Name;
            ii.Price = _price;
            ii.itemflavor = _description;
        }
        int baseId = -1;
        var save = copy.GetComponent<SaveSystemComponent>();
        if (Util.Alive(save))
        {
            baseId = save.prefabID;
            save.prefabID = SaveId;
        }
        else Plugin.L.LogWarning($"{Name}: '{basePrefab.name}' has no save component, so it won't be kept in saves.");
        _template = copy;
        Plugin.L.LogInfo($"{Name}: the item is made (a copy of '{basePrefab.name}', save number {baseId}; the {Name}'s is {SaveId}, price {_price}), found in {where}.");
        try
        {
            string fit = FitCollider(copy); // every copy made from it gets the fitted collider
            if (fit is not null) Plugin.L.LogInfo($"{Name}: {fit}.");
        }
        catch (Exception e) { Util.Warn(Name + "-collider", e); }
        RegisterAll();
    }

    /// <summary>
    /// Puts the item into a save handler's prefab lookup (after the game builds it), so the item in a save is made again
    /// when it loads. Not made yet: its Sabre may be in this handler's own prefab list.
    /// </summary>
    public void Register(AbstractSaveHandler h)
    {
        if (!Util.Alive(h) || _elsewhere) return;
        if (!Util.Alive(_template))
        {
            var list = h.prefabs;
            if (list is not null)
            {
                var prefabs = new List<GameObject>();
                for (int i = 0; i < list.Count; i++)
                    if (Util.Alive(list[i])) prefabs.Add(list[i]);
                CreateFrom(prefabs, $"the {h.GetIl2CppType().Name}'s prefab list");
            }
            if (!Util.Alive(_template)) return;
        }
        var lookup = h.prefabLookup;
        if (lookup is null) return;
        string kind = h.GetIl2CppType().Name;
        if (lookup.ContainsKey(SaveId))
        {
            var other = lookup[SaveId];
            if (Util.Alive(other) && other.Pointer == _template.Pointer) return;
            if (!_clash)
            {
                _clash = true;
                Plugin.L.LogError($"{Name}: save number {SaveId} already belongs to '{(Util.Alive(other) ? other.name : "?")}' in the {kind}'s lookup.");
            }
            return;
        }
        lookup[SaveId] = _template;
        if (_loggedLookups.Add(kind)) Plugin.L.LogInfo($"{Name}: added to the {kind}'s prefab lookup as {SaveId}.");
    }

    private void RegisterAll()
    {
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<AbstractSaveHandler>()))
        {
            var h = obj?.TryCast<AbstractSaveHandler>();
            if (Util.Alive(h)) Register(h);
        }
    }
}
