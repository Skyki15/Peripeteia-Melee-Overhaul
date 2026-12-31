using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The Sabre's stab (Attack.StabTick) carries her forward, on the ground and in mid-air (1.5.8, the user's wish): the
/// way she looks, level, a burst that slows down; further the longer the stab was charged, up to as far as the Katana's
/// dash cut. The game's strike lasts as long as the dash (Combo.CutSpeed), so the blade is sharp all the way; her arms
/// are stretched out after Seconds and stay so (ComboStab). It ends early when the blade hits
/// something, sticks in a wall (it leaves her hand then) or a wall is in her way. Her own walking and the game's fall
/// go on meanwhile.
/// </summary>
internal static class StabDash
{
    public const float Seconds = 0.2f;                       // game time: her arms' thrust, and a tap's dash
    private const float FullSeconds = 0.28f;                 // the fully charged dash (the time of the Katana's)
    public const float LongestSeconds = FullSeconds + 0.05f; // (until it can't hit anybody any more)
    private const float TapDistance = 3f, FullDistance = 8f; // metres: a tap, fully charged (1 and 2 at first: too short for the user)
    // The game's blade meets things only in the physics steps, 50 a second. It's 1.2 m long and moves along its own line, so
    // if she goes no further than this between two steps it can't jump past anyone (metres; she would after a long frame),
    // and hardly at all until the first one, for whoever stands right in front of her.
    private const float MostPerStep = 1f, MostAtFirst = 0.2f;

    private static bool _on, _swinging, _air;
    private static float _startedAt, _seconds, _distance, _done;
    private static float _stepAt, _stepLeft; // the last physics step, and how far she may still go until the next (metres)
    private static Vector3 _dir, _from;
    private static int _logs;

    /// <summary>How long the dash takes (seconds) with that charge (0..1).</summary>
    private static float SecondsFor(float charge) => Mathf.Lerp(Seconds, FullSeconds, charge);

    private const float QuickTap = 0.25f, FullCharge = 0.97f; // charge: up to the first it's a quick tap (hers: 7 to 23 %), from the second on a full one

    /// <summary>What this stab does to whoever it hits (the user's numbers, 2026-12-30): StabDamage for a quick tap, up to StabFullDamage.</summary>
    public static float Damage(PlayerShootScript s)
    {
        float charge = Util.Alive(s) ? Mathf.Clamp01(s.swingMultiplier) : 0f;
        return Mathf.Round(Mathf.Lerp(Plugin.StabDamage.Value, Plugin.StabFullDamage.Value, Mathf.InverseLerp(QuickTap, FullCharge, charge)));
    }

    /// <summary>The Sabre's SwingSpeed for a strike as long as the dash (the game's stab takes 1 / (2 x (1 + charge) x it)).</summary>
    public static float SwingSpeed(PlayerShootScript s)
    {
        float charge = Mathf.Clamp01(s.meleeAttack ? s.swingMultiplier : s.swingStrength);
        return 1f / (SecondsFor(charge) * 2f * (1f + charge));
    }

