using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The combo's poses for the right-click specials (Special.cs, 1.6.0): the Katana's dash cut and the two-handed
/// sword's spin cut. Drive shows them over everything else (but the Katana editor) while one is under way.
/// </summary>
internal static partial class Combo
{
    /// <summary>Degrees the spin cut has turned her whole body round (to her left: down to -360); 0 otherwise.</summary>
    public static float Spin { get; private set; }

    /// <summary>A special's cut is sweeping now (its blade's trail shows).</summary>
    public static bool SpecialCutting { get; private set; }

    /// <summary>An attack of the combo is under way: winding up, cutting or recovering (not the pause between hits).</summary>
    public static bool InAttack => _attacking || _winding || _swinging || _follow || _ownRec;

    // The dash cut (the Katana): her right hand alone, one cut from her left round to her right as she dashes through
    // (1.6.1, after the user's reference video: an iai dash, low and leaning forward the whole way; 1.6.0 stood
    // upright and ended with her arm pointing straight out to the side).
    //   1. The iai stance: deep in her knees, her chest bent well forward and turned to the left, her right hand on
    //      the hilt at her left hip (in the sheath: DashSheathKey; drawn, the blade held low there pointing back).
    //   2. Out to her left, low; 3. level through the front at her waist, the arm reaching forward;
    //   4. the finish: still low and bent forward, her chest turned to the right, the sword arm swept on up to her
    //      right with the blade rising up and back; 5. held a moment, settling a little lower (DashSettle).
    // (DashKeys and DashSettle can be changed with the Katana editor: ComboEdit.cs.)
    // 1.22.1: stance, start and middle as the user set them with the editor (2026-12-08); the rest of their save (left
    // hand on the sheath, elbows, sheath, blade twist, in the sheath) is in ComboEdit.MakePoseCurl. Were
    // (-40, 30, -0.30, -0.30, 0.28, -0.55, -0.20, -0.81), (-30, 32, -0.24, -0.26, 0.45, -0.85, -0.18, 0.50, 0.14, 0.25)
    // and (10, 30, 0.02, -0.20, 0.55, 0.15, -0.08, 1).
    private static readonly BodyKey[] DashKeys =
    {
        // (1.24.4: all five set again by the user, 2026-12-08; 1.22.1's hands were -0.2032, -0.254, 0.1752 /
        // 0.4514, -0.8706, 0.6213 / 0.3886, 0.0096, 0.3332 / 0.30, 0.36, 0.25 / 0.30, 0.30, 0.24.)
        new(-53f, 32f, 0.1056f, 0.2908f, 0.7045f, -0.4378f, -0.4084f, -0.801f, 0.08f, 0.22f, -0.03f),
        new(-75f, 18.25f, 0.6338f, -0.5019f, 1f, -0.9825f, 0.0438f, -0.1808f, 0.14f, 0.25f, -0.02f),
        new(-37f, 17f, 0.3838f, -0.2044f, 0.6233f, 0.1735f, 0.0239f, 0.9845f, 0.18f, 0.26f, 0f),
        new(55f, 25f, 0.3685f, 0.0161f, 0.4506f, 0.8185f, 0.0378f, 0.5733f, 0.16f, 0.24f, 0.05f),
    };
    private static BodyKey DashSettle = new(52f, 28f, 0.4095f, 0.1533f, 0.4155f, 0.8842f, 0.131f, 0.4484f, 0.15f, 0.27f, 0.05f);
    // The mod's own, for the editor's reset (here, after them, so they're set first).
    private static readonly BodyKey[] DashDefaults = (BodyKey[])DashKeys.Clone();
    private static readonly BodyKey DashSettleDefault = DashSettle;

    /// <summary>The dash cut's stance with the Katana still in its sheath: her hand on the hilt there.</summary>
    private static Key DashSheathKey()
    {
        var key = ToKey(DashKeys, 0, 0);
        if (Sheath.SlotInSheath(out var slot, out var rot))
        {
            key.Slot = slot;
            key.Rot = rot;
        }
        return key;
    }

    private static Hit DashHit() => new()
    {
        Wind = Special.FromSheath ? DashSheathKey() : ToKey(DashKeys, 0, 0),
        Start = ToKey(DashKeys, 0, 1),
        Mid = ToKey(DashKeys, 0, 2),
        End = ToKey(DashKeys, 0, 3),
    };

