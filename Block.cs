using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Blocking state, the guard pose and the deflection feedback.
///
/// Pose: CameraPivot.Update places the held melee weapon from its own pose values every frame (rest pose =
/// meleeWeapon.defaultPosition / defaultEuler, plus swing/stab poses while attacking). While blocking we blend
/// the rest pose into a guard pose right before CameraPivot.Update runs (Harmony prefix), so the game positions
/// the sabre itself at the right moment (hands stay on the grip) and its smoothing animates raise and return.
/// The original values are restored exactly when the guard is lowered.
/// </summary>
internal static class Block
{
    public static bool Blocking { get; private set; }

    /// <summary>How far the guard is up as it's shown (0..1, eased).</summary>
    public static float GuardRaised => Mathf.SmoothStep(0f, 1f, _blend);

    // The Sabre's guard (1.26.0, the Sabre editor): moved (metres) and turned (degrees) from the game's rest pose, in
    // the pose's own space. Other swords that block (the Sword of Stalingrad) keep the mod's own.
    internal static readonly Vector3 GuardPlaceDefault = new(-0.10f, 0.08f, 0f), GuardTurnDefault = new(0f, 0f, 80f);
    // 1.39.0: the Sabre's as the user set it (2026-12-08); GuardPlaceDefault / GuardTurnDefault stay the other swords'.
    internal static readonly Vector3 SabreGuardPlaceDefault = new(-0.265f, -0.3858f, 0.041f), SabreGuardTurnDefault = new(43.5f, 11.75f, 178f);
    internal static Vector3 GuardPlace = SabreGuardPlaceDefault, GuardTurn = SabreGuardTurnDefault;
    // (1.33.0) How the Sabre sits in her hand in the guard: moved (metres) and turned about her hand (degrees), in the
    // sword's own frame (Combo.SwordFrame); its blade twist (Combo.GuardTwist) turns the sabre and her hand with it. The
    // game's IK puts her hand on the grip, so her hand's IK goal is moved the other way (GuardGrip).
    internal static readonly Vector3 GuardGripPlaceDefault = new(-0.0005f, 0.0348f, -0.0063f), GuardGripTurnDefault = new(6.5f, 35f, 22.25f); // (1.39.0, the user's)
    internal static Vector3 GuardGripPlace = GuardGripPlaceDefault, GuardGripTurn = GuardGripTurnDefault;
    private static Vector3 _handShift;
    private static int _handShiftFrame = -1;

    // (1.40.0, the user's wish) The Sword of Stalingrad as she holds it, not attacking (the Stalingrad editor's Stance):
    // moved and turned from the game's hold like the guard (the guard eases from this), and her hands on its hilt, slid
    // (metres) and turned (degrees) in the sword's own frame (Combo.SwordFrame: X across the flat, Y toward the tip,
    // Z toward the edge): the game's IK goals moved (StalGrip). The attacks start and end in this hold (Combo.RestKey).
    internal static readonly Vector3 StalHoldPlaceDefault = Vector3.zero, StalHoldTurnDefault = Vector3.zero,
        // 1.40.2: the user's hands on the hilt (2026-12-09).
        StalRightSlideDefault = new(-0.0164f, 0.0039f, -0.0059f), StalRightTurnDefault = new(0f, 0f, -18.25f),
        StalLeftSlideDefault = new(-0.0044f, -0.0566f, 0.001f), StalLeftTurnDefault = new(0f, 0f, 18.25f);
    // (1.40.3) Her hands in the guard: moved on from the stance's (same frame), as far as the guard is up.
    public static readonly Vector3 StalGuardRightSlideDefault = Vector3.zero, StalGuardRightTurnDefault = Vector3.zero,
        StalGuardLeftSlideDefault = new(0.0757f, 0.5354f, -0.0175f), StalGuardLeftTurnDefault = new(-8.75f, 31.75f, -173.25f); // (1.40.4, the user's: left hand up the blade)
    public static Vector3 StalGuardRightSlide = StalGuardRightSlideDefault, StalGuardRightTurn = StalGuardRightTurnDefault,
        StalGuardLeftSlide = StalGuardLeftSlideDefault, StalGuardLeftTurn = StalGuardLeftTurnDefault;
    internal static Vector3 StalHoldPlace = StalHoldPlaceDefault, StalHoldTurn = StalHoldTurnDefault,
        StalRightSlide = StalRightSlideDefault, StalRightTurn = StalRightTurnDefault, StalLeftSlide = StalLeftSlideDefault, StalLeftTurn = StalLeftTurnDefault;

    /// <summary>The Stalingrad's stance moves or turns it (its hold isn't the game's).</summary>
    private static bool StalHeld(meleeWeapon m) => !IsSabre(m) && IsSlashOnly(m) && (StalHoldPlace.sqrMagnitude > 0f || StalHoldTurn.sqrMagnitude > 0f);

    /// <summary>IKControl.OnAnimatorIK postfix: her hands on the Stalingrad's hilt as its stance has them (1.40.0).</summary>
    public static void StalGrip(Animator anim)
    {
        bool over = Combo.Driving && Combo.ToGuard; // (1.5.8: on its way out of a cut into the guard)
        if ((Combo.Driving && !over) || !TwoHandedDrawn) return;
        float gu = over ? Combo.UpBlade : GuardRaised;
        Vector3 rs = StalRightSlide + StalGuardRightSlide * gu, rt = StalRightTurn + StalGuardRightTurn * gu,
                ls = StalLeftSlide + StalGuardLeftSlide * gu, lt = StalLeftTurn + StalGuardLeftTurn * gu; // (guard's 1.40.3)
        bool r = rs.sqrMagnitude > 0f || rt.sqrMagnitude > 0f, l = ls.sqrMagnitude > 0f || lt.sqrMagnitude > 0f;
        var cp = Refs.Cam;
        if ((r || l) && Util.Alive(cp) && Util.Alive(cp.WeaponSlot))
        {
            var sf = cp.WeaponSlot.rotation * Combo.SwordFrame;
            if (r) ShiftGoal(anim, AvatarIKGoal.RightHand, sf, rs, rt);
            if (l) ShiftGoal(anim, AvatarIKGoal.LeftHand, sf, ls, lt);
        }
        if (over) return; // (her elbows: the pose's own, Swing)
        // (1.40.2) Her elbows: the stance's, easing into the guard's as it goes up (the editor's guard holds it up).
        var el = Vector3.Lerp(Combo.StalHoldElbows, Combo.StalGuardElbows, GuardRaised);
        Swivel(anim, AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, el.x);
        Swivel(anim, AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -el.y);
    }

    /// <summary>An elbow swung round its shoulder-hand line by deg (+ = toward her right), through the game's IK hint.</summary>
    private static void Swivel(Animator anim, AvatarIKGoal goal, AvatarIKHint hint, HumanBodyBones upperBone, HumanBodyBones lowerBone, float deg)
    {
        if (Math.Abs(deg) < 0.01f) return;
        var upper = anim.GetBoneTransform(upperBone);
        var lower = anim.GetBoneTransform(lowerBone);
        if (!Util.Alive(upper) || !Util.Alive(lower)) return;
        var s = upper.position;
        var axis = anim.GetIKPosition(goal) - s;
        if (axis.sqrMagnitude < 1e-6f) return;
        anim.SetIKHintPosition(hint, s + Quaternion.AngleAxis(deg, axis.normalized) * (lower.position - s));
        anim.SetIKHintPositionWeight(hint, 1f);
    }

