using System;
using System.Text;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Low, relaxed sabre carry: the sword arm hangs and swings exactly like when she's unarmed, and the sabre sits in
/// that hand, tilted forward and down.
///
/// How the game holds weapons: CameraPivot.Update places a weapon slot (Player/UpperPivot/WeaponPivot/WeaponSlot,
/// which turns with the camera) every frame, and IKControl.OnAnimatorIK pulls the right hand onto the grip point
/// on that slot. While the sabre is drawn this mod fades out the "armed" animation layer, so the animation itself
/// has the arms hanging relaxed.
///
/// The carry turns that around:
///  - the right hand's IK weight is faded out (IK hook), so the arm simply plays the relaxed animation;
///  - after the animation (CameraPivot.LateUpdate postfix) the wrist is bent just enough that the blade points
///    forward and down (and clears the floor), and the weapon slot is put where the game's grip would have it
///    relative to that hand. The grip is measured once per weapon and remembered (GripCache), so equipping goes
///    straight into the carry;
///  - before the game's next update the slot gets the game's own pose back, so the game keeps animating its pose
///    underneath as if nothing happened. Attacks and the guard simply fade the hand IK back in.
/// </summary>
internal static class Carry
{
    /// <summary>The player's IK component (set from the IK hook).</summary>
    public static IKControl PlayerIK;

    /// <summary>The game's own right-hand IK weight this frame, before the carry scales it (set from the IK hook).</summary>
    public static float GameRightIK;

    /// <summary>The game's own left-hand IK weight this frame (set from the IK hook).</summary>
    public static float GameLeftIK;

