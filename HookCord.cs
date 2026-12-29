using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// The hook's cord (Plugin.HookWeapons; the user's wish 2026-11-29, after Sanford's hook in Madness Combat 9).
///
/// Hold the block key with the hook drawn: the hook leaves her hand and she swings it round on its cord in loops on
/// her right side (her arm held forward and low, the hand circling with it; on letting go it swings up into a full
/// stretch ahead, and pulls back for the yank: Combo.HookArm, after the user's photos). Let go: it flies out where
/// the crosshair points, the cord paying out from her hand; the longer she whirled it (the charge, up to
/// ChargeTime), the farther and faster: from QuickRange/QuickSpeed when let go at once to FullRange/FullSpeed fully
/// charged (the user's wish, 2026-11-29: the range was always the same; Plugin's fixed [Hook] values, briefly Mod
/// Configurator settings). Whoever it hits takes damage on the limb it caught, as much as it was charged (QuickDamage to
/// FullDamage; the user's wish, 2026-11-29, replacing a kill on every hit). Only if that kills them (or the hook
/// caught someone already dead) is the body yanked through the air to her feet (the limbs' rigidbodies driven toward
/// her, on the game's dragging layer, as when the player drags a body); someone still alive just takes the hit.
/// Machines take the hit too but are never pulled. A wall, the floor or a prop: the hook clashes on it (the game's
/// own impact for that surface and a clang, as for a slash) and bounces off. After a pull, a hit, a miss or a bounce
/// it flies back into her hand. (Knocking them out instead, with the game's FallDown(die: false) and WakeUp, was
/// tried first: an enemy got up where it had been hooked, its own object having stayed there while the ragdoll flew.)
///
/// The flying hook is a copy of the hook's model (Items.Hook.Model.PartsFor: Melee Overhaul's own, or Model Replacer's
/// if a modder gave the Hook one, else a copy of the hook's own meshes); the one in her hand is hidden meanwhile. The cord is a thin tube from her hand
/// to the ring at the bottom of the handle, built every frame just before drawing (after all posing), in the hook's
/// own rope material when its model has one (the wraps). In first person her hand is drawn through the game's
/// first-person field of view, so the cord starts where her hand is seen (the same mapping as the block sparks).
/// </summary>
internal static class HookCord
{
    private enum Phase { Idle, Spin, Fly, Bounce, Pull, Return }

    // The swing: the circle's radius grows to SpinRadius (the cord paying out), its speed to SpinRate turns a second.
    // Her hand is held low and forward (Combo's hook arm), so the circle sits well out to her right.
    private const float SpinRadiusStart = 0.3f, SpinRadius = 0.65f, SpinPayOut = 0.3f;
    private const float SpinRateStart = 0.6f, SpinRate = 2.0f, SpinRamp = 0.5f;
    private const float SpinSide = 0.35f;        // the circle's centre to the right of her hand (metres)
    // The charge: whirled for ChargeTime it's fully charged. After the first build-up (SpinRamp, or half the charge
    // time if that's shorter) it keeps winding up to SpinRateCharged turns a second, its woosh louder and higher, so
    // the charge can be seen and heard.
    private const float SpinRateCharged = 2.5f;
    // The throw: QuickRange at QuickSpeed when let go at once, up to FullRange at FullSpeed fully charged; the hit's
    // damage grows the same way, QuickDamage to FullDamage (Plugin's fixed [Hook] values, the user's tuned ones).
    private static float QuickRange => Plugin.HookQuickRange.Value;
    private static float QuickSpeed => Plugin.HookQuickSpeed.Value;
    private static float ChargeTime => Math.Max(0.05f, Plugin.HookChargeTime.Value);
    private static float FullRange => Plugin.HookFullRange.Value;
    private static float FullSpeed => Plugin.HookFullSpeed.Value;
    private static float QuickDamage => Plugin.HookQuickDamage.Value;
    private static float FullDamage => Plugin.HookFullDamage.Value;
    private const float ClashFade = 12f;          // the clash's sound fades to its quietest this far from her
    // The throw and the catch, along the path of the hook's head (it flies head first). People are caught within
    // HitRadius of it; the rest of the world (walls, the floor, puddles, props) only stops it within WorldRadius.
    private const float HitRadius = 0.18f, WorldRadius = 0.05f;
    // A wall or the floor: the hook clashes on it (the game's own impact for that surface, a clang) and bounces off
    // it for BounceTime, up to BounceDistance, tipping BounceTurn degrees away from it, before it flies back.
    private const float BounceTime = 0.14f, BounceDistance = 0.5f, BounceTurn = 70f;
    // The throw starts from her hand; the hook seen whips from where it was on its circle onto that line meanwhile.
    private const float LaunchBlend = 0.1f;
    // The pull: the body flies to a point in front of her, at most PullTimeMax seconds.
    private const float PullTimeMax = 1.4f, PullStop = 1.3f;
    // It also ends once the body is PastHer metres beyond her hand along the way it came, or hasn't come StuckGain
    // closer for StuckTime (caught on something). Let go, no limb flies on faster than ReleaseMax (m/s).
    private const float PastHer = 0.5f, StuckGain = 0.1f, StuckTime = 0.4f, ReleaseMax = 6f;
    private const float ReturnTime = 0.22f;
    private const float CordRadius = 0.007f;

    private static Phase _phase = Phase.Idle;
    private static bool _keyWas;
    private static meleeWeapon _hook;
    private static readonly List<Renderer> Hidden = new();

    // The flying copy and the cord.
    private static GameObject _copy, _cordGo;
    private static Mesh _cordMesh;
    private static MeshRenderer _cordRenderer;
    private static Vector3 _ringLocal, _topLocal;  // the ring (bottom of the handle) and the hook's top, in the item's space
    private static string _copyFrom = "";

    // Phase state.
    private static float _phaseStart, _angle;
    private static int _turns;
    private static Vector3 _ring, _dir, _lastHand, _retFrom, _launchOffset;
    private static Vector3 _tip;                   // the flying hook's head: what strikes (the ring trails HookLength behind)
    private static Vector3 _lastY, _retY;          // the hook's long axis as last drawn, and as the return began
    private static Vector3 _bounceFrom, _bounceDir, _bounceAxis;
    private static float _bounceStart, _bounceDist;
    private static readonly AudioSource[] ClangVoices = new AudioSource[2];
    private static readonly AudioSource[] ImpactVoices = new AudioSource[2];
    private static float _flown;
    private static float _charge, _range = 12f, _speed = 28f; // this throw's charge (0..1), reach and speed (set at the throw)
    private static int _damage = 100;                          // and the damage its hit does
    private static readonly AudioSource[] ChopVoices = new AudioSource[2];
    private static HealthScript _target;
    private static HitBox _caught;
    private static Rigidbody _caughtRb;               // the limb the cord holds the body by (the caught one, or the one it hangs from)
    private static HitBox _holdBox;                   // and its hit box
    private static Vector3 _holdLocal, _holdLast;     // where the hook sits, in that limb's space; and where it was last seen
    private static Vector3 _pullLine;                 // the way the body first came (from it toward her)
    private static float _bestDist, _bestAt;          // the closest it has come so far, and when (time into the pull)
    private static bool _pullStarted;
    private static HitBoxes _boxes;
    private static bool _dragLayer;
    private static float _pullFrom;
    private static AudioSource _voice;
    // The block key pressed again while the hook flies (it pulls her after the body if the hit kills) and whether her
    // arm shows the cord pulling her (HookZip), with when that last changed.
    private static bool _zipAsked, _armReel;
    private static float _armSwitch = -10f;

