using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Her arms far from the level's origin (game build of 2026-12-17). More than 500 m away the game poses her at the
/// origin (IKControl.Park), where positions are exact, and draws her hands and coat arms as meshes baked there
/// (LocalSpaceSkin). That's done before CameraPivot.LateUpdate, so whatever mods do to her arms from there on (swings,
/// carrying, the second pistol, her fingers, leaning) didn't show. So they're baked once more just before drawing.
/// </summary>
internal static class FarArms
{
    private static bool _logged;

    /// <summary>Canvas.willRenderCanvases, once her pose for the frame is finished.</summary>
    public static void Rebake()
    {
        if (!Refs.InLevel) return;
        var ik = Refs.Movement.IK;
        if (!Util.Alive(ik) || ik.parked) return;
        var skins = ik.localSkins;
        if (skins is null) return;
        int frame = Time.frameCount;
        bool parked = false;
        try
        {
            for (int i = 0; i < skins.Length; i++)
            {
                var s = skins[i];
                if (!Util.Alive(s) || s.bakedFrame != frame) continue; // (only those the game has baked this frame)
                if (!parked)
                {
                    parked = true;
                    ik.Park();
                }
                s.Bake();
            }
        }
        finally
        {
            if (parked) ik.Unpark();
        }
        if (!parked || _logged) return;
        _logged = true;
        Plugin.L.LogInfo($"Far arms: {Refs.Movement.transform.position.magnitude:0} m from the level's origin, her arms are baked again after the mods' poses.");
    }
}
