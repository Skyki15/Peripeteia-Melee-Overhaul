using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The hook's cord pulls her too (the user's wish, 2026-11-30): while a body is being yanked in on the cord, press the
/// block key again (or already while the hook flies, if it then kills) and she is pulled toward the body as well, the
/// two flying at each other on the cord. Close to the body she lets go of it and flies on with the speed the cord gave
/// her: a movement boost.
///
/// Her movement is the game's (PlayerMovement.Update: one CharacterController.Move from her input and its own vertical
/// speed, vSpeedVal, under twice Unity's gravity; her walking speed is rebuilt from the keys every frame, so the game
/// keeps no speed of its own). The cord's part is our own Move after the game's (Melee Overhaul's movement postfix).
/// At the start of its next update the game reads CharacterController.velocity, which is the LAST Move's, ours: in the
/// air it keeps the fastest fall from it (attachedCCvelocity, which sets her fall damage) and, when that's under a
/// frame's worth, zeroes its own fall speed (as for a ceiling). So:
///  - while the cord carries her up and down (Reel, Flight) the game's vertical speed is held at zero (before its
///    update), and after our Move a zero Move leaves it no speed to read, its fastest fall at zero: the cord's flight
///    never counts as a fall (no fall damage);
///  - once she has landed (Carry) the game's vertical speed is its own again, and after our level Move it's shown its
///    own move's vertical speed (as DodgeMod's KeepFall): without that, a jump out of the carry glided, its fall zeroed
///    every frame (the user's video, 2026-11-30: "floating way too much when I jump afterwards").
/// The parts:
///  - Reel: pulled toward a point a little above where the hook holds the body, with a little lift, her own walking
///    paused (a movement blocker).
///  - Flight: she lets go of the cord close to the body, once past it, after ReelTimeMax, when the body has arrived or a
///    wall is in the way, and flies on with the cord's speed (capped), falling with the game's gravity, her own air
///    control back (the game's walking adds to it).
///  - Carry: landed: the speed bleeds off quickly on the ground, slowly in the air (a jump on keeps it).
/// </summary>
internal static class HookZip
{
    private enum State { Off, Reel, Flight, Carry }

    // The pull: toward a point AimAbove over where the hook holds the body, at ReelSpeed plus ReelLift up, turning
    // toward it at ReelTurn (1/s); off the ground with at least ReelHop up at once.
    private const float ReelSpeed = 16f, ReelLift = 2.5f, ReelTurn = 14f, ReelHop = 3f, AimAbove = 0.5f;
    private const float ReelReach = 1.6f;    // she lets go of the cord this close to the body
    private const float ReelTimeMax = 0.9f;
    // Flying on: at most CarrySpeed along the ground and RiseMax up; the air slows her by AirDrag (1/s), the ground
    // by GroundDrag. The boost ends below CarryStop, or after FlightTimeMax in the air / CarryTimeMax after landing.
    private const float CarrySpeed = 16f, RiseMax = 5f, AirDrag = 0.35f, GroundDrag = 6f, CarryStop = 1.5f;
    private const float FlightTimeMax = 2.5f, CarryTimeMax = 1.5f;
    private const float WallStop = 0.35f;    // a move that got less than this share of the way was stopped by a wall

    private static State _state = State.Off;
    private static Vector3 _v;               // her velocity from the cord (m/s)
    private static float _t, _stateT;        // since it began, since this part of it began (game time)
    private static Vector3 _from, _letGo;    // where it began, where she let go of the cord
    private static GameObject _blocker;
    private static PlayerMovement _blocked;

    /// <summary>She's on her way (pulled, flying on, or still carried by the speed after landing).</summary>
    public static bool Active => _state != State.Off;

    /// <summary>The cord is pulling her right now (her arm stretched toward the body).</summary>
    public static bool Reeling => _state == State.Reel;