    /// <summary>Her hand is busy with the cord (no slashes, no guard, no carry, no two-handed reload help).</summary>
    public static bool HandRaised => _phase != Phase.Idle;

    /// <summary>What her arm does for the cord (Combo.HookArm poses it).</summary>
    public enum Arm { None, Hold, Throw, Yank, Back }

    public static Arm ArmNow => _phase switch
    {
        Phase.Spin => Arm.Hold,
        Phase.Fly => Arm.Throw,
        Phase.Bounce => Arm.Throw, // her arm stays stretched out (the bounce keeps the throw's start time)
        Phase.Pull => _armReel ? Arm.Throw : Arm.Yank, // pulled along herself: her arm stretched out after the cord
        Phase.Return => Arm.Back,
        _ => Arm.None,
    };

    /// <summary>Seconds (game time) since her arm's move began.</summary>
    public static float ArmTime => Time.time - Math.Max(_phaseStart, _armSwitch);

    /// <summary>The body on the cord while it's being pulled in: where the hook holds it.</summary>
    public static bool PullAnchor(out Vector3 at)
    {
        at = default;
        if (_phase != Phase.Pull || !Util.Alive(_target) || !Holdable(_caughtRb) && !Rehold()) return false;
        at = HoldPoint();
        return true;
    }

    /// <summary>The hook's turn on its circle (radians: 0 at the top, going forward over it) and how far it's built up (0..1).</summary>
    public static float SpinAngle => _angle;
    public static float SpinAmount => _phase == Phase.Spin ? Mathf.SmoothStep(0f, 1f, (Time.time - _phaseStart) / SpinPayOut) : 0f;

    /// <summary>How charged the throw would be if let go now (0..1), or -1 while she isn't whirling it.</summary>
    public static float SpinCharge => _phase == Phase.Spin ? Charge(Time.time - _phaseStart) : -1f;

    /// <summary>How long the hook takes to fly back into her hand.</summary>
    public static float ReturnSeconds => ReturnTime;

    // ------------------------------------------------------------------ every frame (Update, from Block.Tick)

    /// <summary>
    /// <paramref name="hook"/>: the drawn hook (null if no hook is drawn); <paramref name="allowed"/>: she may use it
    /// now (in a level, alive, not busy, inventory closed, not reloading the left pistol).
    /// </summary>
    public static void Tick(bool keyHeld, meleeWeapon hook, bool allowed)
    {
        bool pressed = keyHeld && !_keyWas;
        _keyWas = keyHeld;

        if (_phase == Phase.Idle)
        {
            if (pressed && allowed && hook is not null) Begin(hook);
            return;
        }
        // The hook left her hands (put away, dropped, another weapon), or the level/she is gone: stop.
        if (hook is null || !Util.Alive(_hook) || hook.Pointer != _hook.Pointer || !Refs.InLevel || Refs.Health.dead)
        {
            Reset("the hook isn't in her hands any more");
            return;
        }
        float dt = Time.deltaTime;
        switch (_phase)
        {
            case Phase.Spin:
                if (!keyHeld) Throw();
                break;
            case Phase.Fly:
                if (pressed) _zipAsked = true; // pressed again in flight: should it kill, she goes after the body at once
                FlyStep(dt);
                break;
            case Phase.Bounce:
                if (Time.time - _bounceStart >= BounceTime) StartReturn();
                break;
            case Phase.Pull:
                if (pressed || _zipAsked)
                {
                    _zipAsked = false;
                    TryZip();
                }
                PullStep();
                break;
            case Phase.Return:
                if (Time.time - _phaseStart >= ReturnTime) Finish();
                break;
        }
        bool reel = _phase == Phase.Pull && HookZip.Reeling;
        if (reel != _armReel)
        {
            _armReel = reel;
            _armSwitch = Time.time;
        }
    }

    /// <summary>The block key again while a body is pulled in: the cord pulls her toward it too (HookZip).</summary>
    private static void TryZip()
    {
        if (HookZip.Active || !PullAnchor(out var at)) return;
        if (HookZip.Start(at, NameOf(_target))) Woosh(1f, 1.2f);
    }

    /// <summary>Saves, loads, leaving the level: everything back the way it was.</summary>
    public static void Reset(string why)
    {
        if (_phase != Phase.Idle) Plugin.L.LogInfo($"Hook: stopped ({why}).");
        HookZip.Stop(why);
        _zipAsked = _armReel = false;
        EndPull(false);
        ShowHook();
        Destroy();
        _phase = Phase.Idle;
        _hook = null;
    }

    // ------------------------------------------------------------------ the phases

    private static void Begin(meleeWeapon hook)
    {
        _hook = hook;
        if (!BuildCopy(hook))
        {
            Plugin.L.LogWarning("Hook: no model to swing (no meshes on the hook).");
            _hook = null;
            return;
        }
        HideHook();
        _phase = Phase.Spin;
        _phaseStart = Time.time;
        _angle = 0f;
        _lastY = Vector3.zero;
        _turns = 0;
        Plugin.L.LogInfo($"Hook: swinging it on its cord (the flying hook: {_copyFrom}).");
    }

