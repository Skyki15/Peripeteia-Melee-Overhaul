using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The jump attack of the two-handed swords ([General] TwoHandedWeapons). Attack in the air: she raises the sword
/// over her head (the combo's jump-attack wind-up) and is driven straight down, holding it up there as long as she's
/// in the air; the moment she lands the cut comes down (the combo holds the click back from the game until then),
/// and where the blade meets the ground the game's own impact effect for that surface bursts up (the slam).
///
/// Her vertical movement is the game's (PlayerMovement.Update: gravity and the jump in vSpeedVal, one
/// CharacterController.Move). After it, the plunge adds its own Move down. The game reads its fall speed from
/// CharacterController.velocity, which is the last Move's: that would take the plunge's speed for a fall (fall damage,
/// see DodgeMod's notes). So the game's own vertical speed is kept as the fastest fall (attachedCCvelocity), and a
/// zero Move afterwards leaves velocity at rest for the game's next read. She takes the fall damage the game's own fall
/// would give, no more, no less. A jump still rising is ended (jumpTime), so the plunge isn't fighting it.
/// </summary>
internal static class Plunge
{
    private static bool _armed;    // a jump attack is under way (from its click until it has landed)
    private static bool _dropping; // being driven down
    private static bool _landed;
    private static float _t, _dropped;
    private static float _armedAt;

    private const int MaxLayers = 3;
    private static readonly AudioSource[] SlamVoices = new AudioSource[MaxLayers];
    private static readonly AudioSource[] ChopVoices = new AudioSource[MaxLayers];

    /// <summary>She's in the air (not hanging on a ledge): an attack now is the jump attack.</summary>
    public static bool InAir
    {
        get
        {
            var pm = Refs.Movement;
            return Plugin.JumpAttack.Value && Util.Alive(pm) && pm.IsInAir && !pm.LedgeGrab && !pm.IsOnGround;
        }
    }

    /// <summary>Waiting in the air with the sword raised (the click is kept until she lands).</summary>
    public static bool Holding => _armed && !_landed;

    /// <summary>She has landed (or the jump attack gave up waiting): the cut may come down.</summary>
    public static bool Landed => !_armed || _landed;

    /// <summary>The combo chose the jump attack for a new click.</summary>
    public static void Arm()
    {
        _armed = true;
        _dropping = _landed = false;
        _t = _dropped = 0f;
        _armedAt = Time.time;
    }

    /// <summary>The sword is up: down she goes (at once on the ground, if she already landed).</summary>
    public static void Drop()
    {
        if (!_armed || _dropping || _landed) return;
        var pm = Refs.Movement;
        var cc = Util.Alive(pm) ? pm.attachedCC : null;
        if (!Util.Alive(cc) || pm.LedgeGrab || OnGround(pm, cc))
        {
            Land("already on the ground");
            return;
        }
        _dropping = true;
        try
        {
            pm.jumpTime = 0f; // no more jump rise
            if (pm.vSpeedVal > 0f) pm.vSpeedVal = 0f;
        }
        catch { }
    }

    public static void Reset()
    {
        _armed = _dropping = _landed = false;
    }

    /// <summary>PlayerMovement.Update postfix.</summary>
    public static void AfterMove(PlayerMovement pm)
    {
        if (!_armed || _landed) return;
        if (!Refs.InLevel || Refs.Movement.Pointer != pm.Pointer) return;
        var cc = pm.attachedCC;
        if (!Util.Alive(cc) || Refs.Health.dead || pm.LedgeGrab)
        {
            Land("interrupted");
            return;
        }
        if (Time.time - _armedAt > 4f)
        {
            Land("still in the air after 4 s");
            return;
        }
        if (!_dropping) return; // still raising the sword
        if (OnGround(pm, cc))
        {
            Land("landed");
            return;
        }
        float dt = Time.deltaTime;
        _t += dt;

        float gameVy = cc.velocity.y; // the game's own move this frame
        var before = cc.transform.position.y;
        cc.Move(Vector3.down * (Math.Max(1f, Plugin.JumpAttackSpeed.Value) * dt));
        _dropped += before - cc.transform.position.y;
        // The fastest fall is the game's own, and the next read of velocity sees no extra speed.
        if (gameVy < pm.attachedCCvelocity) pm.attachedCCvelocity = gameVy;
        cc.Move(Vector3.zero);
        if (OnGround(pm, cc)) Land("landed");
    }

    /// <summary>
    /// Her feet are on something: the game's own move this frame touched ground below, or there is ground within a
    /// few cm under her capsule (a ray, not her own colliders). Not the game's IsInAir / IsOnGround flags: those are
    /// from its last update and its jump bookkeeping, which the plunge's own moves sit outside of.
    /// </summary>
    private static bool OnGround(PlayerMovement pm, CharacterController cc)
    {
        if (cc.isGrounded) return true;
        var bottom = cc.transform.position + cc.transform.rotation * cc.center + Vector3.down * (cc.height * 0.5f * cc.transform.lossyScale.y);
        return Ground(pm, bottom + Vector3.up * 0.1f, 0.18f + cc.skinWidth, out _);
    }

    public static string Describe()
    {
        var pm = Refs.Movement;
        var cc = Util.Alive(pm) ? pm.attachedCC : null;
        string flags = Util.Alive(pm) ? $"IsInAir {pm.IsInAir}, IsOnGround {pm.IsOnGround}, grounded {(Util.Alive(cc) && cc.isGrounded)}" : "no player";
        return $"armed {_armed}, dropping {_dropping}, landed {_landed}, {flags}";
    }