    /// <summary>How much of the carry is applied, 0..1 (eased).</summary>
    public static float Amount => _weight <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, _weight);

    private const float EquipWindow = 0.3f;    // just equipped: straight into the carry, no blend
    internal const float OutOfGuard = 0.42f;   // seconds: the block key let go, her arm down to her side (1.5.8)
    private const float ViewSettleTime = 0.6f; // third-person only: wait this long after a view switch

    private static float _weight;              // 0 = the game's pose, 1 = the carry
    private static float _drawnFor;            // seconds the sabre has been in her hand
    private static float _fullFor;             // seconds at full carry (for the one-time report)
    private static bool _want, _reported;
    private static string _lastFail;

    // The sabre in her hand and how the game's grip holds it.
    private static meleeWeapon _sabre;

    // (1.26.0) The Sabre's carry, set with the Sabre editor: degrees the blade points down, out to her right, and turns
    // round itself. A hook keeps the mod's own.
    internal static readonly Vector3 BladeTurnDefault = new(35f, 10f, 0f);
    internal static Vector3 BladeTurn = BladeTurnDefault;
    // (1.30.0) And how the Sabre sits in that hand, from the game's grip: moved (metres) and turned about her hand
    // (degrees), in the sword's own frame (Combo.SwordFrame: X across the flat, Y toward the tip, Z toward the edge).
    internal static readonly Vector3 GripPlaceDefault = new(-0.013f, 0.025f, -0.0317f), GripTurnDefault = Vector3.zero; // (1.39.0, the user's)
    internal static Vector3 GripPlace = GripPlaceDefault, GripTurn = GripTurnDefault;
    // (1.41.0) The hook's own, set with the Hook editor's "At rest".
    internal static readonly Vector3 HookBladeTurnDefault = new(-5.5f, 31.5f, 0f), // (1.41.1, the user's)
        HookGripPlaceDefault = new(-0.0045f, 0.0307f, -0.0332f), HookGripTurnDefault = new(-4.75f, 66f, 14.75f);
    internal static Vector3 HookBladeTurn = HookBladeTurnDefault, HookGripPlace = HookGripPlaceDefault, HookGripTurn = HookGripTurnDefault;
    private static Transform _slot;
    private static string _key;
    private static GripCache.Grip _grip;
    private static bool _hasGrip;              // grip known (remembered or measured)
    private static bool _checked;              // measured against the game's grip during this draw

    // Player bones.
    private static IntPtr _animPtr;
    private static Transform _hand, _armR, _armL, _legR, _legL, _footR, _footL, _elbowL, _handL;

    // The game's own slot pose this frame (restored before its next update).
    private static Vector3 _gamePos;
    private static Quaternion _gameRot;
    private static bool _gameValid, _attached;

    // Camera view changes (only matter when the carry is third-person only).
    private static bool _lastFirstPerson, _viewOk;
    private static float _viewChangedAt = -10f;

    // Diagnostics.
    private static float _bend, _down, _gap;

    /// <summary>(1.40.0) Measure her hand on the weapon again (the Stalingrad editor moved it on the hilt).</summary>
    public static void Recheck() => _checked = false;

    public static void Reset()
    {
        _weight = 0f;
        _drawnFor = 0f;
        _fullFor = 0f;
        _want = false;
        _reported = false;
        _sabre = null;
        _slot = null;
        _key = null;
        _hasGrip = false;
        _checked = false;
        _attached = false;
        _gameValid = false;
        Swing.EndOver();
    }

    /// <summary>
    /// CameraPivot.Update prefix: undo last frame's carry placement, so the game's own pose and smoothing carry on
    /// exactly as if the slot had never been moved.
    /// </summary>
    public static void BeforeCameraUpdate()
    {
        if (!_attached) return;
        _attached = false;
        if (!_gameValid || !Util.Alive(_slot)) return;
        _slot.localPosition = _gamePos;
        _slot.localRotation = _gameRot;
    }

    /// <summary>CameraPivot.Update postfix: the game has placed the slot; decide whether to carry.</summary>
    public static void AfterCameraUpdate(CameraPivot cp)
    {
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        var sabre = Refs.Health.dead || Refs.Busy() ? null : Block.DrawnSabre();
        if (sabre == null)
        {
            if (_drawnFor > 0f || _weight > 0f || _sabre is not null) Reset();
            return;
        }
        if (!Holding(sabre)) Take(cp, sabre);
        if (_key == null) LookUpGrip();

        _gamePos = _slot.localPosition; // the pose the game just computed
        _gameRot = _slot.localRotation;
        _gameValid = true;

        float dt = Time.unscaledDeltaTime;
        _drawnFor += dt;

        bool fp = cp.isInFirstPerson;
        if (fp != _lastFirstPerson)
        {
            _lastFirstPerson = fp;
            _viewChangedAt = Time.unscaledTime;
        }
        _viewOk = !Plugin.CarryThirdPersonOnly.Value || (!fp && Time.unscaledTime - _viewChangedAt >= ViewSettleTime);

        bool blocking = Block.Blocking || HookCord.HandRaised; // the hook's cord raises her hand like the guard
        // The Katana: her arm hangs free only while it's in its sheath (its hidden sword in her hand, Iai); drawn, it's
        // held in both hands.
        _want = Plugin.Enabled.Value && Plugin.CarryLow.Value && _viewOk && !Block.IsSlashOnly(sabre) && !Block.IsKnife(sabre)
                && (!Block.IsKatana(sabre) || Iai.Sheathed) && !blocking && !Attacking(cp) && _hasGrip && Bones();

        if (_want && _drawnFor <= EquipWindow)
        {
            _weight = 1f; // just equipped: straight into her relaxed hand, no raised pose first
            Swing.EndOver();
        }
        // (1.5.8) At once, and her arm goes over into it from where it was shown last, a move's end or the guard.
        else if (_want && _weight < 1f && !Combo.Driving && Own(sabre)
                 && Swing.GoOver(Combo.Down > 0f ? Combo.Down : OutOfGuard))
        {
            _weight = 1f;
        }
        else
        {
            float time = _want ? Plugin.CarryBlendTime.Value : blocking ? Plugin.RaiseTime.Value : 0.1f;
            _weight = Mathf.MoveTowards(_weight, _want ? 1f : 0f, dt / Mathf.Max(0.01f, time));
        }
        if (!_hasGrip) _weight = 0f;
        if (Combo.Driving) // an attack starts from where the carry held the sabre (Combo takes it from there)
        {
            _weight = 0f;
            Swing.EndOver();
        }
        Swing.TickOver(dt);
        _fullFor = _weight >= 1f ? _fullFor + dt : 0f;
    }

    /// <summary>
    /// The game resets PlayerShootScript.swingStrength to 0.05 after every swing (not 0); holding an attack
    /// raises it. isSwinging / meleeAttack are set while a swing plays out.
    /// </summary>
    private static bool Attacking(CameraPivot cp)
    {
        if (Combo.LetGo) return false; // (1.5.8: the move is over, whatever is left of the game's own)
        var s = Refs.Shooter;
        if (Util.Alive(s) && (s.isSwinging || s.meleeAttack || s.swingStrength > 0.06f)) return true;
        return cp.swingStrength > 0.08f || Combo.Busy; // between hits she lowers it (the next wind-up starts from there)
    }

    /// <summary>The Sabre and the hook: carried in a hold of their own, her arm going over into it and out of it (Swing.GoOver).</summary>
    private static bool Own(meleeWeapon m) => Block.IsSabre(m) || Block.IsHook(m);

    /// <summary>(1.5.8) Her sword arm hangs (or is on its way down).</summary>
    internal static bool Hangs => _weight >= 1f && Owned;

    /// <summary>(1.5.8) The Sabre or the hook is out.</summary>
    internal static bool Owned => _sabre is not null && Util.Alive(_sabre) && Own(_sabre);

    /// <summary>(1.5.8) Let go of by the combo now, the sabre would go straight into the carry.</summary>
    internal static bool Takes => Owned && _hasGrip && _viewOk
                                  && Plugin.CarryLow.Value && !Block.Blocking && !HookCord.HandRaised && Swing.CanGoOver;

    /// <summary>The blade's direction in the weapon slot's own frame (from the remembered grip).</summary>
    public static bool BladeInSlot(out Vector3 axis)
    {
        axis = Vector3.up;
        if (!_hasGrip) return false;
        axis = Quaternion.Inverse(_grip.SlotRot) * _grip.Blade;
        return axis.sqrMagnitude > 0.5f;
    }

    private static Vector3 _carryPos;
    private static Quaternion _carryRot;
    private static int _carryFrame = -10;

    /// <summary>Where the carry put the slot (in its parent's frame) last frame, if it did.</summary>
    public static bool LastCarry(out Vector3 localPos, out Quaternion localRot)
    {
        localPos = _carryPos;
        localRot = _carryRot;
        return Time.frameCount - _carryFrame <= 1;
    }

    /// <summary>The remembered grip: the weapon slot's position and rotation relative to the hand bone.</summary>
    public static bool Grip(out Vector3 slotPos, out Quaternion slotRot)
    {
        slotPos = _grip.SlotPos;
        slotRot = _grip.SlotRot;
        return _hasGrip;
    }

    /// <summary>The blade's tip in the weapon slot's own frame (from the remembered grip).</summary>
    public static bool TipInSlot(out Vector3 tip)
    {
        tip = Vector3.zero;
        if (!_hasGrip) return false;
        tip = Quaternion.Inverse(_grip.SlotRot) * (_grip.Tip - _grip.SlotPos);
        return true;
    }

    /// <summary>Where the hand bone holds the sabre, in the weapon slot's own frame (from the remembered grip).</summary>
    public static bool GripInSlot(out Vector3 hand)
    {
        hand = Vector3.zero;
        if (!_hasGrip) return false;
        hand = Quaternion.Inverse(_grip.SlotRot) * -_grip.SlotPos;
        return true;
    }

    /// <summary>
    /// CameraPivot.LateUpdate prefix: the animation and IK have run and the camera hasn't moved yet, so when the
    /// game's IK has her hand on the grip, the hand and the slot sit exactly as the game's grip holds them.
    /// Measure that once per draw (first time ever: before the carry can start; afterwards: to re-check).
    /// </summary>
    public static void BeforeCameraLateUpdate(CameraPivot cp)
    {
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        if (_checked || _weight > 0f || _sabre is null || !Util.Alive(_sabre) || !Util.Alive(_slot)) return;
        if (GameRightIK < 0.99f || !Bones()) return;
        Measure();
    }

    /// <summary>CameraPivot.LateUpdate postfix: bend the wrist, put the sabre in the hand, close the fingers.</summary>
    public static void AfterCameraLateUpdate(CameraPivot cp)
    {
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        bool bones = Bones();

        if (_weight > 0f && _hasGrip && bones && _sabre is not null && Util.Alive(_sabre) && Util.Alive(_slot)
            && BodyFrame(out var body))
        {
            float w = Amount;
            var hand = _hand.rotation;

            // Where the blade should point: forward, tilted down and a little outward; less down if the tip
            // would reach the floor.
            bool sab = Block.IsSabre(_sabre), hook = !sab && Block.IsHook(_sabre); // (the hook's own, 1.41.0)
            var bt = sab ? BladeTurn : hook ? HookBladeTurn : BladeTurnDefault;
            float down = bt.x;
            float reach = _grip.Tip.magnitude;
            if (reach > 0.1f && FloorY(out float floor))
            {
                float room = _hand.position.y - floor - 0.08f;
                down = Math.Min(down, MathF.Asin(Math.Clamp(room / reach, -1f, 1f)) * Mathf.Rad2Deg);
            }
            var target = body * (Quaternion.Euler(0f, bt.y, 0f) * (Quaternion.Euler(down, 0f, 0f) * Vector3.forward));

            // Bend the wrist the shortest way (plus the optional roll), then put the sabre in the hand.
            var bend = Quaternion.AngleAxis(bt.z, target) * Quaternion.FromToRotation(hand * _grip.Blade, target);
            // The Katana in its sheath: the sword in her hand is hidden, so her hand just hangs (no bent wrist).
            if (Iai.Sheathed) bend = Quaternion.identity;
            _hand.rotation = Quaternion.Slerp(Quaternion.identity, bend, w) * hand;
            var r = _hand.rotation;
            var slotPos = _hand.position + r * _grip.SlotPos;
            var slotRot = r * _grip.SlotRot;
            float twist = sab ? Combo.CarryTwist : hook ? Combo.HookCarryTwist : 0f;
            var gPlace = hook ? HookGripPlace : GripPlace;
            var gTurn = hook ? HookGripTurn : GripTurn;
            if (sab || hook)
            {
                // (1.32.0: the blade twist first, round the sword's own length, then the turn in her hand.)
                var own = Quaternion.Euler(gTurn) * Quaternion.AngleAxis(twist, Vector3.up);
                var sf = slotRot * Combo.SwordFrame;
                var turn = sf * Quaternion.Slerp(Quaternion.identity, own, w) * Quaternion.Inverse(sf);
                slotRot = turn * slotRot;
                slotPos = _hand.position + turn * (slotPos - _hand.position) + slotRot * Combo.SwordFrame * (gPlace * w);
            }
            _slot.SetPositionAndRotation(slotPos, slotRot);
            _attached = true;

            _bend = Degrees(bend);
            _down = down;
            if (!_reported && _fullFor > 1f)
            {
                _reported = true;
                Plugin.L.LogInfo($"Low carry active: wrist bent {_bend:F0} deg, blade {_down:F0} deg down.");
                Dump("carrying");
            }
        }
        if (!bones || _sabre is null || !Util.Alive(_sabre) || !Util.Alive(_slot)) return;

        // (1.5.8) What was shown before still in it, on her arm's way over into this hold.
        bool goes = Own(_sabre);
        if (goes && Swing.ArmOver(_slot, FloorY(out float ground) ? ground + 0.08f : float.MinValue)) _attached = true;
        if (_weight > 0f && _attached)
        {
            _carryPos = _slot.localPosition;
            _carryRot = _slot.localRotation;
            _carryFrame = Time.frameCount;
        }
        if (goes) Swing.NoteShown(_slot);
    }

    // ------------------------------------------------------------------ the grip

    private static bool Holding(meleeWeapon sabre) =>
        _sabre is not null && Util.Alive(_sabre) && _sabre.Pointer == sabre.Pointer && Util.Alive(_slot);

    /// <summary>A sabre has just come into her hand.</summary>
    private static void Take(CameraPivot cp, meleeWeapon sabre)
    {
        _sabre = sabre;
        _slot = cp.WeaponSlot; // DrawnSabre made sure the sabre is on it
        _drawnFor = 0f;
        _key = null;
        _hasGrip = false;
        _checked = false;
        _attached = false;
        _gameValid = false;
        LookUpGrip();
    }

    /// <summary>The remembered grip for this weapon and character model, if any.</summary>
    private static void LookUpGrip()
    {
        if (!Bones() || !Util.Alive(PlayerIK.animator)) return;
        _key = $"{Block.WeaponName(_sabre)}|{PlayerIK.animator.gameObject.name}|{_hand.name}";
        if (GripCache.TryGet(_key, out var g))
        {
            _grip = g;
            _hasGrip = true;
        }
    }

    /// <summary>
    /// Reads how the sabre sits in the hand while the game's IK holds it (hand on the grip point, full weight).
    /// </summary>
    private static void Measure()
    {
        var target = Util.Alive(PlayerIK) ? PlayerIK.rightHandObj : null;
        if (!Util.Alive(target)) return;
        _gap = (target.position - _hand.position).magnitude;
        if (_gap > 0.02f) { Fail($"her hand is {_gap * 100f:F0} cm from the sabre's grip (waiting until it's on it)"); return; }
        if (!BladeAxis(_sabre, _hand.position, out var blade, out var tip)) { Fail("couldn't work out which way the blade points"); return; }

        var inv = Quaternion.Inverse(_hand.rotation);
        var g = new GripCache.Grip
        {
            SlotPos = inv * (_slot.position - _hand.position),
            SlotRot = inv * _slot.rotation,
            Blade = inv * blade,
            Tip = inv * (tip - _hand.position),
        };
        bool first = !_hasGrip;
        _grip = g;
        _hasGrip = true;
        _checked = true;
        _lastFail = null;
        if (_key != null) GripCache.Store(_key, g);
        if (first) Dump("measured");
    }

    /// <summary>The longest axis of the sabre's mesh, pointing from the end nearer the hand to the tip.</summary>
    internal static bool BladeAxis(meleeWeapon sabre, Vector3 grip, out Vector3 dir, out Vector3 tip)
    {
        dir = Vector3.zero;
        tip = grip;
        float best = 0f;
        foreach (var mf in sabre.GetComponentsInChildren<MeshFilter>())
        {
            if (!Util.Alive(mf)) continue;
            var mesh = mf.sharedMesh;
            if (!Util.Alive(mesh)) continue;
            var b = mesh.bounds;
            var c = b.center;
            var e = b.extents;
            var axis = e.x >= e.y && e.x >= e.z ? new Vector3(e.x, 0f, 0f)
                : e.y >= e.z ? new Vector3(0f, e.y, 0f) : new Vector3(0f, 0f, e.z);
            var t = mf.transform;
            var p1 = t.TransformPoint(c + axis);
            var p2 = t.TransformPoint(c - axis);
            float len = (p1 - p2).magnitude;
            if (len <= best) continue;
            best = len;
            bool p1Far = (p1 - grip).sqrMagnitude >= (p2 - grip).sqrMagnitude;
            tip = p1Far ? p1 : p2;
            dir = (p1Far ? p1 - p2 : p2 - p1) / len;
        }
        if (best >= 0.2f) return true;

        // No usable mesh: from the hand toward the middle of what's drawn.
        best = 0f;
        foreach (var r in sabre.GetComponentsInChildren<Renderer>())
        {
            if (!Util.Alive(r)) continue;
            var v = r.bounds.center - grip;
            float len = v.magnitude;
            if (len <= best) continue;
            best = len;
            dir = v / len;
            tip = grip + v * 2f;
        }
        return best >= 0.1f;
    }

    // ------------------------------------------------------------------ the body

    /// <summary>Her right hand bone (the sabre hand), or null.</summary>
    internal static Transform RightHand => Bones() && Util.Alive(_hand) ? _hand : null;

    private static bool Bones()
    {
        var ik = PlayerIK;
        if (!Util.Alive(ik)) return false;
        var anim = ik.animator;
        if (!Util.Alive(anim)) return false;
        if (anim.Pointer != _animPtr || !Util.Alive(_hand))
        {
            _animPtr = anim.Pointer;
            _hand = _armR = _armL = _legR = _legL = _footR = _footL = _elbowL = _handL = null;
            if (!anim.isHuman) return false;
            _hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            _armR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _armL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _elbowL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            _legR = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _legL = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _footR = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            _footL = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        }
        return Util.Alive(_hand) && Util.Alive(_armR) && Util.Alive(_armL);
    }

    /// <summary>Her left arm's bones: upper arm (shoulder joint), forearm (elbow joint) and hand (wrist joint).</summary>
    public static bool LeftArmBones(out Transform upper, out Transform lower, out Transform hand)
    {
        upper = lower = hand = null;
        if (!Bones() || !Util.Alive(_elbowL) || !Util.Alive(_handL)) return false;
        upper = _armL;
        lower = _elbowL;
        hand = _handL;
        return true;
    }

    /// <summary>Where the character faces (from shoulders and hips, kept level).</summary>
    internal static bool BodyFrame(out Quaternion body)
    {
        body = Quaternion.identity;
        var right = Flat(_armR.position - _armL.position);
        if (Util.Alive(_legR) && Util.Alive(_legL)) right += Flat(_legR.position - _legL.position);
        float len = right.magnitude;
        if (len < 0.01f) return false;
        right /= len;
        body = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up);
        return true;
    }

    /// <summary>Approximate floor height under her (the foot bones sit at the ankles).</summary>
    private static bool FloorY(out float y)
    {
        y = 0f;
        if (!Util.Alive(_footL) || !Util.Alive(_footR)) return false;
        y = Math.Min(_footL.position.y, _footR.position.y) - 0.07f;
        return true;
    }

    // ------------------------------------------------------------------ helpers and diagnostics

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    private static float Degrees(Quaternion q) => 2f * MathF.Acos(Math.Min(1f, Math.Abs(q.w))) * Mathf.Rad2Deg;

    private static string PathOf(Transform t)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 6 && t is not null; i++, t = t.parent)
            sb.Insert(0, i == 0 ? t.name : t.name + "/");
        if (t is not null) sb.Insert(0, ".../");
        return sb.ToString();
    }

    private static string V(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";

    private static void Fail(string reason)
    {
        if (reason == _lastFail) return;
        _lastFail = reason;
        Plugin.L.LogWarning($"Low carry not ready: {reason}.");
    }

    /// <summary>Writes the pose details to the log (automatically when measured / carrying, and on the debug key).</summary>
    public static void Dump(string why)
    {
        try
        {
            var cp = Refs.Cam;
            var sb = new StringBuilder($"Carry [{why}] amount={Amount:F2} want={_want} drawn={_drawnFor:F1}s relaxed={Patches.Relaxed:F2} gameIK={GameRightIK:F2}");
            if (Util.Alive(cp)) sb.Append($" firstPerson={cp.isInFirstPerson} swing={cp.swingStrength:F3}");
            var s = Refs.Shooter;
            if (Util.Alive(s)) sb.Append($" shooter(swing={s.swingStrength:F3} swinging={s.isSwinging} attack={s.meleeAttack})");

            if (Util.Alive(_slot)) sb.Append($"\n  slot '{PathOf(_slot)}'");
            if (Util.Alive(cp) && Util.Alive(cp.melee)) sb.Append($"\n  sabre '{PathOf(cp.melee.transform)}'");
            sb.Append($"\n  grip '{_key}': known={_hasGrip} checked={_checked} gap={_gap * 100f:F1}cm");
            if (_hasGrip) sb.Append($" slotPos={V(_grip.SlotPos)} blade={V(_grip.Blade)} tipReach={_grip.Tip.magnitude:F2}m");

            if (Bones() && BodyFrame(out var body))
            {
                var inv = Quaternion.Inverse(body);
                var sh = _armR.position;
                sb.Append($"\n  body frame (x right, y up, z forward; from the right shoulder): hand={V(inv * (_hand.position - sh))}");
                if (_hasGrip) sb.Append($" blade={V(inv * (_hand.rotation * _grip.Blade))}");
                if (FloorY(out float floor)) sb.Append($" handAboveFloor={_hand.position.y - floor:F2}m");
                sb.Append($" lastBend={_bend:F0} lastDown={_down:F0}");
            }
            Plugin.L.LogInfo(sb.ToString());
        }
        catch (Exception e) { Util.Warn("dump", e); }
    }
}