    /// <summary>PlayerMovement.Update postfix: after the game's own move.</summary>
    public static void AfterMove(PlayerMovement pm)
    {
        if (!Refs.InLevel || Refs.Movement.Pointer != pm.Pointer) return;
        var s = Refs.Shooter;
        bool swinging = Util.Alive(s) && s.isSwinging && s.stab && Attack.Stabbing;
        bool starts = swinging && !_swinging;
        _swinging = swinging;
        if (!_on && !starts) return;

        var cc = pm.attachedCC;
        float dt = Time.deltaTime;
        if (!Util.Alive(cc) || dt <= 0f) return; // (paused)
        if (starts)
        {
            if (pm.LedgeGrab || pm.noMovement || !pm.canMove || Refs.Busy() || Refs.Health.dead) return;
            _on = true;
            _startedAt = Time.time - dt; // (it moves her in this frame already)
            _distance = Mathf.Lerp(TapDistance, FullDistance, s.swingMultiplier);
            _seconds = SecondsFor(s.swingMultiplier);
            _done = 0f;
            _stepAt = Time.fixedTime;
            _stepLeft = MostAtFirst;
            _dir = Special.ViewForward(pm);
            _from = cc.transform.position;
            _air = pm.IsInAir;
        }

        var sabre = Block.DrawnSabre();
        string why = sabre is null ? "the sabre left her hand"
                   : sabre.objectsTouched > 0 ? "the blade hit something"
                   : !swinging ? "the thrust is over"
                   : pm.LedgeGrab ? "she caught a ledge" : null;
        if (why is null)
        {
            // Fast first, slowing to nothing: this frame's part of the way, the same however long the frame is. (What
            // the limits hold back is caught up with in the next frames.)
            float left = 1f - Mathf.Clamp01((Time.time - _startedAt) / _seconds);
            float share = 1f - left * MathF.Sqrt(left);
            if (Time.fixedTime != _stepAt)
            {
                _stepAt = Time.fixedTime;
                _stepLeft = MostPerStep;
            }
            float way = Mathf.Clamp(_distance * (share - _done), 0f, _stepLeft);
            _stepLeft -= way;
            _done += way / _distance;
            var step = _dir * way;
            float gameVy = cc.velocity.y; // the game's own move this frame (gravity), before ours replaces it
            if (step.sqrMagnitude > 1e-10f)
            {
                if (Special.Push(cc, step + (pm.IsInAir ? Vector3.zero : Vector3.down * (2f * dt)))) why = "a wall in the way";
                Special.KeepFall(pm, gameVy);
            }
            if (why is null && left <= 0f) why = "done";
        }
        if (why is null) return;
        _on = false;
        if (_logs++ < 15)
            Plugin.L.LogInfo($"Sabre stab: dashed {Special.Flat(cc.transform.position - _from).magnitude:0.0} of {_distance:0.0} m " +
                             $"{(_air ? "in the air" : "on the ground")} ({why}).");
    }

    public static void Reset() => _on = _swinging = false;

    // ------------------------------------------------------------------ stuck in a wall

    private const float StuckDepth = 0.4f;  // metres of the blade in the wall, at most
    private const float StuckClear = 0.15f; // metres ahead of her eye: its pommel comes back no further than that
    private static float _tipAhead;         // the tip from the sabre's own place, along the blade (metres)

    /// <summary>Before the game's hit, the sabre still in her hand: how far along the blade its tip is.</summary>
    public static void BeforeHit(meleeWeapon sabre)
    {
        _tipAhead = 0f;
        var cp = Refs.Cam;
        if (!Util.Alive(cp) || !Util.Alive(cp.WeaponSlot) || !Carry.TipInSlot(out var tip)) return;
        var t = sabre.transform;
        _tipAhead = Vector3.Dot(cp.WeaponSlot.position + cp.WeaponSlot.rotation * tip - t.position, t.up);
    }

    /// <summary>
    /// The sabre stuck in a wall. The game leaves it where it was when it touched, and 0.2 m deeper: that can be up to the
    /// hilt, as the blade is fast with the dash and already out in front of her in the stance (close to a wall it's in it
    /// before the thrust starts). It's drawn back out then, so there's enough of it to stand on. Returns how deep it was
    /// (metres), 0 if that couldn't be found.
    /// </summary>
    public static float Stuck(meleeWeapon sabre, Collider wall, out float now)
    {
        now = 0f;
        var cp = Refs.Cam;
        if (_tipAhead < 0.5f || !Util.Alive(wall) || !Util.Alive(cp) || !Util.Alive(cp.WeaponSlot)) return 0f;
        var t = sabre.transform;
        var way = t.up;
        // Along the blade onto the wall, from a bit behind her eye.
        float eye = Vector3.Dot(Combo.EyeWorld(cp.WeaponSlot.parent) - t.position, way);
        if (!HookCord.RayOnto(wall, t.position + way * (eye - 0.3f), way, 4f, out var hit)) return 0f;
        float depth = now = _tipAhead - Vector3.Dot(hit.point - t.position, way);
        float back = Math.Min(depth - StuckDepth, -eye - StuckClear);
        if (back <= 0f) return depth;
        t.position -= way * back;
        now = depth - back;
        return depth;
    }
}
