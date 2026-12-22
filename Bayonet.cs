using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Guns with a bayonet (the SKS), in their bayonet fire mode: left click stabs, right click shoots, R reloads.
///
/// The game: a gun's fire modes are 0 safe, 1 semi, 2 burst, 3 auto, 4 launcher, 5 bayonet. Shoot.setFiringMode(i)
/// sets the gun's rate of fire, semi-auto and recoil from mode i, and for mode 5 points Shoot.melee at the bayonet
/// (null in every other mode). PlayerShootScript.Update takes the melee branch whenever AttachedGun.melee is set:
/// stab = rmbBind.down() while a swing charges, and releasing either button swings (a slash with the left button, a
/// stab with the right); PlayerShootScript.FixedUpdate charges the swing (swingStrength) while either button is
/// down. Otherwise Update takes the gun branch: fire1 down fires (PlayerShootScript.fire -> Shoot.Fire, which only
/// refuses in safe mode), fire1 up releases the trigger, R starts a reload (reloadBind.justNowDown -> Shoot.Reload)
/// and the reload circle is drawn. The reload itself runs on the gun's own timer.
///
/// Here, in bayonet mode:
///  - in Update and FixedUpdate the right button reads as the left button's state, so a left click charges and
///    releases as a stab, and holding the right button charges nothing;
///  - while the right button is held, R is pressed or a reload is under way (and no stab is playing), the gun is
///    switched to its shooting mode for that one update (setFiringMode: the mode it was in before the bayonet, else
///    semi) and the game's gun branch runs: fire1 reads the right button (not during a reload), and R reloads.
///    Right after, setFiringMode(5) brings the bayonet back. The selected mode (and its display) stays the bayonet.
///    When the right button is let go the trigger is released (semi-auto fires again).
///  - the aim key (fire2Bind, the right button too) is hidden from the camera and her movement, so shooting
///    doesn't aim or zoom in.
/// </summary>
internal static class Bayonet
{
    private const int BayonetMode = 5;

    /// <summary>Set while the real key state is read (the key hooks leave it alone).</summary>
    public static bool Reading;

    private static bool _inUpdate, _inFixed, _active, _gunPath, _trigger, _wasTrigger;
    private static Shoot _gun;
    private static int _usedMode;
    private static readonly Dictionary<IntPtr, int> ShootMode = new(); // per gun: the mode it shot in last
    private static bool _logged;

    /// <summary>The bayonet of the player's gun while it's in bayonet mode (whatever the controls setting).</summary>
    public static meleeWeapon ActiveMelee()
    {
        var s = Refs.Shooter;
        if (!Util.Alive(s)) return null;
        var gun = s.AttachedGun;
        if (!Util.Alive(gun) || gun.selectedFireMode != BayonetMode) return null;
        var m = gun.melee;
        return Util.Alive(m) ? m : null;
    }

    /// <summary>The player's gun, if it's in bayonet mode (and the setting is on).</summary>
    private static bool InBayonetMode(PlayerShootScript s, out Shoot gun)
    {
        gun = null;
        if (!Plugin.Enabled.Value || !Plugin.BayonetControls.Value) return false;
        var me = Refs.Shooter;
        if (!Util.Alive(me) || me.Pointer != s.Pointer || Refs.Busy()) return false;
        gun = s.AttachedGun;
        if (!Util.Alive(gun)) return false;
        int mode = gun.selectedFireMode;
        if (mode != BayonetMode || !Util.Alive(gun.melee))
        {
            if (mode >= 1 && mode <= 3) ShootMode[gun.Pointer] = mode; // remembered for the bayonet's right click
            return false;
        }
        var inv = Refs.Inventory;
        return !(Util.Alive(inv) && inv.invOn); // the inventory keeps its clicks
    }

    /// <summary>PlayerShootScript.Update prefix.</summary>
    public static void BeforeUpdate(PlayerShootScript s)
    {
        _inUpdate = _active = _gunPath = _trigger = false;
        if (!InBayonetMode(s, out var gun))
        {
            _wasTrigger = false;
            return;
        }
        _gun = gun;
        _active = _inUpdate = true;

        bool rmb = Real(s.rmbBind, Attack.Kind.Down);
        bool reloadKey = Real(s.reloadBind, Attack.Kind.JustDown);
        bool reloading = gun.reloading;
        if ((rmb || reloadKey || reloading) && !s.meleeAttack && !s.isSwinging)
        {
            _usedMode = ShootMode.TryGetValue(gun.Pointer, out int m) ? m : 1;
            gun.setFiringMode(_usedMode);
            // A mode this gun doesn't have shoots at rate 0: try the others.
            for (int alt = 1; alt <= 3 && gun.RateofFire <= 0f; alt++)
                if (alt != _usedMode) gun.setFiringMode(_usedMode = alt);
            _gunPath = !Util.Alive(gun.melee);
            if (!_gunPath) gun.setFiringMode(BayonetMode);
            _trigger = _gunPath && rmb && !reloading && gun.RateofFire > 0f;
            if (_trigger && !_logged)
            {
                _logged = true;
                Plugin.L.LogInfo($"Bayonet: right click shoots the {gun.gameObject.name} in fire mode {_usedMode} (rate {gun.RateofFire:0}, semi-auto {gun.SemiAuto}).");
            }
        }
        if (!_trigger && _wasTrigger)
        {
            try { gun.releaseTrigger(); } catch { } // let go: the next right click fires again
        }
        _wasTrigger = _trigger;
    }

