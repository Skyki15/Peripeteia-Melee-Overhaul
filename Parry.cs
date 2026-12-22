using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Perfect parry: a bullet blocked within a short window after pressing block is sent back where the crosshair
/// points, with extra damage.
///
/// Bullets are hitscan: an enemy gun fires through Shoot.shotData(Ray, LayerMask layers, bool shotbyPlayer,
/// int faction, float rangeLeft), which raycasts and damages what it hits through HitBox.dodmg / HealthScript.TakeDMG /
/// damageScript.takeDamage, using the gun's DMG and naming the gun's owner as the attacker (it only reads the gun's
/// fields). The player's own shots go through the same method with faction 0 and PlayerShootScript.ignoreLayers as
/// the mask (that's what PlayerShootScript.fire passes to Shoot.Fire), and player guns get the player as owner.
///
/// So the reflection calls the enemy gun's own shotData once more, as a player shot from the camera along the
/// crosshair, with the gun's DMG multiplied and the player as owner for that one call (both put back right after).
/// Hit boxes, head shots, blood and kills then work exactly like the player's own shots. It runs from our Update,
/// not inside the enemy's firing code. The gun's own tracer is spawned from the sabre toward the target.
///
/// Ricochets (the user's wish, 2026-11-29, after a Madness Combat 9.5 clip): a bullet stopped by an ordinary block
/// (not a perfect parry) glances off the blade the same way, but in a random direction (within Plugin.RicochetSpread
/// degrees of straight back along its path, so never back at her) and with its normal damage. It can hit whatever is
/// that way, enemies included; each shotgun pellet goes its own way.
/// </summary>
internal static class Parry
{
    private struct Pending
    {
        public Shoot Gun;
        public float Range;
        public Vector3 From;
        public bool Ricochet;  // an ordinary block's ricochet (else a perfect parry)
        public Vector3 Away;   // a ricochet: straight back along the bullet's path, the middle of its random cone
    }

    private const int MaxPerFrame = 4;           // e.g. a parried shotgun blast: every pellet comes back, but not endlessly
    private const int MaxRicochetsPerFrame = 12; // a blocked shotgun blast: every pellet glances off
    private static readonly List<Pending> Queue = new();
    private static int _ricochetsLogged;

    /// <summary>When the last perfect parry happened (drives the parry flick).</summary>
    public static float LastParry { get; private set; } = -10f;

    public static void Add(Shoot gun, float range, Vector3 from)
    {
        LastParry = Time.unscaledTime;
        if (Queue.FindAll(p => !p.Ricochet).Count < MaxPerFrame) Queue.Add(new Pending { Gun = gun, Range = range, From = from });
    }

    /// <summary>A bullet stopped by an ordinary block glances off the blade at <paramref name="from"/>.</summary>
    public static void AddRicochet(Shoot gun, float range, Vector3 from, Vector3 away)
    {
        if (!Plugin.Ricochets.Value || away.sqrMagnitude < 1e-6f) return;
        if (Queue.FindAll(p => p.Ricochet).Count >= MaxRicochetsPerFrame) return;
        Queue.Add(new Pending { Gun = gun, Range = range, From = from, Ricochet = true, Away = away.normalized });
    }

    public static void Clear() => Queue.Clear();

    /// <summary>Fires the queued reflections and ricochets (called every frame from our Update).</summary>
    public static void Process()
    {
        if (Queue.Count == 0) return;
        var list = Queue.ToArray();
        Queue.Clear();
        foreach (var p in list)
        {
            try
            {
                if (p.Ricochet) Glance(p);
                else Reflect(p);
            }
            catch (Exception e) { Util.Warn(p.Ricochet ? "ricochet" : "parry", e); }
        }
    }

    /// <summary>
    /// An ordinary block's ricochet: the enemy gun's own shot once more, from the blade in a random direction, with its
    /// normal damage, the player as its owner (her kill if it hits someone).
    /// </summary>
    private static void Glance(Pending p)
    {
        var gun = p.Gun;
        var shooter = Refs.Shooter;
        if (!Refs.InLevel || !Util.Alive(gun) || !Util.Alive(shooter) || !Util.Alive(Refs.Movement)) return;

        var dir = RandomInCone(p.Away, Plugin.RicochetSpread.Value);
        var ray = new Ray(p.From + dir * 0.05f, dir); // just off the blade
        var mask = shooter.ignoreLayers;
        float range = p.Range > 1f ? p.Range : 500f;
        string target = AimTarget(ray, mask, range, out var end);

        var owner = gun.owner;
        try
        {
            gun.owner = Refs.Movement.transform;
            gun.shotData(ray, mask, true, 0, range);
        }
        finally { gun.owner = owner; }

        Tracer(gun, p.From, end);
        if (_ricochetsLogged > 10) return;
        _ricochetsLogged++;
        Plugin.L.LogInfo(_ricochetsLogged <= 10
            ? $"Ricochet: {gun.gameObject.name}'s bullet glanced off the blade {Vector3.Angle(dir, p.Away):0} deg off straight back, into {target} ({gun.DMG} damage)."
            : "Ricochet: (more ricochets aren't logged)");
    }

