using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Her attack bounces off somebody's guard (Stunned, 1.5.8): the cut, the stab or the dash cut runs back the way it came,
/// fast, and the spin cut turns back; she catches the sword there and takes it into her usual hold. Back along the move's
/// own path, so her arms and the blade go nowhere they don't go in the move itself.
/// </summary>
internal static partial class Combo
{
    private enum Bounce { None, Held, Cut, Stab, Dash, Spin }

    // Seconds (game time): thrown back, caught (she's off balance, and her sword gives a little more), and back into her hold,
    // or down to her side with the Sabre and the hook. Together Plugin.StunTime.
    // (Not slower home than this: as she runs, her own arm swings through that way meanwhile, and the sabre jerked.)
    private const float BounceOut = 0.13f, BounceHome = 0.4f;
    private static float BounceCatch => Math.Max(0.07f, Plugin.StunTime.Value - BounceOut - BounceHome);
    private const float BounceWay = 0.24f, BounceGive = 0.05f; // the share of the move's way it's thrown back, and gives then
    private const float BounceTurn = 0.4f;  // the spin cut: until she has turned back

    private static Bounce _bounce;
    private static IntPtr _bounceOf;   // the weapon
    private static float _bounceT;     // seconds since
    private static float _bounceFrom;  // how far the move had got (the share of its way)
    private static float _bounceSpin;  // the spin cut: degrees she was turned
    private static int _bounceStep;    // the cut
    private static bool _bounceBegins;
    private static bool _bounceOneHand; // the Katana was in her right hand alone
    private static Key _bounceAt;      // the pose shown last
    private static WayRound _bounceSide;

    private static float _cutShown;    // how far the cut was in the last frame that showed one (the share of its way)
    private static int _cutFrame = -10;

    /// <summary>Her blow has met a guard that throws it back: whatever move is under way ends here.</summary>
    public static void Bounced()
    {
        var sabre = Block.DrawnSabre();
        if (sabre is null) return;
        bool cutting = Time.frameCount - _cutFrame <= 1;
        _bounce = Bounce.None;
        _bounceOneHand = KatanaOneHanded; // (while nothing of an earlier one counts)
        _bounce = Bounce.Held; // (hardly begun: it only stops)
        _bounceOf = sabre.Pointer;
        _bounceT = _bounceSpin = 0f;
        _bounceFrom = _cutShown;
        _bounceStep = _step;
        _bounceBegins = true;
        _bounceSide = default;
        if (Special.Now == Special.Kind.Spin)
        {
            _bounce = Bounce.Spin;
            _bounceSpin = Spin % 360f;
            if (_bounceSpin < -180f) _bounceSpin += 360f; // (more than half round: on to the front, not all the way back)
        }
        else if (Special.Now == Special.Kind.Dash)
        {
            if (cutting && _cutShown > CutIn) _bounce = Bounce.Dash;
        }
        else if (_sPhase is StabPhase.Thrust or StabPhase.Back)
        {
            _bounce = Bounce.Stab;
            _bounceFrom = _sPhase == StabPhase.Thrust ? StabOut(_sT) : 1f;
        }
        else if (cutting && _step >= 0 && !_stab) _bounce = Bounce.Cut;
    }

    /// <summary>
    /// The Katana's draw cut and its dash cut are one-handed: her left hand takes the hilt again when it's most of the way
    /// back (as after the cuts themselves, RiseLeftHand).
    /// </summary>
    private static bool BounceOneHanded =>
        _bounce != Bounce.None && _bounceOneHand && _bounceT < BounceOut + BounceCatch + BounceHome * RiseLeftHand;

    /// <summary>Drive: her sword thrown back, at this moment; false when it isn't (any more).</summary>
    private static bool BouncePose(in Poses orig, PlayerShootScript s, meleeWeapon melee, out Key pose)
    {
        pose = default;
        if (_bounce == Bounce.None) return false;
        if (melee.Pointer != _bounceOf)
        {
            _bounce = Bounce.None;
            return false;
        }
        if (_bounceBegins) _bounceAt = _haveLast ? _last : AsShown(out var shown) ? shown : Home(orig);
        _bounceBegins = false;
        _bounceT += Time.deltaTime;

        // Nothing is left of the attack, and the combo starts from its first cut again. (The game's own strike ends and
        // recovers meanwhile, unseen; a click afterwards winds up as always.)
        _winding = _follow = _ownRec = _selected = _woundUp = _stab = _noto = false;
        _swinging = s.isSwinging;
        _attacking = s.meleeAttack;
        _inControl = Attack.ClickMode;
        _step = _settleStep = -1;
        _queue = 0f;
        _lastEnd = Time.time;
        _coverFrame = -10;
        _sPhase = StabPhase.None;
        _sStrike = s.isSwinging && s.stab;
        if (_bounce == Bounce.Stab) // (her legs come back out of the lunge as after any stab)
        {
            _sPhase = StabPhase.Back;
            _sHold = 0f;
            _sT = _bounceT;
            _sFrame = Time.frameCount;
        }
        if (_bounce == Bounce.Spin)
        {
            float left = 1f - Mathf.Clamp01(_bounceT / BounceTurn);
            Spin = _bounceSpin * left * left;
        }

        float t = _bounceT - BounceOut - BounceCatch;
        if (t < 0f)
        {
            // Thrown back: at once at full speed, slowing down.
            float u = 1f - Mathf.Clamp01(_bounceT / BounceOut);
            // (The one-handed cuts out of the sheath: not back to her left hip, from there the blade would come through her.)
            float least = _bounceOneHand || _bounce == Bounce.Dash ? CutIn : 0f;
            float room = Math.Max(0f, _bounceFrom - least);
            float at = _bounceFrom - Math.Min(BounceWay, room) * (1f - u * u)
                       - Math.Min(BounceGive, Math.Max(0f, room - BounceWay)) * Mathf.SmoothStep(0f, 1f, (_bounceT - BounceOut) / BounceCatch);
            if (_bounce == Bounce.Cut) _bounceAt = StrikeAt(_strikeFrom, Build(_bounceStep), at);
            else if (_bounce == Bounce.Dash) _bounceAt = StrikeAt(default, DashHit(), at);
            else if (_bounce == Bounce.Stab) _bounceAt = Straight(_sWound, ToKey(StabNow(1)), at, false);
            pose = _bounceAt;
            return true;
        }
        // The Sabre and the hook: straight down to her side, as after every move.
        if (LetDown(BounceHome))
        {
            _bounce = Bounce.None;
            _sPhase = StabPhase.None;
            return false;
        }
        t /= BounceHome;
        pose = Blend(_bounceAt, Home(orig), Ease(Math.Min(1f, t)), ref _bounceSide);
        if (t >= 1f && (!s.meleeAttack || t >= 2f)) _bounce = Bounce.None; // (there; and the game is through with its strike)
        return true;
    }
}
