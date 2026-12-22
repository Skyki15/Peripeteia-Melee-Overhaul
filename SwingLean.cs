using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// (1.42.2) Leaning with a sword in her hands. The weapon in her hands hangs from the game's WeaponLocation, a holder
/// between the weapon slot and the weapon: the game rolls it with her lean every frame (PlayerMovement.Update), and
/// Gunplay Overhaul's lean turns it with the tilted view (its CameraPivot.LateUpdate postfix, which runs before ours).
/// Everything here puts her hands where the weapon slot says the sword is, so with the holder turned her hands came
/// off the sword (the user's video, 2026-12-09: the Katana's guard while leaning). So first of all the holder's turn
/// is moved onto the slot itself: the sword stays where it is drawn, and the slot is where it really is.
/// The game sets the holder afresh every frame; the slot goes back with the rest of the swing (Restore) before the
/// game's next update.
/// </summary>
internal static partial class Swing
{
    private static int _foldFrame = -1;
    private static float _foldAngle, _foldMove;
    private static bool _foldLogged;

    /// <summary>CameraPivot.LateUpdate postfix, before anything here poses her or the sword.</summary>
    public static void FoldHolder(CameraPivot cp)
    {
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        var slot = cp.WeaponSlot;
        var pm = Refs.Movement;
        if (!Util.Alive(slot) || !Util.Alive(pm)) return;
        var holder = pm.WeaponLocation;
        if (!Util.Alive(holder) || holder.parent is null || holder.parent.Pointer != slot.Pointer) return;
        var sword = Block.DrawnSabre();
        if (sword is null || !Util.IsUnder(sword.transform, holder)) return;
        var lp = holder.localPosition;
        var lr = holder.localRotation;
        if (lp.sqrMagnitude < 1e-10f && Same(lr, Quaternion.identity)) return;

        var pos = holder.position;
        var rot = holder.rotation;
        _foldAngle = Quaternion.Angle(slot.rotation, rot);
        _foldMove = (pos - slot.position).magnitude;
        Remember(slot);
        slot.SetPositionAndRotation(pos, rot);
        holder.localPosition = Vector3.zero;
        holder.localRotation = Quaternion.identity;
        Seal();
        _foldFrame = Time.frameCount;
    }

    /// <summary>(1.43.7, for the log) This frame's lean fold: how far the holder was moved and turned, else null.</summary>
    internal static string FoldNow => _foldFrame == Time.frameCount
        ? $"a lean's turn of the sword's holder, {_foldMove * 100f:F1} cm and {_foldAngle:F1} deg, went onto the weapon slot this frame"
        : "no lean's turn of the sword's holder this frame";

    /// <summary>After her hands are posed: once, how a lean's turn of the holder was taken (for the log).</summary>
    public static void ReportFold()
    {
        if (_foldLogged || _foldFrame != Time.frameCount || _foldAngle < 5f) return;
        _foldLogged = true;
        Plugin.L.LogInfo($"Lean: the sword's holder (WeaponLocation) was turned {_foldAngle:F0} deg and moved " +
                         $"{_foldMove * 100f:F0} cm in the weapon slot; that turn went onto the slot, so her hands follow the sword " +
                         $"(her right hand {RightShort * 100f:F0} cm short of the grip this frame).");
    }
}