    /// <summary>(1.5.8) The Stalingrad's guard has that hand somewhere else on the sword than its stance.</summary>
    internal static bool GuardMoves(bool left) => left ? StalGuardLeftSlide.sqrMagnitude > 0f || StalGuardLeftTurn.sqrMagnitude > 0f
                                                       : StalGuardRightSlide.sqrMagnitude > 0f || StalGuardRightTurn.sqrMagnitude > 0f;

    /// <summary>(1.5.8) One of her hands in the Stalingrad's slot, from where its stance has it to where its guard has it, e of the way (as StalGrip).</summary>
    internal static void GuardHold(bool left, float e, ref Vector3 pos, ref Quaternion rot)
    {
        var sf = Combo.SwordFrame;
        var turn = left ? StalLeftTurn : StalRightTurn;
        pos += sf * ((left ? StalGuardLeftSlide : StalGuardRightSlide) * e);
        rot = sf * Quaternion.Euler(turn + (left ? StalGuardLeftTurn : StalGuardRightTurn) * e) * Quaternion.Inverse(sf * Quaternion.Euler(turn)) * rot;
    }

    private static void ShiftGoal(Animator anim, AvatarIKGoal goal, Quaternion sf, Vector3 slide, Vector3 turn)
    {
        var q = sf * Quaternion.Euler(turn) * Quaternion.Inverse(sf);
        anim.SetIKPosition(goal, anim.GetIKPosition(goal) + sf * slide);
        anim.SetIKRotation(goal, q * anim.GetIKRotation(goal));
    }

    // (1.39.2) Her right hand on the sabre in its guard as it is drawn (the weapon slot in the hand bone's frame), noted
    // just before drawing while the guard is all the way up: the parry swing's contact takes her hand from it, so it
    // matches the guard exactly (the game's IK places it there, the combo's own arm in the swing).
    private static Vector3 _guardHandPos;
    private static Quaternion _guardHandRot = Quaternion.identity;
    private static IntPtr _guardHandFor;
    private static bool _guardHandLogged;

    public static void NoteGuardHand(Transform slot, Transform hand)
    {
        if (!SabreInHand || KatanaInHand || TwoHandedDrawn || Dual.Reloading) return;
        var s = DrawnSabre();
        if (s is null || !Util.Alive(slot) || !Util.Alive(hand)) return;
        NoteTurn(slot);
        if (Combo.Driving) return;
        if (GuardRaised < 0.999f) return;
        var inv = Quaternion.Inverse(hand.rotation);
        _guardHandPos = inv * (slot.position - hand.position);
        _guardHandRot = inv * slot.rotation;
        _guardHandFor = s.Pointer;
        if (_guardHandLogged) return;
        _guardHandLogged = true;
        Plugin.L.LogInfo($"Block: her hand on the sabre in the guard noted (slot in hand {_guardHandPos.x:0.000}, {_guardHandPos.y:0.000}, {_guardHandPos.z:0.000}); the parry's contact uses it.");
    }

    /// <summary>(1.39.2) The weapon slot in her hand bone's frame as the guard last drew it, for the sabre in hand now.</summary>
    public static bool GuardHand(out Vector3 pos, out Quaternion rot)
    {
        pos = _guardHandPos;
        rot = _guardHandRot;
        var s = DrawnSabre();
        return s is not null && _guardHandFor != IntPtr.Zero && s.Pointer == _guardHandFor;
    }

    // (1.5.8) For the log: the most the Sabre turned from one frame to the next as the guard went up or came down (it used
    // to flip over there), and whether an attack or a parry had a part in it.
    private static bool _turnUp, _turnBusy;
    private static float _turnUntil = -1f, _turnMost, _turnTook;
    private static Quaternion _turnLast = Quaternion.identity;
    private static int _turnFrame = -10, _turnLogs;

    private static void NoteTurn(Transform slot)
    {
        if (_turnLogs >= 10) return;
        var rot = slot.localRotation;
        float now = Time.unscaledTime, turned = Time.frameCount - _turnFrame == 1 ? Quaternion.Angle(_turnLast, rot) : 0f;
        _turnLast = rot;
        _turnFrame = Time.frameCount;
        if (_turnUntil >= 0f)
        {
            if (turned > _turnMost)
            {
                _turnMost = turned;
                _turnTook = Time.unscaledDeltaTime;
            }
            _turnBusy |= Combo.Driving;
            if (Blocking == _turnUp && now < _turnUntil) return;
            _turnUntil = -1f;
            _turnLogs++;
            Plugin.L.LogInfo($"Block: the guard went {(_turnUp ? "up" : "down")}{(_turnBusy ? " (with an attack or a parry)" : "")}, " +
                             $"the sabre turned at most {_turnMost:F0} degrees in one frame ({_turnTook * 1000f:F0} ms).");
        }
        if (Blocking == _turnUp) return;
        _turnUp = Blocking;
        _turnUntil = now + 0.5f;
        _turnMost = turned;
        _turnTook = Time.unscaledDeltaTime;
        _turnBusy = false;
    }

    /// <summary>How far her right hand's IK goal was moved off the grip this frame (world), for the fingers.</summary>
    public static Vector3 HandShift => _handShiftFrame == Time.frameCount ? _handShift : Vector3.zero;

    /// <summary>
    /// IKControl.OnAnimatorIK postfix: the Sabre in its guard sits in her hand as the Sabre editor's guard says. Moving
    /// the sabre by d and turning it by T about her hand is the same, seen from the sabre, as moving her hand by -d and
    /// turning it by T's inverse; the sabre itself stays where the guard put it, turned round its length by its blade twist.
    /// </summary>
    public static void GuardGrip(IKControl ik, Animator anim)
    {
        // (1.39.0: not while the combo poses it: the parry swing has the guard's grip in its own contact pose.)
        if (_blend <= 0f || Combo.Driving) return;
        var sabre = DrawnSabre();
        if (!IsSabre(sabre)) return;
        float twist = Combo.GuardTwist;
        if (GuardGripPlace.sqrMagnitude <= 0f && GuardGripTurn.sqrMagnitude <= 0f && twist == 0f) return;
        var target = ik.rightHandObj;
        var cp = Refs.Cam;
        if (!Util.Alive(target) || !Util.Alive(cp) || !Util.Alive(cp.WeaponSlot)) return;
        float g = Mathf.SmoothStep(0f, 1f, _blend);
        var slot = cp.WeaponSlot;
        // (1.37.1) The blade twist turns the sabre itself round its length, put back before the game's next update
        // (RestoreTwist). 1.5.8: before anything is counted from it. The game runs its arms' step more than once a frame, and
        // her hand went to the grip before the twist in the first pass and after it in the next; the combo's guard pose
        // counted on the first, so the sabre turned over in her hand between the two.
        if (twist != 0f && _twistFrame != Time.frameCount)
        {
            if (!_twisted)
            {
                _twistSlot = slot;
                _twistPos = slot.localPosition;
                _twistRot = slot.localRotation;
                _twisted = true;
            }
            _twistFrame = Time.frameCount;
            var grip = target.position;
            var q = Quaternion.AngleAxis(twist * g, slot.rotation * Combo.SwordFrame * Vector3.up);
            slot.SetPositionAndRotation(grip + q * (slot.position - grip), q * slot.rotation);
        }
        var sf = slot.rotation * Combo.SwordFrame;
        var turn = Quaternion.Slerp(Quaternion.identity, sf * Quaternion.Euler(GuardGripTurn) * Quaternion.Inverse(sf), g);
        _handShift = -(sf * (GuardGripPlace * g));
        _handShiftFrame = Time.frameCount;
        anim.SetIKPosition(AvatarIKGoal.RightHand, ik.Goal(target) + _handShift); // (ik.Goal: counted from where the game poses her, see FarArms)
        anim.SetIKRotation(AvatarIKGoal.RightHand, Quaternion.Inverse(turn) * target.rotation);
    }

