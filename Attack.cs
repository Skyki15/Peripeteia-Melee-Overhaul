using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Sabre attacks without the game's hold-to-charge; the right-click stab is the Sabre's alone (1.5.8).
///
/// The game: while attack (left or right button) is held, PlayerShootScript.FixedUpdate raises swingStrength from
/// its rest value 0.05 toward 1; releasing it (Update, Keybind.justNowUp) starts the swing with
/// damage x (1 + swingStrength) and swing speed x (1 + swingStrength). If the right button was the one held, the
/// swing is a stab (a finished stab with a throwable weapon throws it).
///
/// Here, while the sabre is drawn, the game never sees either button held. A left click shows to the game as a
/// release on that same frame, with swingStrength set to ClickStrength just before, so the swing starts at once at
/// a fixed strength. A click while a hit is still playing is kept and starts the next hit as soon as the game
/// allows (so a combo can be clicked in rhythm). The right button is hidden from the game, but for the Sabre without a
/// pistol in the left hand (1.5.8, a player's wish): there it's the game's own stab again, held to charge and let go to
/// stab. Charged up it runs an enemy through and sticks in a wall (she can stand on it and take it back: the "sword
/// hop"). Its hitbox and motion are the game's; its damage is StabDash's, which carries her forward too.
/// </summary>
internal static class Attack
{
    /// <summary>Set while this class reads the real key state itself.</summary>
    public static bool Reading;

    public enum Kind { Down, JustDown, JustUp }

    private static int _frame = -1;
    private static bool _ready;           // this frame: a click is waiting and the game can start a swing
    private static bool _queued;          // a click waiting to start a swing
    private static bool _extra;           // a second click made while the first was still winding up
    private static float _queuedUntil;
    private static float _queuedAt, _sentAt = -1f;

    public static bool ClickMode => Plugin.Enabled.Value && !Plugin.ChargedAttacks.Value;
    private static bool NoStab => Plugin.Enabled.Value && !Plugin.RightClickStab.Value;

    // The Sabre's own stab: what the game is shown of the right button this frame.
    private static int _stabFrame = -10;
    private static bool _stabHeld, _stabDown, _stabUp;
    private static float _stabCharge; // the game's swingStrength while the button was last held

    /// <summary>The Sabre's stab is charging: the game sees the right button held.</summary>
    public static bool StabHeld => _stabHeld && Time.frameCount - _stabFrame <= 2;

    /// <summary>The Sabre's stab is charging, let go or playing (until she has recovered from it).</summary>
    public static bool Stabbing
    {
        get
        {
            if (!ClickMode || !Plugin.SabreStab.Value) return false;
            if (StabHeld || (_stabUp && _stabFrame == Time.frameCount)) return true;
            var s = Refs.Shooter;
            return Util.Alive(s) && s.meleeAttack && s.stab && Block.IsRealSabre(Block.DrawnSabre());
        }
    }

    /// <summary>
    /// Once per frame: the right button as the game sees it with the Sabre. A cut that is playing or waiting comes
    /// first (the button still held then starts the stab's charge), and a release only counts if the game saw the hold.
    /// </summary>
    private static void StabTick(PlayerShootScript s, Keybind rmb)
    {
        int frame = Time.frameCount;
        if (_stabFrame == frame) return;
        bool fresh = frame - _stabFrame <= 2;
        _stabFrame = frame;
        bool down, up;
        Reading = true;
        try
        {
            down = rmb.down();
            up = rmb.justNowUp();
        }
        catch { down = up = false; }
        finally { Reading = false; }

        bool cut = !s.stab && (s.meleeAttack || Combo.InAttack);
        bool charging = _stabHeld && fresh;
        _stabHeld = down && !s.meleeAttack && !Block.Blocking && !Stunned.Now && (charging || (!cut && !_queued));
        _stabDown = _stabHeld && !charging;
        _stabUp = charging && up && !down;
        if (_stabDown) _stabCharge = 0.05f;
        else if (_stabHeld) _stabCharge = Mathf.Clamp(s.swingStrength, 0.05f, 1f);
    }

    /// <summary>A click is waiting for the next hit (the combo flows toward that hit while recovering).</summary>
    public static bool Queued => _queued;

    private static bool _fireHeld;
    private static int _fireFrame = -10;

    /// <summary>The attack button is held down (as read this frame or the last).</summary>
    public static bool FireHeld => _fireHeld && Time.frameCount - _fireFrame <= 1;

