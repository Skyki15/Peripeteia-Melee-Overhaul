using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// White trails behind the blades of others too (1.5.8, the user's wish, 2026-12-26), drawn as hers are (Trail). Iskander's
/// slashes are played from NpcMelee and get theirs there. This is for the attacks that are still the game's own: his swing as
/// he comes running, and the Topielec's thrust with the bayonet. To the game those are guns whose "reload" switches on a trigger
/// box along the blade ("hurt", see BladeBlock); while that is on and the blade moves fast, it leaves a trail.
/// </summary>
internal static class NpcTrails
{
    private const float Fast = 3f; // metres a second, past the one who holds it (drawing it back is slower)

    /// <summary>The blade one sees, in the frame of the model its trigger box hangs on. (The box isn't: the bayonet's grows to twice its length in the thrust.)</summary>
    private static readonly (string Weapon, Vector3 Foot, Vector3 Tip)[] Known =
    {
        ("Sword of Stalingrad", new Vector3(0.1447f, 0.0039f, -0.0062f), new Vector3(1.3227f, 0.0005f, -0.0056f)),
        ("mosinbayonet", new Vector3(0.124f, 1.4608f, -0.0024f), new Vector3(0.1379f, 2.3287f, -0.052f)),
    };

    private sealed class Blade
    {
        public EnemyController Ec;
        public HealthScript Hp;
        public IntPtr Gun;
        public GameObject Hurt;   // null: nothing that cuts
        public Transform Model;
        public Vector3 Foot, Tip;
        public bool Has;
        public Vector3 Last;      // the tip in the last frame, from the one who holds it
    }

    private static readonly Dictionary<IntPtr, Blade> Blades = new(); // by enemy
    private static readonly List<Blade> Cutting = new();              // (those with a blade)
    private static readonly HashSet<string> Logged = new();

    /// <summary>Somebody near her: does he hold a blade?</summary>
    public static void See(HealthScript hs)
    {
        var ec = hs.enemyC;
        if (!Util.Alive(ec)) return;
        var gun = ec.attachedGun;
        if (!Util.Alive(gun)) return;
        if (Blades.TryGetValue(ec.Pointer, out var known) && known.Gun == gun.Pointer && Util.Alive(known.Ec)) return;
        if (Blades.Count >= 200) // (those of levels long gone)
        {
            Blades.Clear();
            Cutting.Clear();
        }
        else if (known is not null) Cutting.Remove(known);
        var blade = Blades[ec.Pointer] = new Blade { Ec = ec, Hp = hs, Gun = gun.Pointer };
        string name = gun.gameObject.name;
        foreach (var k in Known)
        {
            if (!name.StartsWith(k.Weapon, StringComparison.Ordinal)) continue;
            var area = gun.GetComponentInChildren<damagearea>(true);
            if (!Util.Alive(area) || !Util.Alive(area.transform.parent)) return;
            blade.Hurt = area.gameObject;
            blade.Model = area.transform.parent;
            blade.Foot = k.Foot;
            blade.Tip = k.Tip;
            Cutting.Add(blade);
            return;
        }
    }

    /// <summary>After everything has placed the blades of this frame, before Trail.Late.</summary>
    public static void Late()
    {
        if (!Refs.InLevel || Cutting.Count == 0 || Time.deltaTime <= 0f) return;
        for (int i = Cutting.Count - 1; i >= 0; i--)
        {
            var b = Cutting[i];
            if (!Util.Alive(b.Hurt) || !Util.Alive(b.Ec) || !Util.Alive(b.Hp) || !Util.Alive(b.Model))
            {
                Cutting.RemoveAt(i);
                continue;
            }
            if (!b.Hurt.activeInHierarchy || NpcMelee.Moves(b.Ec.Pointer) || b.Hp.dead || b.Hp.unconcious || !Util.Alive(b.Ec.attachedGun)
                || b.Ec.attachedGun.Pointer != b.Gun)
            {
                b.Has = false;
                continue;
            }
            var tip = b.Model.TransformPoint(b.Tip);
            var from = tip - b.Ec.transform.position;
            bool fast = b.Has && (from - b.Last).magnitude > Fast * Time.deltaTime;
            b.Has = true;
            b.Last = from;
            if (!fast) continue;
            Trail.Emit(b.Ec.Pointer, b.Model.TransformPoint(b.Foot), tip);
            if (Logged.Add(b.Ec.gameObject.name)) Plugin.L.LogInfo($"{b.Ec.gameObject.name}'s own attack leaves a trail (blade {(tip - b.Model.TransformPoint(b.Foot)).magnitude:F2} m).");
        }
    }
}