    /// <summary>PlayerShootScript.Update postfix: back to the bayonet.</summary>
    public static void AfterUpdate()
    {
        if (_gunPath && Util.Alive(_gun))
        {
            try { _gun.setFiringMode(BayonetMode); }
            catch (Exception e) { Util.Warn("bayonet", e); }
        }
        if (_active && Util.Alive(_gun))
        {
            try { WorldEffects(_gun); }
            catch (Exception e) { Util.Warn("bayonet-flash", e); }
        }
        _inUpdate = _gunPath = false;
    }

    /// <summary>
    /// In first person the game draws a held gun with first-person materials (its own field of view and scale), and
    /// the effects of its shots (muzzle flash, shells: ItemInfo.inHandParticles) the same way, so they line up. In
    /// bayonet mode it draws the gun with its ordinary world materials instead, but every frame it still switches the
    /// shot effects in the gun's list to first-person materials (CameraPivot.Update -> ItemInfo.setInHandFov ->
    /// InHandParticle.setInHandFOV): the flash showed up and to the right of the muzzle, where the gun would be in the
    /// shooting pose. So while the gun is drawn with world materials its shot effects are too, and they leave the list.
    /// </summary>
    private static void WorldEffects(Shoot gun)
    {
        var item = gun.itemInfo;
        if (!Util.Alive(item) || item.isFirstPersonTex) return;
        var list = item.inHandParticles;
        if (list is null || list.Count == 0) return;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var part = list[i];
            if (Util.Alive(part) && part.isFirstPersonTex) part.setThirdPersonMaterials();
            list.RemoveAt(i);
        }
    }

    /// <summary>PlayerShootScript.FixedUpdate prefix: the swing charges from the left button only.</summary>
    public static void BeforeFixedUpdate(PlayerShootScript s)
    {
        _inFixed = InBayonetMode(s, out _);
    }

    public static void AfterFixedUpdate() => _inFixed = false;

    /// <summary>
    /// The shooter's key reads during its updates in bayonet mode. Returns true when <paramref name="result"/> is
    /// what the game should see instead of the real key state.
    /// </summary>
    public static bool Override(Keybind bind, Attack.Kind kind, out bool result)
    {
        result = false;
        if (Reading || bind is null) return false;
        bool update = _inUpdate && _active;
        var s = Refs.Shooter;
        if (!Util.Alive(s)) return false;
        var fire = s.fire1Bind;
        var rmb = s.rmbBind;
        bool isFire = fire is not null && fire.Pointer == bind.Pointer;
        bool isRmb = !isFire && rmb is not null && rmb.Pointer == bind.Pointer;
        if (!update && !_inFixed)
        {
            // Outside the shooter's own updates: the right button is the trigger now, so it doesn't aim (the
            // camera's and the movement's aim key, fire2Bind, which zooms in third person).
            if (IsAimKey(bind) && ControlsOn())
            {
                result = false;
                return true;
            }
            return false;
        }
        if (!isFire && !isRmb) return false;

        if (update && _gunPath)
        {
            // The gun branch: the trigger is the right button (not while reloading); the right button does nothing else.
            result = isFire && _trigger && Real(rmb, kind);
            return true;
        }
        if (isRmb)
        {
            // The melee side: a left click is a stab (the game stabs when the right button is the one held), and
            // holding the right button charges nothing.
            result = kind != Attack.Kind.JustUp && Real(fire, kind);
            return true;
        }
        return false; // the left button itself: as it is
    }

    private static int _onFrame = -1;
    private static bool _on;

    /// <summary>The bayonet controls apply right now (gun in bayonet mode, setting on, inventory closed); once per frame.</summary>
    private static bool ControlsOn()
    {
        if (_onFrame == Time.frameCount) return _on;
        _onFrame = Time.frameCount;
        var inv = Refs.Inventory;
        _on = Plugin.Enabled.Value && Plugin.BayonetControls.Value && !Refs.Busy() && ActiveMelee() is not null
              && !(Util.Alive(inv) && inv.invOn);
        return _on;
    }

    private static bool IsAimKey(Keybind bind)
    {
        var cam = Refs.Cam;
        var pm = Refs.Movement;
        return (Util.Alive(cam) && cam.fire2Bind is { } a && a.Pointer == bind.Pointer)
            || (Util.Alive(pm) && pm.fire2Bind is { } b && b.Pointer == bind.Pointer);
    }

    private static bool Real(Keybind b, Attack.Kind kind)
    {
        if (b is null) return false;
        Reading = true;
        try
        {
            return kind switch
            {
                Attack.Kind.Down => b.down(),
                Attack.Kind.JustDown => b.justNowDown(),
                _ => b.justNowUp(),
            };
        }
        catch { return false; }
        finally { Reading = false; }
    }
}