    private static Transform _twistSlot;
    private static Vector3 _twistPos;
    private static Quaternion _twistRot;
    private static bool _twisted;
    private static int _twistFrame = -1;

    /// <summary>CameraPivot.Update prefix: the slot back as the game had it before the guard's blade twist.</summary>
    public static void RestoreTwist()
    {
        if (!_twisted) return;
        _twisted = false;
        if (Util.Alive(_twistSlot))
        {
            _twistSlot.localPosition = _twistPos;
            _twistSlot.localRotation = _twistRot;
        }
    }

    // The Sword of Stalingrad's (1.29.0, the Stalingrad editor).
    // 1.40.4: the user's Stalingrad guard (2026-12-09).
    internal static readonly Vector3 StalGuardPlaceDefault = new(-0.2887f, -0.0299f, 0.0449f), StalGuardTurnDefault = new(-31.75f, 28.75f, 80f);
    internal static Vector3 StalGuardPlace = StalGuardPlaceDefault, StalGuardTurn = StalGuardTurnDefault;

    private static float _now; // Time.unscaledTime of the last frame, for physics callbacks (they see the physics clock there)

    private static bool _shootBlocked;
    private static PlayerShootScript _blockedShooter;

    // pose values (guard, recoil and combo all write the weapon's pose fields; the game's own values are kept here)
    private static meleeWeapon _posed;
    private static Combo.Poses _orig;
    private static float _blend;     // 0..1 guard
    private static Vector3 _kickPos, _kickEuler;
    private static float _idleFor;   // seconds nothing has been posing the sabre

    // names of melee weapons (by pointer) and the metal surface for sparks
    private static readonly Dictionary<IntPtr, string> NameCache = new();
    private static IntPtr _surfacesPtr;
    private static int _metalIndex = -1;

    public static void Tick()
    {
        _now = Time.unscaledTime;
        // (The Sabre editor holds the guard up while its Guard is picked, 1.26.0.)
        bool key = KeyHeld() || (KatanaEditor.Open && ((Combo.EditAttack == Combo.SabreGuard && SabreInHand)
                                                        || (Combo.EditAttack == Combo.StalGuard && TwoHandedDrawn)));
        bool ready = Plugin.Enabled.Value && Refs.InLevel && !Refs.Busy() && !Refs.Health.dead && key && !InventoryOpen();
        var sabre = ready ? ReadySabre() : null;
        // No guard while the left pistol is reloaded (her sword hand is on its magazine); a raised guard drops then.
        bool reloading = sabre != null && Dual.Reloading;
        if (reloading && !_reloadLogged)
        {
            _reloadLogged = true;
            Plugin.L.LogInfo("Block: no guard while the left pistol is being reloaded.");
        }
        // A hook ([General] HookWeapons) has no guard at all (no block, no deflecting, no parry): its block key swings
        // the hook on its cord instead (HookCord) - not while her hand is on the left pistol's reload either.
        bool noGuard = sabre != null && IsHook(sabre);
        var hook = Plugin.Enabled.Value && Refs.InLevel && !Refs.Health.dead ? ReadySabre() : null;
        if (hook is not null && !IsHook(hook)) hook = null;
        try { HookCord.Tick(key, hook, hook is not null && !Refs.Busy() && !InventoryOpen() && !Dual.Reloading && !Stunned.Now); }
        catch (Exception e) { Util.Warn("hook-cord", e); }
        // Nor while her last blow, bounced off somebody's guard, has her stunned (Stunned).
        bool stunned = Stunned.Now;
        bool want = ready && sabre != null && !reloading && !stunned && !noGuard;
        // The block key draws the Katana at once (with its own guard the guard pose draws it: Combo.KatanaGuard).
        if (want && IsKatana(sabre) && !Combo.OwnGuard(sabre)) Iai.Draw("the guard");
        if (want && !Blocking && !_announced)
        {
            _announced = true;
            Plugin.L.LogInfo($"Guard raised with {NameCache[sabre.Pointer]}.");
        }
        if (ready && sabre == null && !KnifeDrawn) ExplainNoSabre(); // (a knife's block key throws it)
        // The parry window opens when the guard goes up - but not when it only comes up because the block key was held
        // all through a reload or a stun (that would be a parry without pressing anything).
        if (want && !Blocking) _blockStart = _heldThroughReload ? -10f : Time.unscaledTime;
        // Pressing block with the Katana, the sabre or the Sword of Stalingrad plays block.wav (1.27.0).
        if (want && !Blocking && !_heldThroughReload && KeyHeld() && BlocksWithOwnSound(sabre))
        {
            var clip = BlockSound.Clip;
            if (clip is not null) PlayLayered(RaiseVoices, "BlockRaise", sabre.Audio, clip, 1f, 1f);
        }
        _heldThroughReload = reloading || stunned ? ready : want && _heldThroughReload;
        Blocking = want;

        // No sabre attacks while guarding or while the hook is out on its cord (the game's own shoot-block list).
        bool holdAttacks = want || HookCord.HandRaised;
        if (holdAttacks && !_shootBlocked && Util.Alive(Refs.Shooter))
        {
            Refs.Shooter.cantShoot(Plugin.Root);
            _blockedShooter = Refs.Shooter;
            _shootBlocked = true;
        }
        else if (!holdAttacks && _shootBlocked) ReleaseShoot();

        Patches.ResetContexts(); // attack contexts never span frames
        try { Parry.Process(); } catch (Exception e) { Util.Warn("parry", e); }
        try { UpdateShowers(); } catch (Exception e) { Util.Warn("showers", e); }
    }

    private static bool _announced;
    private static bool _reloadLogged, _heldThroughReload;
    private static float _nextExplain;

    /// <summary>Block key held but no sabre detected: say what the player is holding (every 5 s at most).</summary>
    private static void ExplainNoSabre()
    {
        if (Time.unscaledTime < _nextExplain) return;
        _nextExplain = Time.unscaledTime + 5f;
        string Name(Component c) => Util.Alive(c) ? c.gameObject.name : "nothing";
        var melee = Refs.Cam.melee;
        string meleeInfo = Util.Alive(melee)
            ? $"{Name(melee)} (active={melee.gameObject.activeInHierarchy}, counts as sabre={IsBlockingWeapon(melee)})"
            : "none";
        Plugin.L.LogInfo($"Block key held, but no sabre in your hands. Holding: {Name(Refs.Shooter.currentlyHeld)}, melee weapon: {meleeInfo}.");
    }

