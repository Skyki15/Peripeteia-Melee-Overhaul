using UnityEngine;

namespace MeleeOverhaul;

/// <summary>The live player's components. Re-found after loads, deaths and level changes.</summary>
internal static class Refs
{
    public static PlayerMovement Movement;
    public static HealthScript Health;
    public static PlayerShootScript Shooter;
    public static CameraPivot Cam;
    public static AugSelect Augs;
    public static Inventory3D Inventory;
    public static FootstepController Surfaces;

    private static float _nextSearch;

    public static bool InLevel => Util.Alive(Movement) && Util.Alive(Health) && Util.Alive(Cam) && Util.Alive(Shooter);

    public static bool Busy()
    {
        try { return SaveSystem.isSaving || SaveSystem.isLoading || SaveSystem.transitioningScenesFromLoad; }
        catch { return true; }
    }

    public static void Refresh()
    {
        float now = Time.unscaledTime;
        if (now < _nextSearch) return;
        _nextSearch = now + 1f;

        if (InLevel && !Movement.onMainMenu && !Health.dead) return;

        Movement = null;
        Health = null;
        Shooter = null;
        Cam = null;
        foreach (var pm in Object.FindObjectsOfType<PlayerMovement>())
        {
            if (!Util.Alive(pm) || pm.onMainMenu) continue;
            var hs = pm.playerHP;
            if (!Util.Alive(hs) || hs.dead) continue;
            Movement = pm;
            Health = hs;
            Shooter = pm.playerShoot;
            Cam = pm.camPivot;
            Augs = pm.augs;
            break;
        }
        if (!Util.Alive(Movement)) return;

        var hub = GameObjects.Instance;
        Inventory = Util.Alive(Shooter) ? (Shooter.inventory ?? Shooter.inv) : null;
        if (!Util.Alive(Inventory) && Util.Alive(hub)) Inventory = hub.inventory3D;
        Surfaces = Util.Alive(hub) ? hub.footstepController : null;
        if (!Util.Alive(Surfaces)) Surfaces = Object.FindObjectOfType<FootstepController>();
    }
}
