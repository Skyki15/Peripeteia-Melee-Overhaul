using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The body side of the combo (Combo.cs). The game has no sword animations, so her skeleton (the humanoid
/// IKControl.animator) is posed on top of whatever it plays:
///  - after CameraPivot.Update the slot goes straight onto the combo's pose (the game smooths the slot's
///    position, which on a fast strike would leave only the wrist moving);
///  - after CameraPivot.LateUpdate (the animation, the game's hand IK and the camera have all run):
///    1. her whole body turns about the hips (Combo.HipShare of the hit's turn) and her weight shifts (back in the
///       wind-up, forward and down into the cut); her weapons (CameraPivot.UpperPivot) go with her, and in first
///       person the camera a little (CameraMotion); her feet are put back where they were, so her knees bend;
///    2. her chest turns the rest of the way and leans, spread over the spine bones; the neck turns back, so her
///       head keeps facing where she looks;
///    3. her right arm is bent so the hand is on the sabre's grip (two-bone IK from the shoulder); where the grip
///       is out of reach, the sabre goes to the hand instead.
/// Everything is taken back out before the game's next update (PlayerMovement.Update and CameraPivot.Update
/// prefixes), so the game never sees it.
/// </summary>
internal static partial class Swing
{
    private struct Saved
    {
        public Transform T;
        public Vector3 Pos, SetPos;
        public Quaternion Rot, SetRot;
    }

    private static readonly List<Saved> Changed = new();

    private static IntPtr _animPtr;
    private static Transform _hips, _spine, _chest, _upperChest, _neck, _upperArm, _lowerArm, _hand;
    private static Transform _lThigh, _lShin, _lFoot, _rThigh, _rShin, _rFoot;
    private static float _twist, _lean, _lunge, _dip, _side, _viewTurn;
    private static bool _measured;

    public static void Reset()
    {
        _twist = _lean = _lunge = _dip = _side = _viewTurn = 0f;
        Right.T = Left.T = 1f;
        Right.Taken = Left.Taken = false;
        EndOver();
        ResetStab();
    }

    // ------------------------------------------------------------------ restore

    /// <summary>Takes last frame's changes back out (before the game's next update).</summary>
    public static void Restore()
    {
        for (int i = Changed.Count - 1; i >= 0; i--)
        {
            var s = Changed[i];
            if (!Util.Alive(s.T)) continue;
            if ((s.T.localPosition - s.SetPos).sqrMagnitude < 1e-10f) s.T.localPosition = s.Pos;
            if (Same(s.T.localRotation, s.SetRot)) s.T.localRotation = s.Rot;
        }
        Changed.Clear();
    }

    private static void Remember(Transform t)
    {
        foreach (var s in Changed)
            if (s.T.Pointer == t.Pointer) return;
        Changed.Add(new Saved { T = t, Pos = t.localPosition, Rot = t.localRotation });
    }

    /// <summary>Notes how we left everything (only what still looks like that gets restored).</summary>
    private static void Seal()
    {
        for (int i = 0; i < Changed.Count; i++)
        {
            var s = Changed[i];
            if (!Util.Alive(s.T)) continue;
            s.SetPos = s.T.localPosition;
            s.SetRot = s.T.localRotation;
            Changed[i] = s;
        }
    }

    private static bool Same(Quaternion a, Quaternion b) => Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w) > 0.999999f;

    // ------------------------------------------------------------------ CameraPivot.Update postfix

    /// <summary>The combo's pose straight onto the slot, without the game's lag.</summary>
    public static void AfterCameraUpdate(CameraPivot cp)
    {
        if (!Combo.Driving || !Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        var slot = cp.WeaponSlot;
        if (!Util.Alive(slot)) return;
        slot.localPosition = Combo.SlotPos;
        slot.localRotation = Combo.SlotRot;
        // (1.18.2) A pose counted in her body stays where it was put on her, however the camera turned in the update.
        if (Combo.SlotInWorld(out var worldPos, out var worldRot)) slot.SetPositionAndRotation(worldPos, worldRot);
    }

    // ------------------------------------------------------------------ CameraPivot.LateUpdate postfix

    /// <summary>Before the carry: her body into the hit, her arm onto the sabre.</summary>
    public static void AfterCameraLateUpdate(CameraPivot cp)
    {
        HipTurn = Quaternion.identity;
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        var slot = cp.WeaponSlot;
        if (!Util.Alive(slot) || !Bones() || Block.DrawnSabre() is null)
        {
            if (!LetGo(cp, slot)) Reset(); // (1.5.8: the Sabre stuck in a wall mid-stab: she eases back out of the lunge)
            return;
        }
        try
        {
            Place(cp, slot);
            // The knife's rest hold goes on just before the frame is drawn (BeforeRender), after everything else has
            // moved her and the camera; here only if that hook isn't running.
            _turnSlot = slot;
            if (Time.frameCount - _beforeRenderFrame > 5)
            {
                HoldKnife(slot);
                Block.NoteGuardHand(slot, _hand);
            }
        }
        finally { Seal(); }
    }

    /// <summary>How far her whole body was turned about the hips this frame (the sheath at her hip turns with it).</summary>
    public static Quaternion HipTurn { get; private set; } = Quaternion.identity;

    private static Transform _turnSlot;
    private static int _beforeRenderFrame = -100;
    private static bool _beforeRenderLogged;

    /// <summary>
    /// Canvas.willRenderCanvases: after every script's LateUpdate, right before drawing. The knife at rest is put
    /// into her hand here, so whatever moves her body or the camera later in the frame than the CameraPivot hooks
    /// (turning, the upper body following the view) can't pull them apart: it was drifting beside her hand.
    /// </summary>
    public static void BeforeRender()
    {
        try
        {
            if (!_beforeRenderLogged)
            {
                _beforeRenderLogged = true;
                Plugin.L.LogInfo("Knife hold: placed just before drawing (Canvas.willRenderCanvases runs).");
            }
            int frame = Time.frameCount;
            if (_beforeRenderFrame == frame) return;
            _beforeRenderFrame = frame;
            try { HookCord.Draw(); } catch (Exception e) { Util.Warn("hook-draw", e); } // the flying hook and its cord
            try { Hip.BeforeRender(); } catch (Exception e) { Util.Warn("hip-render", e); } // (1.39.5) the sword on her back
            var slot = _turnSlot;
            _turnSlot = null;
            if (slot is null || !Util.Alive(slot) || !Refs.InLevel || !Bones() || Block.DrawnSabre() is null) return;
            Block.NoteGuardHand(slot, _hand); // (1.39.2)
            try { HoldKnife(slot); }
            finally { Seal(); }
        }
        catch (Exception e) { Util.Warn("knife-hold", e); }
    }

    /// <summary>The knife's rest hold: turned blade-down in her fist, then her hand rolled to the left with it.</summary>
    private static void HoldKnife(Transform slot)
    {
        TurnKnife(slot);
        TiltHand(slot);
    }

    // The knife's rest pose (the user's photo of their own fist): the reversed knife lying level across her fist,
    // pommel out on the left, blade straight out to her right; the knuckles pointing forward and up, away from the
    // view, so the back of her hand faces the camera like a closed fist (the gauntlet's fingers can't curl, so
    // pointing them up read as an open hand); the forearm coming in from down at her right, the hand a little in
    // toward her middle and up from where her arm hangs.
    private static readonly Vector3 RestBlade = new(1f, 0f, 0.12f);         // in her facing: x right, y up, z forward
    private static readonly Vector3 RestFingers = new(-0.1f, 0.6f, 0.8f);   // wrist to knuckles, in her facing
    private static readonly Vector3 RestHandShift = new(-0.08f, 0.06f, 0f); // metres, in her facing
    private const float RestKnifeRight = 0.05f; // the knife slid toward its blade (to her right) in her hand, metres
    private const float RestKnifeOut = 0.03f;   // and out of her palm (the fingers can't close round it), metres

    /// <summary>
    /// At rest: her hand turned so the knife's blade points to her right, then about that line until her fingers
    /// point up (so the back of her hand faces the view); moved in and up a little with her arm bent to reach it
    /// (two-bone IK). The knife goes with her hand (it's glued there). Eased in and out with the blade-down hold;
    /// attacks are left alone. Her facing comes from her shoulders, the same in first and third person.
    /// </summary>
    private static void TiltHand(Transform slot)
    {
        if (!Block.KnifeDrawn || _restReverse <= 0.001f || !Util.Alive(_hand) || !Util.Alive(_upperArm) || !Util.Alive(_lowerArm)) return;
        var knifeObj = Block.DrawnSabre();
        if (knifeObj is null || !Util.Alive(Refs.Movement)) return;
        // Her facing: her body's (the shoulders turn with the stance, which tipped the blade back toward the view).
        var facing = Refs.Movement.transform.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude < 1e-6f) return;
        facing.Normalize();
        var frame = Quaternion.LookRotation(facing, Vector3.up);
        var right = frame * Vector3.right;
        float w = Mathf.SmoothStep(0f, 1f, _restReverse);

        // The knife where her hand holds it now (it follows her hand rigidly below).
        var oldPos = _hand.position;
        var oldRot = _hand.rotation;
        var invOld = Quaternion.Inverse(oldRot);
        var slotPos = invOld * (slot.position - oldPos);
        var slotRot = invOld * slot.rotation;

        // 1. The blade (its tip end, away from her hand) turned to point to her right.
        if (!Carry.BladeAxis(knifeObj, oldPos, out var bladeNow, out _)) return;
        var bladeWant = (frame * RestBlade).normalized;
        var r1 = Quaternion.FromToRotation(bladeNow.normalized, bladeWant);
        // 2. About that line until her fingers (wrist to knuckles) point forward and up, away from the view.
        var twist = Quaternion.identity;
        if (HandShape.Points(_hand, out var wristP, out var indexP, out var littleP))
        {
            var fingers = r1 * ((indexP + littleP) * 0.5f - wristP);
            var f = Vector3.ProjectOnPlane(fingers, bladeWant);
            var u = Vector3.ProjectOnPlane(frame * RestFingers, bladeWant);
            if (f.sqrMagnitude > 1e-8f && u.sqrMagnitude > 1e-8f)
                twist = Quaternion.AngleAxis(Vector3.SignedAngle(f, u, bladeWant), bladeWant);
        }
        var wantRot = Quaternion.Slerp(oldRot, twist * r1 * oldRot, w);

        // 3. In and up a little, her arm bent to reach it.
        var wantPos = oldPos + frame * RestHandShift * w;
        Reach(_upperArm, _lowerArm, _hand, wantPos, wantRot, -Vector3.up + right * 0.8f, 1f); // elbow down and out
        _hand.rotation = wantRot;

        Remember(slot);
        var knifePos = _hand.position + _hand.rotation * slotPos;
        // Slid toward the blade and out of her palm, so it doesn't cut through her hand.
        var shift = bladeWant * RestKnifeRight;
        if (HandShape.Points(_hand, out var wr, out var ix, out var lt))
        {
            var palm = Vector3.Cross((ix + lt) * 0.5f - wr, ix - lt); // a right hand's palm side
            if (palm.sqrMagnitude > 1e-8f) shift += palm.normalized * RestKnifeOut;
        }
        slot.SetPositionAndRotation(knifePos + shift * w, _hand.rotation * slotRot);
    }

    private static float _restReverse; // 0..1: the knife turned blade-down in her fist while she's not attacking
    /// <summary>
    /// In first person the game draws a held item with its first-person materials (a narrow field of view magnified
    /// about the screen centre), but with a melee weapon out her arms are drawn normally, so the knife and her fist
    /// were drawn with two different projections and didn't line up (fine in third person). The knife keeps its
    /// ordinary materials in first person too (re-applied whenever the game switches them), as the left-hand pistol.
    /// </summary>
    private static void WorldMaterials(meleeWeapon knife)
    {
        var info = Util.Alive(knife) ? knife.GetComponent<ItemInfo>() : null;
        if (!Util.Alive(info) || !info.isFirstPersonTex) return;
        var cp = Refs.Cam;
        try { info.setThirdPersonMaterials(true, Util.Alive(cp) && cp.camoValue > 0f, false); }
        catch (Exception e) { Util.Warn("knife-materials", e); }
    }

    private const float GripSpot = -0.154f; // where her fist holds the turned knife: metres from its middle along its line (tuned by the user)

    /// <summary>
    /// The knife turned round in her fist, about its own axis through her hand, so the blade comes out by her little
    /// finger and points down: always at rest (the user's choice), easing back to the ordinary grip for the slashes
    /// and the stab (and fully for any attack that asks for the reverse grip, Combo.ReverseGrip). Her hand stays where
    /// it is; only the knife turns (the slot goes back to the game's pose before its next update).
    /// </summary>
    private static void TurnKnife(Transform slot)
    {
        bool knife = Block.KnifeDrawn;
        bool attacking = Combo.Driving && Combo.Busy;
        _restReverse = Mathf.MoveTowards(_restReverse, knife && !attacking ? 1f : 0f, Time.deltaTime / 0.15f);
        if (!knife)
        {
            _glueFor = IntPtr.Zero; // the next draw records its place in her hand afresh
            _knifeOutSince = -1f;
            return;
        }
        if (_knifeOutSince < 0f) _knifeOutSince = Time.time;
        WorldMaterials(Block.DrawnSabre());
        float amount = Math.Max(_restReverse, Combo.Driving ? Combo.ReverseGrip : 0f);
        if (amount <= 0.001f || !Combo.ReverseTurn(out var axis, out _)) return;
        var knifeObj = Block.DrawnSabre();
        if (knifeObj is null || !Util.Alive(_hand)) return;

        // Glued: the rest hold is worked out while she stands still with the game's hand placement holding her hand
        // fully on the knife (and renewed every time she does); otherwise that kept place in her hand (the hand
        // bone's own frame) is simply put back each frame, so it moves exactly with her hand, wrist bends and arm
        // swing included.
        bool settledRest = !Combo.Driving && amount >= 0.999f;
        var pmNow = Refs.Movement;
        bool canRecord = settledRest && Time.time - _knifeOutSince > 1f && Carry.GameRightIK >= 0.99f
                         && Util.Alive(pmNow) && pmNow.currentSpeed < 0.2f;
        if (settledRest && !canRecord && _glueFor == knifeObj.Pointer)
        {
            Remember(slot);
            slot.SetPositionAndRotation(_hand.position + _hand.rotation * _gluePos, _hand.rotation * _glueRot);
            return;
        }
        if (_glueFor != IntPtr.Zero && _glueFor != knifeObj.Pointer) _glueFor = IntPtr.Zero;

        // At rest the knife goes rigidly into her hand, as her hand holds it (the grip measured from the game's own
        // hold, Carry.Grip): the game moves its weapon holder with the camera and sways it as she walks, while her
        // hand moves with her walk, so the knife wobbled in her fist. (Attacks fit her arm to the knife instead.)
        if (!Combo.Driving && Carry.Grip(out var gripPos, out var gripRot))
        {
            Remember(slot);
            var h = _hand.rotation;
            slot.SetPositionAndRotation(_hand.position + h * gripPos, h * gripRot);
        }

        // The knife's own axis: through the middle of its model, along the blade. It turns about the point of that
        // axis nearest her hand (in her fist), so the handle stays there. (The slot's origin isn't on the knife.)
        bool any = false;
        var bounds = default(Bounds);
        foreach (var r in knifeObj.GetComponentsInChildren<Renderer>())
        {
            if (!Util.Alive(r) || !r.enabled) continue;
            if (!any) { bounds = r.bounds; any = true; }
            else bounds.Encapsulate(r.bounds);
        }
        if (!any) return;
        // The blade's line from the model itself (its longest side, pointing away from her hand).
        var blade = Carry.BladeAxis(knifeObj, _hand.position, out var bladeDir, out _) ? bladeDir.normalized : (slot.rotation * Combo.BladeLocal).normalized;
        var centre = bounds.center;
        var fist = _hand.position + (_hand.position - (Util.Alive(_lowerArm) ? _lowerArm.position : _hand.position)).normalized * 0.07f;
        var pivotWorld = centre + blade * Vector3.Dot(fist - centre, blade);

        Remember(slot);
        var turnAxis = Vector3.ProjectOnPlane(slot.rotation * axis, blade); // across the blade's flat
        if (turnAxis.sqrMagnitude < 1e-4f) turnAxis = Vector3.Cross(blade, Vector3.up);
        if (turnAxis.sqrMagnitude < 1e-4f) return;
        float eased = Mathf.SmoothStep(0f, 1f, amount);
        var turn = Quaternion.AngleAxis(180f * eased, turnAxis.normalized);
        // Turned round, the knife is set so her fist holds it at the same spot of its handle in either view
        // (GripSpot from the knife's middle, on its line): the game's own hand placement grips it a few cm
        // differently in first person (closer to the middle and to one side), which turned round left the handle
        // sticking out above her fist there. Eased in with the turn.
        var centreTurned = pivotWorld + turn * (centre - pivotWorld);
        var axisTurned = (turn * blade).normalized;
        var toFist = fist - centreTurned;
        float u = Vector3.Dot(toFist, axisTurned);
        var aside = toFist - axisTurned * u;
        var shift = (axisTurned * (u - GripSpot) + aside) * eased;
        slot.SetPositionAndRotation(pivotWorld + turn * (slot.position - pivotWorld) + shift, turn * slot.rotation);

        // Fully turned, standing still, her hand on the knife: keep this place in her hand (see above).
        if (canRecord)
        {
            var inv = Quaternion.Inverse(_hand.rotation);
            _gluePos = inv * (slot.position - _hand.position);
            _glueRot = inv * slot.rotation;
            if (_glueFor != knifeObj.Pointer && !_glueLogged)
            {
                _glueLogged = true;
                Plugin.L.LogInfo("Knife hold: its place in her hand recorded (standing still, hand on the knife).");
            }
            _glueFor = knifeObj.Pointer;
        }
    }

    private static IntPtr _glueFor;          // the knife whose place in her hand is kept
    private static float _knifeOutSince = -1f;
    private static bool _glueLogged;
    private static Vector3 _gluePos;         // the weapon slot in the hand bone's frame
    private static Quaternion _glueRot;

    private static void Place(CameraPivot cp, Transform slot)
    {
        var pivot = slot.parent;
        var up = Vector3.up;
        var right = FlatRight(cp, pivot, out var camT);
        var forward = Vector3.Cross(right, up);

        LeftOver(); // (1.5.8: her left arm still on its way down from the hilt after a stab)

        // Her body as the game left it, for the combo's next keys.
        bool leftArm = Carry.LeftArmBones(out var leftShoulder, out var leftElbow, out var leftHand);
        var chestAt = Util.Alive(_chest) ? _chest.position : _spine.position;
        Combo.ObserveBody(pivot, _spine.position, _upperArm.position,
            Util.Alive(leftShoulder) ? leftShoulder.position : _upperArm.position - right * 0.34f, right,
            _hips.position, chestAt, Util.Alive(_upperChest) ? _upperChest.position : chestAt,
            Util.Alive(_lFoot) && Util.Alive(_rFoot) ? _hips.position.y - Math.Min(_lFoot.position.y, _rFoot.position.y) : 0.87f);
        // (1.43.8) How far her right arm reaches, shoulder to wrist (putting the Katana away keeps its first pose in reach).
        Combo.ArmReach = NoteArm(Now, _upperArm, _lowerArm, _hand, forward);
        if (leftArm) Combo.ArmReachLeft = NoteArm(NowLeft, leftShoulder, leftElbow, leftHand, forward);
        bool bothArms = leftArm && Block.TwoHandedDrawn;

        bool driving = Combo.Driving;
        bool twoHanded = Block.BothHandsDrawn; // (the Katana's hold is measured before the camera moves: MeasureLeftBeforeLate)
        if (Block.TwoHandedDrawn && !driving && Block.GuardRaised <= 0f // (1.5.8: not while the guard has her left hand up the blade)
            && Math.Abs(_twist) < 0.01f && Math.Abs(_lean) < 0.01f) MeasureLeft(slot);
        if (driving)
        {
            _twist = Combo.Twist;
            _lean = Combo.Lean;
            _lunge = Combo.Lunge;
            _dip = Combo.Dip;
            _side = Combo.Side;
            _viewTurn = Combo.ViewTurn;
        }
        else EaseBack();
        StabParts(driving); // (1.5.8: her stride and her left hand on the hilt in the Sabre's stab)
        if (!Combo.StabPosed) _letGo = 0f; // (it's over: nothing to ease out of when she puts the sabre away)
        bool body = Math.Abs(_twist) > 0.01f || Math.Abs(_lean) > 0.01f || Math.Abs(_lunge) > 1e-4f
                    || Math.Abs(_dip) > 1e-4f || Math.Abs(_side) > 1e-4f || _stride > 0.001f || _both > 0.001f;
        if (!driving && !body)
        {
            LetArm(Right, Now, _upperArm, _lowerArm, _hand, forward); // (1.5.8)
            if (bothArms) LetArm(Left, NowLeft, leftShoulder, leftElbow, leftHand, forward);
            return;
        }
        if (!Carry.Grip(out var gripPos, out var gripRot)) return;
        if (Block.KatanaInHand && !Iai.Sheathed) KatanaHands.AdjustRight(ref gripPos, ref gripRot); // (her hand slid/turned on the hilt)
        // (1.38.0) A Sabre pose's own grip: the sabre moved and turned in her hand (so her hand moves on it), its elbow.
        float sabreElbow = 0f;
        if (Combo.PoseSabreGrip(out var sGrip, out var sTurn, out sabreElbow))
        {
            var sf = gripRot * Combo.SwordFrame;
            var turn = sf * Quaternion.Euler(sTurn) * Quaternion.Inverse(sf);
            gripRot = turn * gripRot;
            gripPos = turn * (gripPos + sf * sGrip);
        }
        var eye = Combo.StabPosed ? Combo.EyeWorld(pivot) : Vector3.zero; // (for the log)

        // 1. and 2. Her body.
        if (!driving && Carry.Owned && HeldNow(slot, out var place, out var turned)) // (1.5.8: as the guard has it in her hand)
        {
            var sf = gripRot * Combo.SwordFrame;
            var turn = sf * turned * Quaternion.Inverse(sf);
            gripRot = turn * gripRot;
            gripPos = turn * (gripPos + sf * place);
        }
        PoseBody(cp, camT, up, right, forward, driving, out var spinQ);
        if (!driving && (_bodyOver || Carry.Hangs)) // (1.5.8: her arm hangs, or is on its way: ArmOver puts the sabre in it.)
        {
            NoteArm(Right, _upperArm, _lowerArm, _hand, forward);
            return;
        }

        // Her chest's own frame (turned with her).
        var chestQ = spinQ * Quaternion.AngleAxis(_twist + Combo.ChestYaw, up);
        var cRight = chestQ * right;
        var cForward = chestQ * forward;

        // (1.43.7) The Katana going into its sheath: onto the sheath as it hangs this frame, before her hand goes on it.
        if (Block.KatanaInHand && !Iai.Sheathed && Combo.SheathDepth(out float sheathDepth)) OntoSheath(slot, sheathDepth);

        // 3. The hand on the sabre's grip (the slot went with her weapons). The elbow points away from her
        //    body: down and out, or out and up while the hand is raised above the shoulder (clear of her head).
        var handRot = slot.rotation * Quaternion.Inverse(gripRot);
        var handPos = slot.position - handRot * gripPos;
        float raised = Mathf.Clamp01((handPos.y - _upperArm.position.y) / 0.25f);
        var elbowHint = Vector3.Lerp(-up + cRight * 0.5f, cRight + up * 0.3f + cForward * 0.2f, raised);
        bool drawn = Block.KatanaInHand && !Iai.Sheathed;
        Combo.PoseArms(out var poseElbows, out var poseRolls); // (the pose's own, 1.16.0)
        if (!drawn && Combo.PoseStalElbows(out var stalElbows)) sabreElbow = stalElbows.x; // (the Stalingrad's, 1.40.2)
        float elbowHeld = 2f * (1f - Combo.Letting);
        if (Combo.StabPosed) // (1.5.8)
        {
            elbowHint = StabElbow(false, _upperArm, _lowerArm, _hand, handPos, handPos, elbowHint, sabreElbow);
            elbowHeld = ElbowHeld;
            sabreElbow = 0f;
        }
        if (driving)
            Reach(_upperArm, _lowerArm, _hand, handPos, handRot,
                  elbowHint, elbowHeld, drawn ? KatanaHands.RightElbow + poseElbows.x : sabreElbow, drawn ? poseRolls.x : 0f); // (the Katana editor's elbow)
        else Reach(_upperArm, _lowerArm, _hand, handPos, handRot, elbowHint, 0f); // (only her body on its way back)
        EaseElbow(Right, _upperArm, _lowerArm, _hand, driving, forward);
        if (!_measured) Measure(cRight, cForward);
        _rightShort = (_hand.position - handPos).magnitude;
        if ((_hand.position - handPos).sqrMagnitude > 1e-4f) // out of reach: the sabre to the hand
        {
            Remember(slot);
            if (drawn && Combo.GoingIn)
            {
                // (1.21.0) Going into its sheath: only along its own length, so it stays in the sheath.
                Sheath.BladeInSlot(out _, out var along);
                var way = slot.rotation * along;
                slot.SetPositionAndRotation(slot.position + way * Vector3.Dot(_hand.position - handPos, way), slot.rotation);
            }
            else slot.SetPositionAndRotation(_hand.position + handRot * gripPos, handRot * gripRot);
        }

        // 4. The tip stays above the floor (else a low follow-through scrapes it and the game throws stone
        //    sparks): the blade is tipped up about her hand just enough. (Not in the Sabre's stab: it goes where she aims. Nor
        //    into the guard, 1.5.8: crouching, its tip hangs below the floor, and past straight down the blade was swung round.)
        if (!Combo.StabPosed && !Combo.ToGuard && Util.Alive(_lFoot) && Util.Alive(_rFoot) && Carry.TipInSlot(out var tipLocal))
        {
            float floor = Math.Min(_lFoot.position.y, _rFoot.position.y) - 0.07f + TipClearance;
            var grip = _hand.position;
            var v = slot.position + slot.rotation * tipLocal - grip;
            float len = v.magnitude;
            if (grip.y + v.y < floor && len > 0.1f)
            {
                float wantY = Math.Clamp(floor - grip.y, -len * 0.99f, len * 0.99f);
                var flat = new Vector3(v.x, 0f, v.z);
                if (flat.sqrMagnitude < 1e-6f) flat = cForward;
                var want = flat.normalized * MathF.Sqrt(len * len - wantY * wantY) + up * wantY;
                var q = Quaternion.FromToRotation(v, want);
                Remember(slot);
                Remember(_hand);
                slot.SetPositionAndRotation(grip + q * (slot.position - grip), q * slot.rotation);
                _hand.rotation = q * _hand.rotation;
            }
        }

        // 5. A two-handed sword: the left hand on the hilt too.
        if (twoHanded) LeftOnHilt(slot, up, cRight);
        if (bothArms) EaseElbow(Left, leftShoulder, leftElbow, leftHand, _leftHiltFrame == Time.frameCount, forward);
        else if (_both > 0.001f && Block.SabreInHand) LeftOnSabre(slot, up, cRight, cForward); // (1.5.8: the Sabre's stab)
        if (Block.KatanaInHand) LeftFree(up);
        AfterStab(slot, camT, eye);
    }

    /// <summary>Not posed any more: back to standing within a fraction of a second.</summary>
    private static void EaseBack()
    {
        if (_bodyOver) // (1.5.8: in step with her arm)
        {
            float o = Over;
            _twist = _twist0 * o;
            _lean = _lean0 * o;
            _lunge = _lunge0 * o;
            _dip = _dip0 * o;
            _side = _side0 * o;
            _viewTurn = _viewTurn0 * o;
            if (o <= 0f)
            {
                _bodyOver = false;
                _stride = 0f;
            }
            return;
        }
        float dt = Dt;
        float deg = dt * 240f, m = dt * 0.8f;
        _twist = Mathf.MoveTowards(_twist, 0f, deg);
        _lean = Mathf.MoveTowards(_lean, 0f, deg);
        _lunge = Mathf.MoveTowards(_lunge, 0f, m);
        _dip = Mathf.MoveTowards(_dip, 0f, m);
        _side = Mathf.MoveTowards(_side, 0f, m);
        _viewTurn = Mathf.MoveTowards(_viewTurn, 0f, deg);
    }

    /// <summary>Her view's flat right (with the Katana's poses in third person her body's), and the camera's transform.</summary>
    private static Vector3 FlatRight(CameraPivot cp, Transform pivot, out Transform camT)
    {
        var cam = cp.AttachedCam;
        camT = Util.Alive(cam) ? cam.transform : null;
        var right = camT is not null ? camT.right : Util.Alive(pivot) ? pivot.right : Vector3.right;
        // (1.18.2) The Katana's poses go by her body in third person, not the camera: so do its turns and her weight.
        if (Combo.FrameRight(cp, pivot, out var bodyRight)) right = bodyRight;
        right.y = 0f;
        return right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
    }

    /// <summary>Her body into the pose: 1. about the hips, with her weight and her feet; 2. her spine and neck.</summary>
    private static void PoseBody(CameraPivot cp, Transform camT, Vector3 up, Vector3 right, Vector3 forward, bool driving,
                                 out Quaternion spinQ)
    {
        // 1. Her whole body about the hips, and her weight; feet back where they were. The spin cut (Combo.Spin) turns
        //    her all the way round: her feet turn with it (pivoting under her), and so does her head.
        float hipTurn = _twist * Combo.HipShare;
        spinQ = Quaternion.AngleAxis(driving ? Combo.Spin : 0f, up);
        var hipQ = spinQ * Quaternion.AngleAxis(hipTurn, up);
        var hipsPos = _hips.position;
        var shift = forward * _lunge + right * _side - up * _dip;
        var T = hipsPos + shift - hipQ * hipsPos; // x -> hipQ * x + T
        bool legs = Util.Alive(_lThigh) && Util.Alive(_lShin) && Util.Alive(_lFoot)
                    && Util.Alive(_rThigh) && Util.Alive(_rShin) && Util.Alive(_rFoot);
        Vector3 lFoot = default, rFoot = default;
        Quaternion lFootRot = default, rFootRot = default;
        if (legs)
        {
            lFoot = _lFoot.position;
            lFootRot = _lFoot.rotation;
            rFoot = _rFoot.position;
            rFootRot = _rFoot.rotation;
        }
        Move(_hips, hipQ, T);
        Move(cp.UpperPivot, hipQ, T);
        HipTurn = hipQ;
        if (cp.isInFirstPerson && camT is not null)
        {
            float follow = Math.Clamp(Plugin.CameraMotion.Value, 0f, 1f);
            if (follow > 0f)
            {
                // Only the hit's own turn, not the stance (the view would sit turned through a whole combo), and
                // (1.43.2) not the Katana's guard: held, it kept the view and the crosshair turned right while she blocked.
                var camQ = Quaternion.AngleAxis(_viewTurn * Combo.HipShare * follow, up);
                Move(camT, camQ, hipsPos + shift * follow - camQ * hipsPos);
            }
        }
        if (legs && _stride > 0.001f) Stride(hipsPos, lFoot, lFootRot, rFoot, rFootRot, up, right, forward); // (1.5.8: the Sabre's stab)
        else if (legs)
        {
            Reach(_lThigh, _lShin, _lFoot, hipsPos + spinQ * (lFoot - hipsPos), spinQ * lFootRot, spinQ * forward);
            Reach(_rThigh, _rShin, _rFoot, hipsPos + spinQ * (rFoot - hipsPos), spinQ * rFootRot, spinQ * forward);
        }

        // 2. Her chest the rest of the way, and leaning; the neck turns back so the head stays.
        float chestTurn = _twist - hipTurn;
        var total = hipQ;
        bool upper = Util.Alive(_upperChest), chest = Util.Alive(_chest);
        float sSpine = upper ? 0.3f : chest ? 0.5f : 1f;
        float sChest = upper ? 0.35f : 0.5f;
        var sRight = spinQ * right; // (her right, turned round with the spin cut)
        // (1.5.8, the Sabre's stab: _straight = she leans straight ahead however she's turned, the axis turned back by the
        // turn the bones above still add.)
        Vector3 LeanAxis(float left) => _straight > 0f ? Quaternion.AngleAxis(-chestTurn * left * _straight, up) * sRight : sRight;
        total = Turn(_spine, chestTurn, sSpine, LeanAxis(1f), total);
        if (chest) total = Turn(_chest, chestTurn, sChest, LeanAxis(1f - sSpine), total);
        if (upper) total = Turn(_upperChest, chestTurn, 0.35f, LeanAxis(1f - sSpine - sChest), total);
        if (Util.Alive(_neck))
        {
            Remember(_neck);
            _neck.rotation = spinQ * Quaternion.Inverse(total) * _neck.rotation;
        }
    }

    private const float TipClearance = 0.12f; // metres above the floor

    // ------------------------------------------------------------------ two-handed swords: the left hand

    private static Vector3 _leftPos;      // the left hand in the weapon slot's frame, as the game's IK holds it
    private static Quaternion _leftRot;
    private static IntPtr _leftFor;       // the weapon it was measured for
    private static bool _leftLogged;

    /// <summary>
    /// At rest the game's IK holds the left hand on a two-handed sword's hilt: note where, relative to the slot,
    /// so the hand can be put back there while the combo swings the sword (the game's IK has already run by then).
    /// </summary>
    private static void MeasureLeft(Transform slot)
    {
        if (Carry.GameLeftIK < 0.99f) return;
        if (!Carry.LeftArmBones(out _, out _, out var hand)) return;
        var sword = Block.DrawnSabre();
        if (sword is null) return;
        var inv = Quaternion.Inverse(slot.rotation);
        _leftPos = inv * (hand.position - slot.position);
        _leftRot = inv * hand.rotation;
        if (_leftFor != sword.Pointer && !_leftLogged)
        {
            _leftLogged = true;
            Plugin.L.LogInfo($"Two-handed grip: left hand at {V(_leftPos)} in the weapon slot.");
        }
        _leftFor = sword.Pointer;
    }

    /// <summary>
    /// CameraPivot.LateUpdate prefix (the animation and the game's hand IK have run, the camera hasn't moved yet): the
    /// Katana is only ever in both hands while she cuts or guards, so where the game's IK holds her left hand on it is
    /// noted then, the first time that hand is right on the game's grip point (once per sword).
    /// </summary>
    public static void MeasureLeftBeforeLate(CameraPivot cp)
    {
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        var sword = Block.DrawnSabre();
        if (sword is null || !Block.IsKatana(sword) || _leftFor == sword.Pointer || Iai.Sheathed) return;
        if (Patches.Relaxed > 0.01f || Carry.Amount > 0f || Carry.GameLeftIK < 0.99f) return;
        var ik = Carry.PlayerIK;
        var slot = cp.WeaponSlot;
        if (!Util.Alive(ik) || !Util.Alive(slot) || !Carry.LeftArmBones(out _, out _, out var hand)) return;
        float gap = Math.Min(Gap(ik.leftHandObj, hand), Gap(ik.weaponGrabPoint, hand));
        if (gap > 0.02f)
        {
            if (!_gapLogged && gap < 10f)
            {
                _gapLogged = true;
                Plugin.L.LogInfo($"Katana: her left hand is {gap * 100f:F0} cm from the game's grip point on it (its two-handed hold is noted once it's on it).");
            }
            return;
        }
        MeasureLeft(slot);
    }

    private static bool _gapLogged;

    private static float Gap(Transform goal, Transform hand) => Util.Alive(goal) ? (goal.position - hand.position).magnitude : 100f;

    /// <summary>A sword in both hands: her left hand back onto the hilt where the game holds it (two-bone IK).</summary>
    private static void LeftOnHilt(Transform slot, Vector3 up, Vector3 cRight)
    {
        var sword = Block.DrawnSabre();
        if (sword is null || _leftFor != sword.Pointer) return;
        if (!Carry.LeftArmBones(out var upper, out var lower, out var hand)) return;
        // The Katana's hands come off the hilt for the draw cut and while it's put away (Iai): as far as they are.
        float w = Block.IsKatana(sword) ? 1f - Patches.Relaxed : 1f;
        if (w <= 0.001f) return;
        var leftPos = _leftPos;
        var leftRot = _leftRot;
        if (Block.IsKatana(sword)) KatanaHands.AdjustLeft(ref leftPos, ref leftRot); // (slid/turned on the hilt)
        else if (Combo.UpBlade > 0f) Block.GuardHold(true, Combo.UpBlade, ref leftPos, ref leftRot); // (1.5.8: into the guard)
        var target = Vector3.Lerp(hand.position, slot.position + slot.rotation * leftPos, w);
        var rot = Quaternion.Slerp(hand.rotation, slot.rotation * leftRot, w);
        if (!_guardReachLogged && w > 0.99f && Combo.KatanaGuardUp)
        {
            // Once: how well her hands reach the hilt in the Katana's guard (it's up by her head).
            _guardReachLogged = true;
            float arm = (lower.position - upper.position).magnitude + (hand.position - lower.position).magnitude;
            float need = (target - upper.position).magnitude;
            Plugin.L.LogInfo($"Katana guard: her left hand needs {need:F2} m of her {arm:F2} m arm" +
                             (need > arm ? $" ({(need - arm) * 100f:F0} cm short of the hilt)" : "") +
                             $"; her right hand is {_rightShort * 100f:F0} cm short of it.");
        }
        bool katana = Block.IsKatana(sword);
        Combo.PoseArms(out var poseElbows, out var poseRolls); // (the pose's own, 1.16.0)
        float stalLeft = !katana && Combo.PoseStalElbows(out var stalEl) ? -stalEl.y * w : 0f; // (the Stalingrad's, 1.40.2)
        // (1.5.8: into the guard, her elbow over to where the game has it, as the right one's.)
        Reach(upper, lower, hand, target, rot, -up - cRight * 0.6f, 1f - Combo.Letting, katana ? -(KatanaHands.LeftElbow + poseElbows.y * w) : stalLeft,
              katana ? -poseRolls.y * w : 0f); // (the pose's part as far as the hand is on the hilt; LeftFree the rest)
        _leftHiltFrame = Time.frameCount;
        _leftHiltWeight = w;
    }

    private static int _leftHiltFrame = -1;
    private static float _leftHiltWeight;

    /// <summary>This frame: how far her left hand was put on a two-handed sword's hilt (0 = not at all).</summary>
    internal static float LeftHiltWeight => _leftHiltFrame == Time.frameCount ? _leftHiltWeight : 0f;

    /// <summary>
    /// A one-handed Katana move (her left hand off the hilt): it holds the sheath (1.18.0, the user's wish), as the
    /// sheathed idle holds it and glued to it wherever the pose puts the sheath (Sheath.LeftGrip, its turn from her
    /// hand's own as noted resting on the sheath, so her chest turning doesn't twist it); the pose's own "L hand on
    /// sheath" lines slide and turn it there. As far as her arms are let go of the hilt, and as much as the sheathed
    /// idle's left hand is on; without that it hangs, only the pose's elbow and forearm counting.
    /// </summary>
    private static void LeftFree(Vector3 up)
    {
        if (Iai.Sheathed) return;
        float w = Math.Clamp(Patches.Relaxed, 0f, 1f);
        if (w <= 0.001f || !Carry.LeftArmBones(out var upper, out var lower, out var hand)) return;
        Combo.PoseHands(out _, out var slide, out var turn);
        Combo.PoseArms(out var elbows, out var rolls);
        float glue = Math.Clamp(KatanaHands.IdleLeftBlend, 0f, 1f);
        var hb = Sheath.HipBody;
        if (glue > 0f && hb is not null)
        {
            var inBody = _haveLeftBase ? _leftBase : Quaternion.Inverse(hb.Value) * hand.rotation;
            if (Sheath.LeftGrip(inBody, slide, turn, out var pos, out var rot, out var body))
            {
                float g = w * glue;
                Reach(upper, lower, hand, Vector3.Lerp(hand.position, pos, g), Quaternion.Slerp(hand.rotation, rot, g),
                      -up - body * Vector3.right * 0.5f, 1f, -(KatanaHands.IdleLeftElbow * glue + elbows.y) * w, -rolls.y * w);
                return;
            }
        }
        if (elbows.y == 0f && rolls.y == 0f) return;
        var right = (hb ?? Quaternion.identity) * Vector3.right;
        Reach(upper, lower, hand, hand.position, hand.rotation, -up - right * 0.5f, 1f, -elbows.y * w, -rolls.y * w);
    }

    private static float _rightShort;      // this frame: how far her right hand fell short of the grip (out of reach)

    /// <summary>How far her right hand fell short of the sword's grip (out of reach) the last time it was put on it.</summary>
    internal static float RightShort => _rightShort;
    private static bool _guardReachLogged;

    /// <summary>Turns a bone (by <paramref name="w"/>) so its child lies along <paramref name="want"/>.</summary>
    private static void Aim(Transform bone, Vector3 childPos, Vector3 want, float w)
    {
        var cur = childPos - bone.position;
        if (cur.sqrMagnitude < 1e-6f || want.sqrMagnitude < 1e-6f) return;
        Remember(bone);
        var q = Quaternion.FromToRotation(cur, want.normalized);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * bone.rotation;
    }

    /// <summary>Once: her proportions in her chest's frame (from the right shoulder), to check the hits against.</summary>
    private static void Measure(Vector3 cRight, Vector3 cForward)
    {
        _measured = true;
        var o = _upperArm.position;
        var frame = Quaternion.Inverse(Quaternion.LookRotation(cForward, Vector3.up));
        string P(Transform t) => Util.Alive(t) ? V(frame * (t.position - o)) : "-";
        Carry.LeftArmBones(out var lUpper, out _, out _);
        var head = _neck is not null && Util.Alive(_neck) ? _neck.parent : null;
        var anim = Carry.PlayerIK.animator;
        var headBone = Util.Alive(anim) ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        Plugin.L.LogInfo($"Swing body (from the right shoulder, chest frame): left shoulder {P(lUpper)}, neck {P(_neck)}, " +
                         $"head {P(headBone)}, upper chest {P(_upperChest)}, chest {P(_chest)}, spine {P(_spine)}, hips {P(_hips)}; " +
                         $"arm {(_lowerArm.position - o).magnitude:F2}+{(_hand.position - _lowerArm.position).magnitude:F2} m.");
    }

    private static string V(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";

    private static Quaternion Turn(Transform bone, float turn, float share, Vector3 right, Quaternion total)
    {
        Remember(bone);
        var r = Quaternion.AngleAxis(turn * share, Vector3.up) * Quaternion.AngleAxis(_lean * share, right);
        bone.rotation = r * bone.rotation;
        return r * total;
    }

    private static void Move(Transform t, Quaternion q, Vector3 shift)
    {
        if (!Util.Alive(t)) return;
        Remember(t);
        t.position = q * t.position + shift;
        t.rotation = q * t.rotation;
    }

    /// <summary>
    /// Two-bone IK: bends the middle joint and turns the upper bone so the end lands on the target, the middle
    /// joint staying on the side it was on (drawn a little toward <paramref name="hint"/>), swung round by
    /// <paramref name="swivel"/> degrees; the forearm rolled by <paramref name="roll"/> degrees.
    /// </summary>
    private static void Reach(Transform upper, Transform lower, Transform end, Vector3 target, Quaternion rot, Vector3 hint,
                              float hintWeight = 0.3f, float swivel = 0f, float roll = 0f)
    {
        var a = upper.position;
        float la = (lower.position - a).magnitude, lb = (end.position - lower.position).magnitude;
        var to = target - a;
        float dist = to.magnitude;
        if (la < 1e-3f || lb < 1e-3f || dist < 1e-4f) return;
        var dir = to / dist;
        dist = Mathf.Clamp(dist, Math.Abs(la - lb) + 1e-3f, la + lb - 1e-3f);
        var pole = Vector3.ProjectOnPlane(lower.position - a, dir);
        if (pole.sqrMagnitude > 1e-8f) pole.Normalize();
        var lean = Vector3.ProjectOnPlane(hint, dir);
        if (lean.sqrMagnitude > 1e-8f) pole += lean.normalized * hintWeight;
        if (pole.sqrMagnitude < 1e-8f) return;
        pole.Normalize();
        // The elbow swung round the shoulder-hand line (degrees; + = toward her right for the right arm, as the left
        // arm's callers pass it negated, so + is out for both).
        if (swivel != 0f) pole = Quaternion.AngleAxis(swivel, dir) * pole;
        float x = (la * la - lb * lb + dist * dist) / (2f * dist);
        var mid = a + dir * x + pole * MathF.Sqrt(Math.Max(0f, la * la - x * x));
        Remember(upper);
        Remember(lower);
        Remember(end);
        upper.rotation = Quaternion.FromToRotation(lower.position - a, mid - a) * upper.rotation;
        var e = lower.position;
        lower.rotation = Quaternion.FromToRotation(end.position - e, a + dir * dist - e) * lower.rotation;
        // The forearm rolled round its own length (the sleeve turns; the hand keeps its turn below).
        if (roll != 0f)
        {
            var along = end.position - e;
            if (along.sqrMagnitude > 1e-8f) lower.rotation = Quaternion.AngleAxis(roll, along.normalized) * lower.rotation;
        }
        end.rotation = rot;
    }

    // ------------------------------------------------------------------ her elbows, as the combo takes an arm or lets go

    // (1.5.8) The combo has her elbow out to the side, the game and the carry have it under her arm: it snapped over in a
    // single frame at the end of every cut, in first person with her whole forearm. Now it stays on the side it was last
    // shown on and goes over bit by bit, round the line from her shoulder to her hand: her hand stays where it is.
    // (Her left arm too with the Sword of Stalingrad, which she holds in both hands.)
    private const float ElbowLet = 0.35f, ElbowTake = 0.12f; // seconds: let go of (real time, as her arm sinks: Carry), and taken

    private sealed class Arm
    {
        public Vector3 Shoulder, Elbow, Hand, Forward; // as last shown (world), and where she looked
        public int Frame = -10;
        public bool Taken;    // the combo had it
        public float T = 1f;  // 0..1 over to where its elbow goes now
        public Vector3 Side;  // the side it was on before (world), brought along with her arm
        public float Turn;    // degrees from there to where it goes (counted on: never suddenly the other way round)
    }

    private static readonly Arm Right = new(), Left = new(), Now = new(), NowLeft = new(); // (Now: as the game has it this frame)

    /// <summary>Notes how an arm is; how far it reaches, shoulder to wrist (metres).</summary>
    private static float NoteArm(Arm arm, Transform upper, Transform lower, Transform hand, Vector3 forward)
    {
        arm.Shoulder = upper.position;
        arm.Elbow = lower.position;
        arm.Hand = hand.position;
        arm.Forward = forward;
        arm.Frame = Time.frameCount;
        return (arm.Elbow - arm.Shoulder).magnitude + (arm.Hand - arm.Elbow).magnitude;
    }

    /// <summary>The combo doesn't have this arm: its elbow on its way back, or as the game has it.</summary>
    private static void LetArm(Arm arm, Arm now, Transform upper, Transform lower, Transform hand, Vector3 forward)
    {
        if (arm.Taken || arm.T < 1f)
        {
            EaseElbow(arm, upper, lower, hand, false, forward);
            return;
        }
        arm.Shoulder = now.Shoulder;
        arm.Elbow = now.Elbow;
        arm.Hand = now.Hand;
        arm.Forward = forward;
        arm.Frame = now.Frame;
    }

    /// <summary>
    /// (1.5.8) The elbow would turn round the line from the shoulder to the hand to somewhere else at once (the Sabre or the
    /// hook, blocking out of a cut on the run; the Sword of Stalingrad, her left hand going up the blade): it goes over there
    /// like after a change of who has her arm.
    /// </summary>
    private static bool Hops(Arm arm, Vector3 shoulder, Vector3 elbow, Vector3 hand, Vector3 forward)
    {
        if (Time.frameCount - arm.Frame > 1 || !(Block.SabreInHand || Block.HookDrawn || Combo.NearGuard)) return false;
        Vector3 line = hand - shoulder, was = arm.Hand - arm.Shoulder;
        var view = Quaternion.FromToRotation(arm.Forward, forward);
        var before = Quaternion.FromToRotation(view * was, line) * (view * Vector3.ProjectOnPlane(arm.Elbow - arm.Shoulder, was));
        var side = Vector3.ProjectOnPlane(elbow - shoulder, line);
        if (arm.T < 1f) side = Quaternion.AngleAxis(-arm.Turn * (1f - Mathf.SmoothStep(0f, 1f, arm.T)), line) * side;
        return side.magnitude > HopOut && before.magnitude > HopOut && Vector3.Angle(before, side) > HopTurn;
    }

    private const float HopOut = 0.06f, HopTurn = 50f; // metres off that line (less isn't seen), degrees in one frame

    private static void EaseElbow(Arm arm, Transform upper, Transform lower, Transform hand, bool taken, Vector3 forward)
    {
        bool changed = taken != arm.Taken || Hops(arm, upper.position, lower.position, hand.position, forward);
        arm.Taken = taken;
        if (changed) arm.T = 0f;
        else if (arm.T < 1f) arm.T = Math.Min(1f, arm.T + (taken ? Dt / ElbowTake : Time.unscaledDeltaTime / ElbowLet));
        if (arm.T < 1f)
        {
            Vector3 a = upper.position, h = hand.position, line = h - a;
            var side = Vector3.ProjectOnPlane(lower.position - a, line);
            // The side it was on, brought along with her view and her arm from the last frame.
            var view = Quaternion.FromToRotation(arm.Forward, forward);
            var was = arm.Hand - arm.Shoulder;
            if (changed) arm.Side = Vector3.ProjectOnPlane(arm.Elbow - arm.Shoulder, was);
            arm.Side = Quaternion.FromToRotation(view * was, line) * (view * arm.Side);
            if (Time.frameCount - arm.Frame > 1 || side.sqrMagnitude < 1e-6f || arm.Side.sqrMagnitude < 1e-6f)
                arm.T = 1f; // (nothing to go by, or her arm is straight)
            else
            {
                float turn = Vector3.SignedAngle(arm.Side, side, line);
                arm.Turn = changed ? turn : arm.Turn + Mathf.DeltaAngle(arm.Turn, turn);
                Reach(upper, lower, hand, h, hand.rotation, Vector3.zero, 0f, -arm.Turn * (1f - Mathf.SmoothStep(0f, 1f, arm.T)));
            }
        }
        NoteArm(arm, upper, lower, hand, forward);
    }

    // ------------------------------------------------------------------ the skeleton

    private static bool Bones()
    {
        var ik = Carry.PlayerIK;
        if (!Util.Alive(ik)) return false;
        var anim = ik.animator;
        if (!Util.Alive(anim)) return false;
        if (anim.Pointer != _animPtr || !Util.Alive(_hand))
        {
            _animPtr = anim.Pointer;
            _hips = _spine = _chest = _upperChest = _neck = _upperArm = _lowerArm = _hand = null;
            _lThigh = _lShin = _lFoot = _rThigh = _rShin = _rFoot = null;
            if (!anim.isHuman) return false;
            _hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            _spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            _upperChest = anim.GetBoneTransform(HumanBodyBones.UpperChest);
            _neck = anim.GetBoneTransform(HumanBodyBones.Neck);
            _upperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _lowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            _lThigh = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _lShin = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rThigh = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _rShin = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            _rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            Plugin.L.LogInfo($"Swing bones: hips={Name(_hips)} spine={Name(_spine)} chest={Name(_chest)} upperChest={Name(_upperChest)} " +
                             $"neck={Name(_neck)} arm={Name(_upperArm)}/{Name(_lowerArm)}/{Name(_hand)} " +
                             $"legs={Name(_lThigh)}/{Name(_lShin)}/{Name(_lFoot)} {Name(_rThigh)}/{Name(_rShin)}/{Name(_rFoot)}");
        }
        return Util.Alive(_hips) && Util.Alive(_spine) && Util.Alive(_upperArm) && Util.Alive(_lowerArm) && Util.Alive(_hand);
    }

    private static string Name(Transform t) => Util.Alive(t) ? t.name : "-";
}