    // The spin cut (a two-handed sword): from its usual wind-up over her right shoulder the blade comes down level,
    // held out to her right with both hands in front of her chest, edge leading; meanwhile her whole body turns once
    // round to her left (Spin: Swing.cs turns her about her hips), and then the blade goes back to its hold.
    // (1.29.0: both set in the Stalingrad editor. The wind-up is the first slash's, a copy of its own.)
    // (1.43.3: both hands placed by the user in the Stalingrad editor, 2026-12-09; were (-0.04, -0.02, 0.38) and (0, 0.06, 0.28))
    private static BodyKey SpinOut = new(30f, 4f, 0.1225f, -0.0625f, 0.4999f, 1f, 0f, 0.10f, 0.06f, 0.08f, 0f);
    private static readonly BodyKey SpinOutDefault = SpinOut;
    private static BodyKey SpinWind = new(50f, 0f, 0.1117f, -0.0116f, 0.4911f, 0.75f, 0.15f, -0.65f, -0.05f, 0.02f, 0.06f);
    private static readonly BodyKey SpinWindDefault = SpinWind;

    private static Key SpinWindKey() => ToKey(SpinWind, TwoHandedHits[1].Blade - SpinWind.Blade, StalSpin, 0);
    private static Key SpinOutKey() => ToKey(SpinOut, Vector3.forward, StalSpin, 1);
    private const float SpinOutAt = 0.25f; // share of the turn by which the blade is out level

    private static Key _spFrom; // where the sword was as the special began
    private static bool _spHave;

    /// <summary>A special begins (Special.Begin): the combo stops whatever it was showing (putting the Katana away).</summary>
    public static void SpecialBegins()
    {
        _spHave = false;
        _noto = false;
        _follow = _ownRec = false;
        Iai.EndSettle();
    }

    /// <summary>The special is over: the next attack starts the combo from its first hit; the Katana is held ready a while.</summary>
    public static void SpecialEnds()
    {
        _spHave = false;
        Spin = _bounce == Bounce.Spin ? _bounceSpin : 0f; // (1.5.8: thrown back in the middle of a turn, she stays turned until Drive goes on with it)
        SpecialCutting = false;
        _step = -1;
        _lastEnd = Time.time;
    }

    /// <summary>This frame's pose of the special under way (false: none).</summary>
    private static bool SpecialPose(in Poses orig, out Key pose)
    {
        pose = default;
        Spin = 0f;
        SpecialCutting = false;
        var kind = Special.Now;
        if (kind == Special.Kind.None) return false;
        _noto = false;
        var rest = Home(orig);
        if (!_spHave)
        {
            // From where the sword is: lowered in the carry (the Katana in its sheath), or the combo's last pose.
            _spHave = true;
            _spFrom = Carry.LastCarry(out var carryPos, out var carryRot) ? new Key { Slot = carryPos, Rot = carryRot }
                    : _haveLast ? _last : rest;
        }
        float t = Special.T;
        if (kind == Special.Kind.Dash)
        {
            var hit = DashHit();
            float cut = t - Special.DashWind, hold = cut - Special.DashTime, back = hold - Special.DashHold;
            if (cut < 0f) pose = Blend(_spFrom, hit.Wind, Ease(Math.Max(0f, t) / Special.DashWind));
            else if (hold < 0f)
            {
                pose = CutPose(hit.Wind, hit, cut / Special.DashTime);
                SpecialCutting = true;
            }
            else
            {
                var settled = ToKey(DashSettle, DashKeys[3].Blade - DashKeys[2].Blade, EditDash, 4);
                if (back < 0f) pose = Blend(hit.End, settled, Ease(Math.Min(1f, hold / Special.DashHold)));
                else pose = Blend(settled, rest, Ease(Math.Min(1f, back / Special.DashBack)));
            }
            return true;
        }
        var wind = SpinWindKey();
        var held = SpinOutKey();
        float turn = t - Special.SpinWind;
        if (turn < 0f) pose = Blend(_spFrom, wind, Ease(Math.Max(0f, t) / Special.SpinWind));
        else if (Special.SpinTurn(t, out float angle)) // (kept going, she turns on with the blade held out)
        {
            pose = Blend(wind, held, Ease(Math.Min(1f, turn / Special.SpinTime / SpinOutAt)));
            Spin = angle;
            SpecialCutting = true;
        }
        else pose = Blend(held, rest, Ease(Math.Min(1f, (t - Special.SpinTurnEnd) / Special.SpinBack)));
        return true;
    }
}