    /// <summary>Before saves/loads: lower the guard and undo everything.</summary>
    public static void Suspend()
    {
        Blocking = false;
        try { HookCord.Reset("saving or loading"); } catch (Exception e) { Util.Warn("hook-cord", e); }
        try { Special.Stop("saving or loading"); } catch (Exception e) { Util.Warn("special", e); }
        NpcMelee.Reset();
        Stunned.Reset();
        ReleaseShoot();
        RestorePose();
        Carry.Reset();
        Combo.Reset();
        Combo.RestoreSpeed();
        Plunge.Reset();
        Attack.Reset();
        Swing.Reset();
        Trail.Clear();
        Parry.Clear();
        Dual.Suspend();
        Iai.Reset();
    }

    private static void ReleaseShoot()
    {
        try { if (Util.Alive(_blockedShooter)) _blockedShooter.allowShoot(Plugin.Root); }
        finally
        {
            _blockedShooter = null;
            _shootBlocked = false;
        }
    }

    private static bool KeyHeld()
    {
        if (Input.GetKey(Plugin.BlockKey.Value)) return true;
        var alt = Plugin.BlockKeyAlt.Value;
        return alt != KeyCode.None && Input.GetKey(alt);
    }

    private static bool InventoryOpen()
    {
        var inv = Refs.Inventory;
        return Util.Alive(inv) && inv.invOn;
    }

    private static int _drawnFrame = -1;
    private static meleeWeapon _drawn;

    /// <summary>
    /// The sabre, if it's in the player's hands: active on the weapon slot. That includes the game's weapon-switch
    /// animation bringing it up; CameraPivot.melee only points at it once that animation has finished
    /// (CameraPivot.Update assigns it when WeaponSwitchPercent reaches 1). Worked out once per frame.
    /// </summary>
    public static meleeWeapon DrawnSabre()
    {
        if (Time.frameCount == _drawnFrame && (_drawn is null || Util.Alive(_drawn))) return _drawn;
        _drawnFrame = Time.frameCount;
        _drawn = FindDrawnSabre();
        return _drawn;
    }

    /// <summary>
    /// Forget this frame's answer of DrawnSabre (1.24.6): the game has just put a weapon into her hand or taken one
    /// out (WeaponPickup.pickUpWeapon / unattach), possibly after this frame's camera update already asked.
    /// </summary>
    public static void ForgetDrawn() => _drawnFrame = -1;

    private static meleeWeapon FindDrawnSabre()
    {
        var cam = Refs.Cam;
        if (!Util.Alive(cam)) return null;
        var slot = cam.WeaponSlot; // in her hands = on the weapon slot (a thrown, dropped or put-away sabre isn't)
        if (!Util.Alive(slot)) return null;

        meleeWeapon sabre = null;
        var melee = cam.melee;
        if (Util.Alive(melee) && melee.gameObject.activeInHierarchy && Util.IsUnder(melee.transform, slot) && IsBlockingWeapon(melee))
            sabre = melee;
        else
        {
            foreach (var m in slot.GetComponentsInChildren<meleeWeapon>()) // active only: still being switched in
                if (Util.Alive(m) && IsBlockingWeapon(m)) { sabre = m; break; }
        }
        if (sabre is null) return null;

        // Another weapon in her hands as well (mid-switch): only the one the game says is held counts.
        var shooter = Refs.Shooter;
        var held = Util.Alive(shooter) ? shooter.currentlyHeld : null;
        var t = sabre.transform;
        if (Util.Alive(held) && held.gameObject.activeInHierarchy && Util.IsUnder(held, slot)
            && !Util.IsUnder(t, held) && !Util.IsUnder(held, t)) return null;
        return sabre;
    }

    /// <summary>The drawn sabre, once the game's weapon switch has finished (the guard pose works through CameraPivot.melee).</summary>
    public static meleeWeapon ReadySabre()
    {
        var sabre = DrawnSabre();
        if (sabre is null || IsKnife(sabre)) return null; // a knife has no guard and no left-hand pistol
        var melee = Refs.Cam.melee;
        return Util.Alive(melee) && melee.Pointer == sabre.Pointer ? sabre : null;
    }

    /// <summary>The weapon's item name (lower case), as used for matching and for remembering its grip.</summary>
    public static string WeaponName(meleeWeapon melee)
    {
        IsBlockingWeapon(melee);
        return NameCache.TryGetValue(melee.Pointer, out var name) ? name : melee.gameObject.name.ToLowerInvariant();
    }

    /// <summary>The sabre, a two-handed sword or a knife (each with its own moves).</summary>
    private static bool IsBlockingWeapon(meleeWeapon melee)
    {
        string name = CachedName(melee);
        return Matches(name, Plugin.WeaponNames.Value) || Matches(name, Plugin.TwoHandedWeapons.Value) || IsKnife(melee);
    }

    /// <summary>
    /// A knife (Plugin.KnifeWeapons: the Bayonet): its own slashes and a right-click heavy stab; no guard, no carry,
    /// no left-hand pistol, its own damage. Only an item counts (a gun's built-in bayonet, the SKS's, has no item).
    /// </summary>
    public static bool IsKnife(meleeWeapon melee)
    {
        if (!Util.Alive(melee) || !Util.Alive(melee.GetComponent<ItemInfo>())) return false;
        return Matches(CachedName(melee), Plugin.KnifeWeapons.Value);
    }

    /// <summary>The Bayonet, the game's own knife (the item; a gun's built-in one, the SKS's, has none).</summary>
    public static bool IsBayonet(meleeWeapon melee) =>
        Util.Alive(melee) && Util.Alive(melee.GetComponent<ItemInfo>()) && Matches(CachedName(melee), "bayonet");

    /// <summary>The Bayonet, if that's what she has in her hand.</summary>
    public static meleeWeapon BayonetInHand()
    {
        var s = Refs.Shooter;
        var gun = Util.Alive(s) ? s.AttachedGun : null; // (to the game a melee weapon is a gun as well)
        var melee = Util.Alive(gun) ? gun.melee : null;
        return IsBayonet(melee) ? melee : null;
    }

    /// <summary>A knife is in her hands.</summary>
    public static bool KnifeDrawn => IsKnife(DrawnSabre());

    /// <summary>
    /// A hook (Plugin.HookWeapons: Melee Overhaul's own Hook, Items.Hook): held and carried like the sabre, with the left-hand
    /// pistol, but no guard (no block, deflecting or parry) and its own diagonal slashes.
    /// </summary>
    public static bool IsHook(meleeWeapon melee) => Util.Alive(melee) && Matches(CachedName(melee), Plugin.HookWeapons.Value);

    /// <summary>A hook is in her hands.</summary>
    public static bool HookDrawn => IsHook(DrawnSabre());

    /// <summary>A drawn two-handed sword ([General] TwoHandedWeapons) is in her hands.</summary>
    public static bool TwoHandedDrawn => IsSlashOnly(DrawnSabre());

