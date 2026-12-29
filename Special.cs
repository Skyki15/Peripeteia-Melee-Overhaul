using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Right-click special attacks (the user's wish, 2026-12-07: the right button did nothing with these swords):
///  - the Katana: a dash cut. She dashes DashDistance ahead (where she looks, along the ground), drawing it if it's in
///    its sheath, and cuts flat from her left to her right as she goes; everyone near her path is cut, and she passes
///    through them. Then she holds the finish a moment and comes back to her ready hold.
///  - the Sword of Stalingrad: a spin cut. One full turn to her left with the sword held out, everyone in its reach cut
///    as the blade comes round, and she is carried SpinDistance forward a turn (where she looks). With the right button
///    held (or pressed again) she keeps turning, a full turn at a time, cutting everyone again each turn (1.6.2).
/// Only on the ground, and not while blocking, attacking or hanging on a ledge (a press shortly before still counts).
///
/// Her own walking is paused meanwhile (a movement blocker); the moves are our own CharacterController.Move after the
/// game's (Melee Overhaul's movement postfix), as for the hook's cord. The game's melee hit needs the blade to touch
/// someone during the game's own swing, so the specials find their targets themselves (overlap spheres) and hurt each
/// person once, through the game's own limb damage (HitBox.dodmg: blood, armour, kill credit), with the sword's chop
/// sound; nobody behind a wall. The poses are the combo's (Combo.SpecialPose), the full turn her body's (Swing, from
/// Combo.Spin).
/// </summary>
internal static class Special
{
    public enum Kind { None, Dash, Spin }

    // The Katana's dash cut (seconds, game time): her hand to the hilt, crouching; the dash and its cut; the finish
    // held; back to the ready hold.
    public const float DashWind = 0.2f, DashTime = 0.28f, DashHold = 0.55f, DashBack = 0.5f;
    private const float DashDistance = 8f;  // metres (5 until 1.6.2: the user wanted it longer)
    private const float DashReach = 1.7f;   // metres from her middle: everyone this near her path is cut
    private const float PassRadius = 1.1f;  // metres: the people she passes through (her capsule ignores theirs)

    // The Stalingrad's spin cut: the sword back to her right; one turn (SpinTime, easing in and out); back to its hold.
    // Kept going, the turn runs on steadily at its top speed (SpinPeak) between the first half turn and the last.
    public const float SpinWind = 0.16f, SpinTime = 0.55f, SpinBack = 0.35f;
    private const float SpinHalf = SpinTime / 2f;             // the first half turn (easing in), or the last (easing out)
    private const float SpinPeak = 1.5f * 360f / SpinTime;     // degrees a second at the middle of a turn
    private const float SpinRound = 360f / SpinPeak;           // seconds for each further full turn
    // Each turn cuts everyone in reach once, as the blade's heading sweeps past them (1.43.4, the user's wish; 1.6.3 to
    // 1.43.3 cut twice a turn, the heading opposite the blade counting too). Between two hits on someone she turns at
    // least this far (degrees: more than a frame's sweep, less than a turn).
    private const float RehitTurn = 120f;
    private const float SpinDistance = 3f;  // metres forward for each full turn
    private const float SpinReach = 2.3f;   // metres from her middle: as far as the blade reaches round her
    private const float SpinBladeYaw = 75f; // degrees right of her facing: where the blade points as the turn starts

    private const float PressKept = 0.4f;   // seconds a press waits for her to be free (the end of a cut, landing)

    public static Kind Now { get; private set; } = Kind.None;

    /// <summary>When the special under way began (game time).</summary>
    public static float StartedAt { get; private set; } = -100f;

    /// <summary>Seconds (game time) since the special under way began.</summary>
    public static float T => (Time.time - StartedAt) * Speed; // (the dash cut's move speed, 1.24.0; the spin cut's 1.43.5)

    /// <summary>The special's editor move speed: the dash cut's, or (1.43.5) the spin cut's.</summary>
    private static float Speed => Now == Kind.Dash ? Combo.SpeedOf(Combo.EditDash) : Now == Kind.Spin ? Combo.SpeedOf(Combo.StalSpin) : 1f;

    /// <summary>The dash cut began with the Katana in its sheath: it's drawn as the cut starts.</summary>
    public static bool FromSheath { get; private set; }

    public static bool Active => Now != Kind.None;

    /// <summary>The Katana is in her right hand alone: the whole dash cut until it's most of the way back.</summary>
    public static bool OneHanded => Now == Kind.Dash && T < DashWind + DashTime + DashHold + DashBack * 0.6f;

    private static float Total => Now == Kind.Dash ? DashWind + DashTime + DashHold + DashBack
                               : _spinEnding ? SpinTurnEnd + SpinBack : float.MaxValue;

    /// <summary>When (seconds into the spin cut) her turning ends: known once she isn't kept going any more.</summary>
    public static float SpinTurnEnd => SpinWind + SpinTime + _spinRounds * SpinRound;

    /// <summary>
    /// The spin cut at time t: degrees her whole body has turned (to her left: down from 0). The first half turn eases in;
    /// then a steady full turn for each time she was kept going (SpinRounds), still steady while that's being decided;
    /// the last half turn eases out. False before and after the turning.
    /// </summary>
    public static bool SpinTurn(float t, out float angle)
    {
        angle = 0f;
        float e = t - SpinWind;
        if (Now != Kind.Spin || e < 0f) return false;
        if (e < SpinHalf)
        {
            angle = -360f * Smooth(0.5f * e / SpinHalf);
            return true;
        }
        e -= SpinHalf;
        float steady = _spinRounds * SpinRound;
        if (!_spinEnding || e < steady)
        {
            angle = -180f - SpinPeak * e;
            return true;
        }
        float s = (e - steady) / SpinHalf;
        if (s >= 1f)
        {
            angle = -360f * (_spinRounds + 1);
            return false;
        }
        angle = -180f - 360f * _spinRounds - 360f * (Smooth(0.5f + 0.5f * s) - 0.5f);
        return true;
    }

    private static float Smooth(float u) => u * u * (3f - 2f * u);

    private static float _wantAt = -100f;   // the last right click (game time)
    private static Vector3 _dir;            // where she goes (flat)
    private static Vector3 _from;
    private static bool _stopped;           // a wall stopped her (the dash), or she caught a ledge
    private static bool _drawn;
    private static int _spinRounds;         // the spin cut: further full turns she was kept going for
    private static bool _spinEnding;        // ... and she isn't kept going any more: the last half turn
    private static float _turned, _movedTurn; // degrees turned so far: for the hits, and for her move
    private static float _nextWhoosh;       // degrees turned at which the next swing sound plays
    private static float _prevBlade;        // the spin cut: the blade's heading last frame (degrees)
    private static bool _havePrev;
    private static int _hitCount, _killCount;
    private static readonly Dictionary<IntPtr, float> HitAt = new(); // everyone cut: how far she had turned then
    private static readonly List<Collider> Ignored = new();
    private static GameObject _blocker;
    private static PlayerMovement _blocked;
    private static readonly AudioSource[] SwingVoices = new AudioSource[2];
    private static readonly AudioSource[][] SpinVoices = { new AudioSource[2], new AudioSource[2] }; // in turns: each plays out
    private static int _spinVoice;
    private static readonly AudioSource[] ChopVoices = new AudioSource[2];
    private static int _chopFrame = -1;

    // ------------------------------------------------------------------ every frame (Plugin.Update)

    public static void Tick()
    {
        if (Now != Kind.None)
        {
            var w = Block.DrawnSabre();
            if (!Refs.InLevel || Refs.Health.dead || Refs.Busy() || w is null || KindFor(w) != Now) Stop("interrupted");
            else if (Now == Kind.Spin && !_spinEnding) KeepSpinning();
            else if (T >= Total) Stop(null);
            return;
        }
        // (The right button is only read with one of these swords in her hands.)
        if (!Plugin.Enabled.Value || !Refs.InLevel || KindFor(Block.DrawnSabre()) == Kind.None)
        {
            _wantAt = -100f;
            return;
        }
        if (RightPressed()) _wantAt = Time.time;
        if (Stunned.Now) _wantAt = -100f; // (pressed while she can't: nothing comes of it)
        if (Time.time - _wantAt > PressKept || !CanStart(out var kind)) return;
        _wantAt = -100f;
        Begin(kind);
    }

    /// <summary>
    /// Each time the spin cut is halfway round a turn (the blade behind her): one more full turn while the right button is
    /// held, or was pressed again during the last turn; else she eases out over the last half turn.
    /// </summary>
    private static void KeepSpinning()
    {
        if (RightPressed()) _wantAt = Time.time;
        if (T - SpinWind - SpinHalf < _spinRounds * SpinRound) return;
        if (RightHeld() || Time.time - _wantAt <= SpinRound / Speed)
        {
            _spinRounds++;
            _wantAt = -100f;
            return;
        }
        _spinEnding = true;
    }

    private static Kind KindFor(meleeWeapon w) =>
        w is null ? Kind.None : Block.IsKatana(w) ? Kind.Dash : Block.IsSlashOnly(w) ? Kind.Spin : Kind.None;

    /// <summary>The right button pressed this frame (read for real: the game never sees it with a sword drawn).</summary>
    private static bool RightPressed()
    {
        var s = Refs.Shooter;
        if (!Plugin.Enabled.Value || !Util.Alive(s) || s.rmbBind is not { } rmb) return false;
        Attack.Reading = true;
        try { return rmb.justNowDown(); }
        catch { return false; }
        finally { Attack.Reading = false; }
    }

    /// <summary>The right button is held (read for real).</summary>
    private static bool RightHeld()
    {
        var s = Refs.Shooter;
        if (!Util.Alive(s) || s.rmbBind is not { } rmb) return false;
        Attack.Reading = true;
        try { return rmb.down(); }
        catch { return false; }
        finally { Attack.Reading = false; }
    }

    private static bool CanStart(out Kind kind)
    {
        kind = Kind.None;
        if (!Plugin.Enabled.Value || !Plugin.ComboEnabled.Value || !Refs.InLevel || Refs.Busy() || Refs.Health.dead) return false;
        kind = KindFor(Block.DrawnSabre());
        if (kind == Kind.None) return false;
        var inv = Refs.Inventory;
        if (Util.Alive(inv) && inv.invOn) return false;
        var s = Refs.Shooter;
        var pm = Refs.Movement;
        var cc = pm.attachedCC;
        if (!Util.Alive(cc) || Block.Blocking || s.isSwinging || s.meleeAttack || Combo.InAttack) return false;
        if (Plunge.Holding || HookZip.Active || pm.LedgeGrab || pm.noMovement || !pm.canMove) return false;
        return pm.IsOnGround || cc.isGrounded;
    }

    private static void Begin(Kind kind)
    {
        var pm = Refs.Movement;
        var cc = pm.attachedCC;
        Now = kind;
        StartedAt = Time.time;
        FromSheath = kind == Kind.Dash && Iai.Sheathed;
        _dir = ViewForward(pm);
        _from = cc.transform.position;
        _stopped = _drawn = _havePrev = _spinEnding = false;
        _spinRounds = 0;
        _turned = _movedTurn = _nextWhoosh = 0f;
        _hitCount = _killCount = 0;
        HitAt.Clear();
        Walking(pm, false);
        Attack.Reset(); // a click waiting for the next cut is dropped
        Combo.SpecialBegins();
        try
        {
            if (kind == Kind.Dash) EnemyGuard.DashStarts(_dir, (DashWind + DashTime * 1.15f) / Speed); // (as long as it cuts: Hits)
            else EnemyGuard.AttackStarts(4f);
        }
        catch (Exception e) { Util.Warn("enemy-guard", e); }
        Plugin.L.LogInfo(kind == Kind.Dash
            ? $"Katana: dash cut{(FromSheath ? ", out of the sheath" : "")}."
            : "Two-handed sword: spin cut.");
    }

    /// <summary>The special is over (or cut short): her walking back, her capsule colliding with everyone again.</summary>
    public static void Stop(string why)
    {
        if (Now == Kind.None) return;
        var was = Now;
        Now = Kind.None;
        Walking(Util.Alive(_blocked) ? _blocked : Refs.Movement, true);
        Collide();
        Combo.SpecialEnds();
        var pm = Refs.Movement;
        var cc = Util.Alive(pm) ? pm.attachedCC : null;
        float moved = Util.Alive(cc) ? Flat(cc.transform.position - _from).magnitude : 0f;
        Plugin.L.LogInfo($"{(was == Kind.Dash ? "Katana dash cut" : "Spin cut")} over{(why != null ? $" ({why})" : "")}: " +
                         $"{moved:0.0} m{(_stopped ? " (a wall stopped her)" : "")}" +
                         $"{(was == Kind.Spin ? $", {_spinRounds + 1} turn{(_spinRounds > 0 ? "s" : "")}" : "")}, " +
                         $"{_hitCount} hit, {_killCount} killed.");
    }

    // ------------------------------------------------------------------ her move (PlayerMovement.Update postfix)

    public static void AfterMove(PlayerMovement pm)
    {
        if (Now == Kind.None || !Refs.InLevel || Refs.Movement.Pointer != pm.Pointer) return;
        var cc = pm.attachedCC;
        if (!Util.Alive(cc)) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // paused
        float t = T;
        float gameVy = cc.velocity.y; // the game's own move this frame (gravity), before ours replaces it
        if (pm.LedgeGrab) _stopped = true; // (caught a ledge: the game has her)
        Vector3 step = Vector3.zero;
        if (Now == Kind.Dash)
        {
            float u = (t - DashWind) / DashTime;
            if (u > 0f && u < 1f && !_stopped)
                step = _dir * (DashDistance / DashTime * 1.5f * MathF.Sqrt(1f - u) * dt * Combo.SpeedOf(Combo.EditDash)); // a burst, slowing down
            if (u > 0f && !_drawn) Draw();
            if (u > -0.05f && u < 1.2f) Pass(cc, step);
        }
        else if (SpinTurn(t, out float angle))
        {
            // Carried forward with the turn (SpinDistance a turn), where she looks: she can steer while she spins.
            float turned = -angle, by = Math.Max(0f, turned - _movedTurn);
            _movedTurn = turned;
            _dir = ViewForward(pm);
            if (!_stopped) step = _dir * (SpinDistance * by / 360f);
            // A swing sound as the turn starts, then each time the blade comes round past her front (180, 540, ...).
            if (turned >= _nextWhoosh)
            {
                SwingSound();
                _nextWhoosh = _nextWhoosh <= 0f ? 180f : _nextWhoosh + 360f;
            }
        }
        if (step.sqrMagnitude > 1e-10f)
        {
            try
            {
                bool ground = !pm.IsInAir;
                // (A wall ends the dash; the spin just pushes on against whatever is in the way.)
                if (Push(cc, step + (ground ? Vector3.down * (2f * dt) : Vector3.zero)) && Now == Kind.Dash)
                {
                    _stopped = true;
                    Plugin.L.LogInfo("Dash cut: a wall in the way stopped her.");
                }
                KeepFall(pm, gameVy);
            }
            catch (Exception e) { Util.Warn("special-move", e); }
        }
        try { Hits(cc, t); }
        catch (Exception e) { Util.Warn("special-hits", e); }
    }

    /// <summary>The dash cut leaves the sheath as the cut starts: drawn (its sound), and the cut's own sound.</summary>
    private static void Draw()
    {
        _drawn = true;
        if (FromSheath) Iai.Draw("the dash cut");
        var k = Block.DrawnSabre();
        var slash = KatanaSounds.Slash();
        if (k is not null && slash is not null)
            Block.PlayLayered(SwingVoices, "DashSlash", k.Audio, slash, 1.5f, UnityEngine.Random.Range(0.97f, 1.03f));
    }

    /// <summary>A spin cut's swing sound (two sets of voices in turns, so each plays out over the next one).</summary>
    private static void SwingSound()
    {
        var w = Block.DrawnSabre();
        if (w is null) return;
        var clip = SwingSounds.Pick() ?? w.wooshSound;
        if (!Util.Alive(clip)) return;
        _spinVoice = 1 - _spinVoice;
        Block.PlayLayered(SpinVoices[_spinVoice], _spinVoice == 0 ? "SpinSwingA" : "SpinSwingB", w.Audio, clip, 1.2f,
            UnityEngine.Random.Range(0.92f, 1.0f));
    }

    /// <summary>The people just ahead of her on the dash: her capsule passes through them (until the dash is over).</summary>
    private static void Pass(CharacterController cc, Vector3 step)
    {
        var at = Center(cc) + step;
        foreach (var col in Physics.OverlapSphere(at, PassRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!Util.Alive(col) || col.isTrigger || Own(col) || PersonOf(col) is null) continue;
            bool known = false;
            foreach (var c in Ignored)
                if (Util.Alive(c) && c.Pointer == col.Pointer) { known = true; break; }
            if (known) continue;
            try
            {
                Physics.IgnoreCollision(cc, col, true);
                Ignored.Add(col);
            }
            catch (Exception e) { Util.Warn("special-pass", e); }
        }
    }

    /// <summary>Her capsule collides with everyone again.</summary>
    private static void Collide()
    {
        var pm = Util.Alive(_blocked) ? _blocked : Refs.Movement;
        var cc = Util.Alive(pm) ? pm.attachedCC : null;
        foreach (var col in Ignored)
        {
            if (!Util.Alive(col) || !Util.Alive(cc)) continue;
            try { Physics.IgnoreCollision(cc, col, false); }
            catch (Exception e) { Util.Warn("special-pass", e); }
        }
        Ignored.Clear();
    }

    // ------------------------------------------------------------------ the hits

    private static void Hits(CharacterController cc, float t)
    {
        var center = Center(cc);
        if (Now == Kind.Dash)
        {
            float u = (t - DashWind) / DashTime;
            if (u < 0f || u > 1.15f) return;
            foreach (var (hs, col) in People(center, DashReach))
            {
                // Beside her or ahead, not behind where she started from.
                if (Vector3.Dot(Flat(col.bounds.center - center), _dir) < -0.4f * Flat(col.bounds.center - center).magnitude) continue;
                Cut(hs, col, center, Plugin.KatanaDashDamage.Value);
                if (Now == Kind.None) return; // (it bounced off somebody's guard)
            }
            return;
        }
        // The spin cut: the blade's heading (out to her right of her view as the turn starts, then turned with her) sweeps
        // round to her left; everyone whose bearing it crossed since the last frame is cut.
        // The sweep runs from exactly where the blade starts to exactly where the turning ends, each frame's stretch
        // counted from just past where the last one ended, so a full turn crosses everyone exactly once.
        bool turning = SpinTurn(t, out float angle);
        if (!turning && (!_havePrev || t < SpinWind)) return; // (before the turn, or after its last stretch)
        _turned = -angle;
        float blade = ViewYaw() + SpinBladeYaw + angle;
        if (!_havePrev)
        {
            _prevBlade = ViewYaw() + SpinBladeYaw;
            _havePrev = true;
        }
        float swept = Math.Min(180f, _prevBlade - blade); // (below 0: her view turned the other way faster than she spins)
        if (swept > 0f)
        {
            foreach (var (hs, col) in People(center, SpinReach))
            {
                var to = Flat(col.bounds.center - center);
                if (to.sqrMagnitude < 1e-4f) continue;
                float bearing = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                float past = Mathf.Repeat(_prevBlade - bearing, 360f); // (1.43.4: once a turn; 180 was twice)
                if (past > 0f && past <= swept) Cut(hs, col, center, Plugin.SpinDamage.Value);
                if (Now == Kind.None) return;
            }
        }
        _prevBlade = blade;
        if (!turning) _havePrev = false; // the turning is over: that was its last stretch
    }

    /// <summary>Everyone (alive, not yet cut by this special) within reach: each person's collider nearest to her.</summary>
    private static List<(HealthScript, Collider)> People(Vector3 center, float reach)
    {
        var found = new List<(HealthScript, Collider)>();
        var near = new List<float>();
        int mask = Util.Alive(Refs.Shooter) ? (int)Refs.Shooter.ignoreLayers : ~0;
        foreach (var col in Physics.OverlapSphere(center, reach, mask, QueryTriggerInteraction.Ignore))
        {
            if (!Util.Alive(col) || Own(col)) continue;
            var hs = PersonOf(col);
            if (hs is null || hs.dead || Done(hs)) continue;
            if (Math.Abs(col.bounds.center.y - center.y) > 1.6f) continue;
            float d = (col.bounds.center - center).sqrMagnitude;
            int i = found.FindIndex(p => p.Item1.Pointer == hs.Pointer);
            if (i < 0)
            {
                found.Add((hs, col));
                near.Add(d);
            }
            else if (d < near[i])
            {
                found[i] = (hs, col);
                near[i] = d;
            }
        }
        return found;
    }

    /// <summary>Cut already: by the dash, or by the spin within its last turn.</summary>
    private static bool Done(HealthScript hs) =>
        HitAt.TryGetValue(hs.Pointer, out float at) && (Now != Kind.Spin || _turned - at < RehitTurn);

    /// <summary>One cut on someone: on the limb nearest her, as the game's own melee hit, unless a wall is between.</summary>
    private static void Cut(HealthScript hs, Collider col, Vector3 center, float amount)
    {
        if (Done(hs)) return;
        var target = col.bounds.center;
        if (!Clear(center + Vector3.up * 0.3f, target, hs)) return;
        HitAt[hs.Pointer] = _turned;
        // Iskander's guard (EnemyGuard): half the damage, or none. Each turn of the spin is a blow of its own.
        var guard = EnemyGuard.Meets(hs, Now == Kind.Spin);
        if (guard == Guarded.Perfect)
        {
            Stunned.By(hs);
            return;
        }
        if (guard == Guarded.Normal) amount *= Plugin.BladeBlockLets.Value;
        int damage = Math.Max(1, (int)amount);
        int before = hs.HP;
        var hb = col.GetComponent<HitBox>() ?? col.GetComponentInParent<HitBox>();
        var dealer = Dealer();
        bool sword = Now == Kind.Spin; // the Sword of Stalingrad's kills give energy back
        try
        {
            if (sword) KillEnergy.Watch();
            Patches.OnGuard = guard == Guarded.Normal;
            if (Util.Alive(hb)) hb.dodmg(damage, dealer, false, false, false, true);
            else hs.TakeDMG(false, damage, dealer, false, false);
        }
        catch (Exception e)
        {
            Util.Warn("special-damage", e);
            return;
        }
        finally
        {
            Patches.OnGuard = false;
            if (sword) KillEnergy.Stop();
        }
        if (sword) KillEnergy.PaySword();
        _hitCount++;
        bool killed = Util.Alive(hs) && hs.dead;
        if (killed) _killCount++;
        Chop();
        if (Plugin.LogHits.Value)
            Plugin.L.LogInfo($"{(Now == Kind.Dash ? "Dash cut" : "Spin cut")}: '{NameOf(hs)}' by '{col.name}', {damage} damage, " +
                             $"HP {before} -> {(Util.Alive(hs) ? hs.HP : 0)}{(killed ? " (killed)" : "")}.");
    }

    /// <summary>Nothing but people between her and the target (no cutting through walls).</summary>
    private static bool Clear(Vector3 from, Vector3 to, HealthScript target)
    {
        var d = to - from;
        float len = d.magnitude;
        if (len < 0.05f) return true;
        int mask = Util.Alive(Refs.Shooter) ? (int)Refs.Shooter.ignoreLayers : ~0;
        var hits = Physics.RaycastAll(from, d / len, len, mask, QueryTriggerInteraction.Ignore);
        if (hits == null) return true;
        for (int i = 0; i < hits.Length; i++)
        {
            var c = hits[i].collider;
            if (!Util.Alive(c) || Own(c) || PersonOf(c) is not null) continue;
            if (Util.Alive(c.attachedRigidbody) && !c.attachedRigidbody.isKinematic) continue; // loose props
            return false;
        }
        return true;
    }

    /// <summary>The sword's chop into flesh (the game plays it when a melee weapon hits someone), once a frame.</summary>
    private static void Chop()
    {
        if (_chopFrame == Time.frameCount) return;
        _chopFrame = Time.frameCount;
        var w = Block.DrawnSabre();
        if (w is null || !Util.Alive(w.chopSound)) return;
        try { Block.PlayLayered(ChopVoices, "SpecialChop", w.Audio, w.chopSound, 1.2f, UnityEngine.Random.Range(0.94f, 1.06f)); }
        catch (Exception e) { Util.Warn("special-chop", e); }
    }

    /// <summary>A person or a machine to fight (not a crate or a camera with health), for any of its colliders.</summary>
    private static HealthScript PersonOf(Collider col)
    {
        var hs = col.GetComponentInParent<HealthScript>();
        if (!Util.Alive(hs))
        {
            var ec = col.GetComponentInParent<EnemyController>();
            hs = Util.Alive(ec) ? ec.health : null;
        }
        if (!Util.Alive(hs) || hs.isPlayer || (Util.Alive(Refs.Health) && hs.Pointer == Refs.Health.Pointer)) return null;
        return hs.enemy || Util.Alive(hs.enemyC) ? hs : null;
    }

    /// <summary>Her own body, or anything she carries.</summary>
    private static bool Own(Collider col)
    {
        var pm = Refs.Movement;
        return Util.Alive(pm) && col.transform.IsChildOf(pm.transform);
    }

    /// <summary>The player as the dealer of the damage: the game credits her (kills: HealthScript.playerKill).</summary>
    private static Transform Dealer()
    {
        var hub = GameObjects.Instance;
        return Util.Alive(hub) && Util.Alive(hub.playerTransform) ? hub.playerTransform
             : Util.Alive(Refs.Movement) ? Refs.Movement.transform : null;
    }

    private static string NameOf(HealthScript hs)
    {
        try { return hs.transform.root.name; }
        catch { return "?"; }
    }

    // ------------------------------------------------------------------ bits

    /// <summary>Moves her; true when a wall took most of the step.</summary>
    internal static bool Push(CharacterController cc, Vector3 step)
    {
        var before = cc.transform.position;
        var flags = cc.Move(step);
        if ((flags & CollisionFlags.Sides) == 0) return false;
        var want = Flat(step);
        float len = want.magnitude;
        if (len < 1e-4f) return false;
        var moved = Flat(cc.transform.position - before);
        return Vector3.Dot(moved, want / len) < 0.35f * len;
    }

    /// <summary>
    /// After our level Move in the air (DodgeMod's KeepFall, as the hook's cord): the game reads the last Move's vertical
    /// speed, ours, at the start of its next update, so its fastest fall takes in its own move's speed.
    /// </summary>
    internal static void KeepFall(PlayerMovement pm, float gameVy)
    {
        if (!pm.IsInAir || pm.LedgeGrab) return;
        if (gameVy < pm.attachedCCvelocity) pm.attachedCCvelocity = gameVy;
        float seen = pm.IsJumping ? gameVy : pm.attachedCCvelocity;
        if (Math.Abs(seen) >= Time.deltaTime && pm.useSavedVerticalVelocity < 1) pm.useSavedVerticalVelocity = 1;
    }

    /// <summary>Her own walking paused (the special) or back (the game's PlayerMovement.movementBlockers).</summary>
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
                _blocker = new GameObject("MeleeOverhaul.Special");
                UnityEngine.Object.DontDestroyOnLoad(_blocker);
                _blocker.hideFlags = HideFlags.HideAndDontSave;
            }
            pm.UnallowMovement(_blocker);
            _blocked = pm;
        }
        catch (Exception e) { Util.Warn("special-walk", e); }
    }

    /// <summary>Where she looks, along the ground.</summary>
    internal static Vector3 ViewForward(PlayerMovement pm)
    {
        var cam = Util.Alive(Refs.Cam) ? Refs.Cam.AttachedCam : null;
        var fwd = Util.Alive(cam) ? cam.transform.forward : Util.Alive(pm) ? pm.transform.forward : Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-4f && Util.Alive(pm)) fwd = Flat(pm.transform.forward);
        return fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
    }

    /// <summary>Her view's heading (degrees, 0 = world +z, + = to the right).</summary>
    private static float ViewYaw()
    {
        var f = ViewForward(Refs.Movement);
        return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
    }

    private static Vector3 Center(CharacterController cc) => cc.transform.position + cc.transform.rotation * cc.center;

    internal static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
}
