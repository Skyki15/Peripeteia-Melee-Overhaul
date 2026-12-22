using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The game's crosshair: where her shots are aimed (used to aim the left-hand pistol). Your guns keep their own
/// accuracy (the pin-point option was for testing and is gone).
/// </summary>
internal static class Pistols
{
    private const float Range = 500f;

    /// <summary>
    /// The game's crosshair ray: PlayerShootScript.attachedCam through PlayerShootScript.ScreenPosition, as
    /// PlayerShootScript.Update aims the gun in the right hand.
    /// </summary>
    public static bool CrosshairRay(PlayerShootScript shooter, out Ray ray)
    {
        ray = default;
        var cam = Util.Alive(shooter.attachedCam) ? shooter.attachedCam : Camera.main;
        if (!Util.Alive(cam)) return false;
        var view = cam.transform;
        ray = new Ray(view.position, view.forward);
        try
        {
            var r = cam.ScreenPointToRay(shooter.ScreenPosition);
            if (r.direction.sqrMagnitude > 0.5f) ray = r;
        }
        catch (Exception e) { Util.Warn("crosshair", e); }
        return true;
    }

    /// <summary>What the crosshair is on (the player's shots' layers, no triggers), else the point at the range.</summary>
    public static Vector3 CrosshairPoint(PlayerShootScript shooter, Ray ray, float range, out bool hit)
    {
        hit = Physics.Raycast(ray, out var h, range, (int)shooter.ignoreLayers, QueryTriggerInteraction.Ignore);
        return ray.origin + ray.direction * (hit ? Math.Max(1f, h.distance) : range);
    }
}
