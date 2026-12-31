using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Melee Overhaul: hold the block key with the sabre drawn to raise it into a guard and deflect bullets (and enemy
/// melee hits) from the front, perfect parries send bullets back along the crosshair; the sabre is held one-handed,
/// carried low and relaxed, and its attacks chain into a combo of slashes.
/// (Formerly "Sabre Overhaul", GUID community.peripeteia.sabreoverhaul, and before that "Peripeteia Sabre Block",
/// GUID community.peripeteia.sabreblock. Briefly "Sword Overhaul", community.peripeteia.swordoverhaul.)
/// </summary>
[BepInPlugin(Guid, Name, Version)]
[BepInDependency(Fingers.ModGuid, BepInDependency.DependencyFlags.SoftDependency)] // (loaded first if it's there)
public class Plugin : BasePlugin
{
    public const string Guid = "community.peripeteia.meleeoverhaul";
    public const string Name = "Melee Overhaul";
    public const string Version = "1.5.14";

    internal static ManualLogSource L;
    private static System.Action _beforeRender; // kept alive for the before-render hook
    internal static ConfigFile Cfg;
    internal static GameObject Root;

    internal static ConfigEntry<bool> Enabled;

    /// <summary>AttackSpeed (KatanaSpeed with the Katana), kept within its range.</summary>
    internal static float Speed => Math.Clamp((Block.KatanaInHand ? KatanaSpeed?.Value : AttackSpeed?.Value) ?? 1f, 0.5f, 3f)
                                   * (Block.TwoHandedDrawn ? Math.Clamp(TwoHandedSpeed?.Value ?? 0.5f, 0.25f, 1f) : 1f)
                                   * (Block.KatanaInHand ? Combo.KatanaMoveSpeed : Block.SabreInHand ? Combo.SabreMoveSpeed
                                      : Block.TwoHandedDrawn ? Combo.StalMoveSpeed : Block.HookDrawn ? Combo.HookMoveSpeed : 1f); // (each attack's own, 1.24.0; the Sabre's 1.26.0, Stalingrad/hook 1.29.0)

    /// <summary>Stance, for the weapon in her hands (a two-handed sword and the Katana are swung square to the front).</summary>
    internal static float StanceNow => Block.BothHandsDrawn ? 0f : Block.KnifeDrawn ? 0f : Stance.Value;
    internal static ConfigEntry<KeyCode> BlockKey, BlockKeyAlt;


    // Fixed values (2026-11-27, no longer settings in the Mod Configurator): the user's tuned values.
    // [Carry]
    internal static readonly Fixed<float> CarryBladeDown = new(35.0f); // BladeDown
    internal static readonly Fixed<float> CarryBladeOut = new(10.0f); // BladeOutward
    internal static readonly Fixed<float> CarryBladeRoll = new(0.0f); // BladeRoll
    internal static readonly Fixed<float> CarryBlendTime = new(0.35f); // BlendTime
    internal static readonly Fixed<bool> CarryLow = new(true); // Enabled
    internal static readonly Fixed<bool> CarryThirdPersonOnly = new(false); // ThirdPersonOnly
    // [DualWield]
    internal static readonly Fixed<string> DualAlwaysPistols = new("stetchkin; model 3; communist party shotgun; toz-34 obrez"); // AlsoPistols (the last two: sawn-off shotguns)
    internal static readonly Fixed<string> DualNeverPistols = new("pp-90; dual pp2000"); // small enough, but not for one hand (a two-handed SMG, a pair)
    internal static readonly Fixed<float> DualReachDown = new(0.06f); // ArmDown
    internal static readonly Fixed<float> DualReachIn = new(0.06f); // ArmInward
    internal static readonly Fixed<float> DualReach = new(0.82f); // ArmReach
    internal static readonly Fixed<bool> DualRunFire = new(true); // FireWhileRunning
    internal static readonly Fixed<int> DualMaxSize = new(5); // MaxPistolSize
    internal static readonly Fixed<float> DualKickLight = new(12f);  // a shot turns the gun up in her hand (degrees): the lightest one
    internal static readonly Fixed<float> DualKickStrong = new(24f); //   and a sawn-off shotgun (on top of the view's kick and the gun's own)
    internal static readonly Fixed<bool> DualHud = new(true); // ShowAmmo
    internal static readonly Fixed<bool> DualTwoHandedReload = new(true); // TwoHandedReload
    // [Parry]
    internal static readonly Fixed<float> ParryDamage = new(5.0f); // DamageMultiplier
    internal static readonly Fixed<bool> ParryEnabled = new(true); // Enabled
    internal static readonly Fixed<bool> ParryFlick = new(true); // Flick
    internal static readonly Fixed<float> ParryWindow = new(0.25f); // Window
    // A bullet stopped by an ordinary block glances off the blade in a random direction (Parry.Glance; the user's
    // wish, 2026-11-29, after a Madness Combat 9.5 clip): within this many degrees of straight back along its path.
    internal static readonly Fixed<bool> Ricochets = new(true);
    internal static readonly Fixed<float> RicochetSpread = new(70f);
    // [Combo]
    internal static readonly Fixed<float> AttackSpeed = new(1.3f); // AttackSpeed
    internal static readonly Fixed<float> KatanaSpeed = new(1.0f); // the Katana's AttackSpeed (1.23.0, the user's wish: was 1.3)
    internal static readonly Fixed<bool> AttackWhileRunning = new(true); // AttackWhileRunning
    internal static readonly Fixed<float> BodyMotion = new(1.0f); // BodyMotion
    internal static readonly Fixed<float> BodyTurn = new(1.0f); // BodyTurn
    internal static readonly Fixed<float> CameraMotion = new(0.35f); // CameraMotion
    internal static readonly Fixed<bool> ChargedAttacks = new(false); // ChargedAttacks
    internal static readonly Fixed<float> ClickStrength = new(0.5f); // ClickStrength
    internal static readonly Fixed<float> ComboWindow = new(0.5f); // ComboWindow
    internal static readonly Fixed<bool> ContinuousHits = new(true); // ContinuousHits
    internal static readonly Fixed<float> CutTime = new(0.25f); // CutTime
    internal static readonly Fixed<float> HitDamage = new(30.0f); // a Sabre slash (30 since 1.5.13, the user's wish; 25 before)
    internal static readonly Fixed<float> EdgeRoll = new(0.0f); // EdgeRoll
    internal static readonly Fixed<bool> ComboEnabled = new(true); // Enabled
    internal static readonly Fixed<float> FirstWindUpTime = new(0.4f); // FirstWindUpTime
    internal static readonly Fixed<bool> FullSwing = new(true); // FullSwing
    internal static readonly Fixed<float> HitboxLength = new(1.25f); // HitboxLength
    internal static readonly Fixed<float> HitboxWidth = new(0.2f); // HitboxWidth
    internal static readonly Fixed<bool> JumpAttack = new(true); // JumpAttack
    internal static readonly Fixed<float> JumpAttackDamage = new(150.0f); // JumpAttackDamage
    internal static readonly Fixed<float> JumpAttackSpeed = new(18.0f); // JumpAttackSpeed
    internal static readonly Fixed<bool> LogHits = new(false); // LogHits (was on for testing)
    internal static readonly Fixed<bool> RightClickStab = new(false); // RightClickStab
    internal static readonly Fixed<float> StabDamage = new(50f), StabFullDamage = new(100f); // (1.5.13) the Sabre's stab: a quick tap, and fully charged (the game: 26 to 50)
    internal static readonly Fixed<float> BayonetStab = new(50f);     // (1.5.13) the Bayonet's stab, tapped or held, in her hand or thrown (the user's wish; the game: 10 to 20)
    internal static readonly Fixed<bool> SabreStab = new(true);       // (1.5.8) the Sabre's own stab on right click, without a pistol in the left hand
    internal static readonly Fixed<float> SlashHeight = new(0.0f); // SlashHeight
    internal static readonly Fixed<float> SlashReach = new(0.0f); // SlashReach
    internal static readonly Fixed<float> Stance = new(35.0f); // Stance
    internal static readonly Fixed<float> TwoHandedDamage = new(75.0f); // TwoHandedDamage
    internal static readonly Fixed<float> TwoHandedSpeed = new(0.5f); // TwoHandedSpeed
    internal static readonly Fixed<bool> TwoHandedSwingSounds = new(true); // TwoHandedSwingSounds
    internal static readonly Fixed<float> WindUpTime = new(0.2f); // WindUpTime
    // [Effects]
    internal static readonly Fixed<bool> Ding = new(true); // Ding
    internal static readonly Fixed<float> Recoil = new(1.0f); // Recoil
    internal static readonly Fixed<int> SparkBursts = new(3); // SparkBursts
    internal static readonly Fixed<bool> SparkShower = new(true); // SparkShower
    internal static readonly Fixed<bool> Sparks = new(true); // Sparks
    internal static readonly Fixed<bool> TrailEnabled = new(true); // Trail
    internal static readonly Fixed<float> TrailGlow = new(1.0f); // TrailGlow
    internal static readonly Fixed<float> TrailOpacity = new(0.1f); // TrailOpacity
    internal static readonly Fixed<float> TrailTime = new(0.2f); // TrailTime

    // Fixed values (no longer settings in the Mod Configurator; set by the user's choices, 2026-11-27).
    internal static readonly Fixed<float> BlockAngle = new(70f);              // degrees from the view that are blocked
    internal static readonly Fixed<bool> BlockMelee = new(true);              // enemy melee hits from the front too
    internal static readonly Fixed<float> BladeBlockLets = new(0.5f);         // the share of such a hit an ordinary block lets through (a perfect one: nothing)
    internal static readonly Fixed<float> BladeBlockLetsStalingrad = new(0.35f); // ... with the Sword of Stalingrad in her hands, which has no perfect block (the user's number, 2026-12-31; not Iskander's)
    internal static readonly Fixed<float> EnemyBlockChance = new(0.7f);       // Iskander blocks so many of the attacks he can block (EnemyGuard; not in his own strokes: 4 of 10 of all)
    internal static readonly Fixed<float> EnemyShotChance = new(0.9f);        // ... and that he makes up his mind to stop her bullets (for 0.7 s each time)
    internal static readonly Fixed<float> EnemyPerfectChance = new(0.2f);     // ... and of the same, so many perfectly
    internal static readonly Fixed<float> StunTime = new(1f);                 // seconds she can't attack or block then (Stunned; Combo.BounceHome fills it; the user's wish: longer than 0.5)
    internal static readonly Fixed<string> WeaponNames = new("sabre,saber,hook,katana");  // weapons with the sabre's moves and guard (hook, katana: Melee Overhaul's own items, Items)
    // Hooks (2026-11-29, the user's wish): held and carried like the sabre, with the left-hand pistol, but no guard
    // (no block, deflecting or parry) and their own slashes: diagonal, top left to bottom right, then top right to
    // bottom left (Combo.HookHits).
    internal static readonly Fixed<string> HookWeapons = new("hook");
    internal static readonly Fixed<string> TwoHandedWeapons = new("stalingrad");
    // Knives: OFF (empty list), the Bayonet knife is the game's own: its position, animations and attacks. The
    // slashes, the charged stab, the throw on the block key, the reverse grip and the rest poses were tried and
    // turned down by the user (2026-11-27). Everything for knives is gated on this list (Block.IsKnife).
    internal static readonly Fixed<string> KnifeWeapons = new("");
    internal static readonly Fixed<bool> KnifeReverseGrip = new(false), KnifeIdlePose = new(false), KnifeGuardHand = new(false), KnifeHeavy = new(false);
    internal static readonly Fixed<float> KnifeHeavyMultiplier = new(2f);    // the stab: x the knife's own damage
    internal static readonly Fixed<bool> BayonetControls = new(true);         // bayonet mode: left stab, right shoot, R reload
    internal static readonly Fixed<float> BayonetReach = new(0.6f);           // metres past the bayonet's tip
    internal static readonly Fixed<float> BayonetWidth = new(0.15f);          // metres, smallest width/thickness
    internal static readonly Fixed<float> TwoHandedMoveSpeed = new(0.8f);     // her speed with a two-handed sword in hand
    internal static readonly Fixed<bool> OneHanded = new(true);               // sabre in the right hand only
    // The config-reload and pose-dump keys are off: F10/F11 are the game's quicksave and quickload.
    internal static readonly Fixed<KeyCode> ReloadKey = new(KeyCode.None), DumpKey = new(KeyCode.None);

    // The guard pose (fixed, no longer settings): offset of the sabre from its rest pose in metres (x right, y up,
    // z away from her), extra turn in degrees (z ~80-90 = blade horizontal), and how long raising it takes.
    internal static readonly Fixed<float> PosX = new(-0.10f), PosY = new(0.08f), PosZ = new(0f);
    internal static readonly Fixed<float> RotX = new(0f), RotY = new(0f), RotZ = new(80f), RaiseTime = new(0.12f);
    internal static ConfigEntry<bool> Profile, ShowHitbox;
    internal static ConfigEntry<float> DingVolume;
    internal static ConfigEntry<bool> HookChargeCircle;
    // Settings since 1.5.5 (a player's comment on the mod page, 2026-12-19).
    // On by default since 1.5.6, a cost per weapon (the user's wish, 2026-12-22). Was BlockCostsEnergy, off, in 1.5.5:
    // renamed, or the "off" that 1.5.5 saved would stay.
    internal static ConfigEntry<bool> BlockUsesEnergy;
    internal static ConfigEntry<float> BlockEnergy, BlockEnergyTwoHanded; // percent of her full energy a blocked bullet costs
    // (1.5.8, the user's wish, 2026-12-25) percent of her full energy an enemy killed with a perfect parry gives back
    internal static ConfigEntry<float> ParryKillBody, ParryKillHead;
    internal static ConfigEntry<float> StalingradKill; // the same for a kill with the Sword of Stalingrad (the user's wish, 2026-12-26)
    internal static ConfigEntry<bool> DualEnabled;     // the last pistol goes into her left hand by itself
    // (1.5.7, a player's comment on the mod page, 2026-12-22: the game hangs put-away weapons on her itself)
    internal static ConfigEntry<bool> WeaponsOnBody;   // the mod's own copies at her hip and on her back
    internal static ConfigEntry<bool> SheathEditorOn, HoldEditorOn, AttackEditorOn;
    // Her usual grips, from Flexible Finger Bones' settings (Fingers.cs; [Fingers] here until it was a mod of its own again).
    internal static readonly Fingers.Amount MeleeFingers = new("melee", 1, 0.6f), MeleeIndex = new("melee", 0, 0.6f), MeleeThumb = new("melee", 4, 0.6f);
    internal static readonly Fingers.Amount SupportFingers = new("support", 1, 0.4f), SupportIndex = new("support", 0, 0.4f), SupportThumb = new("support", 4, 0.4f);
    // [Hook] the cord's throw: let go at once, and fully charged (in between, it grows evenly with the time it
    // whirled). Fixed (2026-11-29): briefly Mod Configurator settings, now the user's tuned values, hidden again.
    internal static readonly Fixed<float> HookQuickRange = new(5f);     // QuickThrowRange: metres (briefly 2, then 4)
    internal static readonly Fixed<float> HookQuickSpeed = new(18f);    // QuickThrowSpeed: metres a second (briefly 10)
    internal static readonly Fixed<float> HookHitDamage = new(75f);     // a Hook slash (the sabre's is HitDamage, 30)
    internal static readonly Fixed<float> HookQuickDamage = new(50f);   // QuickThrowDamage (was 20)
    internal static readonly Fixed<float> HookChargeTime = new(1.2f);   // FullChargeTime: seconds of whirling
    internal static readonly Fixed<float> HookFullRange = new(15f);     // FullChargeRange: metres (was 12)
    internal static readonly Fixed<float> HookFullSpeed = new(28f);     // FullChargeSpeed: metres a second
    internal static readonly Fixed<float> HookFullDamage = new(150f);   // FullChargeDamage (was 100; most enemies have 100 health, some 300 or 500)
    // [Katana] (1.4.0, the user's choice 2026-12-06): a fast two-handed sword, kept in its sheath until she attacks or
    // blocks (Iai): the first cut comes straight out of the sheath (the draw cut), harder than the rest.
    internal static readonly Fixed<float> KatanaHitDamage = new(50f);   // its cuts (50 again since 1.42.3, the user's wish; 25 from 1.5.4)
    internal static readonly Fixed<float> KatanaDrawDamage = new(50f);  // the draw cut (100 until 1.5.4)
    // Right-click specials (1.6.0, the user's wish 2026-12-07): damage to each one they cut.
    internal static readonly Fixed<float> KatanaDashDamage = new(100f); // the Katana's dash cut (50 until 1.6.3)
    internal static readonly Fixed<float> SpinDamage = new(50f);        // a two-handed sword's spin cut, one hit a turn (1.43.4; two a turn 1.6.3-1.43.3, one of 75 before)
    internal static readonly Fixed<float> KatanaParryWindow = new(0.25f); // seconds, the same as the sabre's ParryWindow (0.4 until 1.24.8)

    /// <summary>
    /// The mod was briefly called Sword Overhaul, and before that Sabre Overhaul: its settings and measured grips
    /// (community.peripeteia.swordoverhaul.* / sabreoverhaul.*) move over to the new name the first time, so nothing
    /// has to be set up again. The newest old name wins.
    /// </summary>
    private void CarryOverOldFiles()
    {
        string[] oldGuids = { "community.peripeteia.swordoverhaul", "community.peripeteia.sabreoverhaul" };
        try
        {
            string dir = BepInEx.Paths.ConfigPath;
            bool moved = false;
            foreach (var ext in new[] { ".cfg", ".grips.txt" })
            {
                string to = System.IO.Path.Combine(dir, Guid + ext);
                foreach (var oldGuid in oldGuids)
                {
                    string from = System.IO.Path.Combine(dir, oldGuid + ext);
                    if (!System.IO.File.Exists(from) || System.IO.File.Exists(to)) continue;
                    System.IO.File.Move(from, to);
                    moved = true;
                }
            }
            if (moved)
            {
                Config.Reload();
                Log.LogInfo("Carried the old Sword Overhaul / Sabre Overhaul settings over to Melee Overhaul.");
            }
        }
        catch (System.Exception e) { Log.LogWarning("Couldn't carry the old settings over: " + e.Message); }
    }

    public override void Load()
    {
        L = Log;
        Cfg = Config;
        CarryOverOldFiles();

        Enabled = Config.Bind("General", "Enabled", true, "Sabre blocking on/off.");
        BlockKey = Config.Bind("General", "BlockKey", KeyCode.Mouse3,
            "Hold to block with the sabre (Mouse3 = back side button of the mouse).");
        BlockKeyAlt = Config.Bind("General", "BlockKeyAlt", KeyCode.Mouse4,
            "Second key that also blocks (Mouse4 = forward side button). Set to None to disable.");
        DingVolume = Config.Bind("General", "DingVolume", 1f,
            "Loudness of the deflection clang: 1 = the game's normal level, up to 4 (above 1 the sound is layered: 2 = +6 dB, 3 = +9.5 dB, 4 = +12 dB). The game's effects volume applies on top.");
        WeaponsOnBody = Config.Bind("General", "WeaponsOnBody", true,
            "Show the Sabre, the Hook and the Katana's sheath at her hip and the Sword of Stalingrad on her back while they're on her quickslot bar but not in her hands. Off: the mod shows none of them, only the game's own holstered weapons are left. The Katana's sheath still shows while the Katana is equipped.");
        // The energy cost: hidden from the Mod Configurator (the user's wish, 2026-12-22), still in the settings file.
        BlockUsesEnergy = Config.Bind("General", "BlockUsesEnergy", true, new ConfigDescription(
            "Blocking bullets costs energy (how much: the two settings below). Without enough energy left, bullets go through her guard. Off: blocking is free.",
            null, "Hidden"));
        BlockEnergy = Config.Bind("General", "BlockEnergySabreKatana", 1f, new ConfigDescription(
            "Energy each bullet blocked with the Sabre or the Katana costs, in percent of her full energy bar. Only with BlockUsesEnergy on.",
            new AcceptableValueRange<float>(0.1f, 5f), "Hidden"));
        BlockEnergyTwoHanded = Config.Bind("General", "BlockEnergyStalingrad", 0.5f, new ConfigDescription(
            "Energy each bullet blocked with the Sword of Stalingrad costs, in percent of her full energy bar. Only with BlockUsesEnergy on.",
            new AcceptableValueRange<float>(0.1f, 5f), "Hidden"));
        // The energy for kills: the user's values, found in game, and hidden from the Mod Configurator too (2026-12-26).
        ParryKillBody = Config.Bind("General", "ParryKillEnergyBody", 5f, new ConfigDescription(
            "Energy she gets back for killing an enemy with a perfect parry (Sabre or Katana) that hits the body, in percent of her full energy bar.",
            new AcceptableValueRange<float>(1f, 10f), "Hidden"));
        ParryKillHead = Config.Bind("General", "ParryKillEnergyHead", 10f, new ConfigDescription(
            "Energy she gets back for killing an enemy with a perfect parry (Sabre or Katana) that hits the head, in percent of her full energy bar.",
            new AcceptableValueRange<float>(1f, 10f), "Hidden"));
        StalingradKill = Config.Bind("General", "StalingradKillEnergy", 3f, new ConfigDescription(
            "Energy she gets back for each enemy she kills with the Sword of Stalingrad, in percent of her full energy bar.",
            new AcceptableValueRange<float>(1f, 10f), "Hidden"));
        DualEnabled = Config.Bind("DualWield", "PistolInLeftHand", true,
            "The last pistol she held goes into her left hand when she draws the sabre or the Hook. Off: her left hand stays empty.");
        HookChargeCircle = Config.Bind("Hook", "ChargeCircle", true,
            "While she whirls the Hook, the game's reload circle in the middle of the screen fills up with the charge. A full ring = fully charged (the longest, hardest throw).");
        ShowHitbox = Config.Bind("Debug", "ShowHitbox", false,
            "Show the hitbox of the sabre, the two-handed sword or a gun's bayonet (in bayonet mode) as a see-through red box (faint while it can't hit, bright while the blade is sharp).");
        // Hidden from the Mod Configurator (its "Hidden" tag): the sheath's place is set in the mod now (1.3.1).
        SheathEditorOn = Config.Bind("Debug", "SheathEditor", false, new ConfigDescription(
            "Switch on to use the sheath editor: press End in game while the Katana's sheath shows to move and turn it at her hip with the mouse. Save (Ctrl+S) in the editor keeps where you put it.",
            null, "Hidden"));
        // Hidden too: the Katana's ready hold is set in the mod now (1.4.10).
        HoldEditorOn = Config.Bind("Debug", "KatanaHoldEditor", false, new ConfigDescription(
            "Switch on to use the Katana hold editor: press End in game with the Katana in her hands to move and turn how she holds it ready (between cuts, before she puts it away) with the mouse. Save (Ctrl+S) in the editor keeps it.",
            null, "Hidden"));
        // The user's wish (2026-12-07): set the Katana's attack poses in game (1.7.0 attack 1 only, as Attack1Editor).
        // (1.43.9, the user: named the Melee Editor, for all melee weapons; was KatanaAttackEditor)
        AttackEditorOn = Config.Bind("Debug", "MeleeEditor", false, // (1.43.10: off by default, the user's wish)
            "Melee Editor: press End in game with the Katana, the Sabre, the Sword of Stalingrad or the Hook in her hands to change the poses of its moves with the mouse. P plays a move slowly, V switches to a free camera. Save (Ctrl+S) in the editor keeps them.");
        Profile = Config.Bind("Debug", "Profile", false,
            "Write to the log every 5 seconds how much frame time each part of the mod takes (for tracking down frame drops).");

        Fingers.Link();
        Patches.Apply();
        KatanaEditor.Load();
        try
        {
            _beforeRender = new System.Action(() =>
            {
                Swing.BeforeRender();
                try { FarArms.Rebake(); } catch (Exception e) { Util.Warn("far-arms", e); }
                try { FreeView.BeforeRender(); } catch (Exception e) { Util.Warn("free-view", e); }
            });
            // (Canvas.willRenderCanvases: the game build of 2026-12-17 has no Application.onBeforeRender any more.)
            Canvas.add_willRenderCanvases(Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Canvas.WillRenderCanvases>(_beforeRender));
            FreeView.Available = true;
        }
        catch (Exception e) { Log.LogWarning("Knife hold: no before-render hook (" + e.Message + "); placed in LateUpdate instead."); }

        ClassInjector.RegisterTypeInIl2Cpp<SabreBehaviour>();
        Root = new GameObject("MeleeOverhaul");
        UnityEngine.Object.DontDestroyOnLoad(Root);
        Root.hideFlags = HideFlags.HideAndDontSave;
        Root.AddComponent<SabreBehaviour>();

        Log.LogInfo($"{Name} {Version} loaded - hold {BlockKey.Value} / {BlockKeyAlt.Value} with the sabre drawn to block.");
    }
}

/// <summary>A value that used to be a setting: fixed now, read the same way (.Value).</summary>
internal sealed class Fixed<T>
{
    public Fixed(T value) => Value = value;
    public T Value { get; }
}

public class SabreBehaviour : MonoBehaviour
{
    public SabreBehaviour(IntPtr ptr) : base(ptr) { }

    public void Update()
    {
        try
        {
            if (Plugin.ReloadKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.ReloadKey.Value))
            {
                Plugin.Cfg.Reload();
                Plugin.L.LogInfo("Config reloaded.");
            }
            if (Plugin.DumpKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.DumpKey.Value))
            {
                Carry.Dump("key");
                Dual.Dump("key");
            }
        }
        catch (Exception e) { Util.Warn("reload", e); }

        long t = Prof.Start();
        try { Refs.Refresh(); } catch (Exception e) { Util.Warn("refs", e); }
        try { NpcMelee.Tick(); } catch (Exception e) { Util.Warn("npc-tick", e); }
        try { Block.Tick(); } catch (Exception e) { Util.Warn("block", e); }
        try { Special.Tick(); } catch (Exception e) { Util.Warn("special", e); }
        try { Streaks.Tick(); } catch (Exception e) { Util.Warn("ricochet-streaks", e); }
        try { Dual.Tick(); } catch (Exception e) { Util.Warn("dual", e); }
        try { Reach.Tick(); } catch (Exception e) { Util.Warn("hitbox", e); }
        try { MultiHit.Tick(); } catch (Exception e) { Util.Warn("multi-hit", e); }
        try { Items.Tick(); } catch (Exception e) { Util.Warn("custom-items", e); }
        try { KatanaEditor.Tick(); } catch (Exception e) { Util.Warn("katana-editor", e); }
        Prof.Stop(Prof.Tick, t);
    }

    public void OnGUI()
    {
        try { Dual.DrawHud(); } catch (Exception e) { Util.Warn("dual-hud", e); }
        try { KatanaEditor.Paint(); } catch (Exception e) { Util.Warn("katana-editor-paint", e); }
    }
}
