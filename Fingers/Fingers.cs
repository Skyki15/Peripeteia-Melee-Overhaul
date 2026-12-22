using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Flexible Finger Bones, built into Melee Overhaul (the user's wish, 2026-12-07, 1.11.0; it may go again once the game
/// has finger bones of its own). Rigs the player's hands once per level (GauntletRig) and closes the fingers round what
/// she holds, every frame (CameraPivot.LateUpdate, last: after the animation, the hand IK and the mods' own hands):
///  - the Katana: each hand as the Katana editor says (KatanaHands: on the hilt, and with it sheathed);
///  - right hand on a gun's grip (IKControl.rightHandObj): gun grip; on another melee weapon: melee grip;
///  - left hand on the gun's front (IKControl.leftHandObj, or weaponGrabPoint while reloading), or on a two-handed
///    sword's hilt: support grip;
///  - otherwise open, as the game made the hand.
/// Off while the separate Flexible Finger Bones plugin is installed (both would rig the same hands).
/// </summary>
internal static class Fingers
{
    public const string StandaloneGuid = "community.peripeteia.flexiblefingerbones";

    private const float MaxKnuckle = 80f, MaxMiddle = 90f, MaxTip = 45f, MaxThumbBase = 55f, MaxThumbTip = 50f;
    private const float GripNear = 0.05f, GripFar = 0.12f;

    private sealed class Side
    {
        public string Name;
        public GauntletRig.HandRig Rig;
        public readonly float[] Target = new float[GauntletRig.JointCount];
        public string Shown = "open";
        public Mesh Source, Rigged;
        public readonly List<(SkinnedMeshRenderer smr, Transform[] bones)> Renderers = new();
    }

    private static readonly Side Right = new() { Name = "Right hand" };
    private static readonly Side Left = new() { Name = "Left hand" };
    private static IntPtr _body;
    private static int _tries;
    private static float _nextTry, _nextCheck;
    private static int _logged;
    private static int _standalone = -1; // -1 not checked yet, 0 no, 1 yes
    private static readonly float[] Mix = new float[5], A = new float[5], B = new float[5], Lever = new float[5];

    /// <summary>CameraPivot.LateUpdate postfix (last), the player's own camera pivot.</summary>
    public static void Tick(CameraPivot cp)
    {
        if (!Plugin.FingersOn.Value || Standalone()) return;
        if (!Refs.InLevel || Refs.Cam.Pointer != cp.Pointer || Refs.Movement.onMainMenu) return;
        var ik = Refs.Movement.IK;
        var anim = Util.Alive(ik) ? ik.animator : null;
        if (!Util.Alive(anim)) return;

        if (anim.Pointer != _body)
        {
            _body = anim.Pointer;
            _tries = 0;
            _nextTry = 0f;
            Forget(Right);
            Forget(Left);
        }
        if (Time.unscaledTime >= _nextCheck)
        {
            _nextCheck = Time.unscaledTime + 1f;
            Check(Right);
            Check(Left);
        }
        if ((Right.Rig is null || Left.Rig is null) && _tries < 3 && Time.unscaledTime >= _nextTry)
        {
            _tries++;
            _nextTry = Time.unscaledTime + 2f;
            Build(anim);
        }
        if (Right.Rig is not null && !Right.Rig.Alive) Right.Rig = null;
        if (Left.Rig is not null && !Left.Rig.Alive) Left.Rig = null;
        if (Right.Rig is null && Left.Rig is null) return;

        Decide(ik);
        float k = 1f - MathF.Exp(-Time.deltaTime / Math.Max(0.01f, Plugin.FingerCloseTime.Value / 3f));
        Move(Right, k);
        Move(Left, k);
    }

    /// <summary>The fingers don't move: switched off, or the separate Flexible Finger Bones plugin is there.</summary>
    public static bool Off => !Plugin.FingersOn.Value || _standalone == 1;

    private static bool Standalone()
    {
        if (_standalone >= 0) return _standalone == 1;
        bool there;
        try { there = BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey(StandaloneGuid); }
        catch { there = false; }
        _standalone = there ? 1 : 0;
        if (there)
            Plugin.L.LogWarning("Fingers: the separate Flexible Finger Bones plugin is installed, so Melee Overhaul's own " +
                                "fingers (and the Katana editor's finger lines) stay off. Remove BepInEx\\plugins\\FlexibleFingerBones " +
                                "to use the built-in ones.");
        else Plugin.L.LogInfo("Fingers: built-in finger joints on (Flexible Finger Bones).");
        return there;
    }

    // ------------------------------------------------------------------ poses

    private static void Decide(IKControl ik)
    {
        bool on = !Refs.Health.dead;
        var gun = on ? Refs.Shooter.AttachedGun : null;
        bool armed = Util.Alive(gun) && gun.gameObject.activeInHierarchy;
        bool melee = armed && Util.Alive(gun.melee) && Util.Alive(gun.melee.GetComponent<ItemInfo>()); // a gun's bayonet has no item

        if (on && Block.KatanaInHand)
        {
            // The Katana: her right hand holds it whenever it's out of the sheath (Patches.Relaxed is only her arms'
            // animation: it's 1 for the one-handed draw cut and rising cut too, the sword still in her hand). The left
            // hand grips as far as it's on the hilt (Swing.LeftOnHilt), else takes the sheathed idle's fingers as
            // far as her arms are let go.
            float onHilt = Iai.Sheathed ? 0f : 1f;
            float free = Iai.Sheathed ? 1f : Math.Clamp(Patches.Relaxed, 0f, 1f);
            KatanaHands.Curls(false, true, A);
            KatanaHands.Curls(false, false, B);
            for (int i = 0; i < 5; i++) Mix[i] = A[i] * onHilt + B[i] * free;
            if (onHilt > 0f) Combo.AddPoseCurl(false, Mix); // (the pose's own fingers, set in the Katana editor)
            Aim(Right, Mix, onHilt >= 0.5f ? "Katana grip" : "Katana sheathed");

            float leftHilt = Swing.LeftHiltWeight;
            KatanaHands.Curls(true, true, A);
            KatanaHands.Curls(true, false, B);
            for (int i = 0; i < 5; i++) Mix[i] = A[i] * leftHilt + B[i] * free * (1f - leftHilt);
            if (onHilt > 0f) Combo.AddPoseCurl(true, Mix);
            Aim(Left, Mix, leftHilt >= 0.5f ? "Katana grip" : free >= 0.5f ? "Katana sheathed" : "open");
            return;
        }

        float right = armed && Right.Rig is not null ? Near(Right.Rig.Hand, ik.rightHandObj, Block.HandShift) : 0f;
        float left = armed && Left.Rig is not null
            ? Math.Max(Near(Left.Rig.Hand, ik.leftHandObj), Near(Left.Rig.Hand, ik.weaponGrabPoint)) : 0f;
        if (melee) left = Math.Max(left, Swing.LeftHiltWeight); // (a two-handed sword's hilt)
        bool lever = on && Dual.LeftFingers(Lever);             // (a one-handed gun of Firearm Expansion in her left hand)

        bool stal = Block.TwoHandedDrawn;
        if (melee && (Block.SabreInHand || stal || Block.HookDrawn))
        {
            // The Sabre (1.28.0), the Stalingrad and the hook (1.29.0): the melee grip plus the editor's fingers for
            // the pose; her left hand the editor's too: on the Stalingrad's hilt from the support grip, else from open,
            // unless it holds the pistol.
            Mix[0] = Plugin.MeleeIndex.Value;
            Mix[1] = Mix[2] = Mix[3] = Plugin.MeleeFingers.Value;
            Mix[4] = Plugin.MeleeThumb.Value;
            Combo.AddMoveCurl(false, Mix);
            for (int i = 0; i < 5; i++) Mix[i] = Math.Clamp(Mix[i], 0f, 1f) * right;
            Aim(Right, Mix, right >= 0.5f ? (stal ? "Stalingrad grip" : Block.HookDrawn ? "hook grip" : "sabre grip") : "open");

            if (stal)
            {
                Mix[0] = Plugin.SupportIndex.Value;
                Mix[1] = Mix[2] = Mix[3] = Plugin.SupportFingers.Value;
                Mix[4] = Plugin.SupportThumb.Value;
                Combo.AddMoveCurl(true, Mix);
                for (int i = 0; i < 5; i++) Mix[i] = Math.Clamp(Mix[i], 0f, 1f) * left;
                Aim(Left, Mix, left >= 0.5f ? "Stalingrad hilt" : "open");
                return;
            }

            if (lever) { Aim(Left, Lever, "lever grip"); return; }

            Array.Clear(B, 0, 5);
            Combo.AddMoveCurl(true, B);
            bool posed = false;
            for (int i = 0; i < 5; i++)
            {
                float grip = i == 0 ? Plugin.SupportIndex.Value : i == 4 ? Plugin.SupportThumb.Value : Plugin.SupportFingers.Value;
                float own = Math.Clamp(B[i], 0f, 1f);
                posed |= own > 0.05f;
                Mix[i] = grip * left + own * (1f - left);
            }
            Aim(Left, Mix, left >= 0.5f ? "support grip" : posed ? "sabre pose" : "open");
            return;
        }

        if (melee) Aim(Right, Plugin.MeleeFingers.Value, Plugin.MeleeIndex.Value, Plugin.MeleeThumb.Value, right, "melee grip");
        else Aim(Right, Plugin.GunFingers.Value, Plugin.GunTrigger.Value, Plugin.GunThumb.Value, right, "gun grip");
        if (lever) Aim(Left, Lever, "lever grip");
        else Aim(Left, Plugin.SupportFingers.Value, Plugin.SupportIndex.Value, Plugin.SupportThumb.Value, left, "support grip");
    }

    /// <summary>1 when the hand is on the point, fading to 0 a few centimetres away.</summary>
    private static float Near(Transform hand, Transform point, Vector3 shift = default)
    {
        if (!Util.Alive(hand) || !Util.Alive(point)) return 0f;
        float d = (hand.position - point.position - shift).magnitude; // (shift: the Sabre's guard grip, 1.33.0)
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GripNear, GripFar, d));
    }

    private static void Aim(Side s, float fingers, float index, float thumb, float amount, string what)
    {
        Mix[0] = index * amount;
        Mix[1] = Mix[2] = Mix[3] = fingers * amount;
        Mix[4] = thumb * amount;
        Aim(s, Mix, amount >= 0.5f ? what : "open");
    }

    /// <summary>Each finger's curl (index, middle, ring, little, thumb; 0 open .. 1 a tight fist) as the hand's target.</summary>
    private static void Aim(Side s, float[] curl, string shown)
    {
        if (s.Rig is null) return;
        for (int f = 0; f < 4; f++)
        {
            float a = Math.Clamp(curl[f], 0f, 1f);
            s.Target[f * 3] = a * MaxKnuckle;
            s.Target[f * 3 + 1] = a * MaxMiddle;
            s.Target[f * 3 + 2] = a * MaxTip;
        }
        float t = Math.Clamp(curl[4], 0f, 1f);
        s.Target[12] = t * MaxThumbBase;
        s.Target[13] = t * MaxThumbTip;
        if (shown == s.Shown) return;
        s.Shown = shown;
        if (_logged++ < 40) Plugin.L.LogInfo($"Fingers, {s.Name.ToLowerInvariant()}: {shown}");
    }

    private static void Move(Side s, float k)
    {
        var rig = s.Rig;
        if (rig is null) return;
        for (int j = 0; j < GauntletRig.JointCount; j++)
        {
            float a = rig.Angle[j] + (s.Target[j] - rig.Angle[j]) * k;
            if (Math.Abs(a - s.Target[j]) < 0.01f) a = s.Target[j];
            rig.Bend(j, a);
        }
    }

    // ------------------------------------------------------------------ rigging

    private static void Forget(Side s)
    {
        s.Rig = null;
        s.Source = s.Rigged = null;
        s.Renderers.Clear();
        s.Shown = "open";
    }

    /// <summary>
    /// If something gave a rigged renderer another mesh: the hand's own mesh again gets the rigged copy back; any other
    /// mesh gets the renderer's own bones back (the finger joints would not match it).
    /// </summary>
    private static void Check(Side s)
    {
        if (s.Rig is null || !Util.Alive(s.Rigged)) return;
        for (int i = s.Renderers.Count - 1; i >= 0; i--)
        {
            var (smr, bones) = s.Renderers[i];
            if (!Util.Alive(smr))
            {
                s.Renderers.RemoveAt(i);
                continue;
            }
            var mesh = smr.sharedMesh;
            if (Util.Alive(mesh) && mesh.Pointer == s.Rigged.Pointer) continue;
            if (Util.Alive(mesh) && Util.Alive(s.Source) && mesh.Pointer == s.Source.Pointer)
            {
                smr.sharedMesh = s.Rigged;
                if (_logged++ < 40) Plugin.L.LogInfo($"Fingers, {s.Name.ToLowerInvariant()}: '{smr.name}' had its own mesh back, rigged again.");
                continue;
            }
            MeshIO.SetBones(smr, bones);
            s.Renderers.RemoveAt(i);
            if (_logged++ < 40) Plugin.L.LogInfo($"Fingers, {s.Name.ToLowerInvariant()}: '{smr.name}' got another mesh ('{(Util.Alive(mesh) ? mesh.name : "none")}'), its fingers are left alone.");
        }
    }

    private static void Build(Animator anim)
    {
        var smrs = anim.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToArray();
        bool last = _tries >= 3;
        if (Right.Rig is null) RigHand(Right, anim.GetBoneTransform(HumanBodyBones.RightHand), smrs, "R", last);
        if (Left.Rig is null) RigHand(Left, anim.GetBoneTransform(HumanBodyBones.LeftHand), smrs, "L", last);
    }

    /// <summary>
    /// Finds the mesh that makes this hand (the one with the most vertices on the hand bone alone), works out its finger
    /// rig, makes the joints and gives every renderer of that mesh the rigged copy.
    /// </summary>
    private static void RigHand(Side s, Transform hand, SkinnedMeshRenderer[] smrs, string tag, bool last)
    {
        string name = "Fingers, " + s.Name.ToLowerInvariant();
        if (!Util.Alive(hand))
        {
            if (last) Plugin.L.LogWarning($"{name}: no hand bone in her rig, left as it is.");
            return;
        }

        var groups = new Dictionary<IntPtr, (Mesh mesh, int bone, List<SkinnedMeshRenderer> list)>();
        foreach (var smr in smrs)
        {
            if (!Util.Alive(smr)) continue;
            var mesh = smr.sharedMesh;
            if (!Util.Alive(mesh) || !mesh.isReadable || mesh.name.EndsWith(" (fingers)", StringComparison.Ordinal)) continue;
            var bones = MeshIO.Bones(smr);
            int bone = Array.FindIndex(bones, b => Util.Alive(b) && b.Pointer == hand.Pointer);
            if (bone < 0) continue;
            if (!groups.TryGetValue(mesh.Pointer, out var g)) groups[mesh.Pointer] = g = (mesh, bone, new List<SkinnedMeshRenderer>());
            if (g.bone == bone) g.list.Add(smr);
        }

        GauntletRig.Plan best = null;
        (Mesh mesh, int bone, List<SkinnedMeshRenderer> list) bestGroup = default;
        BoneWeight[] bestWeights = null;
        Matrix4x4[] bestBind = null;
        var reasons = new List<string>();
        foreach (var g in groups.Values)
        {
            try
            {
                var bind = MeshIO.Bindposes(g.mesh);
                var weights = MeshIO.Weights(g.mesh);
                if (g.bone >= bind.Length) continue;
                var plan = GauntletRig.Analyse(MeshIO.Vertices(g.mesh), weights, bind[g.bone], g.bone, MeshIO.Triangles(g.mesh), out var why);
                if (plan is null)
                {
                    if (!why.StartsWith("only ", StringComparison.Ordinal)) reasons.Add($"'{g.mesh.name}': {why}");
                    continue;
                }
                if (best is not null && plan.Moved <= best.Moved) continue;
                best = plan;
                bestGroup = g;
                bestWeights = weights;
                bestBind = bind;
            }
            catch (Exception e)
            {
                reasons.Add($"'{g.mesh.name}': {e.GetType().Name} {e.Message}");
            }
        }
        if (best is null)
        {
            if (last) Plugin.L.LogWarning($"{name}: no gauntlet fingers found, left as it is." + (reasons.Count > 0 ? " " + string.Join("; ", reasons) : ""));
            return;
        }

        var rig = GauntletRig.MakeJoints(best, hand, GauntletRig.FingerBases(hand), bestBind[bestGroup.bone], $"Flexible Finger Bones {tag} ");
        var rigged = GauntletRig.RiggedCopy(bestGroup.mesh, best, rig, bestWeights, bestBind);
        var names = new List<string>();
        foreach (var smr in bestGroup.list)
        {
            var bones = MeshIO.Bones(smr);
            if (bones.Length != bestBind.Length) continue;
            MeshIO.SetBones(smr, bones.Concat(rig.Joints).ToArray());
            smr.sharedMesh = rigged;
            s.Renderers.Add((smr, bones));
            names.Add(smr.name);
        }
        s.Rig = rig;
        s.Source = bestGroup.mesh;
        s.Rigged = rigged;
        Plugin.L.LogInfo($"{name} rigged ({string.Join(", ", names)}; mesh '{bestGroup.mesh.name}', {best.Moved} vertices now follow " +
                         $"{GauntletRig.JointCount} finger joints): {best.Report}");
    }
}