    /// <summary>
    /// The throw starts from her hand (held out in front of her, about waist high), not from where the hook was on its
    /// circle: let go at the bottom of the circle, the hook was a hand's breadth above the floor, caught on a puddle or
    /// the floor right beside her and came straight back, as if it hadn't been thrown (the user's video, 2026-11-29).
    /// The hook seen still leaves from its place on the circle and joins the throw's line within LaunchBlend.
    /// </summary>
    private static void Throw()
    {
        // The charge: how long she whirled it (game time, as the spin itself: slow motion charges as slowly as it spins).
        float spun = Time.time - _phaseStart;
        _charge = Charge(spun);
        _range = Mathf.Lerp(QuickRange, FullRange, _charge);
        _speed = Mathf.Lerp(QuickSpeed, FullSpeed, _charge);
        _damage = Math.Max(1, Mathf.RoundToInt(Mathf.Lerp(QuickDamage, FullDamage, _charge)));
        var start = ThrowOrigin();
        var shooter = Refs.Shooter;
        Vector3 aim;
        if (Util.Alive(shooter) && Pistols.CrosshairRay(shooter, out var ray))
            aim = Pistols.CrosshairPoint(shooter, ray, _range + 2f, out _);
        else
        {
            var cam = Camera.main;
            aim = Util.Alive(cam) ? cam.transform.position + cam.transform.forward * _range : start + Vector3.forward;
        }
        _dir = aim - start;
        if (_dir.sqrMagnitude < 0.01f) _dir = Camera.main is { } c && Util.Alive(c) ? c.transform.forward : Vector3.forward;
        _dir.Normalize();
        // Its head leaves her hand, the ring trailing behind it; seen, the ring starts where it was last drawn on
        // its circle (_ring) and joins the line.
        _tip = start;
        _launchOffset = _ring - (_tip - _dir * HookLength());
        if (_launchOffset.sqrMagnitude > 4f) _launchOffset = Vector3.zero; // not drawn on it yet: straight from her hand
        _flown = 0f;
        _zipAsked = false;
        _phase = Phase.Fly;
        _phaseStart = Time.time;
        try { EnemyGuard.AttackStarts(_range + 1f, true); }
        catch (Exception e) { Util.Warn("enemy-guard", e); }
        Woosh(0.8f + 0.2f * _charge, 0.9f + 0.1f * _charge);
        Plugin.L.LogInfo($"Hook: thrown from her hand toward a point {(aim - start).magnitude:0.0} m away after {spun:0.00} s of whirling " +
                         $"(charge {_charge * 100f:0} %: it flies {_range:0.0} m at most, {_speed:0} m/s, {_damage} damage).");
    }

    /// <summary>How charged the throw is after <paramref name="spun"/> seconds of whirling (0 let go at once, 1 at ChargeTime).</summary>
    private static float Charge(float spun) => Mathf.Clamp01(spun / ChargeTime);

    /// <summary>Where the throw starts: her right hand (the real one, not where first person draws it).</summary>
    private static Vector3 ThrowOrigin()
    {
        var hand = Carry.RightHand;
        if (hand is not null) return hand.position;
        var cam = Camera.main;
        if (Util.Alive(cam))
        {
            var view = cam.transform;
            return view.position + Flat(view.forward) * 0.45f + Vector3.down * 0.35f;
        }
        return _lastHand;
    }