    /// <summary>The block key while a body is pulled in: she goes toward it too. False if she can't.</summary>
    public static bool Start(Vector3 anchor, string name)
    {
        if (_state != State.Off) return false;
        var pm = Refs.Movement;
        var cc = Util.Alive(pm) ? pm.attachedCC : null;
        if (!Util.Alive(cc) || Refs.Busy() || Refs.Health.dead || pm.LedgeGrab || pm.noMovement)
        {
            Plugin.L.LogInfo("Hook: she can't be pulled along now (not free to move).");
            return false;
        }
        var to = anchor + Vector3.up * AimAbove - Center(cc);
        float dist = to.magnitude;
        if (dist < ReelReach + 0.4f)
        {
            Plugin.L.LogInfo($"Hook: '{name}' is already close ({dist:0.0} m): the cord doesn't pull her.");
            return false;
        }
        _v = to / dist * ReelSpeed + Vector3.up * ReelLift;
        if (pm.IsOnGround || cc.isGrounded) _v.y = Math.Max(_v.y, ReelHop);
        _from = cc.transform.position;
        _t = _stateT = 0f;
        _state = State.Reel;
        Walking(pm, false);
        Plugin.L.LogInfo($"Hook: the cord pulls her toward '{name}' too ({dist:0.0} m away, {ReelSpeed:0} m/s).");
        return true;
    }

    /// <summary>Saves, loads, the hook gone, dead: the boost ends here, everything handed back to the game.</summary>
    public static void Stop(string why)
    {
        if (_state == State.Off) return;
        Walking(Util.Alive(_blocked) ? _blocked : Refs.Movement, true);
        Plugin.L.LogInfo($"Hook: the cord's boost is over ({why}), {Covered():0.0} m in all, after {_t:0.00} s.");
        _state = State.Off;
    }

    // ------------------------------------------------------------------ every frame, around the game's move

    /// <summary>PlayerMovement.Update prefix: while the cord carries her, the game's own vertical speed stays at zero.</summary>
    public static void BeforeMove(PlayerMovement pm)
    {
        if (!Usable(pm, out _)) return;
        if (_state is State.Reel or State.Flight)
        {
            try
            {
                pm.vSpeedVal = 0f; // its move this frame: one frame of its gravity, under a centimetre
                pm.jumpTime = 0f;  // and no jump of its own going on rising
            }
            catch (Exception e) { Util.Warn("hook-zip-fall", e); }
        }
    }

    /// <summary>PlayerMovement.Update postfix: the cord's part of her move this frame.</summary>
    public static void AfterMove(PlayerMovement pm)
    {
        if (!Usable(pm, out var cc)) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // paused
        _t += dt;
        _stateT += dt;
        float gameVy = cc.velocity.y; // the game's own move this frame (gravity, a jump), before ours replaces it
        bool ownFall = _state is State.Reel or State.Flight;
        bool pushed = false;
        switch (_state)
        {
            case State.Reel:
                pushed = Reel(pm, cc, dt);
                break;
            case State.Flight:
                pushed = Flight(pm, cc, dt);
                break;
            case State.Carry:
                pushed = Carry(pm, cc, dt);
                break;
        }
        if (!pushed) return;
        try
        {
            if (ownFall)
            {
                // The cord's flight is no fall for the game: nothing for it to read, its fastest fall at zero.
                cc.Move(Vector3.zero);
                pm.attachedCCvelocity = 0f;
            }
            else KeepFall(pm, gameVy);
        }
        catch (Exception e) { Util.Warn("hook-zip-fall", e); }
    }

    /// <summary>Running, for this player: false (and the boost stopped, if it must) otherwise.</summary>
    private static bool Usable(PlayerMovement pm, out CharacterController cc)
    {
        cc = null;
        if (_state == State.Off) return false;
        var me = Refs.Movement;
        if (!Refs.InLevel || !Util.Alive(me))
        {
            Stop("left the level");
            return false;
        }
        if (me.Pointer != pm.Pointer) return false;
        cc = pm.attachedCC;
        if (!Util.Alive(cc) || Refs.Health.dead || Refs.Busy())
        {
            Stop("interrupted");
            return false;
        }
        if (pm.LedgeGrab)
        {
            Stop("she caught a ledge");
            return false;
        }
        return true;
    }

