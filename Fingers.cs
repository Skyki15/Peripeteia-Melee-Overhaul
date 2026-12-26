using System;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Her fingers with the weapons of this mod. The finger joints are a mod of their own, Flexible Finger Bones (built in here
/// from 1.11.0 to 1.5.7; on its own again as other mods need it too: the user's wish, 2026-12-26). It closes her hands round
/// guns by itself and asks here, every frame and for each hand, how the fingers are with a melee weapon:
///  - the Katana: each hand as the Melee Editor says (KatanaHands: on the hilt, and with it sheathed);
///  - another melee weapon: the melee grip, with the editor's fingers for the pose on top; her left hand on a hilt;
///  - a one-handed gun of Firearm Expansion in her left hand.
/// Without that mod everything else works, her hands stay open as the game made them. It's called by reflection, so this
/// DLL loads (and builds) without it.
/// </summary>
internal static class Fingers
{
    public const string ModGuid = "community.peripeteia.flexiblefingerbones";

    private const float GripNear = 0.05f, GripFar = 0.12f;
    private static readonly float[] A = new float[5], B = new float[5];
    private static Func<string, float[], bool> _grip; // Flexible Finger Bones' settings (Api.Grip)

    /// <summary>The fingers don't move: Flexible Finger Bones isn't there (or too old to ask).</summary>
    public static bool Off { get; private set; } = true;

    /// <summary>Once, as the mod loads (BepInEx has loaded Flexible Finger Bones by then: Plugin's soft dependency).</summary>
    public static void Link()
    {
        try
        {
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(ModGuid, out var info) || info.Instance is null)
            {
                Plugin.L.LogInfo("Fingers: Flexible Finger Bones isn't installed, her hands stay open.");
                return;
            }
            var api = info.Instance.GetType().Assembly.GetType("FlexibleFingerBones.Api");
            var add = api?.GetMethod("AddPoser", BindingFlags.Public | BindingFlags.Static);
            var grip = api?.GetMethod("Grip", BindingFlags.Public | BindingFlags.Static);
            if (add is null || grip is null)
            {
                Plugin.L.LogWarning($"Fingers: Flexible Finger Bones {info.Metadata.Version} is too old, her fingers don't follow the melee weapons' poses. It needs 1.0.0 or newer.");
                return;
            }
            _grip = (Func<string, float[], bool>)Delegate.CreateDelegate(typeof(Func<string, float[], bool>), grip);
            add.Invoke(null, new object[] { Plugin.Name, (Func<bool, Transform, float[], string>)Pose });
            Off = false;
            Plugin.L.LogInfo($"Fingers: with Flexible Finger Bones {info.Metadata.Version}.");
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Fingers: no link to Flexible Finger Bones ({(e.InnerException ?? e).Message}).");
        }
    }

    /// <summary>One finger's amount in a grip of Flexible Finger Bones (its settings), or the usual one without it.</summary>
    public sealed class Amount
    {
        private static readonly float[] All = new float[5];
        private readonly string _of;
        private readonly int _finger;
        private readonly float _usual;

        /// <param name="of">"melee" or "support".</param>
        /// <param name="finger">0 index, 1 middle (ring and little the same), 4 thumb.</param>
        public Amount(string of, int finger, float usual)
        {
            _of = of;
            _finger = finger;
            _usual = usual;
        }

        public float Value => _grip is not null && _grip(_of, All) ? All[_finger] : _usual;
    }

    /// <summary>
    /// How a hand's fingers are now (index, middle, ring, little, thumb; 0 open .. 1 a tight fist), and its name for the
    /// log. Null: Flexible Finger Bones' own grip (a gun, or nothing in her hands). She's alive when it asks.
    /// </summary>
    private static string Pose(bool leftHand, Transform hand, float[] curl)
    {
        if (!Refs.InLevel || Refs.Movement.onMainMenu) return null;
        if (Block.KatanaInHand) return leftHand ? KatanaLeft(curl) : KatanaRight(curl);

        var gun = Refs.Shooter.AttachedGun;
        bool armed = Util.Alive(gun) && gun.gameObject.activeInHierarchy;
        bool melee = armed && Util.Alive(gun.melee) && Util.Alive(gun.melee.GetComponent<ItemInfo>()); // a gun's bayonet has no item
        if (!melee) return leftHand && Dual.LeftFingers(curl) ? "lever grip" : null; // (a one-handed gun of Firearm Expansion)
        var ik = Refs.Movement.IK;
        return leftHand ? MeleeLeft(ik, hand, curl) : MeleeRight(ik, hand, curl);
    }

    // The Katana: her right hand holds it whenever it's out of the sheath (Patches.Relaxed is only her arms' animation: it's
    // 1 for the one-handed draw cut and rising cut too, the sword still in her hand). The left hand grips as far as it's on
    // the hilt (Swing.LeftOnHilt), else takes the sheathed idle's fingers as far as her arms are let go.
    private static float Free => Iai.Sheathed ? 1f : Math.Clamp(Patches.Relaxed, 0f, 1f);

    private static string KatanaRight(float[] curl)
    {
        float onHilt = Iai.Sheathed ? 0f : 1f, free = Free;
        KatanaHands.Curls(false, true, A);
        KatanaHands.Curls(false, false, B);
        for (int i = 0; i < 5; i++) curl[i] = A[i] * onHilt + B[i] * free;
        if (onHilt > 0f) Combo.AddPoseCurl(false, curl); // (the pose's own fingers, set in the Melee Editor)
        return onHilt >= 0.5f ? "Katana grip" : "Katana sheathed";
    }

    private static string KatanaLeft(float[] curl)
    {
        float onHilt = Swing.LeftHiltWeight, free = Free;
        KatanaHands.Curls(true, true, A);
        KatanaHands.Curls(true, false, B);
        for (int i = 0; i < 5; i++) curl[i] = A[i] * onHilt + B[i] * free * (1f - onHilt);
        if (!Iai.Sheathed) Combo.AddPoseCurl(true, curl);
        return onHilt >= 0.5f ? "Katana grip" : free >= 0.5f ? "Katana sheathed" : "open";
    }

    // The Sabre (1.28.0), the Stalingrad and the hook (1.29.0): the melee grip plus the editor's fingers for the pose; her
    // left hand the editor's too: on the Stalingrad's hilt from the support grip, else from open, unless it holds the pistol.
    private static bool Posable => Block.SabreInHand || Block.TwoHandedDrawn || Block.HookDrawn;

    private static string MeleeRight(IKControl ik, Transform hand, float[] curl)
    {
        float on = Combo.StabPosed ? 1f // (1.5.8: the Sabre's stab holds it elsewhere than the game, but holds it)
                                   : Near(hand, ik.rightHandObj, Block.HandShift);
        curl[0] = Plugin.MeleeIndex.Value;
        curl[1] = curl[2] = curl[3] = Plugin.MeleeFingers.Value;
        curl[4] = Plugin.MeleeThumb.Value;
        if (Posable) Combo.AddMoveCurl(false, curl);
        for (int i = 0; i < 5; i++) curl[i] = Math.Clamp(curl[i], 0f, 1f) * on;
        return on < 0.5f ? "open" : !Posable ? "melee grip" : Block.TwoHandedDrawn ? "Stalingrad grip" : Block.HookDrawn ? "hook grip" : "sabre grip";
    }

    private static string MeleeLeft(IKControl ik, Transform hand, float[] curl)
    {
        float hilt = Swing.LeftHiltWeight; // (a two-handed sword's hilt)
        float on = Math.Max(Math.Max(Near(hand, ik.leftHandObj), Near(hand, ik.weaponGrabPoint)), hilt);
        bool stal = Block.TwoHandedDrawn;
        if (!stal && Dual.LeftFingers(curl)) return "lever grip";

        float index = Plugin.SupportIndex.Value, fingers = Plugin.SupportFingers.Value, thumb = Plugin.SupportThumb.Value;
        if (stal || !Posable)
        {
            curl[0] = index;
            curl[1] = curl[2] = curl[3] = fingers;
            curl[4] = thumb;
            if (stal) Combo.AddMoveCurl(true, curl);
            for (int i = 0; i < 5; i++) curl[i] = Math.Clamp(curl[i], 0f, 1f) * on;
            return on < 0.5f ? "open" : stal ? "Stalingrad hilt" : "support grip";
        }

        Array.Clear(B, 0, 5);
        Combo.AddMoveCurl(true, B);
        bool posed = false;
        for (int i = 0; i < 5; i++)
        {
            float grip = i == 0 ? index : i == 4 ? thumb : fingers;
            // (1.5.8, the Sabre's stab: a fist round its thin hilt, and the editor's change to that.)
            if (hilt > 0f) grip = Math.Clamp(Math.Max(grip, Combo.StabFist) + B[i], 0f, 1f);
            float own = Math.Clamp(B[i], 0f, 1f);
            posed |= own > 0.05f;
            curl[i] = grip * on + own * (1f - on);
        }
        return on >= 0.5f ? "support grip" : posed ? "sabre pose" : "open";
    }

    /// <summary>1 when the hand is on the point, fading to 0 a few centimetres away.</summary>
    private static float Near(Transform hand, Transform point, Vector3 shift = default)
    {
        if (!Util.Alive(hand) || !Util.Alive(point)) return 0f;
        float d = (hand.position - point.position - shift).magnitude; // (shift: the Sabre's guard grip, 1.33.0)
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GripNear, GripFar, d));
    }
}