    /// <summary>The share of a blade's damage her ordinary block lets through with what she holds.</summary>
    public static float BladeLets => (TwoHandedDrawn ? Plugin.BladeBlockLetsStalingrad : Plugin.BladeBlockLets).Value;

    private static readonly Dictionary<IntPtr, bool> KatanaCache = new();

    /// <summary>
    /// Melee Overhaul's Katana (Items.Katana, 1.4.0): the sabre's guard and parry, but held in both hands, with its own
    /// cuts and no left-hand pistol, and kept in its sheath until she attacks or blocks (Iai).
    /// </summary>
    public static bool IsKatana(meleeWeapon melee)
    {
        if (!Util.Alive(melee)) return false;
        if (!KatanaCache.TryGetValue(melee.Pointer, out bool yes))
        {
            yes = Items.Katana.Is(melee.GetComponent<ItemInfo>());
            KatanaCache[melee.Pointer] = yes;
        }
        return yes;
    }

    /// <summary>The Katana is in her hands (as the game has it: drawn, or still in its sheath, Iai.Sheathed).</summary>
    public static bool KatanaInHand => IsKatana(DrawnSabre());

    /// <summary>A sword held in both hands: a two-handed sword, or the Katana.</summary>
    public static bool BothHandsDrawn => TwoHandedDrawn || KatanaInHand;

    /// <summary>The sabre itself (1.26.0): a sword the mod poses that isn't the Katana, a knife, a hook or a two-handed sword.</summary>
    public static bool IsSabre(meleeWeapon melee) =>
        Util.Alive(melee) && !IsKatana(melee) && !IsKnife(melee) && !IsHook(melee) && !IsSlashOnly(melee);

    /// <summary>The game's sabre itself, by its name (1.36.1: not just any other melee weapon, like the bayonet knife).</summary>
    public static bool IsRealSabre(meleeWeapon melee) => IsSabre(melee) && Matches(CachedName(melee), "sabre,saber");

    /// <summary>The sabre is in her hands (the Sabre editor's).</summary>
    public static bool SabreInHand => IsSabre(DrawnSabre());

    /// <summary>The block key is held.</summary>
    internal static bool KeyDown => KeyHeld();

    /// <summary>One of the [General] TwoHandedWeapons: two-handed slashes, but no guard, parry, carry, left-hand pistol or [Combo] Damage.</summary>
    public static bool IsSlashOnly(meleeWeapon melee)
    {
        if (!Util.Alive(melee)) return false;
        string name = CachedName(melee);
        return !Matches(name, Plugin.WeaponNames.Value) && Matches(name, Plugin.TwoHandedWeapons.Value);
    }

    private static string CachedName(meleeWeapon melee)
    {
        if (!NameCache.TryGetValue(melee.Pointer, out var name))
        {
            var ii = melee.GetComponent<ItemInfo>();
            name = (Util.Alive(ii) && !string.IsNullOrWhiteSpace(ii.ItemName) ? ii.ItemName : melee.gameObject.name).ToLowerInvariant();
            NameCache[melee.Pointer] = name;
        }
        return name;
    }