    private static void Land(string why)
    {
        if (_landed) return;
        _landed = true;
        _dropping = false;
        if (Plugin.LogHits.Value)
            Plugin.L.LogInfo($"Jump attack: {why} after {_t:F2} s, driven down {_dropped:F1} m; the cut comes down.");
    }

    /// <summary>The cut is over: the jump attack is done.</summary>
    public static void Done() => _armed = false;

    // ------------------------------------------------------------------ the slam

    /// <summary>
    /// The blade hits the ground: the game's own impact effect for that surface, as when a melee weapon hits a wall
    /// or the floor (meleeWeapon.OnCollisionEnter: the surface's FootstepEmitter gives its sound material, whose
    /// FootstepController effects are pooled particle bursts with their sound), a few along the blade, plus the
    /// sword's chop sound. The sword's own contacts with the floor are left out (Combo.IgnoreHit), so this is the one
    /// effect of the slam.
    /// </summary>
    public static void Slam()
    {
        try
        {
            var pm = Refs.Movement;
            var cam = Refs.Cam;
            var fc = Refs.Surfaces;
            var sword = Block.DrawnSabre();
            if (!Util.Alive(pm) || !Util.Alive(cam) || !Util.Alive(fc) || sword is null) return;
            var slot = cam.WeaponSlot;
            if (!Util.Alive(slot)) return;

            // Where the blade comes down: below its tip (or a little ahead of her).
            var flatFwd = Vector3.ProjectOnPlane(Util.Alive(cam.AttachedCam) ? cam.AttachedCam.transform.forward : pm.transform.forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = pm.transform.forward;
            flatFwd.Normalize();
            var tip = Carry.TipInSlot(out var tipLocal) ? slot.position + slot.rotation * tipLocal
                    : pm.transform.position + flatFwd * 1.2f + Vector3.up * 0.3f;
            if (!Ground(pm, tip + Vector3.up * 0.6f, 2.5f, out var hit)
                && !Ground(pm, pm.transform.position + flatFwd * 1.2f + Vector3.up * 1f, 3f, out hit)) return;

            var impact = Burst(hit, flatFwd, out var what);
            var audio = sword.Audio;
            float pitch = UnityEngine.Random.Range(0.9f, 1.0f);
            if (impact is not null) Block.PlayLayered(SlamVoices, "Slam", audio, impact, 2f, pitch);
            if (Util.Alive(sword.chopSound)) Block.PlayLayered(ChopVoices, "SlamChop", audio, sword.chopSound, 1.5f, pitch);
            if (Plugin.LogHits.Value) Plugin.L.LogInfo($"Jump attack slam on {what}.");
        }
        catch (Exception e) { Util.Warn("slam", e); }
    }

    /// <summary>
    /// The burst where a blade is slammed on the ground: the game's impact effects for that surface, a few along the blade's line
    /// (<paramref name="flatFwd"/>). Returns the first one's sound, which it doesn't play itself (null: none).
    /// </summary>
    internal static AudioClip Burst(RaycastHit hit, Vector3 flatFwd, out string what)
    {
        var fc = Refs.Surfaces;
        int surface = 0;
        AudioClip impact = null;
        var col = hit.collider;
        what = $"'{(Util.Alive(col) ? col.name : "?")}'";
        if (!Util.Alive(fc)) return null;
        var emitter = Util.Alive(col) ? col.GetComponent<FootstepEmitter>() ?? col.GetComponentInParent<FootstepEmitter>() : null;
        if (Util.Alive(emitter))
        {
            try { surface = emitter.getAssignedSound(hit.triangleIndex); }
            catch { surface = emitter.assignedSound; }
        }
        var pools = fc.GetEffects(surface);
        if ((pools == null || pools.Length == 0) && surface != 0) pools = fc.GetEffects(0);
        if (pools != null && pools.Length > 0)
        {
            var right = Vector3.Cross(Vector3.up, flatFwd);
            var rot = Quaternion.LookRotation(hit.normal);
            for (int i = 0; i < 4; i++)
            {
                // Along the blade's line where it struck, a few cm apart, the first right on the contact.
                var at = hit.point + (i == 0 ? Vector3.zero : flatFwd * ((i - 1.5f) * 0.25f) + right * UnityEngine.Random.Range(-0.08f, 0.08f));
                var pool = pools[UnityEngine.Random.Range(0, pools.Length)];
                if (!Util.Alive(pool)) continue;
                var fx = pool.next(at, rot);
                if (i == 0 && Util.Alive(fx)) impact = Block.TakeSound(fx);
            }
        }
        what += $" (surface {surface}, {(pools == null ? 0 : pools.Length)} effects, sound {(impact is null ? "none" : impact.name)})";
        return impact;
    }

    /// <summary>The first ground below <paramref name="from"/> that isn't part of her.</summary>
    internal static bool Ground(PlayerMovement pm, Vector3 from, float reach, out RaycastHit best)
    {
        best = default;
        int mask = pm.jumpLayers.value != 0 ? pm.jumpLayers.value : Physics.DefaultRaycastLayers;
        var hits = Physics.RaycastAll(from, Vector3.down, reach, mask, QueryTriggerInteraction.Ignore);
        if (hits == null) return false;
        float d = float.MaxValue;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            var h = hits[i];
            if (h.distance >= d || !Util.Alive(h.collider) || Util.IsUnder(h.collider.transform, pm.transform)) continue;
            d = h.distance;
            best = h;
            found = true;
        }
        return found;
    }
}