    /// <summary>Where the flying hook's ring is seen: behind its head on the throw's line, after the short whip off its circle.</summary>
    private static Vector3 FlySeen()
    {
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.time - _phaseStart) / LaunchBlend));
        return _tip - _dir * HookLength() + _launchOffset * (1f - k);
    }

    /// <summary>The hook from its ring (the bottom of the handle) to its top (metres).</summary>
    private static float HookLength() => Math.Max(0.05f, (_topLocal - _ringLocal).magnitude);

    private static void FlyStep(float dt)
    {
        if (dt <= 0f) return;
        // The last step stops exactly at the throw's reach.
        float step = Math.Min(_speed * dt, Math.Max(0f, _range - _flown));
        var from = _tip;
        var to = _tip + _dir * step;
        if (step > 0f && Catch(from, to, out var col, out var point))
        {
            _tip = point;
            OnHit(col, point);
            return;
        }
        _tip = to;
        _flown += step;
        if (_flown >= _range - 1e-3f || (_tip - _lastHand).magnitude >= _range)
        {
            Plugin.L.LogInfo($"Hook: missed (nothing caught within {_range:0.0} m).");
            StartReturn();
        }
    }

    /// <summary>
    /// The first thing on the hook's way: spheres along it, every StepLength, overlapping each other so nothing slips
    /// between them. (Physics.SphereCastAll is stripped from this game.) A person within HitRadius is caught first,
    /// even where a wall or the floor is as near (someone against a wall, or lying down); anything else stops the
    /// hook only within WorldRadius. She herself, the hook in her hand and the rest of what she carries never count.
    /// </summary>
    private static bool Catch(Vector3 from, Vector3 to, out Collider found, out Vector3 point)
    {
        found = null;
        point = to;
        var d = to - from;
        float len = d.magnitude;
        if (len < 1e-4f) return false;
        int mask = Util.Alive(Refs.Shooter) ? (int)Refs.Shooter.ignoreLayers : ~0;
        int steps = Math.Max(1, (int)Math.Ceiling(len / StepLength));
        for (int s = 1; s <= steps; s++)
        {
            var p = from + d * (s / (float)steps);
            foreach (var col in Physics.OverlapSphere(p, HitRadius, mask, QueryTriggerInteraction.Ignore))
            {
                if (!Util.Alive(col) || Own(col) || !IsPerson(col.GetComponentInParent<HealthScript>())) continue;
                found = col;
                point = p;
                return true;
            }
            foreach (var col in Physics.OverlapSphere(p, WorldRadius, mask, QueryTriggerInteraction.Ignore))
            {
                if (!Util.Alive(col) || Own(col)) continue;
                found = col;
                point = p;
                return true;
            }
        }
        return false;
    }

    private const float StepLength = 0.15f;

    /// <summary>Her own body, the hook in her hand, or anything else under the player (the left-hand pistol).</summary>
    private static bool Own(Collider col)
    {
        var t = col.transform;
        if (Util.Alive(Refs.Movement) && t.IsChildOf(Refs.Movement.transform)) return true;
        if (Util.Alive(_hook) && t.IsChildOf(_hook.transform)) return true;
        var hs = col.GetComponentInParent<HealthScript>();
        return Util.Alive(hs) && (hs.isPlayer || (Util.Alive(Refs.Health) && hs.Pointer == Refs.Health.Pointer));
    }

    /// <summary>A person or a machine to fight (not a crate or a camera with health).</summary>
    private static bool IsPerson(HealthScript hs) => Util.Alive(hs) && (hs.enemy || Util.Alive(hs.enemyC));

    /// <summary>
    /// The hook's chop into flesh: the game plays the weapon's chopSound when a melee weapon hits someone
    /// (meleeWeapon.OnCollisionEnter). On our own sources, fainter the farther away, as the clash.
    /// </summary>
    private static void Chop(float far)
    {
        try
        {
            var chop = Util.Alive(_hook) && Util.Alive(_hook.chopSound) ? _hook.chopSound : null;
            if (chop is null) return;
            float volume = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(far / ClashFade));
            Block.PlayLayered(ChopVoices, "HookChop", _hook.Audio, chop, volume, UnityEngine.Random.Range(0.94f, 1.06f));
        }
        catch (Exception e) { Util.Warn("hook-chop", e); }
    }

    /// <summary>The player as the dealer of the hook's damage: the game credits her (kills: HealthScript.playerKill).</summary>
    private static Transform Dealer()
    {
        var hub = GameObjects.Instance;
        return Util.Alive(hub) && Util.Alive(hub.playerTransform) ? hub.playerTransform
             : Util.Alive(Refs.Movement) ? Refs.Movement.transform : null;
    }

    /// <summary>
    /// A breakable (crates, bottles, lamps, barrels: the game's damageScript on the struck collider) takes the hook's
    /// slash damage, as a slash does (the user's wish, 2026-11-29): exactly the game's own steps for a melee weapon
    /// striking one (meleeWeapon.OnCollisionEnter): its hit effect on the contact, takeDamage (not explosive, dealt by
    /// her), setBaseLayer. At no hit points left the game breaks it apart itself. Returns a note for the log.
    /// </summary>
    private static string Smash(Collider col, Vector3 contact, Vector3 normal)
    {
        try
        {
            var ds = col.GetComponent<damageScript>();
            if (!Util.Alive(ds)) return "";
            int before = ds.CurrentHitPoints;
            int damage = Math.Max(1, (int)Plugin.HookHitDamage.Value); // a Hook slash's damage
            ds.damageEffect(contact, normal);
            ds.takeDamage(damage, false, Dealer());
            ds.setBaseLayer();
            int after = Util.Alive(ds) ? ds.CurrentHitPoints : 0;
            return $", breakable: {damage} damage, HP {before} -> {after}{(after <= 0 ? " (broken)" : "")}";
        }
        catch (Exception e)
        {
            Util.Warn("hook-breakable", e);
            return ", breakable: failed";
        }
    }

    // ------------------------------------------------------------------ the clash on a wall or the floor

    /// <summary>
    /// The hook's head struck a wall, the floor or a prop (the user's wish, 2026-11-29: the throw should clash on it,
    /// like a slash does). As the game does when a melee weapon strikes something that isn't a person
    /// (meleeWeapon.OnCollisionEnter): the struck surface's sound material (its FootstepEmitter, per triangle on a
    /// mesh) gives FootstepController's impact effects for it (dust and chips on stone, sparks on metal, a splash on
    /// water), each played once on the contact, facing out of the surface; and the weapon's ding. Both sounds play
    /// on our own sources (the game's 3D ones can't be heard here, as for the block), fainter the farther away.
    /// A breakable takes the slash's damage (Smash). Then the hook bounces off.
    /// </summary>
    private static void Clash(Collider col, Vector3 tip)
    {
        var contact = tip;
        var normal = -_dir;
        int triangle = -1;
        bool touched = ContactOn(col, tip, out var hit);
        if (touched)
        {
            contact = hit.point;
            normal = hit.normal;
            triangle = hit.triangleIndex;
        }
        if (normal.sqrMagnitude < 1e-6f) normal = -_dir;
        normal.Normalize();

        int surface = 0, effects = 0;
        AudioClip impact = null;
        try
        {
            surface = SurfaceOf(col, triangle);
            var fc = Refs.Surfaces;
            if (Util.Alive(fc))
            {
                var pools = fc.GetEffects(surface);
                if ((pools == null || pools.Length == 0) && surface != 0) pools = fc.GetEffects(0);
                if (pools != null)
                {
                    var rot = Quaternion.LookRotation(normal);
                    for (int i = 0; i < pools.Length; i++)
                    {
                        var pool = pools[i];
                        if (!Util.Alive(pool)) continue;
                        var fx = pool.next(contact, rot);
                        if (!Util.Alive(fx)) continue;
                        effects++;
                        var clip = Block.TakeSound(fx);
                        if (impact is null) impact = clip;
                    }
                }
            }
        }
        catch (Exception e) { Util.Warn("hook-clash-effect", e); }
        string smashed = Smash(col, contact, normal);

        float far = (contact - _lastHand).magnitude;
        float volume = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(far / ClashFade));
        float pitch = UnityEngine.Random.Range(0.92f, 1.05f);
        var clang = Util.Alive(_hook) && Util.Alive(_hook.dingSound) ? _hook.dingSound : null;
        try
        {
            var like = Util.Alive(_hook) ? _hook.Audio : null;
            if (clang is not null) Block.PlayLayered(ClangVoices, "HookClang", like, clang, volume, pitch);
            if (impact is not null) Block.PlayLayered(ImpactVoices, "HookImpact", like, impact, volume * 1.2f, pitch);
        }
        catch (Exception e) { Util.Warn("hook-clash-sound", e); }

        Plugin.L.LogInfo($"Hook: clashed on '{col.name}' (layer {col.gameObject.layer}, {far:0.0} m away, surface {surface}, " +
                         $"{effects} effect(s), sounds {(clang is null ? "-" : clang.name)} + {(impact is null ? "-" : impact.name)}" +
                         $"{(touched ? "" : ", no contact ray")}{smashed}), not a person: it bounces off and comes back.");
        StartBounce(contact, normal);
    }

    /// <summary>
    /// Where the head met <paramref name="col"/>: a ray along the throw onto it, else (a graze along the floor) one
    /// straight down onto it. The game's melee does the same for the surface's triangle on a mesh.
    /// </summary>
    private static bool ContactOn(Collider col, Vector3 tip, out RaycastHit best)
    {
        if (RayOnto(col, tip - _dir * 0.6f, _dir, 0.9f, out best)) return true;
        return RayOnto(col, tip + Vector3.up * 0.3f, Vector3.down, 0.6f, out best);
    }

    /// <summary>The nearest place on <paramref name="col"/> along a ray.</summary>
    internal static bool RayOnto(Collider col, Vector3 from, Vector3 way, float reach, out RaycastHit best)
    {
        best = default;
        var hits = Physics.RaycastAll(from, way, reach, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null) return false;
        float d = float.MaxValue;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            var h = hits[i];
            if (h.distance >= d || !Util.Alive(h.collider) || h.collider.Pointer != col.Pointer) continue;
            d = h.distance;
            best = h;
            found = true;
        }
        return found;
    }

    /// <summary>The struck surface's sound material (0 if it has none), as the game reads it for a melee hit.</summary>
    private static int SurfaceOf(Collider col, int triangle)
    {
        var emitter = col.GetComponent<FootstepEmitter>() ?? col.GetComponentInParent<FootstepEmitter>();
        if (!Util.Alive(emitter)) return 0;
        try { return emitter.getAssignedSound(triangle >= 0 ? triangle : 0); }
        catch
        {
            try { return emitter.assignedSound; }
            catch { return 0; }
        }
    }

    /// <summary>Off the surface: back along the reflected throw, lifted out of it, shorter where something is in the way.</summary>
    private static void StartBounce(Vector3 contact, Vector3 normal)
    {
        _bounceFrom = FlySeen();
        var away = Vector3.Reflect(_dir, normal) + normal * 0.5f;
        _bounceDir = away.sqrMagnitude > 1e-6f ? away.normalized : normal;
        // Turning about this axis tips the head out of the surface (toward its normal).
        _bounceAxis = Vector3.Cross(_dir, normal);
        if (_bounceAxis.sqrMagnitude < 1e-6f) _bounceAxis = Vector3.Cross(_dir, Vector3.up);
        if (_bounceAxis.sqrMagnitude < 1e-6f) _bounceAxis = Vector3.right;
        _bounceAxis.Normalize();
        _bounceDist = BounceDistance;
        try
        {
            var hits = Physics.RaycastAll(contact + normal * 0.05f, _bounceDir, BounceDistance + 0.1f, ~0, QueryTriggerInteraction.Ignore);
            if (hits != null)
                for (int i = 0; i < hits.Length; i++)
                {
                    var h = hits[i];
                    if (!Util.Alive(h.collider) || Own(h.collider)) continue;
                    _bounceDist = Math.Min(_bounceDist, Math.Max(0f, h.distance - 0.1f));
                }
        }
        catch (Exception e) { Util.Warn("hook-bounce", e); }
        _bounceStart = Time.time;
        _phase = Phase.Bounce; // _phaseStart stays the throw's: her arm keeps its stretch
    }

    private static void OnHit(Collider col, Vector3 point)
    {
        var hs = col.GetComponentInParent<HealthScript>();
        var hb = col.GetComponent<HitBox>() ?? col.GetComponentInParent<HitBox>();
        if (!IsPerson(hs))
        {
            Clash(col, point);
            return;
        }

        string name = NameOf(hs);
        bool wasDead = hs.dead;
        int hpBefore = hs.HP;
        bool mechanical = hs.IsMechanical || Util.Alive(hs.tankscript);
        var dealer = Dealer();
        int damage = _damage;
        if (!wasDead)
        {
            // Iskander's guard (EnemyGuard): half the damage, or none and the hook bounces off his sword.
            var guard = EnemyGuard.Meets(hs);
            if (guard == Guarded.Perfect)
            {
                Plugin.L.LogInfo($"Hook: bounces off the sword of '{name}'.");
                StartBounce(point, -_dir);
                return;
            }
            if (guard == Guarded.Normal) damage = Math.Max(1, (int)(damage * Plugin.BladeBlockLets.Value));
            try
            {
                // The hit, on the limb it caught (its blood, armour and limb damage there), as hard as the throw was
                // charged. No headshot bonus, so the damage is what the charge says. Not fire, so it lands at once.
                Patches.OnGuard = guard == Guarded.Normal;
                if (Util.Alive(hb)) hb.dodmg(damage, dealer, false, false, false, true);
                else hs.TakeDMG(false, damage, dealer, false, false);
            }
            catch (Exception e) { Util.Warn("hook-damage", e); }
            finally { Patches.OnGuard = false; }
        }
        bool killed = !wasDead && hs.dead;
        // Only a body comes along: one this hit killed, or one it caught already dead. Never a machine.
        bool pull = !mechanical && hs.dead;
        float far = (point - _lastHand).magnitude;
        Plugin.L.LogInfo($"Hook: caught '{name}' by '{(Util.Alive(hb) ? hb.name : col.name)}' {far:0.0} m away; " +
                         (wasDead ? "already dead" : $"{damage} damage (charge {_charge * 100f:0} %), HP {hpBefore} -> {hs.HP}") +
                         (mechanical ? (killed ? ", destroyed" : "") + ", a machine: not pulled"
                          : killed ? ", killed: the body is pulled in" : wasDead ? ": the body is pulled in" : ", still alive: not pulled") + ".");
        if (!wasDead) Chop(far);
        if (!pull)
        {
            StartReturn();
            return;
        }

        _target = hs;
        _caught = hb;
        _boxes = hs.hitboxes;
        // The limb it holds the body by. At death the game switches off the right forearm (it holds the gun's joint:
        // IKControl.DestroyJoints), and a cut-off limb is shrunk to nothing: such a limb no longer moves with the body,
        // so the cord holds the limb it hangs from instead. (Holding the switched-off forearm, the pull aimed at a point
        // the body never reached and flung it off for the whole pull: the user's video, 2026-12-09.)
        var first = Util.Alive(hb) ? hb.attachedRB : col.attachedRigidbody;
        var hold = HoldFor(hb, first, point);
        if (hold is null)
        {
            Plugin.L.LogInfo($"Hook: no limb of '{name}' to hold the body by: not pulled.");
            _target = null;
            _caught = null;
            _boxes = null;
            StartReturn();
            return;
        }
        if (!Util.Alive(first) || hold.Pointer != first.Pointer) LogHold(first, hold);
        HoldBy(hold, point);
        _pullFrom = (point - _lastHand).magnitude;
        _pullStarted = false;
        if (Util.Alive(_boxes))
        {
            try
            {
                _boxes.setDraggingLayer(true); // as when the player drags a body
                _dragLayer = true;
            }
            catch (Exception e) { Util.Warn("hook-drag-layer", e); }
        }
        _phase = Phase.Pull;
        _phaseStart = Time.time;
        Woosh(0.8f, 0.8f);
    }

    /// <summary>The body flies to her: every limb's rigidbody steered toward a point in front of her, lifted at first.</summary>
    private static void PullStep()
    {
        float t = Time.time - _phaseStart;
        if (!Util.Alive(_target))
        {
            StartReturn();
            return;
        }
        if (!Holdable(_caughtRb) && !Rehold())
        {
            Plugin.L.LogInfo($"Hook: no limb of '{NameOf(_target)}' left to hold the body by: let go after {t:0.00} s.");
            EndPull(true);
            StartReturn();
            return;
        }
        var cam = Camera.main;
        var view = Util.Alive(cam) ? cam.transform : Refs.Movement.transform;
        var fwd = Flat(view.forward);
        // In front of her, about hip height: from her hand (the third-person camera is metres behind her).
        var hand = Carry.RightHand;
        var from = hand is not null ? hand.position : view.position + Vector3.down * 0.4f;
        var dest = from + fwd * 1.0f + Vector3.down * 0.6f;
        var caught = HoldPoint();
        var to = dest - caught;
        float dist = to.magnitude;
        if (!_pullStarted)
        {
            _pullStarted = true;
            _pullLine = dist > 1e-4f ? to / dist : fwd;
            _bestDist = dist;
            _bestAt = t;
        }
        else if (dist < _bestDist - StuckGain)
        {
            _bestDist = dist;
            _bestAt = t;
        }
        string end = dist < PullStop ? ""
                   : Vector3.Dot(caught - from, _pullLine) > PastHer ? " (it went past her)"
                   : t - _bestAt > StuckTime ? " (it stopped coming)"
                   : t >= PullTimeMax ? " (time ran out)"
                   : null;
        if (end != null)
        {
            Plugin.L.LogInfo($"Hook: pulled '{NameOf(_target)}' {Math.Max(0f, _pullFrom - dist):0.0} m in {t:0.00} s{end}.");
            EndPull(true);
            StartReturn();
            return;
        }
        var dir = to / dist;
        float speed = Mathf.Clamp(dist * 5f, 5f, 16f);
        var want = dir * speed + Vector3.up * Mathf.Clamp(dist * 0.6f, 0f, 3.5f) * (t < 0.35f ? 1f : 0.4f);
        foreach (var rb in Bodies())
        {
            if (rb.isKinematic) continue;
            bool held = Util.Alive(_caughtRb) && rb.Pointer == _caughtRb.Pointer;
            rb.velocity = Vector3.Lerp(rb.velocity, want, held ? 0.6f : 0.3f);
        }
    }

    private static readonly List<Rigidbody> BodyList = new();

    /// <summary>The caught body's limbs (its hitboxes' rigidbodies), else the one that was hit.</summary>
    private static List<Rigidbody> Bodies()
    {
        BodyList.Clear();
        try
        {
            var list = Util.Alive(_boxes) ? _boxes.hitboxes : null;
            if (list is not null)
                for (int i = 0; i < list.Count; i++)
                {
                    var hb = list[i];
                    if (!Util.Alive(hb)) continue;
                    var rb = hb.attachedRB;
                    if (Holdable(rb)) BodyList.Add(rb); // not a limb the game switched off or cut off
                }
        }
        catch (Exception e) { Util.Warn("hook-bodies", e); }
        if (BodyList.Count == 0 && Holdable(_caughtRb)) BodyList.Add(_caughtRb);
        return BodyList;
    }

    /// <summary>
    /// A limb the cord can hold the body by and pull: there, switched on (at death the game switches off the right
    /// forearm, the one holding the gun's joint) and not cut off (the game shrinks a cut-off limb to nothing).
    /// </summary>
    private static bool Holdable(Rigidbody rb)
    {
        if (!Util.Alive(rb)) return false;
        try { return rb.gameObject.activeInHierarchy && rb.transform.localScale.sqrMagnitude > 1e-6f; }
        catch { return false; }
    }

    /// <summary>
    /// The limb to hold the body by, for one caught by <paramref name="box"/> (<paramref name="rb"/> its own body): that
    /// one if it can be held, else the limb it hangs from (up its joints), else the limb nearest <paramref name="near"/>.
    /// </summary>
    private static Rigidbody HoldFor(HitBox box, Rigidbody rb, Vector3 near)
    {
        if (Holdable(rb)) return rb;
        try
        {
            var b = Util.Alive(box) ? box : BoxOf(rb);
            for (int i = 0; i < 6 && Util.Alive(b); i++)
            {
                var joint = b.charjoint;
                var up = Util.Alive(joint) ? joint.connectedBody : null;
                if (!Util.Alive(up)) break;
                if (Holdable(up)) return up;
                b = BoxOf(up);
            }
        }
        catch (Exception e) { Util.Warn("hook-hold", e); }
        Rigidbody best = null;
        float bestD = float.MaxValue;
        foreach (var body in Bodies())
        {
            float d = (body.position - near).sqrMagnitude;
            if (d < bestD)
            {
                bestD = d;
                best = body;
            }
        }
        return best;
    }

    /// <summary>The caught body's hit box on <paramref name="rb"/>, if any.</summary>
    private static HitBox BoxOf(Rigidbody rb)
    {
        if (!Util.Alive(rb)) return null;
        try
        {
            var list = Util.Alive(_boxes) ? _boxes.hitboxes : null;
            if (list is not null)
                for (int i = 0; i < list.Count; i++)
                {
                    var hb = list[i];
                    if (Util.Alive(hb) && Util.Alive(hb.attachedRB) && hb.attachedRB.Pointer == rb.Pointer) return hb;
                }
        }
        catch (Exception e) { Util.Warn("hook-box", e); }
        return null;
    }

    /// <summary>Holds the body by <paramref name="rb"/>, the hook at <paramref name="point"/> (kept in that limb's space).</summary>
    private static void HoldBy(Rigidbody rb, Vector3 point)
    {
        _caughtRb = rb;
        _holdBox = BoxOf(rb);
        _holdLast = point;
        try { _holdLocal = rb.transform.InverseTransformPoint(point); }
        catch { _holdLocal = Vector3.zero; }
    }

    /// <summary>Where the hook holds the body now: on the limb it holds it by, as that one moves.</summary>
    private static Vector3 HoldPoint()
    {
        if (Holdable(_caughtRb))
        {
            try { _holdLast = _caughtRb.transform.TransformPoint(_holdLocal); }
            catch { }
        }
        return _holdLast;
    }

    /// <summary>The limb it held the body by can't be held any more (switched off or cut off since): the next one.</summary>
    private static bool Rehold()
    {
        if (!Util.Alive(_target)) return false;
        var was = _caughtRb;
        var hold = HoldFor(_holdBox, was, _holdLast);
        if (hold is null) return false;
        LogHold(was, hold);
        HoldBy(hold, _holdLast);
        return true;
    }

    private static void LogHold(Rigidbody was, Rigidbody now)
    {
        string why = "none there", what = "-";
        try
        {
            if (Util.Alive(was))
            {
                what = was.name;
                why = !was.gameObject.activeInHierarchy
                    ? "switched off by the game: at death it switches off the right forearm, the one holding the gun"
                    : "cut off";
            }
        }
        catch { }
        Plugin.L.LogInfo($"Hook: '{what}' can't hold the body ({why}); held by '{now.name}' instead.");
    }

    private static Vector3 Capped(Vector3 v, float max)
    {
        float m = v.magnitude;
        return m > max ? v * (max / m) : v;
    }

    /// <summary>The pull is over: slow the body down, off the dragging layer.</summary>
    private static void EndPull(bool landed)
    {
        if (Util.Alive(_target) && landed)
            foreach (var rb in Bodies())
                if (!rb.isKinematic) rb.velocity = Capped(rb.velocity * 0.35f, ReleaseMax);
        if (_dragLayer && Util.Alive(_boxes))
        {
            try { _boxes.setDraggingLayer(false); }
            catch (Exception e) { Util.Warn("hook-drag-layer", e); }
        }
        _dragLayer = false;
        _target = null;
        _caught = null;
        _caughtRb = null;
        _holdBox = null;
        _boxes = null;
    }

    private static void StartReturn()
    {
        _retFrom = _phase == Phase.Fly ? FlySeen() : _ring; // from where it's seen (it may still be joining the line)
        _retY = _lastY;                                      // and turning from how it lay (after a bounce, tipped)
        _zipAsked = false;                                   // no body coming: a press in flight pulls her nowhere
        _phase = Phase.Return;
        _phaseStart = Time.time;
    }

    private static void Finish()
    {
        ShowHook();
        Destroy();
        _phase = Phase.Idle;
        _hook = null;
    }

    // ------------------------------------------------------------------ drawing (just before the frame is drawn)

    /// <summary>Places the flying hook and the cord, after everything else has moved this frame.</summary>
    public static void Draw()
    {
        if (_phase == Phase.Idle) return;
        if (!Util.Alive(_copy))
        {
            if (Util.Alive(_hook) && !BuildCopy(_hook)) return;
            if (!Util.Alive(_copy)) return;
        }
        var cam = Camera.main;
        if (!Util.Alive(cam)) return;
        var view = cam.transform;
        var hand = HandPoint(cam);
        _lastHand = hand;
        var fwd = Flat(view.forward);
        var right = Vector3.Cross(Vector3.up, fwd).normalized;

        Vector3 y, z;
        switch (_phase)
        {
            case Phase.Spin:
            {
                float t = Time.time - _phaseStart;
                float ramp = Mathf.Clamp01(t / SpinRamp);
                // After the first build-up it keeps winding up until the throw is fully charged (seen and heard).
                float full = ChargeTime;
                float windUp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Math.Min(SpinRamp, full * 0.5f), full, t));
                float rate = Mathf.Lerp(SpinRateStart, SpinRate, Mathf.SmoothStep(0f, 1f, ramp)) + (SpinRateCharged - SpinRate) * windUp;
                float before = _angle;
                _angle += 2f * Mathf.PI * rate * Time.deltaTime;
                if (Mathf.Floor(_angle / (2f * Mathf.PI)) > Mathf.Floor(before / (2f * Mathf.PI)))
                {
                    _turns++;
                    Woosh(0.35f + 0.35f * ramp + 0.2f * windUp, 1f + 0.1f * ramp + 0.12f * windUp);
                }
                float radius = Mathf.Lerp(SpinRadiusStart, SpinRadius, Mathf.SmoothStep(0f, 1f, t / SpinPayOut));
                // A vertical circle beside her on the right, going forward over the top (as for a cast to the front).
                var centre = hand + right * SpinSide * (radius / SpinRadius);
                _ring = centre + radius * (Mathf.Cos(_angle) * Vector3.up + Mathf.Sin(_angle) * fwd);
                var tangent = -Mathf.Sin(_angle) * Vector3.up + Mathf.Cos(_angle) * fwd;
                y = (_ring - hand).normalized; // the handle points out along the cord
                z = tangent;                   // the point leads
                break;
            }
            case Phase.Fly:
                y = _dir;
                z = Vector3.ProjectOnPlane(Vector3.up, _dir);
                break;
            case Phase.Bounce:
            {
                // Off the surface fast, slowing; the head tipping out of it.
                float u = Mathf.Clamp01((Time.time - _bounceStart) / BounceTime);
                float e = 1f - (1f - u) * (1f - u);
                _ring = _bounceFrom + _bounceDir * (_bounceDist * e);
                y = Quaternion.AngleAxis(BounceTurn * e, _bounceAxis) * _dir;
                z = Vector3.ProjectOnPlane(Vector3.up, y);
                break;
            }
            case Phase.Pull:
            {
                var at = Util.Alive(_target) ? HoldPoint() : _ring;
                var d = at - hand;
                y = d.sqrMagnitude > 1e-6f ? d.normalized : fwd;
                z = Vector3.ProjectOnPlane(Vector3.up, y);
                // The hook's top in the body, the ring toward her.
                _ring = at - y * Mathf.Max(0.05f, (_topLocal - _ringLocal).magnitude * 0.7f);
                break;
            }
            default: // Return
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.time - _phaseStart) / ReturnTime));
                _ring = Vector3.Lerp(_retFrom, hand, k);
                var d = _ring - hand;
                var along = d.sqrMagnitude > 1e-6f ? d.normalized : fwd; // the handle out along the cord
                y = _retY.sqrMagnitude > 0.5f ? Vector3.Slerp(_retY, along, k) : along; // from how it lay
                z = Vector3.ProjectOnPlane(Vector3.up, y); // the point up, as it flew (no roll on the way back)
                break;
            }
        }
        if (z.sqrMagnitude < 1e-6f) z = Vector3.ProjectOnPlane(right, y);
        _lastY = y;
        var rot = Quaternion.LookRotation(z.normalized, y);
        var seen = _phase == Phase.Fly ? FlySeen() : _ring;
        var ct = _copy.transform;
        ct.rotation = rot;
        ct.position = seen - rot * _ringLocal;
        DrawCord(hand, seen);
    }

    /// <summary>Her right hand, where it's seen (first person: through the game's first-person field of view).</summary>
    private static Vector3 HandPoint(Camera cam)
    {
        var handBone = Carry.RightHand;
        var view = cam.transform;
        var p = handBone is not null ? handBone.position : view.position + Flat(view.forward) * 0.45f + Vector3.down * 0.35f;
        var cp = Refs.Cam;
        if (!Util.Alive(cp) || !cp.isInFirstPerson || !Util.Alive(_hook)) return p;
        var info = _hook.GetComponent<ItemInfo>();
        if (!Util.Alive(info) || !info.isFirstPersonTex) return p;
        float fpvFov;
        try { fpvFov = Shader.GetGlobalFloat("_FPV_FieldOfView"); }
        catch { return p; }
        if (fpvFov <= 1f || fpvFov >= 179f || Math.Abs(fpvFov - cam.fieldOfView) < 0.1f) return p;
        var v = view.InverseTransformPoint(p);
        if (v.z <= 0.01f) return p;
        float k = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(fpvFov * 0.5f * Mathf.Deg2Rad);
        var seen = new Vector3(v.x / v.z * k, v.y / v.z * k, 1f).normalized * v.magnitude;
        return view.TransformPoint(seen);
    }

    // ------------------------------------------------------------------ the cord

    private const int Sides = 6;
    private static readonly Vector3[] CordVerts = new Vector3[(Sides + 1) * 2];
    private static readonly Vector3[] CordNormals = new Vector3[(Sides + 1) * 2];
    private static readonly Vector2[] CordUvs = new Vector2[(Sides + 1) * 2];
    private static int[] _cordTris;

    private static void DrawCord(Vector3 a, Vector3 b)
    {
        if (!Util.Alive(_cordGo) || !Util.Alive(_cordMesh)) return;
        var d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f)
        {
            _cordRenderer.enabled = false;
            return;
        }
        _cordRenderer.enabled = true;
        var axis = d / len;
        var side = Vector3.Cross(axis, Vector3.up);
        if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(axis, Vector3.right);
        side.Normalize();
        var up = Vector3.Cross(side, axis);
        float vLen = len / 0.05f; // the rope's texture repeats every 5 cm
        for (int i = 0; i <= Sides; i++)
        {
            float ang = i / (float)Sides * Mathf.PI * 2f;
            var n = side * Mathf.Cos(ang) + up * Mathf.Sin(ang);
            CordVerts[i] = a + n * CordRadius;
            CordVerts[Sides + 1 + i] = b + n * CordRadius;
            CordNormals[i] = n;
            CordNormals[Sides + 1 + i] = n;
            CordUvs[i] = new Vector2(i / (float)Sides, 0f);
            CordUvs[Sides + 1 + i] = new Vector2(i / (float)Sides, vLen);
        }
        if (_cordTris is null)
        {
            _cordTris = new int[Sides * 6];
            for (int i = 0, t = 0; i < Sides; i++)
            {
                int a0 = i, a1 = i + 1, b0 = Sides + 1 + i, b1 = Sides + 2 + i;
                _cordTris[t++] = a0; _cordTris[t++] = b0; _cordTris[t++] = a1;
                _cordTris[t++] = a1; _cordTris[t++] = b0; _cordTris[t++] = b1;
            }
        }
        _cordMesh.Clear();
        _cordMesh.vertices = CordVerts;
        _cordMesh.normals = CordNormals;
        _cordMesh.uv = CordUvs;
        _cordMesh.triangles = _cordTris;
        _cordMesh.RecalculateBounds();
    }

    // ------------------------------------------------------------------ the flying copy

    /// <summary>
    /// The model the hook shows, its parts in the item's own space: Melee Overhaul's own (Model.CustomModel), or Model
    /// Replacer's if a modder gave the Hook one of their own.
    /// </summary>
    internal static List<(Mesh mesh, Material[] materials, Vector3 pos, Quaternion rot, Vector3 scale)> ModelParts(GameObject item)
    {
        try { return Items.Hook.Model.PartsFor(item); }
        catch (Exception e)
        {
            Util.Warn("hook-model", e);
            return null;
        }
    }

    private static bool BuildCopy(meleeWeapon hook)
    {
        Destroy();
        var item = hook.gameObject;
        var root = item.transform;
        var parts = new List<(Mesh mesh, Material[] mats, Vector3 pos, Quaternion rot, Vector3 scale)>();
        var replaced = ModelParts(item);
        if (replaced is not null && replaced.Count > 0)
        {
            foreach (var p in replaced)
                if (Util.Alive(p.mesh)) parts.Add(p);
            _copyFrom = $"the Hook's model, {parts.Count} part(s)";
        }
        else
        {
            // The hook's own meshes, as they're placed in it.
            var rs = root.lossyScale;
            foreach (var mr in item.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!Util.Alive(mr) || !mr.enabled || mr.forceRenderingOff || mr.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (!Util.Alive(mf) || !Util.Alive(mf.sharedMesh) || mf.sharedMesh.vertexCount == 0) continue;
                var t = mr.transform;
                var ts = t.lossyScale;
                var mats = mr.sharedMaterials;
                var arr = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++) arr[i] = mats[i];
                parts.Add((mf.sharedMesh, arr, root.InverseTransformPoint(t.position), Quaternion.Inverse(root.rotation) * t.rotation,
                           new Vector3(ts.x / Nz(rs.x), ts.y / Nz(rs.y), ts.z / Nz(rs.z))));
            }
            _copyFrom = $"the hook's own meshes, {parts.Count} part(s)";
        }
        if (parts.Count == 0) return false;

        _copy = new GameObject("MeleeOverhaul.FlyingHook") { hideFlags = HideFlags.HideAndDontSave };
        Object.DontDestroyOnLoad(_copy);
        bool any = false;
        var min = Vector3.zero;
        var max = Vector3.zero;
        Material rope = null;
        foreach (var (mesh, mats, pos, rot, scale) in parts)
        {
            var go = new GameObject("part") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(_copy.transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.On;
            if (mats.Length >= 2 && Util.Alive(mats[mats.Length - 1])) rope = mats[mats.Length - 1]; // the wraps: a rope look
            // The model's box in the item's space: the ring is at the bottom, the top at the top.
            var b = mesh.bounds;
            var m = Matrix4x4.TRS(pos, rot, scale);
            for (int i = 0; i < 8; i++)
            {
                var c = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!any) { min = max = c; any = true; }
                else
                {
                    min = Vector3.Min(min, c);
                    max = Vector3.Max(max, c);
                }
            }
        }
        var mid = (min + max) * 0.5f;
        _ringLocal = new Vector3(mid.x, min.y, mid.z);
        _topLocal = new Vector3(mid.x, max.y, mid.z);

        _cordGo = new GameObject("MeleeOverhaul.HookCord") { hideFlags = HideFlags.HideAndDontSave };
        Object.DontDestroyOnLoad(_cordGo);
        _cordMesh = new Mesh { name = "MeleeOverhaul HookCord", hideFlags = HideFlags.HideAndDontSave };
        _cordMesh.MarkDynamic();
        _cordGo.AddComponent<MeshFilter>().sharedMesh = _cordMesh;
        _cordRenderer = _cordGo.AddComponent<MeshRenderer>();
        _cordRenderer.sharedMaterial = rope ?? parts[0].mats[0];
        _cordRenderer.shadowCastingMode = ShadowCastingMode.On;
        _cordRenderer.enabled = false;
        return true;
    }

    private static float Nz(float v) => Mathf.Abs(v) < 1e-5f ? 1f : v;

    private static void Destroy()
    {
        if (Util.Alive(_copy)) Object.Destroy(_copy);
        if (Util.Alive(_cordGo)) Object.Destroy(_cordGo);
        if (Util.Alive(_cordMesh)) Object.Destroy(_cordMesh);
        _copy = null;
        _cordGo = null;
        _cordMesh = null;
        _cordRenderer = null;
    }

    /// <summary>The hook in her hand goes invisible while its copy flies (its renderers, put back exactly afterwards).</summary>
    private static void HideHook()
    {
        Hidden.Clear();
        if (!Util.Alive(_hook)) return;
        foreach (var r in _hook.GetComponentsInChildren<Renderer>(true))
        {
            if (!Util.Alive(r) || r.forceRenderingOff) continue;
            r.forceRenderingOff = true;
            Hidden.Add(r);
        }
    }

    private static void ShowHook()
    {
        foreach (var r in Hidden)
            if (Util.Alive(r)) r.forceRenderingOff = false;
        Hidden.Clear();
    }

    // ------------------------------------------------------------------ bits

    private static Vector3 Flat(Vector3 v)
    {
        var f = new Vector3(v.x, 0f, v.z);
        return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
    }

    private static string NameOf(HealthScript hs)
    {
        try
        {
            var ec = hs.enemyC;
            if (Util.Alive(ec) && !string.IsNullOrWhiteSpace(ec.CharacterName)) return ec.CharacterName;
            return hs.gameObject.name;
        }
        catch { return "?"; }
    }

    /// <summary>The hook's own whoosh (its swing sound), in the game's effects volume.</summary>
    private static void Woosh(float volume, float pitch)
    {
        if (!Util.Alive(_hook)) return;
        var clip = _hook.wooshSound;
        if (!Util.Alive(clip)) return;
        try
        {
            var voice = Block.Voice(ref _voice, "HookWoosh", _hook.Audio);
            voice.Stop();
            voice.clip = clip;
            voice.volume = Mathf.Clamp01(volume);
            voice.pitch = pitch;
            voice.Play();
        }
        catch (Exception e) { Util.Warn("hook-sound", e); }
    }
}
