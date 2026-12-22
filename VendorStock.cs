using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// (1.5.0, the user's wish 2026-12-09) Vendor Jan sells the Hook, the Katana and the Sword of Stalingrad. (Until then
/// the Hook was put into Marie's basement stash, HookStash, removed: "it didn't work anyway".)
///
/// How the game stocks a shop (disassembly): shop.onStart, once (shopstarted), hands its wares list to the container
/// it is (container.objects = wares, isShop = true) and runs container.onStart, which copies each prefab in, adds it
/// and registers it with the save system. So the three are put among Jan's wares (shop.onStart prefix), and the game
/// does the rest, the same as for the vendor's own goods.
///
/// (1.5.1, the user's wish 2026-12-11) The arena's "Vendor Computer" (its gun shop) sells them too.
///
/// Which shop is Jan's: the one with an interaction label ("Vendor Jan") near it. Every shop that starts is logged
/// once with the nearest label, so a miss shows in the log.
///
/// A level that comes back from a save skips the wares (container.onStart: SaveVersionController's flag) and holds
/// what was saved. So when she opens Jan's shop (shop.showShop prefix), each of the three it doesn't hold is put in
/// the game's way (container.onStart's own steps: a copy, kinematic, ItemInfo.onStart, the container noted, under
/// GameObjects' ItemParent, container.addItem), once a visit: one she buys comes back on her next visit (the user's
/// test 2026-12-09: a saved game showed none).
/// </summary>
internal static class VendorStock
{
    private const string Vendor = "jan"; // the label is "Vendor Jan"
    // (1.5.1) Other shops that sell them, by their whole label: the arena's gun shop. The arena has four "Vendor
    // Computer"s; only the one whose interaction is the gun shop ("Access Gun Shop") sells them (the user's wish).
    private static readonly string[] Sellers = { "Vendor Computer" };
    private const string SellerKind = "gun";
    private static readonly Dictionary<IntPtr, string> Prompts = new(); // container -> its interaction's name
    private const float Near = 6f;       // metres from the shop to its vendor's label
    private const string StalName = "Sword of Stalingrad";

    private static int _sceneHandle = int.MinValue;
    private static readonly List<frob> Labels = new();
    private static readonly HashSet<IntPtr> Logged = new(), Stocked = new();
    private static readonly Dictionary<IntPtr, string> IsJans = new(); // the seller's label, or null
    private static GameObject _stal;

    /// <summary>shop.onStart prefix: before the shop takes its wares.</summary>
    public static void BeforeStart(shop s)
    {
        if (!Plugin.Enabled.Value || !Util.Alive(s) || s.shopstarted) return;
        var scene = s.gameObject.scene;
        if (scene.handle != _sceneHandle) NewVisit(scene);

        bool jan = Jans(s, out var label, out float dist, out string who);
        if (Logged.Add(s.Pointer))
            Plugin.L.LogInfo($"Shop '{s.name}' in {scene.name} at {s.transform.position}: nearest label " +
                             (label is null ? "none" : $"'{label.ShortName}' / '{label.Fullname}' {dist:0.0} m away") +
                             (jan ? $" -> {who}: adding the Hook, the Katana and the Sword of Stalingrad." : "."));
        if (!jan) return;

        var wares = s.wares;
        if (wares is null) { wares = new Il2CppSystem.Collections.Generic.List<ItemInfo>(); s.wares = wares; }
        Add(wares, Items.Hook.Template, "the Hook");
        Add(wares, Items.Katana.Template, "the Katana");
        Add(wares, Stalingrad(), "the Sword of Stalingrad");
    }

    /// <summary>
    /// container.BeginLoot prefix: she opens a container. A seller's shop gets each of the three it doesn't hold, once a
    /// visit. (1.5.1: the arena's Vendor Computer is no shop component, only a container marked as a shop, opened
    /// straight from its interaction, Interaction.Interact -> container.BeginLoot; shop.showShop ends there too.)
    /// </summary>
    public static void BeforeLoot(container s)
    {
        if (!Plugin.Enabled.Value || !Util.Alive(s) || !s.isShop) return;
        var scene = s.gameObject.scene;
        if (scene.handle != _sceneHandle) NewVisit(scene);
        bool seller = Jans(s, out var label, out float dist, out string who);
        if (Logged.Add(s.Pointer))
            Plugin.L.LogInfo($"Shop '{s.name}' opened in {scene.name} at {s.transform.position}: nearest label " +
                             (label is null ? "none" : $"'{label.ShortName}' / '{label.Fullname}' {dist:0.0} m away") +
                             (seller ? $" -> {who}." : "."));
        if (!seller || !Stocked.Add(s.Pointer)) return;
        var added = new List<string>();
        Put(s, Items.Hook.Template, added, who);
        Put(s, Items.Katana.Template, added, who);
        Put(s, Stalingrad(), added, who);
        Plugin.L.LogInfo(added.Count > 0
            ? $"{who}: put into the shop as she opened it: {string.Join(", ", added)}."
            : $"{who}: the shop already holds the Hook, the Katana and the Sword of Stalingrad.");
    }