    private static bool Reel(PlayerMovement pm, CharacterController cc, float dt)
    {
        string why = null;
        Vector3 to = default;
        float dist = 0f;
        if (!HookCord.PullAnchor(out var anchor)) why = "the body has arrived";
        else
        {
            to = anchor + Vector3.up * AimAbove - Center(cc);
            dist = to.magnitude;
            if (dist < ReelReach) why = $"{dist:0.0} m from the body";
            else if (Vector3.Dot(to, _v) <= 0f) why = "past the body";
            else if (_stateT > ReelTimeMax) why = "the cord's pull ran out";
        }
        if (why != null)
        {
            LetGo(pm, why);
            return Flight(pm, cc, dt); // flying on from this very frame
        }
        var want = to / dist * ReelSpeed + Vector3.up * ReelLift;
        _v = Vector3.Lerp(_v, want, 1f - Mathf.Exp(-ReelTurn * dt));
        var flags = Push(cc, _v * dt, out bool stopped);
        if ((flags & CollisionFlags.Below) != 0 && _v.y < 0f) _v.y = 0f; // along the floor
        if ((flags & CollisionFlags.Above) != 0 && _v.y > 0f) _v.y = 0f; // under a ceiling
        if (stopped) LetGo(pm, "a wall in the way");
        return true;
    }

    private static bool Flight(PlayerMovement pm, CharacterController cc, float dt)
    {
        var h = Flat(_v) * Mathf.Exp(-AirDrag * dt);
        _v = new Vector3(h.x, _v.y + Gravity() * dt, h.z);
        var flags = Push(cc, _v * dt, out _);
        if ((flags & CollisionFlags.Above) != 0 && _v.y > 0f) _v.y = 0f;
        if ((flags & CollisionFlags.Below) != 0 && _v.y <= 0f)
        {
            Plugin.L.LogInfo($"Hook: she landed {Flat(cc.transform.position - _letGo).magnitude:0.0} m on from where she let go, " +
                             $"after {_stateT:0.00} s in the air, at {Flat(_v).magnitude:0.0} m/s.");
            Enter(State.Carry);
            _v = Flat(_v);
            return true;
        }
        if (_stateT > FlightTimeMax)
        {
            // Still in the air: the game takes her fall over from here (no faster than it would have begun).
            try { pm.vSpeedVal = Mathf.Clamp(_v.y, -5f, 0f); }
            catch (Exception e) { Util.Warn("hook-zip-fall", e); }
            Plugin.L.LogInfo($"Hook: still in the air after {_stateT:0.00} s: the game's own fall from here.");
            Enter(State.Carry);
            _v = Flat(_v);
        }
        return true;
    }

    private static bool Carry(PlayerMovement pm, CharacterController cc, float dt)
    {
        bool ground = !pm.IsInAir; // the game's own, from its move just now
        _v = Flat(_v) * Mathf.Exp(-(ground ? GroundDrag : AirDrag) * dt);
        if (_v.magnitude < CarryStop)
        {
            Stop("slowed down");
            return false;
        }
        if (_stateT > CarryTimeMax)
        {
            Stop("carried long enough");
            return false;
        }
        // On the ground a little down as well, so she follows a slope down instead of sailing off it.
        Push(cc, _v * dt + (ground ? Vector3.down * (2f * dt) : Vector3.zero), out bool stopped);
        if (stopped) Stop("a wall in the way");
        return true;
    }

    // ------------------------------------------------------------------ bits