    private static bool _heavy, _extraHeavy;
    private static float _heavyAt;      // when the waiting stab's right click was pressed (game time)
    private static bool _heavyHeld;     // its right button is still held: the stab is charging
    private static float _lastCharge;   // the charge of the stab last handed to the game, 0..1

    /// <summary>Seconds of holding right click for a knife's stab to reach full charge.</summary>
    public const float StabChargeTime = 1f;

    /// <summary>A knife's stab is charging: right click still held (the stab waits for its release).</summary>
    public static bool HeavyCharging => _queued && _heavy && _heavyHeld;

    /// <summary>The charge of the stab now playing (or last played), 0 = a tap, 1 = held the full charge time.</summary>
    public static float StabCharge => _lastCharge;

    /// <summary>The block keys' state for the given read (the knife's throw is on them).</summary>
    private static bool BlockKey(Kind kind)
    {
        bool Read(KeyCode k) => k != KeyCode.None && (kind == Kind.Down ? Input.GetKey(k) : kind == Kind.JustDown ? Input.GetKeyDown(k) : Input.GetKeyUp(k));
        return Read(Plugin.BlockKey.Value) || Read(Plugin.BlockKeyAlt.Value);
    }

    /// <summary>The waiting click is a knife's heavy stab (right click).</summary>
    public static bool HeavyQueued => _queued && _heavy;

    /// <summary>When the waiting click was made (game time): tells one click from the next.</summary>
    public static float QueuedAt => _queuedAt;

    /// <summary>
    /// Called from the Keybind.down / justNowDown / justNowUp prefixes. Returns true when the game should get
    /// <paramref name="result"/> instead of the real key state.
    /// </summary>
    public static bool Override(Keybind bind, Kind kind, out bool result)
    {
        result = false;
        if (Reading || Dual.Reading || bind is null) return false;
        // A right-click special under way (Special): with held attacks the game starts no swing of its own meanwhile
        // (clicks wait for it to end: Combo.ReleaseOk).
        if (Special.Active && !ClickMode && Refs.Shooter is { } sp && Util.Alive(sp) && sp.fire1Bind is { } f1
            && f1.Pointer == bind.Pointer)
        {
            result = false;
            return true;
        }
        // The Bayonet has bounced off his guard (Stunned): the game itself takes its clicks, so they're kept from it here.
        if (Stunned.Now && Block.BayonetInHand() is not null && Refs.Shooter is { } her
            && ((her.fire1Bind is { } left && left.Pointer == bind.Pointer) || (her.rmbBind is { } right && right.Pointer == bind.Pointer)))
            return !(Util.Alive(Refs.Inventory) && Refs.Inventory.invOn);
        if (!ClickMode && !NoStab) return false;
        var s = Refs.Shooter;
        if (!Util.Alive(s)) return false;

        var fire = s.fire1Bind;
        bool isFire = fire is not null && fire.Pointer == bind.Pointer;
        bool isRmb = !isFire && s.rmbBind is { } rmb && rmb.Pointer == bind.Pointer;
        if (!isFire && !isRmb) return false;
        var inv = Refs.Inventory;
        if (Util.Alive(inv) && inv.invOn) return false; // the inventory keeps its clicks
        if (Block.DrawnSabre() is null)
        {
            _queued = _extra = false;
            return false;
        }

        if (isRmb)
        {
            if (Block.KnifeDrawn)
            {
                if (!Plugin.KnifeHeavy.Value) return false; // a knife keeps the game's own right-click stab
                if (ClickMode) Tick(s, s.fire1Bind);         // its stab is ours (right click, read for real)
                // The game's right button (its charged stab, which throws a throwable knife) is the block key now:
                // a knife has no guard. Hold it to charge the throw, let go to throw.
                result = BlockKey(kind);
                return true;
            }
            // (Dual.HideBind has the button first while the left hand holds a pistol.)
            if (ClickMode && Plugin.SabreStab.Value && Block.IsRealSabre(Block.DrawnSabre()))
            {
                StabTick(s, bind);
                // A physics step in the frame of the release drops the charge back to 0.05 before the game reads it
                // here (at 60 frames a second nearly always): the stab gets what was charged.
                if (kind == Kind.JustUp && _stabUp) s.swingStrength = Math.Max(s.swingStrength, _stabCharge);
                result = kind == Kind.Down ? _stabHeld : kind == Kind.JustDown ? _stabDown : _stabUp;
                return true;
            }
            return NoStab; // hidden: no stab, no stab-throw
        }
        if (!ClickMode) return false;

        Tick(s, bind);
        if (kind == Kind.JustUp && _ready)
        {
            // The game reads swingStrength right after this call to start the swing.
            s.swingStrength = Mathf.Clamp(Plugin.ClickStrength.Value, 0.05f, 1f);
            s.saveSwing = s.swingStrength;
            s.stab = false;
            _sentAt = _queuedAt;
            _lastCharge = _heavy ? Mathf.Clamp01((Time.time - _heavyAt) / StabChargeTime) : 0f;
            result = true;
        }
        return true;
    }