    private static void Put(container s, ItemInfo template, List<string> added, string who)
    {
        if (!Util.Alive(template)) return;
        string name = (template.ItemName ?? "").Trim();
        var held = s.objectsContained;
        if (held is not null)
            for (int i = 0; i < held.Count; i++)
                if (Util.Alive(held[i]) && string.Equals((held[i].ItemName ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var go = Instantiatorhelper.checkIfPrefab(template.gameObject);
            if (go is null) return;
            go.transform.position = Vector3.down * 1000f;
            var rb = go.GetComponent<Rigidbody>();
            if (rb is not null) rb.isKinematic = true;
            var ii = go.GetComponent<ItemInfo>();
            if (ii is null) return;
            ii.onStart();
            ii.storageContainer = s;
            ii.storageContainerIsShop = s.isShop;
            if (Util.Alive(ii.shootScript)) ii.shootScript.detachHipElement(true);
            var parent = GameObjects.Instance;
            if (Util.Alive(parent)) go.transform.SetParent(parent.ItemParent);
            s.addItem(ii);
            added.Add(name);
        }
        catch (Exception e) { Plugin.L.LogWarning($"{who}: couldn't put '{name}' into the shop: {e.Message}"); }
    }

    /// <summary>This shop sells them: Jan's or the arena's (worked out once per shop and visit); who = its label.</summary>
    private static bool Jans(container s, out frob label, out float dist, out string who)
    {
        label = NearestLabel(s.transform.position, out dist);
        if (!IsJans.TryGetValue(s.Pointer, out who))
        {
            who = label is not null && dist <= Near && IsJan(label) ? (label.ShortName ?? label.Fullname ?? "Vendor").Trim() : null;
            // A Vendor Computer (not Jan): only the gun shop.
            if (who is not null && !HasWord(label, Vendor))
            {
                Prompts.TryGetValue(s.Pointer, out string prompt);
                if (prompt is null || prompt.IndexOf(SellerKind, StringComparison.OrdinalIgnoreCase) < 0) who = null;
                Plugin.L.LogInfo($"Shop '{s.name}': its interaction is '{prompt ?? "(none found)"}'" +
                                 (who is null ? ", not the gun shop: left as it is." : ": the gun shop."));
            }
            IsJans[s.Pointer] = who;
        }
        return who is not null;
    }

    private static void Add(Il2CppSystem.Collections.Generic.List<ItemInfo> wares, ItemInfo item, string what)
    {
        if (!Util.Alive(item))
        {
            Plugin.L.LogWarning($"Vendor: {what} isn't loaded yet, so it isn't for sale this visit.");
            return;
        }
        string name = (item.ItemName ?? "").Trim();
        for (int i = 0; i < wares.Count; i++)
        {
            var w = wares[i];
            if (Util.Alive(w) && (w.Pointer == item.Pointer || string.Equals((w.ItemName ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)))
                return; // already sold there
        }
        wares.Add(item);
    }

    /// <summary>The game's Sword of Stalingrad prefab (by its item name; not the "Fix" or NPC test copies).</summary>
    private static ItemInfo Stalingrad()
    {
        if (Util.Alive(_stal)) return _stal.GetComponent<ItemInfo>();
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<ItemInfo>()))
        {
            var ii = obj?.TryCast<ItemInfo>();
            if (!Util.Alive(ii)) continue;
            var go = ii.gameObject;
            if (go.scene.IsValid() || ii.transform.parent != null) continue; // a prefab, not one in a level
            if (!string.Equals((ii.ItemName ?? "").Trim(), StalName, StringComparison.OrdinalIgnoreCase)) continue;
            _stal = go;
            return ii;
        }
        return null;
    }

    private static void NewVisit(UnityEngine.SceneManagement.Scene scene)
    {
        _sceneHandle = scene.handle;
        Labels.Clear();
        Stocked.Clear();
        IsJans.Clear();
        Prompts.Clear();
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Interaction>()))
        {
            var it = obj?.TryCast<Interaction>();
            if (!Util.Alive(it) || it.gameObject.scene.handle != scene.handle) continue;
            var c = it.containerAction;
            if (Util.Alive(c) && !string.IsNullOrEmpty(it.customInteractionName)) Prompts[c.Pointer] = it.customInteractionName;
        }
        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<frob>()))
        {
            var f = obj?.TryCast<frob>();
            if (!Util.Alive(f) || f.gameObject.scene.handle != scene.handle) continue;
            Labels.Add(f);
        }
    }

    private static frob NearestLabel(Vector3 at, out float dist)
    {
        frob best = null;
        dist = float.MaxValue;
        foreach (var f in Labels)
        {
            if (!Util.Alive(f)) continue;
            string text = ((f.ShortName ?? "") + (f.Fullname ?? "")).Trim();
            if (text.Length == 0) continue;
            float d = (f.transform.position - at).magnitude;
            // A vendor's own label beats a closer thing's (a crate, a door) when both are near.
            if (IsJan(f)) d -= Near;
            if (d < dist) { dist = d; best = f; }
        }
        if (best is not null) dist = (best.transform.position - at).magnitude;
        return best;
    }

    private static bool HasWord(frob f, string w)
    {
        foreach (var text in new[] { f.ShortName, f.Fullname })
        {
            if (string.IsNullOrEmpty(text)) continue;
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(word.Trim(), w, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static bool IsJan(frob f)
    {
        foreach (var text in new[] { f.ShortName, f.Fullname })
        {
            if (string.IsNullOrEmpty(text)) continue;
            foreach (var seller in Sellers)
                if (string.Equals(text.Trim(), seller, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(word.Trim(), Vendor, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