    /// <summary>Lets go of the cord: her own walking back, flying on with its speed (capped).</summary>
    private static void LetGo(PlayerMovement pm, string why)
    {
        Walking(pm, true);
        var h = Flat(_v);
        if (h.magnitude > CarrySpeed) h = h.normalized * CarrySpeed;
        _v = new Vector3(h.x, Math.Min(_v.y, RiseMax), h.z);
        var cc = pm.attachedCC;
        _letGo = Util.Alive(cc) ? cc.transform.position : _from;
        Plugin.L.LogInfo($"Hook: she let go of the cord ({why}) after {_stateT:0.00} s, {Covered():0.0} m pulled; " +
                         $"flying on at {h.magnitude:0.0} m/s ({_v.y:0.0} m/s up).");
        Enter(State.Flight);
    }

    private static void Enter(State s)
    {
        _state = s;
        _stateT = 0f;
    }

    /// <summary>
    /// After our level Move in the air (DodgeMod's KeepFall): the game reads the last Move's vertical speed, ours, at the
    /// start of its next update. So its fastest fall takes in its own move's speed, and its zeroing of the fall speed
    /// is skipped once (useSavedVerticalVelocity, its own "keep the fall speed" count) while its own move really was
    /// taking her up or down.
    /// </summary>
    private static void KeepFall(PlayerMovement pm, float gameVy)
    {
        if (!pm.IsInAir || pm.LedgeGrab) return; // on the ground or hanging on a ledge it resets these itself
        if (gameVy < pm.attachedCCvelocity) pm.attachedCCvelocity = gameVy;
        float seen = pm.IsJumping ? gameVy : pm.attachedCCvelocity;
        if (Math.Abs(seen) >= Time.deltaTime && pm.useSavedVerticalVelocity < 1) pm.useSavedVerticalVelocity = 1;
    }

    /// <summary>Moves her; a wall in the way takes away the speed into it (along it she keeps going).</summary>
    private static CollisionFlags Push(CharacterController cc, Vector3 step, out bool stopped)
    {
        stopped = false;
        var before = cc.transform.position;
        var flags = cc.Move(step);
        if ((flags & CollisionFlags.Sides) == 0) return flags;
        var want = Flat(step);
        float len = want.magnitude;
        if (len < 1e-4f) return flags;
        var moved = Flat(cc.transform.position - before);
        if (Vector3.Dot(moved, want / len) < WallStop * len) stopped = true;
        float dt = Time.deltaTime;
        var along = moved / Math.Max(dt, 1e-4f);
        if (along.sqrMagnitude < Flat(_v).sqrMagnitude) _v = new Vector3(along.x, _v.y, along.z);
        return flags;
    }

    /// <summary>Her own walking paused (Reel) or back (the game's PlayerMovement.movementBlockers).</summary>
    private static void Walking(PlayerMovement pm, bool on)
    {
        try
        {
            if (on)
            {
                if (Util.Alive(_blocked) && Util.Alive(_blocker)) _blocked.AllowMovement(_blocker);
                _blocked = null;
                return;
            }
            if (!Util.Alive(pm) || Util.Alive(_blocked)) return;
            if (!Util.Alive(_blocker))
            {
                _blocker = new GameObject("MeleeOverhaul.HookCordPull");
                UnityEngine.Object.DontDestroyOnLoad(_blocker);
                _blocker.hideFlags = HideFlags.HideAndDontSave;
            }
            pm.UnallowMovement(_blocker);
            _blocked = pm;
        }
        catch (Exception e) { Util.Warn("hook-zip-walk", e); }
    }

    private static float Gravity() => Physics.gravity.y * 2f; // the game falls at twice Unity's gravity

    private static Vector3 Center(CharacterController cc) =>
        cc.transform.position + cc.transform.rotation * cc.center;

    private static float Covered()
    {
        var pm = Refs.Movement;
        var cc = Util.Alive(pm) ? pm.attachedCC : null;
        return Util.Alive(cc) ? Flat(cc.transform.position - _from).magnitude : 0f;
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
}
