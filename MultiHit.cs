using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// One sabre swing can hurt several enemies.
///
/// The game's melee hit (meleeWeapon.OnCollisionEnter) only deals damage while objectsTouched is 0; after its first
/// hit it counts one and calls NotSharp, which sets objectsTouched to 10, turns the blade's collisions off and puts it
/// on the ignore layer - so a swing hurt only the first enemy it met, and the blade passed through the next one.
/// For the drawn sabre, once the game has done that, the blade is made sharp again (as it was just before the hit)
/// for the rest of the swing: each enemy can be hit once per swing (more limbs of the same body don't count again),
/// up to MaxTargets. When the swing is over the blade is made blunt again (NotSharp), as the game would have.
/// </summary>
internal static class MultiHit
{
    private const int MaxTargets = 3;

    private static readonly List<IntPtr> HitThisSwing = new();
    private static bool _resharpened;
    private static int _logged;

    // Before the game's collision code (the prefix) - restored after it.
    private static int _layerBefore, _touchedBefore;
    private static bool _kinBefore, _detectBefore;
    private static IntPtr _target;
    private static bool _watching;

    private static bool On => Plugin.Enabled.Value;

    /// <summary>meleeWeapon.BecomeSharp postfix: a new swing.</summary>
    public static void SwingStarts(meleeWeapon m)
    {
        if (!IsSabre(m)) return;
        HitThisSwing.Clear();
        _resharpened = false;
    }

    /// <summary>OnCollisionEnter prefix: false skips the game's hit (an enemy this swing already hurt).</summary>
    public static bool Before(meleeWeapon m, Collision collision)
    {
        _watching = false;
        if (!On || !IsSabre(m) || m.objectsTouched >= 1) return true;
        _target = TargetOf(collision);
        if (_target != IntPtr.Zero && HitThisSwing.Contains(_target)) return false; // that one is already cut
        _watching = true;
        _touchedBefore = m.objectsTouched;
        _layerBefore = m.gameObject.layer;
        var rb = m.attachedRb;
        if (Util.Alive(rb))
        {
            _kinBefore = rb.isKinematic;
            _detectBefore = rb.detectCollisions;
        }
        return true;
    }

    /// <summary>His guard stopped the blade (EnemyGuard): this swing doesn't count for him any more.</summary>
    public static void Stopped(HealthScript hs)
    {
        if (!HitThisSwing.Contains(hs.Pointer)) HitThisSwing.Add(hs.Pointer);
    }

    /// <summary>OnCollisionEnter postfix: the game hit something and went blunt - sharpen it again for the next one.</summary>
    public static void After(meleeWeapon m)
    {
        if (!_watching) return;
        _watching = false;
        if (m.objectsTouched <= _touchedBefore) return; // nothing was hit
        if (_target != IntPtr.Zero) HitThisSwing.Add(_target);
        if (HitThisSwing.Count >= MaxTargets || !SwingGoingOn()) return;
        m.objectsTouched = 0;
        m.gameObject.layer = _layerBefore;
        var rb = m.attachedRb;
        if (Util.Alive(rb))
        {
            rb.isKinematic = _kinBefore;
            rb.detectCollisions = _detectBefore;
        }
        _resharpened = true;
        if (_logged++ < 10)
            Plugin.L.LogInfo($"Multi-hit: the sabre stays sharp for the rest of the swing ({HitThisSwing.Count} hit so far).");
    }

    /// <summary>Every frame: once the swing is over, a sabre this made sharp again goes blunt, as the game would have.</summary>
    public static void Tick()
    {
        if (!_resharpened || SwingGoingOn()) return;
        _resharpened = false;
        var sabre = Block.DrawnSabre();
        if (sabre is not null && sabre.objectsTouched < 10)
        {
            try { sabre.NotSharp(); }
            catch (Exception e) { Util.Warn("multi-hit", e); }
        }
    }

    private static bool SwingGoingOn()
    {
        var s = Refs.Shooter;
        return Util.Alive(s) && (s.isSwinging || Combo.Cutting);
    }

    private static bool IsSabre(meleeWeapon m)
    {
        var sabre = Block.DrawnSabre();
        return sabre is not null && Util.Alive(m) && sabre.Pointer == m.Pointer;
    }

    /// <summary>Whose body the blade touched: its health script (one per character), else its rigidbody or root.</summary>
    private static IntPtr TargetOf(Collision collision)
    {
        try
        {
            var col = collision?.collider;
            if (!Util.Alive(col)) return IntPtr.Zero;
            var hp = col.GetComponentInParent<HealthScript>();
            if (Util.Alive(hp)) return hp.Pointer;
            var rb = col.attachedRigidbody;
            if (Util.Alive(rb)) return rb.Pointer;
            return col.transform.root.Pointer;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
}
