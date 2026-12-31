using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Her guard against other people's blades (1.5.8, the user's wish, 2026-12-26): an ordinary block takes half of the
/// blow's damage off (the Sword of Stalingrad's 65 percent, Block.BladeLets), a perfect one (block pressed just before it lands) all of it.
///
/// Enemies don't fight with the game's meleeWeapon script. Iskander's Sword of Stalingrad (and the bayonet on the
/// Topielec's Mosin) is a gun without bullets whose reload animation is the swing: while it lasts, it switches on a trigger
/// box along the blade ("hurt") with a damagearea script. damagearea.OnTriggerStay hurts her in every physics step (50 a
/// second) for each of her 11 hit boxes in it, 75 damage each time with Iskander's sword, so one swing always killed her,
/// block or not: neither a bullet nor a meleeWeapon, it went straight through her guard.
///
/// So a swing that meets her guard counts as one blow: the game's own hits of that swing are all left out, and an
/// ordinary block lets one hit of that share of the blade's damage through, to her torso (which is what that share of her health
/// is counted by: PlayerHealth.TakeDMG). A swing that finds no guard is the game's own.
///
/// Iskander's slashes are played from NpcMelee now, which deals one blow with each through the same damagearea.
/// </summary>
internal static class BladeBlock
{
    private const int PlayerLayer = 8;            // the layer of her hit boxes
    internal const int Torso = 5;                 // the torso in PlayerHealth.HealthAmounts, and in HitBox.playerScriptHitboxRef
    private const float SameSwing = 0.3f;         // swings begin at least 0.8 s apart

    private sealed class Blade
    {
        public damagearea Area;
        public Shoot Gun;            // the "gun" it belongs to (null: a trap or the like, not a blade)
        public Animator Anim;        // plays the swing
        public float Met = -10f;     // when the swing that last met her guard began
        public float Began, Last = -10f; // (without an animation) this swing's beginning, the last touch
    }

    private static readonly Dictionary<IntPtr, Blade> Blades = new();
    private static float _lastMet = -10f;
    private static int _logs;

    /// <summary>Something that hurts by touch touches <paramref name="other"/>. False: her guard has it, the game's own hit is left out.</summary>
    public static bool MayHurt(damagearea area, Collider other)
    {
        bool? dealt = NpcMelee.Deals(area, out float cut, out int full); // (a blade moved from there: only the blows from there count)
        if (dealt == false) return false;
        if (dealt is null && NpcMelee.Any && Plugin.Enabled.Value && other.gameObject.layer == NpcMelee.BodyLayer && GuardHas(area, other)) return false;
        // A swing she has blocked stays blocked when she lets go of the key before it is through.
        if (!Block.Blocking && Math.Abs(Time.time - _lastMet) > 1.5f) return true;
        if (!Plugin.Enabled.Value || !Refs.InLevel || other.gameObject.layer != PlayerLayer) return true;
        var blade = Find(area);
        if (!Util.Alive(blade.Gun)) return true;
        var owner = Wielder(blade.Gun);
        if (!Util.Alive(owner) || owner.Pointer == Refs.Movement.transform.Pointer) return true;

        float swing = dealt == true ? cut : SwingStart(blade);
        if (dealt != true && Math.Abs(swing - blade.Met) < SameSwing)
        {
            blade.Met = swing;
            _lastMet = Time.time;
            return false;
        }
        if (!Block.MeetBlade(owner.position, out bool perfect, dealt != true || !NpcMelee.Unparriable)) return true;
        blade.Met = swing;
        _lastMet = Time.time;
        if (perfect && dealt == true) NpcMelee.Parried();
        int damage = perfect ? 0 : Math.Max(1, (int)Math.Round(full * Block.BladeLets));
        int before = Refs.Health.HP;
        if (damage > 0)
        {
            var health = Refs.Health;
            health.TakeDMG(false, damage, area.transform, false, Torso, false);
            // The game works her health out anew from her body parts there: damage that went past them (the sword's own
            // hits, traps) would be given back. Never by a blow she blocks.
            if (health.HP > before) health.TakeDMG(false, damage + health.HP - before, area.transform, false, false);
        }
        if (_logs++ < 30)
            Plugin.L.LogInfo($"{(perfect ? "Perfect block" : "Block")}: {owner.name}'s {blade.Gun.name} ({full} damage), " +
                             $"{damage} gets through; her health {before} -> {Refs.Health.HP}.");
        return false;
    }

    /// <summary>Somebody's bayonet (or the game's own swing of a sword) touches an enemy: true if that's Iskander, and his guard has it (EnemyGuard).</summary>
    private static bool GuardHas(damagearea area, Collider other)
    {
        var part = other.GetComponent<HitBox>();
        var hs = Util.Alive(part) ? part.HPScript : null;
        if (!Util.Alive(hs) || NpcMelee.Find(hs) is null) return false;
        var blade = Find(area);
        var owner = Util.Alive(blade.Gun) ? Wielder(blade.Gun) : null;
        if (!Util.Alive(owner) || Util.IsUnder(owner, hs.enemyC.transform) || Util.IsUnder(blade.Gun.transform, hs.enemyC.transform)) return false;
        var guard = EnemyGuard.BlockedBy(hs, area.Pointer, SwingStart(blade), owner.position, true, out bool first);
        if (first && guard == Guarded.Normal)
            NpcMelee.Through(part, hs, Math.Max(1, (int)Math.Round(area.damage * Plugin.BladeBlockLets.Value)), area.transform, other.bounds.center, true);
        return guard != Guarded.No;
    }

    /// <summary>What deals the damage is a blade somebody holds (a bayonet, a sword), not a trap.</summary>
    public static bool Held(Transform dealer)
    {
        if (!Util.Alive(dealer)) return false;
        var area = dealer.GetComponent<damagearea>();
        return Util.Alive(area) && Util.Alive(Find(area).Gun);
    }

    private static Blade Find(damagearea area)
    {
        if (Blades.TryGetValue(area.Pointer, out var blade) && Util.Alive(blade.Area)) return blade;
        if (Blades.Count >= 100) Blades.Clear(); // those of levels long gone
        var gun = area.GetComponentInParent<Shoot>();
        return Blades[area.Pointer] = new Blade
        {
            Area = area,
            Gun = Util.Alive(gun) ? gun : null,
            Anim = Util.Alive(gun) ? gun.GetComponent<Animator>() : null,
        };
    }

    /// <summary>Who holds it: the game names him as the owner of the gun; else the body it hangs on.</summary>
    public static Transform Wielder(Shoot gun)
    {
        if (!Util.Alive(gun)) return null;
        if (Util.Alive(gun.owner)) return gun.owner;
        var hs = gun.GetComponentInParent<HealthScript>();
        return Util.Alive(hs) ? hs.transform : null;
    }

    /// <summary>
    /// When the swing the blade is in began, from how far its animation has played: each of his two swings is a state of its
    /// own, and one that follows on itself starts again. (No animation: touches close together are one swing.)
    /// </summary>
    private static float SwingStart(Blade blade)
    {
        float now = Time.time;
        if (now - blade.Last > 0.3f) blade.Began = now;
        blade.Last = now;
        if (Util.Alive(blade.Anim))
        {
            var state = blade.Anim.GetCurrentAnimatorStateInfo(0);
            float length = state.length, played = state.normalizedTime;
            if (length > 0.05f) return now - (played - Mathf.Floor(played)) * length;
        }
        return blade.Began;
    }
}
