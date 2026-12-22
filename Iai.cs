using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The Katana's draw (the user's wish, 2026-12-06). Equipped, the Katana stays in its sheath at her left hip and her
/// hands are free. An attack draws it: her right hand goes to the hilt and the first cut comes straight out of the
/// sheath (the draw cut, Combo's DrawStep: faster and harder than the others). Holding the attack button keeps her
/// cutting, with both hands on the hilt (Attack). Once she stops (the button let go and the last cut over), she puts
/// it back in the sheath (Combo.Noto). The block key draws it at once into the guard (Block.Tick).
///
/// While it's in the sheath the game still has the Katana in her hand: that one is hidden (its renderers forced off)
/// and the sheath shows its own copy (Sheath.cs); her arm hangs free (the low carry, Carry.cs), her left hand too.
/// </summary>
internal static class Iai
{
    private static IntPtr _for;              // the Katana in her hand this state is for
    private static bool _sheathed = true;
    private static float _settleUntil = -1f; // game time: just sheathed, her arm still letting go of the hilt
    private static int _logs;

    // The Katana in her hand whose renderers are forced off (while it's in the sheath).
    private static meleeWeapon _hidden;
    private static readonly List<Renderer> HiddenRenderers = new();
    private static float _nextScan;

    /// <summary>The Katana in her hand (the state follows it: one that has just come into her hand is in its sheath).</summary>
    private static meleeWeapon Katana()
    {
        var k = Block.DrawnSabre();
        if (k is null || !Block.IsKatana(k))
        {
            _for = IntPtr.Zero;
            return null;
        }
        if (k.Pointer != _for)
        {
            _for = k.Pointer;
            _sheathed = true;
            _settleUntil = -1f;
        }
        return k;
    }

    /// <summary>The Katana in her hand is in its sheath (false when she has none in her hand).</summary>
    public static bool Sheathed => Katana() is not null && _sheathed;

    /// <summary>It has just gone into its sheath: the hidden sword stays there while her arm lets go of the hilt.</summary>
    public static bool Settling => Sheathed && Time.time < _settleUntil;

    /// <summary>Her hands are off the hilt: it's in its sheath, or it's in one hand (the draw cut, putting it away).</summary>
    public static bool OneHanded => Katana() is not null && (_sheathed || Combo.KatanaOneHanded);

    /// <summary>Out of the sheath, into her hand.</summary>
    public static void Draw(string why)
    {
        var k = Katana();
        if (k is null || !_sheathed) return;
        _sheathed = false;
        _settleUntil = -1f;
        _drawnFrame = Time.frameCount;
        KatanaSounds.Draw(k);
        Log($"Katana: drawn ({why}).");
    }

    private static int _drawnFrame = -10;

    /// <summary>It has only just come out of its sheath (this frame or the last two): the guard rises from there.</summary>
    public static bool JustDrawn => Katana() is not null && !_sheathed && Time.frameCount - _drawnFrame <= 2;

    /// <summary>Back in its sheath (the end of putting it away); her arm lets go of the hilt over the next moment.</summary>
    public static void Sheathe(float settle)
    {
        if (Katana() is null) return;
        _sheathed = true;
        _settleUntil = Time.time + settle;
        Log("Katana: back in its sheath.");
    }

    /// <summary>A new attack: her arm isn't letting go of the hilt any more.</summary>
    public static void EndSettle() => _settleUntil = -1f;

    /// <summary>Before saves and loads: shown again, and in its sheath the next time it's in her hand.</summary>
    public static void Reset()
    {
        _for = IntPtr.Zero;
        _sheathed = true;
        _settleUntil = -1f;
        Show();
    }

    private static void Log(string line)
    {
        if (_logs >= 6 && !Plugin.LogHits.Value) return;
        _logs++;
        Plugin.L.LogInfo(line);
    }

    /// <summary>CameraPivot.LateUpdate postfix (before the sheath): the Katana in her hand is hidden while it's in the sheath.</summary>
    public static void Late()
    {
        var k = Plugin.Enabled.Value && Refs.InLevel ? Katana() : null;
        bool hide = k is not null && _sheathed;
        if (_hidden is not null)
        {
            bool same = hide && Util.Alive(_hidden) && _hidden.Pointer == k.Pointer;
            // Her hands switching to something else with the Katana in its sheath: it stays hidden until it's put away
            // (dropped, it's off her weapon slot and shows again).
            bool leaving = k is null && Plugin.Enabled.Value && Util.Alive(_hidden) && _hidden.gameObject.activeInHierarchy
                           && Util.Alive(Refs.Cam) && Util.IsUnder(_hidden.transform, Refs.Cam.WeaponSlot);
            if (!same && !leaving) Show();
        }
        if (!hide) return;
        // Its renderers once, then again now and then (in case the game or another mod adds or changes any).
        if (_hidden is null || Time.unscaledTime >= _nextScan) Hide(k);
    }

    private static void Hide(meleeWeapon k)
    {
        _hidden = k;
        _nextScan = Time.unscaledTime + 0.5f;
        HiddenRenderers.Clear();
        foreach (var r in k.GetComponentsInChildren<Renderer>(true))
        {
            if (!Util.Alive(r)) continue;
            HiddenRenderers.Add(r);
            if (!r.forceRenderingOff) r.forceRenderingOff = true;
        }
    }

    private static void Show()
    {
        foreach (var r in HiddenRenderers)
            if (Util.Alive(r) && r.forceRenderingOff) r.forceRenderingOff = false;
        HiddenRenderers.Clear();
        _hidden = null;
    }
}