    /// <summary>Once per frame: notice clicks, and whether the game could start a swing now.</summary>
    private static void Tick(PlayerShootScript s, Keybind fire)
    {
        if (_frame == Time.frameCount) return;
        _frame = Time.frameCount;
        float now = Time.time; // game time, like the swing it waits for (slow motion stretches both)

        // The click that was handed to the game last frame has started its swing; a click made meanwhile (during
        // the wind-up) now waits for the next hit.
        if (_queued && _sentAt == _queuedAt && (s.isSwinging || s.meleeAttack))
        {
            _queued = _extra;
            _heavy = _extraHeavy;
            _extra = _extraHeavy = false;
            if (_queued)
            {
                _queuedAt = now;
                _queuedUntil = now + 2f;
            }
        }

        bool pressed, heavy = false;
        Reading = true;
        try
        {
            pressed = fire.justNowDown();
            _fireHeld = fire.down();
            _fireFrame = Time.frameCount;
            // A knife: a right click is its heavy stab (queued like a click).
            if (!pressed && Plugin.KnifeHeavy.Value && Block.KnifeDrawn && s.rmbBind is { } rmb && rmb.justNowDown()) pressed = heavy = true;
        }
        catch { pressed = false; }
        finally { Reading = false; }
        if (StabHeld) pressed = false; // the Sabre's stab is charging: no cut in between
        if (Stunned.Now) pressed = _queued = _extra = false; // her blow has bounced off: clicks count for nothing until she has the sword back
        // The Katana (the user's wish, 2026-12-06): holding the button keeps her cutting. It counts as a new click as
        // soon as the last one has started its cut (so the next cut follows as soon as the game allows).
        if (!pressed && !_queued && _fireHeld && Block.KatanaInHand && !Stunned.Now) pressed = true;

        if (pressed && _queued && _sentAt != _queuedAt && !s.meleeAttack)
        {
            _extra = true; // already winding up for a click: this one is for the hit after
            _extraHeavy = heavy;
        }
        else if (pressed)
        {
            _queued = true;
            _heavy = heavy;
            if (heavy) _heavyAt = now;
            _queuedAt = now;
            // During a hit the click waits for it to end; otherwise it only counts right away (after the wind-up).
            _queuedUntil = now + (s.meleeAttack ? 2f / Math.Min(1f, Plugin.Speed) : 0.25f + Math.Max(0f, Math.Max(Plugin.WindUpTime.Value, Plugin.FirstWindUpTime.Value)) / Plugin.Speed);
        }
        if (_queued && Plunge.Holding) _queuedUntil = Math.Max(_queuedUntil, now + 0.5f); // the jump attack waits for the ground
        // A knife's stab charges while right click is held, and waits for its release.
        _heavyHeld = false;
        if (_queued && _heavy && s.rmbBind is { } stabKey)
        {
            Reading = true;
            try { _heavyHeld = stabKey.down(); }
            catch { _heavyHeld = false; }
            finally { Reading = false; }
            if (_heavyHeld) _queuedUntil = Math.Max(_queuedUntil, now + 0.5f);
        }
        if (_queued && now > _queuedUntil) _queued = _extra = false;

        // The game starts a swing on release only when none is playing and the last one has recovered.
        // Clicked combo hits wind up first (Combo.ReleaseOk), then strike.
        _ready = _queued && !s.isSwinging && s.swingTimer <= 0f && Combo.ReleaseOk;
    }

    public static void Reset()
    {
        _queued = _ready = _extra = false;
        _stabHeld = _stabDown = _stabUp = false;
        StabDash.Reset();
        _sentAt = -1f;
    }
}