    /// <summary>A random direction within <paramref name="degrees"/> of <paramref name="axis"/>, spread evenly over that cone.</summary>
    private static Vector3 RandomInCone(Vector3 axis, float degrees)
    {
        var a = axis.normalized;
        float cosMax = Mathf.Cos(Mathf.Clamp(degrees, 0f, 89f) * Mathf.Deg2Rad);
        float cos = Mathf.Lerp(cosMax, 1f, UnityEngine.Random.value); // even over the cone's area
        float sin = Mathf.Sqrt(Math.Max(0f, 1f - cos * cos));
        float phi = UnityEngine.Random.value * 2f * Mathf.PI;
        var u = Vector3.Cross(a, Math.Abs(a.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        var v = Vector3.Cross(a, u);
        return (a * cos + (u * Mathf.Cos(phi) + v * Mathf.Sin(phi)) * sin).normalized;
    }

    private static void Reflect(Pending p)
    {
        var gun = p.Gun;
        var cam = Camera.main;
        var shooter = Refs.Shooter;
        if (!Refs.InLevel || !Util.Alive(gun) || !Util.Alive(cam) || !Util.Alive(shooter)) return;

        var view = cam.transform;
        var ray = new Ray(view.position, view.forward); // straight down the crosshair
        var mask = shooter.ignoreLayers;                // the mask the game uses for the player's own shots
        float range = p.Range > 1f ? p.Range : 500f;
        string target = AimTarget(ray, mask, range, out var end);

        int dmg = gun.DMG;
        var owner = gun.owner;
        int boosted = Math.Max(1, (int)Math.Round(dmg * Plugin.ParryDamage.Value));
        try
        {
            gun.DMG = boosted;
            gun.owner = Refs.Movement.transform; // the player dealt it (and the shooter isn't skipped as the owner)
            gun.shotData(ray, mask, true, 0, range);
        }
        finally
        {
            gun.DMG = dmg;
            gun.owner = owner;
        }

        Tracer(gun, p.From, end);
        Plugin.L.LogInfo($"Perfect parry: {gun.gameObject.name}'s bullet sent back at {target} for {boosted} damage " +
                         $"({dmg} x {Plugin.ParryDamage.Value:0.##}).");
    }

    /// <summary>What the crosshair points at (for the tracer's end and the log).</summary>
    private static string AimTarget(Ray ray, LayerMask mask, float range, out Vector3 end)
    {
        if (Physics.Raycast(ray, out var hit, range, (int)mask))
        {
            float d = hit.distance;
            end = ray.origin + ray.direction * d;
            var c = hit.collider;
            return Util.Alive(c) ? $"'{c.gameObject.name}' {d:F0} m away" : $"something {d:F0} m away";
        }
        end = ray.origin + ray.direction * Math.Min(range, 100f);
        return "nothing (missed)";
    }

    /// <summary>
    /// The line the bullet leaves, from the sabre to where it went (Streaks: an amber line like the guns' tracers,
    /// that fades). Until
    /// 2026-11-29 this was the enemy gun's own tracer (EffectPoolManager.next), which couldn't be seen: first it was
    /// switched off right after the game had started it (SetActive(false)/(true) stops a particle tracer for good),
    /// then, started the game's way, it was still only a dash for a frame or two from the gun's own small pool.
    /// </summary>
    private static void Tracer(Shoot gun, Vector3 from, Vector3 to)
    {
        if ((to - from).sqrMagnitude < 0.01f) return;
        Streaks.Spawn(from, to);
    }

    /// <summary>
    /// The parry flick: the guard snaps out toward the shot and settles back (fast out, slower back). Pose space:
    /// the game subtracts pose positions from the weapon slot, so -z here moves the sabre forward.
    /// </summary>
    public static bool Flick(out Vector3 pos, out Vector3 euler)
    {
        pos = default;
        euler = default;
        float t = Time.unscaledTime - LastParry;
        const float Out = 0.06f, Total = 0.26f;
        if (!Plugin.ParryFlick.Value || t < 0f || t > Total) return false;
        if (Combo.Driving) return false; // the full-body parry swing (Combo.ParrySwing) is playing instead
        float f = t < Out ? Mathf.SmoothStep(0f, 1f, t / Out) : 1f - Mathf.SmoothStep(0f, 1f, (t - Out) / (Total - Out));
        pos = new Vector3(0.05f, -0.03f, -0.12f) * f;
        euler = new Vector3(-18f, 22f, -40f) * f;
        return true;
    }
}