    private static bool Matches(string name, string list)
    {
        if (string.IsNullOrEmpty(list)) return false;
        foreach (var part in list.Split(','))
        {
            var p = part.Trim().ToLowerInvariant();
            if (p.Length > 0 && name.Contains(p)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ guard pose

    /// <summary>Called right before CameraPivot.Update positions the held melee weapon.</summary>
    public static void ApplyPose(CameraPivot cp)
    {
        var melee = cp.melee;
        if (Util.Alive(_posed) && (!Util.Alive(melee) || melee.Pointer != _posed.Pointer)) RestorePose();
        if (!Util.Alive(melee)) return;

        float dt = Time.unscaledDeltaTime;
        float target = Blocking ? 1f : 0f; // (the hook's cord poses her arm through Combo.HookArm, not the guard)
        _blend = Mathf.MoveTowards(_blend, target, dt / Mathf.Max(0.01f, Plugin.RaiseTime.Value));
        float decay = Mathf.Exp(-dt * 16f);
        _kickPos *= decay;
        _kickEuler *= decay;
        bool kicking = _kickEuler.sqrMagnitude > 0.01f || _kickPos.sqrMagnitude > 1e-7f;

        // The game's own pose values: kept from when we started changing them, otherwise read fresh.
        var orig = Util.Alive(_posed) ? _orig : Combo.Read(melee);
        bool flicking = Parry.Flick(out var flickPos, out var flickEuler);
        bool guard = _blend > 0f || kicking || flicking;
        // The Katana has a guard pose of its own (Combo.KatanaGuard, shown by the combo): only the block key itself
        // holds the combo back (let go, it carries on from the guard at once), and the guard offsets below aren't used.
        if (Combo.OwnGuard(melee)) guard = false;
        bool combo = Combo.Drive(cp, melee, orig, !guard && !Blocking, out var comboPos, out var comboEuler);
        // The Katana just put in its sheath: its hidden sword stays there while her arm lets go of the hilt (Iai).
        if (!combo && !guard && Combo.Settle(orig, out comboPos, out comboEuler)) combo = true;

        bool held = StalHeld(melee); // (1.40.0: the Stalingrad's stance poses it at rest too)
        if (!combo && !guard)
        {
            if (Util.Alive(_posed) && !held) RestorePose();
            // Nothing posing it: remember where the slot rests (the combo mirrors around her centre line). (Held in its
            // stance: where the game's hold would have it, the stance's place added back.)
            _idleFor = Combo.Active ? 0f : _idleFor + dt;
            var slot = cp.WeaponSlot;
            if (_idleFor > 0.5f && Util.Alive(slot) && DrawnSabre() is { } drawn && drawn.Pointer == melee.Pointer)
                Combo.ObserveRest(slot.localPosition + (held && Util.Alive(_posed) ? StalHoldPlace : Vector3.zero));
            if (!held) return;
        }
        else _idleFor = 0f;
        if (!Util.Alive(_posed))
        {
            _posed = melee;
            _orig = orig;
        }

        if (combo)
        {
            // All three pose fields on the hit's pose: every lerp in CameraPivot.Update lands on it.
            Combo.Write(melee, new Combo.Poses
            {
                Pos = comboPos, Euler = comboEuler,
                StartPos = comboPos, StartEuler = comboEuler,
                EndPos = comboPos, EndEuler = comboEuler,
            });
            return;
        }

        float e = Mathf.SmoothStep(0f, 1f, _blend);
        bool sabre = IsSabre(melee);
        bool stal = !sabre && IsSlashOnly(melee);
        var offPos = sabre ? GuardPlace : stal ? StalGuardPlace : GuardPlaceDefault;
        var offRot = sabre ? GuardTurn : stal ? StalGuardTurn : GuardTurnDefault;
        var p = _orig;
        var holdPos = stal ? StalHoldPlace : Vector3.zero; // (1.40.0: the guard eases out of the stance)
        var holdRot = stal ? StalHoldTurn : Vector3.zero;
        p.Pos = _orig.Pos + Vector3.Lerp(holdPos, offPos, e) + _kickPos + flickPos;
        p.Euler = _orig.Euler + Vector3.Lerp(holdRot, offRot, e) + _kickEuler + flickEuler;
        Combo.Write(melee, p);
        if (sabre) Combo.IntoGuard(cp.WeaponSlot, e); // (1.5.8)
    }

    /// <summary>True while the game's own rest pose is untouched (no guard or recoil applied).</summary>
    public static bool PoseIsVanilla => _posed is null;

    /// <summary>The knock of a blocked hit, in pose space (the Katana's own guard puts it on: Combo.KatanaGuard).</summary>
    public static bool Kick(out Vector3 pos, out Vector3 euler)
    {
        pos = _kickPos;
        euler = _kickEuler;
        return _kickEuler.sqrMagnitude > 0.01f || _kickPos.sqrMagnitude > 1e-7f;
    }

    private static void RestorePose()
    {
        if (Util.Alive(_posed)) Combo.Write(_posed, _orig);
        _posed = null;
        _blend = 0f;
        _kickPos = Vector3.zero;
        _kickEuler = Vector3.zero;
    }

    // ------------------------------------------------------------------ deflection

    /// <summary>
    /// True if a bullet travelling in <paramref name="travelDir"/> is blocked. Effects play once per shot
    /// (one bullet can damage several hit boxes): <paramref name="handled"/> tracks that. A bullet blocked within the
    /// parry window after pressing block is a perfect parry; in full auto only the first of a burst (Parry.FirstOfBurst).
    /// </summary>
    public static bool TryDeflect(Vector3 travelDir, ref bool handled, Shoot gun, float range)
    {
        if (!Blocking) return false;
        if (travelDir.sqrMagnitude < 1e-6f) return false;

        var cam = Camera.main;
        var view = Util.Alive(cam) ? cam.transform : Refs.Movement.transform;
        var toAttacker = -travelDir.normalized;
        if (Vector3.Angle(toAttacker, view.forward) > Plugin.BlockAngle.Value) return false;

        if (!handled)
        {
            if (!PayForBlock(gun)) return false; // out of energy: the bullet goes through
            handled = true;
            // Where the attack meets the blade: on the sabre's blade itself (else a little in front of the camera,
            // along the incoming path).
            var point = view.position + toAttacker * 0.55f - view.up * 0.05f;
            if (BladeContact(toAttacker, out var onBlade)) point = onBlade;
            bool first = gun is not null && Parry.FirstOfBurst(gun, _blockStart);
            bool parry = first && !TwoHandedDrawn // no parry with a two-handed sword
                         && InParryWindow(Time.unscaledTime);
            bool swing = parry && !Parry.FullAuto(gun); // the parry's swing is for single shots only
            try { Feedback(toAttacker, point, parry, swing, true); }
            catch (Exception e) { Util.Warn("feedback", e); }
            if (parry) Parry.Add(gun, range, point, swing);
            else if (gun is not null) Parry.AddRicochet(gun, range, point, toAttacker); // an ordinary block: it glances off
        }
        return true;
    }

    /// <summary>Block was pressed just before <paramref name="now"/>. (The Katana's window is the sabre's since 1.24.8.)</summary>
    private static bool InParryWindow(float now) =>
        Plugin.ParryEnabled.Value && now - _blockStart <= (KatanaInHand ? Plugin.KatanaParryWindow.Value : Plugin.ParryWindow.Value);

    /// <summary>
    /// (1.5.8, the user's wish, 2026-12-26) A blade swung by someone at <paramref name="from"/> meets her guard: true if it's
    /// up and he is in front of her. Pressed just before, it's a <paramref name="perfect"/> block, with the parry's swing (never
    /// with the Sword of Stalingrad: it has no perfect block at all, the user's rule, 2026-12-31). Asked once for each blow. It costs no energy, as ever.
    /// <paramref name="parries"/> false: a blow that can't be parried, the perfect block is a usual one.
    /// </summary>
    public static bool MeetBlade(Vector3 from, out bool perfect, bool parries = true)
    {
        perfect = false;
        if (!Blocking || !Plugin.BlockMelee.Value) return false;
        var cam = Camera.main;
        var view = Util.Alive(cam) ? cam.transform : Refs.Movement.transform;
        var toHim = from - view.position;
        toHim.y = 0f; // where he stands, not how tall he is
        if (toHim.sqrMagnitude < 0.01f) toHim = view.forward;
        toHim.Normalize();
        if (Vector3.Angle(toHim, view.forward) > Plugin.BlockAngle.Value) return false;

        perfect = parries && !TwoHandedDrawn && InParryWindow(_now);
        var point = view.position + toHim * 0.55f - view.up * 0.05f;
        if (BladeContact(toHim, out var onBlade)) point = onBlade;
        try { Feedback(toHim, point, perfect, perfect, false); }
        catch (Exception e) { Util.Warn("feedback", e); }
        if (perfect) Parry.Swing(_now);
        return true;
    }

    private static IntPtr _paidGun;
    private static int _paidFrame = -1;
    private static bool _paid, _payLogged, _payLoggedTwoHanded;

    /// <summary>
    /// [General] BlockUsesEnergy, BlockEnergy...: a blocked bullet costs part of her energy. False when she hasn't enough left. A shot is
    /// paid once, however many pellets it has (they all come from one gun in one frame).
    /// </summary>
    private static bool PayForBlock(Shoot gun)
    {
        if (!Plugin.BlockUsesEnergy.Value) return true;
        bool twoHanded = TwoHandedDrawn;
        float percent = (twoHanded ? Plugin.BlockEnergyTwoHanded : Plugin.BlockEnergy).Value;
        var id = gun is null ? IntPtr.Zero : gun.Pointer;
        if (_paidFrame == Time.frameCount && _paidGun == id) return _paid;
        _paidFrame = Time.frameCount;
        _paidGun = id;
        var augs = Refs.Augs;
        if (!Util.Alive(augs)) return _paid = true;
        float cost = augs.MaxEnergyAmount * percent / 100f;
        _paid = augs.EnergyAmount >= cost;
        if (_paid) augs.EnergyAmount -= cost;
        if (twoHanded ? !_payLoggedTwoHanded : !_payLogged)
        {
            if (twoHanded) _payLoggedTwoHanded = true; else _payLogged = true;
            Plugin.L.LogInfo($"Block energy ({(twoHanded ? "Stalingrad" : "Sabre/Katana")}): a bullet costs {cost:0.##} ({percent:0.#}% of {augs.MaxEnergyAmount:0.#}), she has {augs.EnergyAmount:0.#} left" +
                             (_paid ? "." : ": not enough, it goes through."));
        }
        return _paid;
    }

    /// <summary>
    /// A point on the drawn blade, two thirds of the way from her hand to the tip, just on the side the attack comes
    /// from, where the sparks start. In first person the game may draw the sabre with its first-person materials
    /// (FirstPersonView shader: seen through a narrower field of view, so magnified about the screen centre), so the
    /// point is moved to where the blade is seen: the same distance from the camera, along the line of sight that
    /// passes through the blade as drawn.
    /// </summary>
    private static bool BladeContact(Vector3 toAttacker, out Vector3 point)
    {
        point = default;
        var sabre = DrawnSabre();
        var hand = Carry.RightHand;
        if (sabre is null || hand is null) return false;
        var grip = hand.position;
        if (!Carry.BladeAxis(sabre, grip, out _, out var tip)) return false;
        point = Vector3.Lerp(grip, tip, 0.65f) + toAttacker * 0.03f;

        var cp = Refs.Cam;
        if (!Util.Alive(cp) || !cp.isInFirstPerson) return true;
        var info = sabre.GetComponent<ItemInfo>();
        bool fpv = Util.Alive(info) && info.isFirstPersonTex;
        var cam = Util.Alive(cp.AttachedCam) ? cp.AttachedCam : Camera.main;
        float fpvFov = 0f;
        if (fpv && Util.Alive(cam))
        {
            try { fpvFov = Shader.GetGlobalFloat("_FPV_FieldOfView"); } catch { fpvFov = 0f; }
            if (fpvFov > 1f && fpvFov < 179f && Math.Abs(fpvFov - cam.fieldOfView) > 0.1f)
            {
                var t = cam.transform;
                var v = t.InverseTransformPoint(point);
                if (v.z > 0.01f)
                {
                    float k = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(fpvFov * 0.5f * Mathf.Deg2Rad);
                    var seen = new Vector3(v.x / v.z * k, v.y / v.z * k, 1f).normalized * v.magnitude;
                    point = t.TransformPoint(seen);
                }
            }
        }
        if (!_contactLogged)
        {
            _contactLogged = true;
            Plugin.L.LogInfo(fpv
                ? $"Block sparks in first person: the sabre is drawn with first-person materials (its field of view {fpvFov:0.#}, the camera's {(Util.Alive(cam) ? cam.fieldOfView : 0f):0.#}); sparks moved to where it's seen."
                : "Block sparks in first person: the sabre is drawn with normal materials; sparks on the blade as it is.");
        }
        return true;
    }

    private static bool _contactLogged;

    private static float _blockStart = -10f; // when the block key went down (the parry window starts there)

    private static void Feedback(Vector3 toAttacker, Vector3 point, bool parry, bool swing, bool bullet)
    {
        float r = Plugin.Recoil.Value;
        if (r > 0f && !swing) // a parry snaps the sabre out instead (Parry.Flick)
        {
            _kickEuler += new Vector3(UnityEngine.Random.Range(-6f, 6f), UnityEngine.Random.Range(-4f, 4f), UnityEngine.Random.Range(-10f, 10f)) * r;
            _kickPos += new Vector3(0f, 0.01f, -0.035f) * r;
        }
        Clang(toAttacker, point, parry, bullet);
    }

    /// <summary>Sparks and the clang where blades (or a bullet and a blade) meet; <paramref name="parry"/>: brighter and louder.
    /// Far away from her: with less than 1 <paramref name="loud"/>; <paramref name="like"/>: whose loudness setting counts without a sword in her hand.</summary>
    internal static void Clang(Vector3 toAttacker, Vector3 point, bool parry, bool bullet = false, float loud = 1f, AudioSource like = null)
    {
        var sabre = DrawnSabre();
        AudioClip impact = null;

        if (Plugin.Sparks.Value)
        {
            var rot = Quaternion.LookRotation(toAttacker);
            int bursts = Mathf.Clamp(Plugin.SparkBursts.Value * (parry ? 2 : 1), 1, 8);
            for (int i = 0; i < bursts; i++)
            {
                // First burst exactly on the contact point, the others scattered a few cm around it.
                var jitter = i == 0 ? Vector3.zero : UnityEngine.Random.insideUnitSphere * 0.06f;
                var spread = i == 0 ? Quaternion.identity : Quaternion.Euler(UnityEngine.Random.Range(-25f, 25f), UnityEngine.Random.Range(-25f, 25f), 0f);
                var fx = SpawnMetalImpact(point + jitter, rot * spread);
                if (i == 0 && Util.Alive(fx)) impact = TakeSound(fx);
            }
            if (Plugin.SparkShower.Value || parry) SpawnSparkShower(point, rot);
        }

        // A parry rings brighter and louder.
        if (Plugin.Ding.Value) PlayDeflectSounds(sabre, impact, parry ? 1.25f : 1f, (parry ? 1.3f : 1f) * loud, bullet, like);
    }

    // ------------------------------------------------------------------ deflection sounds

    private const int MaxLayers = 4;
    private static readonly AudioSource[] ClangVoices = new AudioSource[MaxLayers];
    private static readonly AudioSource[] ImpactVoices = new AudioSource[MaxLayers];
    private static readonly AudioSource[] ClashVoices = new AudioSource[MaxLayers];
    private static readonly AudioSource[] RicochetVoices = new AudioSource[MaxLayers];
    private static readonly AudioSource[] RaiseVoices = new AudioSource[1];
    private static bool _soundReported;

    /// <summary>
    /// The sabre's metal "ding" (swordDing) plus the game's bullet-on-metal impact sound (tankDing), played on our own
    /// non-positional audio sources in the sabre's mixer group ('Effects', so the game's effects volume applies).
    /// An audio source can't go above volume 1, and the clang lands right on top of the enemy's gunshot, so
    /// DingVolume above 1 plays the clip on several sources at once: started in the same frame they play in step
    /// and add up (2 layers = +6 dB, 3 = +9.5 dB, 4 = +12 dB).
    /// </summary>
    private static void PlayDeflectSounds(meleeWeapon sabre, AudioClip impact, float pitch, float boost, bool bullet, AudioSource like)
    {
        var sabreAudio = Util.Alive(sabre) ? sabre.Audio : like;
        var clang = Util.Alive(sabre) && Util.Alive(sabre.dingSound) ? sabre.dingSound : null;
        float volume = Mathf.Clamp(Plugin.DingVolume.Value * boost, 0f, MaxLayers);
        // Blade on blade: the user's own clash sounds. The game's clang rings along only with a perfect block.
        var clash = bullet ? null : ClashSounds.Next();
        if (clash is not null)
        {
            PlayLayered(ClashVoices, "Clash", sabreAudio, clash, volume, UnityEngine.Random.Range(0.95f, 1.05f));
            if (boost > 1f && clang is not null) PlayLayered(ClangVoices, "Clang", sabreAudio, clang, volume, pitch);
            return;
        }
        if (clang is null && (impact is null || bullet)) clang = MetalClank();
        if (clang is not null) PlayLayered(ClangVoices, "Clang", sabreAudio, clang, volume, pitch);
        if (impact is not null) PlayLayered(ImpactVoices, "Impact", sabreAudio, impact, volume * 0.7f, pitch);
        // A blocked bullet also whines off the blade (ricochet.wav), a little higher or lower each time.
        var ricochet = bullet ? Ricochet.Clip : null;
        if (ricochet is not null) PlayLayered(RicochetVoices, "Ricochet", sabreAudio, ricochet, volume, pitch * UnityEngine.Random.Range(0.92f, 1.08f));

        if (_soundReported) return;
        _soundReported = true;
        Plugin.L.LogInfo($"Deflection sound: clang {ClipName(clang)}, impact {ClipName(impact)}, ricochet {ClipName(ricochet)}, volume {volume:F2}, " +
                         $"mixer '{MixerName(sabreAudio)}'. Game's own source: {Describe3D(sabreAudio)}");
    }

    private static bool BlocksWithOwnSound(meleeWeapon melee) => IsKatana(melee) || IsSabre(melee) || IsSlashOnly(melee);

    /// <summary>Plays a clip at <paramref name="volume"/> (may be above 1) on as many layered sources as that needs.</summary>
    internal static void PlayLayered(AudioSource[] voices, string name, AudioSource like, AudioClip clip, float volume, float pitch)
    {
        if (volume <= 0f) return;
        int layers = Math.Clamp((int)Math.Ceiling(volume - 0.001f), 1, voices.Length);
        float each = volume / layers;
        for (int i = 0; i < layers; i++)
        {
            var voice = Voice(ref voices[i], $"{name}{i + 1}", like);
            voice.Stop();
            voice.clip = clip;
            voice.volume = each;
            voice.pitch = pitch;
            voice.Play();
        }
    }

    internal static AudioSource Voice(ref AudioSource voice, string name, AudioSource like)
    {
        if (!Util.Alive(voice))
        {
            var go = new GameObject("MeleeOverhaul." + name);
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            voice = go.AddComponent<AudioSource>();
            voice.spatialBlend = 0f; // heard the same wherever the listener is
        }
        if (Util.Alive(like))
        {
            var group = like.outputAudioMixerGroup;
            if (Util.Alive(group)) voice.outputAudioMixerGroup = group; // the game's volume for its sounds
        }
        return voice;
    }

    /// <summary>
    /// A pooled impact effect's own sound clip. Its 3D source is stopped (the pool re-activates its objects, so it
    /// would only sometimes restart, and inaudibly), and the clip plays on our source instead.
    /// </summary>
    internal static AudioClip TakeSound(GameObject fx)
    {
        foreach (var src in fx.GetComponentsInChildren<AudioSource>(true))
        {
            if (!Util.Alive(src) || !Util.Alive(src.clip)) continue;
            src.Stop();
            return src.clip;
        }
        return null;
    }

    /// <summary>One of the game's metal footstep sounds (fallback when there's no ding or impact sound).</summary>
    private static AudioClip MetalClank()
    {
        var fc = Refs.Surfaces;
        if (!Util.Alive(fc) || _metalIndex < 0) return null;
        var mats = fc.FootstepMaterials;
        if (mats == null || _metalIndex >= mats.Count) return null;
        var clips = mats[_metalIndex].footstepSounds;
        if (clips == null || clips.Length == 0) return null;
        var clip = clips[UnityEngine.Random.Range(0, clips.Length)];
        return Util.Alive(clip) ? clip : null;
    }

    private static string ClipName(AudioClip c) => c is null ? "none" : $"'{c.name}'";

    private static string MixerName(AudioSource s)
    {
        var g = Util.Alive(s) ? s.outputAudioMixerGroup : null;
        return Util.Alive(g) ? g.name : "none";
    }

    /// <summary>Diagnostics: where the listener is and how far the sabre's own 3D sound reaches.</summary>
    private static string Describe3D(AudioSource s)
    {
        try
        {
            var listener = UnityEngine.Object.FindObjectOfType<AudioListener>();
            string l = Util.Alive(listener) ? $"listener on '{listener.gameObject.name}'" : "no audio listener found";
            if (!Util.Alive(s)) return l + ".";
            float d = Util.Alive(listener) ? (listener.transform.position - s.transform.position).magnitude : -1f;
            return $"{l} {d:F1} m away; 3D {s.spatialBlend:F2}, range {s.minDistance:F1}-{s.maxDistance:F1} m, volume {s.volume:F2}.";
        }
        catch (Exception e) { return $"(no 3D info: {e.Message})"; }
    }

    // ------------------------------------------------------------------ hacksaw spark shower

    private static GameObject _showerPrefab;
    private static bool _showerSearched;
    private static readonly List<(GameObject go, float stopAt)> Showers = new();

    /// <summary>A brief burst from the hacksaw's spark effect, stopped quickly so it doesn't keep spraying.</summary>
    private static void SpawnSparkShower(Vector3 pos, Quaternion rot)
    {
        if (!Util.Alive(_showerPrefab))
        {
            if (_showerSearched) return;
            _showerSearched = true;
            foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Hacksaw>()))
            {
                var saw = obj?.TryCast<Hacksaw>();
                if (Util.Alive(saw) && Util.Alive(saw.sparksPrefab)) { _showerPrefab = saw.sparksPrefab; break; }
            }
            Plugin.L.LogInfo(Util.Alive(_showerPrefab)
                ? $"Spark shower uses the hacksaw effect '{_showerPrefab.name}'."
                : "No hacksaw spark effect loaded; deflections use the metal impacts only.");
            if (!Util.Alive(_showerPrefab)) return;
        }

        var pool = EffectPool.Instance;
        if (!Util.Alive(pool)) return;
        var manager = pool.getEffectPoolManager(_showerPrefab);
        if (!Util.Alive(manager)) return;
        var go = manager.next(pos, rot);
        if (Util.Alive(go)) Showers.Add((go, Time.unscaledTime + 0.15f));
    }

    /// <summary>Stops spark showers after their short burst (called every frame).</summary>
    public static void UpdateShowers()
    {
        for (int i = Showers.Count - 1; i >= 0; i--)
        {
            var (go, stopAt) = Showers[i];
            if (Util.Alive(go) && Time.unscaledTime < stopAt) continue;
            Showers.RemoveAt(i);
            if (!Util.Alive(go)) continue;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                if (Util.Alive(ps)) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting); // sparks already flying finish naturally
        }
    }

    /// <summary>The game's own bullet-on-metal impact effect (pooled), from FootstepController's surface list.</summary>
    private static GameObject SpawnMetalImpact(Vector3 pos, Quaternion rot)
    {
        var fc = Refs.Surfaces;
        if (!Util.Alive(fc)) return null;
        if (_surfacesPtr != fc.Pointer)
        {
            _surfacesPtr = fc.Pointer;
            _metalIndex = FindMetalSurface(fc);
        }
        if (_metalIndex < 0) return null;

        var managers = fc.effectManagers;
        if (managers == null || _metalIndex >= managers.Length) return null;
        var hits = managers[_metalIndex]?.hitManagers;
        if (hits == null || hits.Length == 0) return null;
        var pool = hits[UnityEngine.Random.Range(0, hits.Length)];
        return Util.Alive(pool) ? pool.next(pos, rot) : null;
    }

    private static int FindMetalSurface(FootstepController fc)
    {
        var mats = fc.FootstepMaterials;
        if (mats == null) return -1;
        for (int i = 0; i < mats.Count; i++)
        {
            var name = mats[i]?.name;
            if (!string.IsNullOrEmpty(name) && name.ToLowerInvariant().Contains("metal"))
            {
                Plugin.L.LogInfo($"Deflection sparks use the '{name}' impact effect.");
                return i;
            }
        }
        Plugin.L.LogInfo("No metal surface effect found; deflections play without sparks.");
        return -1;
    }
}
