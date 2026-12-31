using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Which attack is hitting the player? The game damages the player through HealthScript.TakeDMG from many places
/// (bullets, explosions, fire, gas, falls...). Bullets are fired by Shoot.shotData (with their direction) and melee
/// hits come from meleeWeapon.OnCollisionEnter, so those two set a short-lived context that the damage hook reads.
/// The blades enemies swing are neither: they hurt through damagearea.OnTriggerStay (BladeBlock).
/// Everything else never has a context and is never blocked.
/// </summary>
internal static class Patches
{
    private static Harmony _harmony;

    private static int _shotDepth;
    private static Vector3 _shotDir;
    private static bool _shotHandled;
    private static Shoot _shotGun;    // the enemy gun firing (a perfect parry sends its bullet back)
    private static float _shotRange;

    private static int _meleeDepth;
    private static meleeWeapon _meleeWeapon;
    private static int _hitLogs;
    private static bool _meleeStopped;      // a perfect block: this melee hit does nothing to her
    private static meleeWeapon _softened;   // an ordinary one: this weapon does only a share of its damage in this hit
    private static float _softenedFrom;     // its own damageMultiplier
    /// <summary>This hit is hers, on an enemy's guard (EnemyGuard): his sword takes it. No blood, no instant kill by the head.</summary>
    internal static bool OnGuard;
    /// <summary>A melee weapon of the game's own kind is hitting something right now.</summary>
    internal static bool InMelee => _meleeDepth > 0;
    private static Collider _meleeOn;       // ... this

    /// <summary>That something is him (and not, say, a barrel that goes off beside him then).</summary>
    internal static bool BladeOn(EnemyController ec)
    {
        if (_meleeDepth <= 0 || !Util.Alive(_meleeOn)) return false;
        var hs = _meleeOn.GetComponentInParent<HealthScript>();
        return Util.Alive(hs) && Util.Alive(hs.enemyC) && hs.enemyC.Pointer == ec.Pointer;
    }

    public static void ResetContexts()
    {
        _shotDepth = 0;
        _meleeDepth = 0;
        _meleeStopped = false;
        Unsoften();
        KillEnergy.Stop();
    }

    public static void Apply()
    {
        _harmony = new Harmony(Plugin.Guid);

        int damage = 0;
        var damagePrefix = new HarmonyMethod(typeof(Patches), nameof(DamagePrefix));
        foreach (var m in typeof(HealthScript).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            if ((m.Name == "TakeDMG" || m.Name == "TakeDelayedDMG") && TryPatch(m, damagePrefix)) damage++;

        bool limbs = TryPatch(AccessTools.Method(typeof(PlayerHealth), nameof(PlayerHealth.TakeDMG)),
            new HarmonyMethod(typeof(Patches), nameof(LimbPrefix)));
        // Whose head or limb a perfect parry's bullet or the Sword of Stalingrad hits (KillEnergy: a kill gives energy back). The other dodmg calls this one.
        int hitBoxes = 0;
        foreach (var m in typeof(HitBox).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            if (m.Name == nameof(HitBox.dodmg) && m.GetParameters().Length == 7
                && TryPatch(m, new HarmonyMethod(typeof(Patches), nameof(HitBoxPrefix)))) hitBoxes++;
        Plugin.L.LogInfo($"Kill energy hook: {hitBoxes}/1");
        int heads = 0, prods = 0;
        foreach (var m in typeof(HitBox).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            if (m.Name == nameof(HitBox.dodmg) && m.GetParameters().Length == 7
                && TryPatch(m, new HarmonyMethod(typeof(Patches), nameof(GuardedHeadPrefix)))) heads++;
        foreach (var m in typeof(HealthScript).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            if (m.Name == nameof(HealthScript.TakeDelayedDMG) && TryPatch(m, new HarmonyMethod(typeof(Patches), nameof(DelayedPrefix)))) prods++;
        // (First and last: other mods don't take a blow on his guard for one that shakes him.)
        bool shakes = TryPatch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.tookDamage)),
            new HarmonyMethod(typeof(Patches), nameof(ShakenPrefix)) { priority = Priority.First },
            new HarmonyMethod(typeof(Patches), nameof(ShakenPostfix)) { priority = Priority.First });
        bool hands = TryPatch(AccessTools.Method(typeof(IKControl), nameof(IKControl.OnAnimatorIK)),
            new HarmonyMethod(typeof(Patches), nameof(EnemyHandsPrefix)));
        // (Last: then his pace is what every other mod has made of it.)
        bool walks = TryPatch(AccessTools.Method(typeof(EnemyController), nameof(EnemyController.Update)), null,
            new HarmonyMethod(typeof(Patches), nameof(EnemyUpdated)) { priority = Priority.Last });
        // (Last: Enhanced Combat AI also tells that script how far he has to go.)
        bool holds = TryPatch(AccessTools.Method(typeof(wardencontroller), nameof(wardencontroller.FixedUpdate)),
            new HarmonyMethod(typeof(Patches), nameof(HoldPrefix)) { priority = Priority.Last }, new HarmonyMethod(typeof(Patches), nameof(HoldPostfix)));
        Plugin.L.LogInfo($"Enemy guard hooks: head {heads}/1, prod {prods}/1, hands {hands}, flinch {shakes}, walk {walks}, stays {holds}");
        bool bullets = TryPatch(AccessTools.Method(typeof(Shoot), nameof(Shoot.shotData)),
            new HarmonyMethod(typeof(Patches), nameof(ShotPrefix)), new HarmonyMethod(typeof(Patches), nameof(ShotPostfix)));
        // (Last: then the way of the bullet is what every other mod has made of it.)
        bool stops = TryPatch(AccessTools.Method(typeof(Shoot), nameof(Shoot.shotData)),
            new HarmonyMethod(typeof(Patches), nameof(GuardedShotPrefix)) { priority = Priority.Last });
        Plugin.L.LogInfo($"Enemy guard against bullets: {stops}");
        // She heals, out of her hand or straight out of the inventory: Iskander sees it (NpcAim).
        bool cures = TryPatch(AccessTools.Method(typeof(ConsumableItem), nameof(ConsumableItem.use)),
            new HarmonyMethod(typeof(Patches), nameof(CurePrefix)), new HarmonyMethod(typeof(Patches), nameof(CurePostfix)));
        Plugin.L.LogInfo($"Healing hook: {cures}");
        bool melee = TryPatch(AccessTools.Method(typeof(meleeWeapon), nameof(meleeWeapon.OnCollisionEnter)),
            new HarmonyMethod(typeof(Patches), nameof(MeleePrefix)), new HarmonyMethod(typeof(Patches), nameof(MeleePostfix)));
        bool blades = TryPatch(AccessTools.Method(typeof(damagearea), nameof(damagearea.OnTriggerStay)),
            new HarmonyMethod(typeof(Patches), nameof(BladePrefix)));
        Plugin.L.LogInfo($"Enemy blade hook: {blades}");
        // A blocked hit draws no blood on her (BloodPrefix, DebrisPrefix).
        int blood = 0;
        var bloodPrefix = new HarmonyMethod(typeof(Patches), nameof(BloodPrefix));
        foreach (var m in typeof(HealthScript).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            if (m.Name == "bloodSpurt" && TryPatch(m, bloodPrefix)) blood++;
        bool debris = TryPatch(AccessTools.Method(typeof(Shoot), nameof(Shoot.emitDebris)),
            new HarmonyMethod(typeof(Patches), nameof(DebrisPrefix)));
        bool stains = TryPatch(AccessTools.Method(typeof(HealthScript), nameof(HealthScript.Bleed)),
            new HarmonyMethod(typeof(Patches), nameof(BleedPrefix)));
        Plugin.L.LogInfo($"No blood on a blocked hit: bloodSpurt hooks {blood}, debris hook {debris}, blood stains hook {stains}");
        // The drawn sabre's strikes don't count the floor (no stone sparks, no early end to the cut).
        bool floor = TryPatch(AccessTools.Method(typeof(meleeWeapon), nameof(meleeWeapon.OnCollisionEnter)),
            new HarmonyMethod(typeof(Patches), nameof(FloorPrefix)));
        Plugin.L.LogInfo($"Sabre floor-hit hook: {floor}");
        // One swing can hurt several enemies (MultiHit).
        bool multi = TryPatch(AccessTools.Method(typeof(meleeWeapon), nameof(meleeWeapon.OnCollisionEnter)),
            new HarmonyMethod(typeof(Patches), nameof(MultiPrefix)))
            & TryPatch(AccessTools.Method(typeof(meleeWeapon), nameof(meleeWeapon.BecomeSharp)),
            new HarmonyMethod(typeof(Patches), nameof(SharpPrefix)), new HarmonyMethod(typeof(Patches), nameof(SharpPostfix)));
        Plugin.L.LogInfo($"Sabre multi-hit hooks: {multi}");
        bool pose = TryPatch(AccessTools.Method(typeof(CameraPivot), nameof(CameraPivot.Update)),
            new HarmonyMethod(typeof(Patches), nameof(PosePrefix)), new HarmonyMethod(typeof(Patches), nameof(CarryPostfix)));
        bool carryLate = TryPatch(AccessTools.Method(typeof(CameraPivot), nameof(CameraPivot.LateUpdate)),
            new HarmonyMethod(typeof(Patches), nameof(CarryMeasurePrefix)), new HarmonyMethod(typeof(Patches), nameof(CarryLatePostfix)));
        Plugin.L.LogInfo($"Low carry hooks: {pose}/{carryLate}");
        // (1.24.6) A weapon put into her hand (or taken out) after this frame's camera update: look again at once, or
        // it shows for a frame as the game holds it (the Katana out of its sheath, the sabre and hook raised).
        bool switched = TryPatch(AccessTools.Method(typeof(WeaponPickup), nameof(WeaponPickup.pickUpWeapon)), null,
                                 new HarmonyMethod(typeof(Patches), nameof(SwitchedPostfix)))
                        & TryPatch(AccessTools.Method(typeof(WeaponPickup), nameof(WeaponPickup.unattach)), null,
                                   new HarmonyMethod(typeof(Patches), nameof(SwitchedPostfix)));
        Plugin.L.LogInfo($"Weapon switch hooks: {switched}");

        // One-handed grip: after the game has placed both hands (IKControl.OnAnimatorIK), release the left hand.
        bool grip = TryPatch(AccessTools.Method(typeof(IKControl), nameof(IKControl.OnAnimatorIK)),
            null, new HarmonyMethod(typeof(Patches), nameof(OneHandedPostfix)));
        Plugin.L.LogInfo($"One-handed grip hook: {grip}");

        // Input: dual wield's right click is the pistol's; with the sabre drawn a left click swings at once (no
        // hold-to-charge) and the right button is hidden from the game (no stab, but for the Sabre's own: Attack).
        int binds = 0;
        if (TryPatch(AccessTools.Method(typeof(Keybind), nameof(Keybind.down)),
                new HarmonyMethod(typeof(Patches), nameof(DownPrefix)))) binds++;
        if (TryPatch(AccessTools.Method(typeof(Keybind), nameof(Keybind.justNowDown)),
                new HarmonyMethod(typeof(Patches), nameof(JustDownPrefix)))) binds++;
        if (TryPatch(AccessTools.Method(typeof(Keybind), nameof(Keybind.justNowUp)),
                new HarmonyMethod(typeof(Patches), nameof(JustUpPrefix)))) binds++;
        Plugin.L.LogInfo($"Input hooks: {binds}/3");

        // Running: the game's attack code sees no sprint while the sabre is drawn (sprinting turns canShoot off, which
        // cancels a swing halfway and blunts the blade).
        int run = 0;
        foreach (var name in new[] { nameof(PlayerShootScript.Update), nameof(PlayerShootScript.FixedUpdate) })
            if (TryPatch(AccessTools.Method(typeof(PlayerShootScript), name),
                    new HarmonyMethod(typeof(Patches), nameof(RunPrefix)), new HarmonyMethod(typeof(Patches), nameof(RunPostfix)))) run++;
        Plugin.L.LogInfo($"Attack while running hooks: {run}/2");
        bool bayonet = TryPatch(AccessTools.Method(typeof(PlayerShootScript), nameof(PlayerShootScript.Update)),
            new HarmonyMethod(typeof(Patches), nameof(BayonetPrefix)), new HarmonyMethod(typeof(Patches), nameof(BayonetPostfix)));
        bayonet &= TryPatch(AccessTools.Method(typeof(PlayerShootScript), nameof(PlayerShootScript.FixedUpdate)),
            new HarmonyMethod(typeof(Patches), nameof(BayonetFixedPrefix)), new HarmonyMethod(typeof(Patches), nameof(BayonetFixedPostfix)));
        Plugin.L.LogInfo($"Bayonet controls hooks: {bayonet}");
        bool recover = TryPatch(AccessTools.Method(typeof(PlayerShootScript), nameof(PlayerShootScript.FixedUpdate)), null,
            new HarmonyMethod(typeof(Patches), nameof(RecoverPostfix)));
        Plugin.L.LogInfo($"Attack speed hook: {recover}");
        bool circle = TryPatch(AccessTools.Method(typeof(PlayerShootScript), nameof(PlayerShootScript.Update)), null,
            new HarmonyMethod(typeof(Patches), nameof(ChargeCirclePostfix)));
        Plugin.L.LogInfo($"Hook charge circle hook: {circle}");
        bool view = TryPatch(AccessTools.Method(typeof(PlayerShootScript), nameof(PlayerShootScript.Update)), null,
            new HarmonyMethod(typeof(Patches), nameof(LeftKickPostfix)));
        Plugin.L.LogInfo($"Dual wield view kick hook: {view}");

        // The combo's body pose is taken back out before the game's movement update too (it turns her upper body).
        bool move = TryPatch(AccessTools.Method(typeof(PlayerMovement), nameof(PlayerMovement.Update)),
            new HarmonyMethod(typeof(Patches), nameof(MovementPrefix)), new HarmonyMethod(typeof(Patches), nameof(MovementPostfix)));
        Plugin.L.LogInfo($"Body pose restore hook: {move}");

        var suspend = new HarmonyMethod(typeof(Patches), nameof(BeforeSaveOrLoad));
        int save = 0;
        if (TryPatch(AccessTools.Method(typeof(SaveHandler), nameof(SaveHandler.SaveProcedure)), suspend)) save++;
        if (TryPatch(AccessTools.Method(typeof(SaveHandler), nameof(SaveHandler.LoadProcedure)), suspend)) save++;

        Plugin.L.LogInfo($"Hooks: damage={damage} limbs={limbs} bullets={bullets} melee={melee} pose={pose} save/load={save}");

        // Our items (Items: the Hook, the Katana): items in a save are made again from the save handlers' prefab lookups.
        bool lookup = TryPatch(AccessTools.Method(typeof(AbstractSaveHandler), nameof(AbstractSaveHandler.GeneratePrefabLookup)), null,
            new HarmonyMethod(typeof(Patches), nameof(PrefabLookupPostfix)));
        Plugin.L.LogInfo($"Item save hook: {lookup}");
        // Our items' models, shown by Melee Overhaul itself (Model.CustomModel), before the game gathers the item's renderers.
        bool model = TryPatch(AccessTools.Method(typeof(ItemInfo), nameof(ItemInfo.onStart)),
            new HarmonyMethod(typeof(Patches), nameof(ItemModelPrefix)));
        Plugin.L.LogInfo($"Item model hook: {model}");
        // (1.5.0) Vendor Jan sells the Hook, the Katana and the Sword of Stalingrad (VendorStock; was the basement stash).
        bool vendor = TryPatch(AccessTools.Method(typeof(shop), nameof(shop.onStart)),
            new HarmonyMethod(typeof(Patches), nameof(VendorPrefix)));
        bool vendorShow = TryPatch(AccessTools.Method(typeof(container), nameof(container.BeginLoot)),
            new HarmonyMethod(typeof(Patches), nameof(VendorShowPrefix)));
        Plugin.L.LogInfo($"Vendor hook: {vendor}, {vendorShow}");
    }

    private static void ItemModelPrefix(ItemInfo __instance)
    {
        try
        {
            if (Util.Alive(__instance) && !__instance.started) Items.BeforeStart(__instance);
        }
        catch (Exception e) { Util.Warn("hook-model", e); }
    }

    private static void VendorShowPrefix(container __instance)
    {
        try { VendorStock.BeforeLoot(__instance); }
        catch (Exception e) { Util.Warn("vendor", e); }
    }

    private static void CurePrefix(ConsumableItem __instance, out int __state)
    {
        __state = 0;
        try { __state = __instance.currentUses; }
        catch (Exception e) { Util.Warn("cure", e); }
    }

    private static void CurePostfix(ConsumableItem __instance, int __state)
    {
        // (One use fewer: it did something. At full health it doesn't.)
        try { if (__instance.currentUses < __state) NpcMelee.SheUsed(__instance); }
        catch (Exception e) { Util.Warn("cure", e); }
    }

    private static void VendorPrefix(shop __instance)
    {
        try { VendorStock.BeforeStart(__instance); }
        catch (Exception e) { Util.Warn("vendor", e); }
    }

    private static void PrefabLookupPostfix(AbstractSaveHandler __instance)
    {
        try { Items.Register(__instance); }
        catch (Exception e) { Util.Warn("hook-item-saves", e); }
    }

    private static bool TryPatch(MethodBase method, HarmonyMethod prefix, HarmonyMethod postfix = null)
    {
        if (method == null) return false;
        try
        {
            _harmony.Patch(method, prefix, postfix);
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Could not hook {method.DeclaringType?.Name}.{method.Name}: {e.Message}");
            return false;
        }
    }

    // ------------------------------------------------------------------ attack contexts

    private static void ShotPrefix(Shoot __instance, ref Ray direction, bool shotbyPlayer, float rangeLeft)
    {
        if (shotbyPlayer) return; // your own shots keep the gun's own accuracy
        if (_shotDepth++ == 0)
        {
            _shotHandled = false;
            _shotGun = __instance;
            _shotRange = rangeLeft;
            try { Parry.Fired(__instance); }
            catch (Exception e) { Util.Warn("burst", e); }
        }
        _shotDir = direction.direction;
    }

    /// <summary>
    /// A bullet that Iskander's guard stops (EnemyGuard) goes no farther than to him: the game then has it hit nothing at
    /// all, so there's no damage, blood or hole. (Not left out altogether: Shoot.Fire goes on with what shotData returns.)
    /// </summary>
    private static void GuardedShotPrefix(Shoot __instance, Ray direction, LayerMask layers, bool shotbyPlayer, ref float rangeLeft)
    {
        try
        {
            if (EnemyGuard.Stops(__instance, direction, layers.value, rangeLeft, shotbyPlayer, out float at)) rangeLeft = Math.Max(0.01f, at - 0.5f);
        }
        catch (Exception e) { Util.Warn("enemy-guard-bullet", e); }
    }

    private static void ShotPostfix(bool shotbyPlayer)
    {
        if (!shotbyPlayer && _shotDepth > 0) _shotDepth--;
    }

    /// <summary>A trap, or the edge of a sword an enemy swings, touches somebody (every physics step).</summary>
    private static bool BladePrefix(damagearea __instance, Collider other, bool __runOriginal)
    {
        if (!__runOriginal) return false; // (another mod has it already: it misses her because she's dodging, Dodge 1.1.1)
        try { return BladeBlock.MayHurt(__instance, other); }
        catch (Exception e) { Util.Warn("blade", e); }
        return true;
    }

    /// <summary>
    /// Someone else's melee weapon (the game's own kind; no enemy of the game has one so far) hits her: her guard takes half
    /// of its damage off (Block.BladeLets), a perfect block all of it.
    /// </summary>
    private static void MeetGuard(meleeWeapon weapon, Collision collision)
    {
        _meleeStopped = false;
        if (!Block.Blocking) return;
        var hit = collision?.collider;
        if (!Util.Alive(hit) || !Util.IsUnder(hit.transform, Refs.Movement.transform)) return;
        if (Block.DrawnSabre() is { } hers && hers.Pointer == weapon.Pointer) return;
        var owner = BladeBlock.Wielder(weapon.shootscript);
        if (!Block.MeetBlade(Util.Alive(owner) ? owner.position : weapon.transform.position, out _meleeStopped) || _meleeStopped) return;
        Soften(weapon, Block.BladeLets);
    }

    private static void Soften(meleeWeapon weapon, float lets)
    {
        _softened = weapon;
        _softenedFrom = weapon.damageMultiplier;
        weapon.damageMultiplier = _softenedFrom * lets;
    }

    /// <summary>
    /// Her blade touches somebody: Iskander may have his guard up (EnemyGuard). Not for one this swing has already cut.
    /// </summary>
    private static Guarded TheirGuard(Collision collision, out HealthScript who)
    {
        who = null;
        try
        {
            var col = collision?.collider;
            if (!Util.Alive(col)) return Guarded.No;
            who = col.GetComponentInParent<HealthScript>();
            return Util.Alive(who) ? EnemyGuard.Meets(who) : Guarded.No;
        }
        catch (Exception e) { Util.Warn("enemy-guard", e); }
        return Guarded.No;
    }

    /// <summary>HitBox.dodmg: what a blade does to an NPC (MeleeDamage), and what a bullet to the head does to Iskander (Headshots).</summary>
    private static void GuardedHeadPrefix(HitBox __instance, ref int DMG, Transform dealer, bool extraDmg, bool NonLethal, ref bool ignoreHeadshot)
    {
        if (OnGuard) ignoreHeadshot = true;
        try
        {
            if (!MeleeDamage.Hit(__instance, ref DMG, dealer, extraDmg, NonLethal, ref ignoreHeadshot))
                Headshots.Soften(__instance, ref DMG, extraDmg, NonLethal, ref ignoreHeadshot);
        }
        catch (Exception e) { Util.Warn("headshots", e); }
    }

    /// <summary>HealthScript.TakeDelayedDMG: the Electric Prod hurts that way, past the hit box (MeleeDamage).</summary>
    private static void DelayedPrefix(HealthScript __instance, ref bool HeadShot, ref int DMG, Transform dealer, bool nonLethal)
    {
        try { MeleeDamage.Delayed(__instance, ref HeadShot, ref DMG, dealer, nonLethal); }
        catch (Exception e) { Util.Warn("melee-damage", e); }
    }

    /// <summary>EnemyController.tookDamage: how long a blow of hers shakes him (Stagger).</summary>
    private static void ShakenPrefix(EnemyController __instance, Transform dealer, out Stagger.Was __state)
    {
        __state = default;
        try { Stagger.Before(__instance, dealer, out __state); }
        catch (Exception e) { Util.Warn("stagger", e); }
    }

    private static void ShakenPostfix(EnemyController __instance, Stagger.Was __state)
    {
        try { Stagger.After(__instance, __state); }
        catch (Exception e) { Util.Warn("stagger", e); }
    }

    /// <summary>The game's own script on Iskander: it doesn't throw him to the middle of the map (NpcMelee.Holds).</summary>
    private static void HoldPrefix(wardencontroller __instance, out bool __state)
    {
        __state = false;
        try { __state = NpcMelee.Holds(__instance); }
        catch (Exception e) { Util.Warn("npc-hold", e); }
    }

    private static void HoldPostfix(wardencontroller __instance, bool __state)
    {
        if (!__state) return;
        try { NpcMelee.HoldEnds(__instance); }
        catch (Exception e) { Util.Warn("npc-hold", e); }
    }

    /// <summary>The game has moved an enemy on: Iskander walks with his shotgun (NpcWalk).</summary>
    private static void EnemyUpdated(EnemyController __instance)
    {
        try { NpcMelee.AfterGame(__instance); }
        catch (Exception e) { Util.Warn("npc-walk", e); }
        try { if (Plugin.Enabled.Value) MeleeDamage.After(__instance); }
        catch (Exception e) { Util.Warn("melee-damage", e); }
    }

    /// <summary>Before an enemy's hands are laid on the weapon (IKControl.OnAnimatorIK).</summary>
    private static void EnemyHandsPrefix(IKControl __instance)
    {
        try { NpcMelee.BeforeIK(__instance); }
        catch (Exception e) { Util.Warn("enemy-guard-hands", e); }
    }

    private static meleeWeapon _backstabs;  // a melee weapon, while its hit does no more from behind than from the front
    private static float _backstabsFrom;    // its own backstabMultiplier

    /// <summary>
    /// From behind the game multiplies the damage of a stab (and of some weapons' swings) by the weapon's own bonus: 5, the Bayonet's
    /// is 30. Not here: MeleeDamage says what counts from behind (the user's rule, 2026-12-30). For this one hit.
    /// </summary>
    private static void NoBackstab(meleeWeapon weapon)
    {
        if (!Plugin.Enabled.Value || _backstabs is not null) return;
        float own = weapon.backstabMultiplier;
        if (own == 1f) return;
        _backstabs = weapon;
        _backstabsFrom = own;
        weapon.backstabMultiplier = 1f;
    }

    private static void Unsoften()
    {
        if (_backstabs is not null)
        {
            try { if (Util.Alive(_backstabs)) _backstabs.backstabMultiplier = _backstabsFrom; }
            catch (Exception e) { Util.Warn("backstab", e); }
            finally { _backstabs = null; }
        }
        OnGuard = false;
        if (_softened is null) return;
        try { if (Util.Alive(_softened)) _softened.damageMultiplier = _softenedFrom; }
        finally { _softened = null; }
    }

    private static bool MeleePrefix(meleeWeapon __instance, Collision collision)
    {
        try
        {
            if (_meleeDepth++ == 0)
            {
                BayonetHits(__instance); // (first: a guard takes its part off this)
                MeetGuard(__instance, collision);
            }
            NoBackstab(__instance);
            _meleeWeapon = __instance;
            _meleeOn = collision?.collider;
            KillEnergy.SwordHits(__instance);
        }
        catch { }
        return !BayonetStopped(__instance, collision);
    }

    /// <summary>The Bayonet's stab does BayonetStab, however long she held it. (The game sets the multiplier anew for every swing.)</summary>
    private static void BayonetHits(meleeWeapon weapon)
    {
        if (!Plugin.Enabled.Value || !weapon.isStabbing || weapon.DamageValue <= 0 || !Block.IsBayonet(weapon)) return;
        weapon.damageMultiplier = (Plugin.BayonetStab.Value + 0.01f) / weapon.DamageValue; // (the game cuts off what's behind the point)
    }

    private const float BayonetFor = 3f;    // seconds: thrown, it's on its way for a while
    private const float BayonetNear = 0.6f; // ... the thrust, and the first metres of its way: so long his guard waits for it
    private static IntPtr _bayonet;         // the Bayonet she has last stabbed with
    private static float _bayonetAt;        // ... when,
    private static int _bayonetAttack;      // which attack of hers that was (EnemyGuard),
    private static Vector3 _bayonetWay;     // and where to

    /// <summary>
    /// Her blade gets sharp: is it a stab with the Bayonet? The game's right click with it: a thrust, and if that meets nobody she lets go
    /// of it and it flies on. It counts as a stab (isStabbing) until it hits something. Iskander sees it coming.
    /// </summary>
    private static void BayonetStarts(meleeWeapon weapon)
    {
        try
        {
            if (Block.BayonetInHand() is not { } held || held.Pointer != weapon.Pointer) return;
            _bayonet = IntPtr.Zero;
            if (!Plugin.Enabled.Value || !weapon.isStabbing) return;
            _bayonet = weapon.Pointer;
            _bayonetAt = Time.time;
            _bayonetWay = Special.ViewForward(Refs.Movement);
            EnemyGuard.DashStarts(_bayonetWay, BayonetNear, true, true);
            _bayonetAttack = EnemyGuard.Latest;
        }
        catch (Exception e) { Util.Warn("bayonet-stab", e); }
    }

    /// <summary>
    /// It hits: Iskander's guard may stop it (true: the game's own hit is left out). In her hand it bounces off as the Sabre does, and
    /// she keeps it; on its way his sword knocks it out of the air. If it gets through it stuns him (EnemyGuard.Meets, Stagger).
    /// </summary>
    private static bool BayonetStopped(meleeWeapon weapon, Collision collision)
    {
        if (_bayonet == IntPtr.Zero) return false;
        try
        {
            if (weapon.Pointer != _bayonet || !weapon.isStabbing || weapon.objectsTouched >= 1 || Time.time - _bayonetAt > BayonetFor) return false;
            var hit = collision?.collider;
            var who = Util.Alive(hit) ? hit.GetComponentInParent<HealthScript>() : null;
            if (!Util.Alive(who) || EnemyGuard.KnifeMeets(who, _bayonetAttack, _bayonetAt, _bayonetWay) != Guarded.Perfect) return false;
            _bayonet = IntPtr.Zero;
            weapon.isStabbing = false;
            if (Block.BayonetInHand() is { } held && held.Pointer == weapon.Pointer)
            {
                weapon.NotSharp();
                Refs.Shooter.isSwinging = false; // (else the game lets go of it at the end of the thrust)
                Stunned.By(who, "stab with the Bayonet");
                return true;
            }
            weapon.objectsTouched = 10; // (as in NotSharp: it hurts nobody any more)
            var rb = weapon.attachedRb;
            if (Util.Alive(rb) && !rb.isKinematic)
            {
                var off = Quaternion.AngleAxis(UnityEngine.Random.Range(-60f, 60f), Vector3.up) * -_bayonetWay;
                rb.velocity = off * 3f + Vector3.up * 2.5f;
                rb.angularVelocity = new Vector3(UnityEngine.Random.Range(-15f, 15f), UnityEngine.Random.Range(-15f, 15f), UnityEngine.Random.Range(-15f, 15f));
            }
            Plugin.L.LogInfo($"{who.gameObject.name} knocks her Bayonet out of the air, {(Refs.Movement.transform.position - who.transform.position).magnitude:F0} m away from her.");
            return true;
        }
        catch (Exception e) { Util.Warn("bayonet-stab", e); }
        return false;
    }

    private static bool FloorPrefix(meleeWeapon __instance, Collision collision)
    {
        try { return !Combo.IgnoreHit(__instance, collision); }
        catch { return true; }
    }

    private static meleeWeapon _stabbed; // the Sabre, in the collision of a stab
    private static int _stuckLogs;

    private static void MeleePostfix(meleeWeapon __instance, Collision collision)
    {
        if (_meleeDepth > 0) _meleeDepth--;
        Unsoften();
        try { KillEnergy.SwordDone(); }
        catch (Exception e) { Util.Warn("kill-energy", e); }
        if (_stabbed is not null)
        {
            _stabbed = null;
            try
            {
                // Stuck in a wall the game takes it out of her hand (and out of the inventory).
                Block.ForgetDrawn();
                if (Util.Alive(__instance) && Block.DrawnSabre() is null)
                {
                    var wall = collision?.collider;
                    float depth = StabDash.Stuck(__instance, wall, out float now);
                    if (_stuckLogs++ < 10)
                        Plugin.L.LogInfo($"Sabre stab: stuck in '{(Util.Alive(wall) ? wall.name : "?")}', out of her hand, " +
                                         (depth <= 0f ? "how deep isn't known." : $"{depth * 100f:F0} cm deep{(now < depth ? $", drawn out to {now * 100f:F0} cm" : "")}."));
                }
            }
            catch (Exception e) { Util.Warn("stab", e); }
            return;
        }
        try { MultiHit.After(__instance); }
        catch (Exception e) { Util.Warn("multi-hit", e); }
    }

    private static bool MultiPrefix(meleeWeapon __instance, Collision collision)
    {
        try
        {
            // The hit's damage is DamageValue x damageMultiplier (the game sets the multiplier from the swing's
            // strength, 1.5 for a click): for the drawn sabre it's set so a hit does [Combo] Damage; a two-handed
            // sword does [Combo] TwoHandedDamage, or JumpAttackDamage with the jump attack.
            var sabre = Block.DrawnSabre();
            var guard = Guarded.No;
            if (sabre is not null && sabre.Pointer == __instance.Pointer && Combo.GameStab && MultiHit.Again(collision)) return false; // (the stab, on its way through their other limbs)
            if (Plugin.Enabled.Value && sabre is not null && sabre.Pointer == __instance.Pointer && __instance.objectsTouched < 1)
            {
                guard = TheirGuard(collision, out var who);
                if (guard == Guarded.Perfect)
                {
                    MultiHit.Stopped(who);
                    Stunned.By(who);
                    return false;
                }
            }
            // The combo's cuts never stab: a throwable blade (the Bayonet knife) that hits while flagged as stabbing
            // impales the enemy, the game parents it to them and it leaves her hand. Only the game's own stab may.
            if (Plugin.Enabled.Value && sabre is not null && sabre.Pointer == __instance.Pointer)
            {
                if (Combo.GameStab)
                {
                    // The Sabre's stab (1.5.8): more damage with the charge (StabDash.Damage), one target.
                    _stabbed = __instance;
                    StabDash.BeforeHit(__instance);
                    if (__instance.DamageValue > 0) __instance.damageMultiplier = (StabDash.Damage(Refs.Shooter) + 0.01f) / __instance.DamageValue; // (the game cuts off what's behind the point)
                    if (guard == Guarded.Normal) Soften(__instance, Plugin.BladeBlockLets.Value);
                    OnGuard = guard == Guarded.Normal;
                    return true;
                }
                __instance.isStabbing = false;
            }
            if (Plugin.Enabled.Value && sabre is not null && sabre.Pointer == __instance.Pointer && __instance.DamageValue > 0)
            {
                if (Block.IsKnife(sabre))
                {
                    // A knife keeps its own damage (the game's click: x1.5). The stab hits harder: x2 for a tap, up to x4
                    // when held the full charge time.
                    if (Combo.KnifeHeavyHit) __instance.damageMultiplier = Plugin.KnifeHeavyMultiplier.Value * (1f + Attack.StabCharge);
                }
                else
                {
                    // The Hook hits harder than the sabre (HookHitDamage, the user's wish 2026-11-29).
                    // The Katana: its draw cut hits hardest (KatanaDrawDamage), its other cuts KatanaHitDamage.
                    float damage = Block.IsHook(sabre) ? Plugin.HookHitDamage.Value
                                 : Block.IsKatana(sabre) ? (Combo.DrawCutHit ? Plugin.KatanaDrawDamage.Value : Plugin.KatanaHitDamage.Value)
                                 : !Block.IsSlashOnly(sabre) ? Plugin.HitDamage.Value
                                 : Combo.JumpAttackHit ? Plugin.JumpAttackDamage.Value : Plugin.TwoHandedDamage.Value;
                    __instance.damageMultiplier = damage / __instance.DamageValue;
                }
            }
            if (!MultiHit.Before(__instance, collision)) return false;
            if (guard == Guarded.Normal) Soften(__instance, Plugin.BladeBlockLets.Value);
            OnGuard = guard == Guarded.Normal;
            return true;
        }
        catch { return true; }
    }

    /// <summary>The strike starts: a two-handed sword gets one of its swing sounds before the game plays it.</summary>
    private static void SharpPrefix(meleeWeapon __instance)
    {
        try
        {
            var drawn = Block.DrawnSabre();
            if (Plugin.Enabled.Value && drawn is not null && drawn.Pointer == __instance.Pointer && !Combo.GameStab)
                __instance.isStabbing = false; // a cut, not a stab (see MultiPrefix)
        }
        catch { }
        try { SwingSounds.BeforeStrike(__instance); }
        catch (Exception e) { Util.Warn("swing-sound", e); }
    }

    private static void SharpPostfix(meleeWeapon __instance)
    {
        try { MultiHit.SwingStarts(__instance); }
        catch { }
        BayonetStarts(__instance);
        try
        {
            // The stab carries her 3 to 8 m forward (StabDash).
            var drawn = Block.DrawnSabre();
            if (drawn is null || drawn.Pointer != __instance.Pointer) return;
            if (Combo.GameStab) EnemyGuard.DashStarts(Special.ViewForward(Refs.Movement), StabDash.LongestSeconds, true);
            else EnemyGuard.AttackStarts(4f);
        }
        catch (Exception e) { Util.Warn("enemy-guard", e); }
    }

    // ------------------------------------------------------------------ damage

    private static bool IsPlayer(HealthScript hs)
    {
        if (hs.isPlayer) return true;
        var p = Refs.Health;
        return p is not null && p.Pointer == hs.Pointer;
    }

    /// <summary>True if the current attack on the player is blocked.</summary>
    private static bool Blocked()
    {
        if (!Block.Blocking) return false;
        if (_shotDepth > 0) return Block.TryDeflect(_shotDir, ref _shotHandled, _shotGun, _shotRange);
        return _meleeDepth > 0 && _meleeStopped;
    }

    private static bool DamagePrefix(HealthScript __instance, object[] __args)
    {
        long t = Prof.Start();
        try
        {
            if (_meleeDepth > 0 && _hitLogs < 40 && !IsPlayer(__instance)) LogSabreHit(__instance, __args);
            if (KillEnergy.Watching) KillEnergy.Strikes(__instance, false); // someone without hit boxes (else HitBoxPrefix came first)
            if (IsPlayer(__instance) && Blocked()) return false; // skip the damage
            if (_stabbed is not null && _meleeDepth > 0 && !IsPlayer(__instance)) MultiHit.Hurt(__instance);
        }
        catch (Exception e) { Util.Warn("damage", e); }
        finally { Prof.Stop(Prof.Hits, t); }
        return true;
    }

    /// <summary>HitBox.dodmg, just before a limb takes its damage: whose it is, for a kill that gives energy (KillEnergy).</summary>
    private static void HitBoxPrefix(HitBox __instance)
    {
        if (!KillEnergy.Watching) return;
        try { KillEnergy.Strikes(__instance.HPScript, __instance.head); }
        catch (Exception e) { Util.Warn("kill-energy", e); }
    }

    /// <summary>A hit of the drawn sabre on someone else: its damage and their health, to the log (40 lines at most).</summary>
    private static void LogSabreHit(HealthScript hp, object[] args)
    {
        var sabre = Block.DrawnSabre();
        if (sabre is null || !Util.Alive(_meleeWeapon) || sabre.Pointer != _meleeWeapon.Pointer) return;
        string amount = "?";
        if (args is not null)
            foreach (var a in args)
                if (a is int or float) { amount = a.ToString(); break; }
        _hitLogs++;
        string who;
        try { who = hp.transform.root.name; } catch { who = "?"; }
        Plugin.L.LogInfo($"Sabre hit: '{who}' takes {amount} (sabre damage {sabre.DamageValue} x {sabre.damageMultiplier:F2}); " +
                         $"health {hp.HP}/{hp.maxHP} before the hit.");
    }

    private static bool LimbPrefix(PlayerHealth __instance, ref int __result)
    {
        try
        {
            if (Blocked())
            {
                __result = 0;
                return false;
            }
        }
        catch (Exception e) { Util.Warn("limbs", e); }
        return true;
    }

    /// <summary>
    /// A blocked hit draws no blood on her: the bullet or blade met the sabre, not her (the user's wish, 2026-11-29).
    /// The game spurts blood (and plays a flesh sound) where a hit meets a body through HealthScript.bloodSpurt, apart
    /// from the damage: Shoot.shotData calls bloodSpurt(RaycastHit) after the damage, HitBox.dodmg calls it inside,
    /// meleeWeapon.OnCollisionEnter calls bloodSpurt(Vector3, Quaternion) before it. Only the damage was cancelled
    /// (DamagePrefix, LimbPrefix), so her blood still came. When it comes first, this is where the block is decided
    /// (Blocked: the clang, sparks and ricochet then start here, still once per hit).
    /// The same for an enemy whose guard takes hers (OnGuard; the user's wish, 2026-12-26): half of its damage gets through,
    /// but there are only sparks.
    /// </summary>
    private static bool BloodPrefix(HealthScript __instance)
    {
        try
        {
            if (OnGuard) return false;
            if (Util.Alive(__instance) && IsPlayer(__instance) && (Blocked() || (_meleeDepth > 0 && _softened is not null))) return false;
        }
        catch (Exception e) { Util.Warn("blood", e); }
        return true;
    }

    /// <summary>HealthScript.Bleed: the blood a hit throws on the wall or the floor behind.</summary>
    private static bool BleedPrefix() => !OnGuard;

    /// <summary>
    /// A blocked bullet leaves none of the hit surface's debris, sound or bullet hole on her either (Shoot.emitDebris,
    /// in the same shot). _shotHandled is only set when this enemy shot hit her and was blocked.
    /// </summary>
    private static bool DebrisPrefix() => !(_shotDepth > 0 && _shotHandled);

    // ------------------------------------------------------------------ one-handed grip

    private static float _calm;      // 0 = the game's armed pose, 1 = relaxed arms (armed animation layer faded out)
    private static int _calmFrame = -1;

    /// <summary>How far the armed animation layer is faded out (0..1).</summary>
    public static float Relaxed => _calm;

    /// <summary>
    /// One-handed sabre with a relaxed left arm. In IKControl.OnAnimatorIK the game
    ///  - ramps IKControl.layerWt to 1 while a weapon is held and calls Animator.SetLayerWeight(1, layerWt):
    ///    animator layer 1 is the "holding a weapon" upper-body pose (layer 0 = relaxed, unarmed);
    ///  - pulls the left hand onto the weapon with IK unless IKControl.oneHanded is set (pistols). That branch reads
    ///    the weapon's reload animation without a null check, so we don't flip the flag.
    /// After the game has done both, we fade layer 1 out and release the left hand. The body then uses the
    /// relaxed unarmed pose, while the game's IK keeps the right hand on the sabre grip.
    /// </summary>
    private static void OneHandedPostfix(IKControl __instance)
    {
        long t = Prof.Start();
        try
        {
            if (!__instance.isPlayer) return;
            Carry.PlayerIK = __instance;
            var anim = __instance.animator;
            if (!Util.Alive(anim)) return;

            // The game's own hold on the grip this frame (the carry only measures the grip when it's full).
            Carry.GameRightIK = Math.Min(anim.GetIKPositionWeight(AvatarIKGoal.RightHand), anim.GetIKRotationWeight(AvatarIKGoal.RightHand));
            Carry.GameLeftIK = Math.Min(anim.GetIKPositionWeight(AvatarIKGoal.LeftHand), anim.GetIKRotationWeight(AvatarIKGoal.LeftHand));
            float carry = Carry.Amount;

            // Advance the blend once per frame (the IK callback can run more than once per frame).
            if (Time.frameCount != _calmFrame)
            {
                _calmFrame = Time.frameCount;
                var drawn = Block.DrawnSabre();
                bool relax = Plugin.Enabled.Value && (Plugin.OneHanded.Value || carry > 0f) && drawn != null
                             && !Block.IsSlashOnly(drawn) // a two-handed sword keeps the game's two-handed hold
                             // The Katana is held in both hands once drawn; in its sheath (and for the draw cut and
                             // putting it away) her hands are off the hilt (Iai).
                             && (!Block.IsKatana(drawn) || carry > 0f || Iai.OneHanded);
                _calm = Mathf.MoveTowards(_calm, relax ? 1f : 0f, Time.deltaTime / 0.15f);
                // Carried low from the moment it's equipped: relax the arms at once too, or the "holding a
                // weapon" animation would lift the (IK-free) sword arm for a moment.
                if (carry >= 1f) _calm = 1f;
            }

            // Dual wield: the left hand holds the pistol, aimed at the crosshair (our own goal for that hand,
            // whatever the game set for it).
            if (Dual.Active) Dual.ApplyIK(__instance, anim);

            // The Sabre in its guard: as the Sabre editor has it in her hand (1.33.0).
            Block.GuardGrip(__instance, anim);
            Block.StalGrip(anim); // (1.40.0: her hands on the Stalingrad's hilt in its stance)

            if (_calm <= 0f && carry <= 0f) return;

            if (_calm > 0f) anim.SetLayerWeight(1, Mathf.Clamp01(__instance.layerWt) * (1f - _calm));

            // Left hand off the sabre: one-handed grip, and always while the sabre hangs low at the right side.
            // Dual wield: the left hand holds the pistol instead (set above).
            float left = Dual.Active ? 0f : Math.Max(Plugin.OneHanded.Value ? _calm : 0f, carry);
            if (left > 0f) ScaleIK(anim, AvatarIKGoal.LeftHand, 1f - left);

            // Low carry: the right arm plays the relaxed animation; Carry puts the sabre into that hand afterwards.
            if (carry > 0f) ScaleIK(anim, AvatarIKGoal.RightHand, 1f - carry);
        }
        catch (Exception e) { Util.Warn("grip", e); }
        finally { Prof.Stop(Prof.IK, t); }
    }

    private static void ScaleIK(Animator anim, AvatarIKGoal goal, float keep)
    {
        anim.SetIKPositionWeight(goal, anim.GetIKPositionWeight(goal) * keep);
        anim.SetIKRotationWeight(goal, anim.GetIKRotationWeight(goal) * keep);
    }

    // ------------------------------------------------------------------ pose and saves

    private static void PosePrefix(CameraPivot __instance)
    {
        long t = Prof.Start();
        try { Block.RestoreTwist(); }
        catch (Exception e) { Util.Warn("twist-restore", e); }
        try { Swing.Restore(); }
        catch (Exception e) { Util.Warn("swing-restore", e); }
        try { Dual.RestoreSlot(); }
        catch (Exception e) { Util.Warn("dual-restore", e); }
        try { Carry.BeforeCameraUpdate(); }
        catch (Exception e) { Util.Warn("carry-restore", e); }
        try { Block.ApplyPose(__instance); }
        catch (Exception e) { Util.Warn("pose", e); }
        Prof.Stop(Prof.Pose, t);
    }

    private static int _camUpdateFrame = -1; // the frame CarryPostfix last ran (the camera's update is done)
    private static int _camLateFrame = -1;   // the frame CarryLatePostfix last ran (the carry has placed the sabre)
    private static int _switchLogs;

    /// <summary>
    /// WeaponPickup.pickUpWeapon / unattach postfix (1.24.6): her hands changed. The game does this in
    /// WeaponPickup.Update, which can run after this frame's camera update: then the carry (and the Katana's sheath, the
    /// IK) still had "nothing in her hand" for this frame, and the new weapon showed for a frame as the game holds it.
    /// So look again now, before the animation, the IK and LateUpdate.
    /// </summary>
    private static void SwitchedPostfix()
    {
        try
        {
            Block.ForgetDrawn();
            // (Only between the camera's update and its LateUpdate: after that the slot holds the carry's pose, not
            // the game's, and the next frame starts afresh anyway.)
            if (Time.frameCount != _camUpdateFrame || Time.frameCount == _camLateFrame || !Refs.InLevel || !Util.Alive(Refs.Cam)) return;
            Carry.AfterCameraUpdate(Refs.Cam);
            if (_switchLogs < 3)
            {
                _switchLogs++;
                var held = Block.DrawnSabre();
                Plugin.L.LogInfo($"Weapon switched after the camera's update (frame {Time.frameCount}): looked again at once " +
                                 $"({(held is null ? "no sabre-like weapon" : Block.WeaponName(held))} in her hand, carry {Carry.Amount:F2}).");
            }
        }
        catch (Exception e) { Util.Warn("switch", e); }
    }

    private static void CarryPostfix(CameraPivot __instance)
    {
        _camUpdateFrame = Time.frameCount;
        long t = Prof.Start();
        try { Swing.AfterCameraUpdate(__instance); }
        catch (Exception e) { Util.Warn("swing", e); }
        try { Carry.AfterCameraUpdate(__instance); }
        catch (Exception e) { Util.Warn("carry", e); }
        Prof.Stop(Prof.UpdatePost, t);
    }

    private static void CarryMeasurePrefix(CameraPivot __instance)
    {
        long t = Prof.Start();
        try { Carry.BeforeCameraLateUpdate(__instance); }
        catch (Exception e) { Util.Warn("carry-measure", e); }
        try { Swing.MeasureLeftBeforeLate(__instance); }
        catch (Exception e) { Util.Warn("two-handed-measure", e); }
        Prof.Stop(Prof.LatePre, t);
    }

    private static void CarryLatePostfix(CameraPivot __instance)
    {
        _camLateFrame = Time.frameCount;
        long t = Prof.Start();
        // (1.42.2) A lean's turn of the sword's holder onto the weapon slot first, so her hands follow the sword.
        try { Swing.FoldHolder(__instance); }
        catch (Exception e) { Util.Warn("lean-fold", e); }
        try { Swing.AfterCameraLateUpdate(__instance); }
        catch (Exception e) { Util.Warn("swing-late", e); }
        Swing.ReportFold();
        Prof.Stop(Prof.Swing, t);
        t = Prof.Start();
        try { Carry.AfterCameraLateUpdate(__instance); }
        catch (Exception e) { Util.Warn("carry-late", e); }
        try { Swing.IdleHands(__instance); }
        catch (Exception e) { Util.Warn("katana-idle-hands", e); }
        try { KnifeGuard.Late(__instance); }
        catch (Exception e) { Util.Warn("knife-guard", e); }
        NpcMelee.Late();
        Prof.Stop(Prof.Carry, t);
        t = Prof.Start();
        try { Dual.Late(__instance); }
        catch (Exception e) { Util.Warn("dual-late", e); }
        Prof.Stop(Prof.Dual, t);
        t = Prof.Start();
        try { NpcTrails.Late(); }
        catch (Exception e) { Util.Warn("npc-trails", e); }
        try { Trail.Late(__instance); }
        catch (Exception e) { Util.Warn("trail", e); }
        Reach.Late();
        Prof.Stop(Prof.Trail, t);
        try { Iai.Late(); }
        catch (Exception e) { Util.Warn("katana-draw", e); }
        try { Sheath.Late(__instance); }
        catch (Exception e) { Util.Warn("sheath", e); }
        try { Hip.Late(__instance); }
        catch (Exception e) { Util.Warn("hip", e); }
    }

    private static bool DownPrefix(Keybind __instance, ref bool __result) => BindPrefix(__instance, Attack.Kind.Down, ref __result);
    private static bool JustDownPrefix(Keybind __instance, ref bool __result) => BindPrefix(__instance, Attack.Kind.JustDown, ref __result);
    private static bool JustUpPrefix(Keybind __instance, ref bool __result) => BindPrefix(__instance, Attack.Kind.JustUp, ref __result);

    private static void BayonetPrefix(PlayerShootScript __instance)
    {
        try { Bayonet.BeforeUpdate(__instance); }
        catch (Exception e) { Util.Warn("bayonet", e); }
    }

    private static void BayonetPostfix()
    {
        try { Bayonet.AfterUpdate(); }
        catch (Exception e) { Util.Warn("bayonet", e); }
    }

    /// <summary>PlayerShootScript.Update postfix: the left gun's recoil kicks the view too (Dual.KickView).</summary>
    private static void LeftKickPostfix(PlayerShootScript __instance)
    {
        try { Dual.KickView(__instance); }
        catch (Exception e) { Util.Warn("left-kick", e); }
    }

    private static bool _chargeCircle;

    /// <summary>
    /// PlayerShootScript.Update postfix: while she whirls the Hook, the game's reload circle in the middle of the screen
    /// shows the charge (the user's idea, 2026-12-01). The game fills that circle here for a reload and for a throw's
    /// strength (PlayerShootScript.Reload), and CrosshairFade shows it while it's between 0.05 and 1 and fades it out
    /// otherwise, so it's kept just under 1 when fully charged (a full ring that stays) and set to 0 when she lets go.
    /// </summary>
    private static void ChargeCirclePostfix(PlayerShootScript __instance)
    {
        try
        {
            float c = HookCord.SpinCharge;
            if (c < 0f || !Plugin.HookChargeCircle.Value)
            {
                if (!_chargeCircle) return;
                _chargeCircle = false;
                if (Util.Alive(__instance.Reload)) __instance.Reload.fillAmount = 0f;
                return;
            }
            var img = __instance.Reload;
            if (!Util.Alive(img)) return;
            img.fillAmount = Mathf.Clamp(c, 0.05f, 0.999f);
            _chargeCircle = true;
        }
        catch (Exception e) { Util.Warn("charge-circle", e); }
    }

    private static void BayonetFixedPrefix(PlayerShootScript __instance)
    {
        try { Bayonet.BeforeFixedUpdate(__instance); }
        catch (Exception e) { Util.Warn("bayonet", e); }
    }

    private static void BayonetFixedPostfix() => Bayonet.AfterFixedUpdate();

    private static bool BindPrefix(Keybind bind, Attack.Kind kind, ref bool result)
    {
        if (Bayonet.Reading) return true; // the real key state
        long t = Prof.Start();
        try
        {
            if (Bayonet.Override(bind, kind, out bool b))
            {
                result = b;
                return false;
            }
            if (Dual.HideBind(bind))
            {
                result = false;
                return false;
            }
            if (!Attack.Override(bind, kind, out bool r)) return true;
            result = r;
            return false;
        }
        catch { return true; }
        finally { Prof.Stop(Prof.Bind, t); }
    }

    private static float _sprint;
    private static CameraPivot _sprintCam;

    private static void RunPrefix(PlayerShootScript __instance)
    {
        _sprintCam = null;
        try
        {
            if (!Plugin.Enabled.Value || !Plugin.AttackWhileRunning.Value) return;
            var s = Refs.Shooter;
            if (!Util.Alive(s) || s.Pointer != __instance.Pointer || Block.DrawnSabre() is null) return;
            var cp = __instance.cameraScript;
            if (!Util.Alive(cp)) return;
            _sprint = cp.sprintLower;
            if (_sprint <= 0f) return;
            _sprintCam = cp;
            cp.sprintLower = 0f;
        }
        catch { _sprintCam = null; }
    }

    private static void RunPostfix()
    {
        try
        {
            if (_sprintCam is not null && Util.Alive(_sprintCam)) _sprintCam.sprintLower = _sprint;
        }
        catch { }
        _sprintCam = null;
    }

    private static void RecoverPostfix(PlayerShootScript __instance)
    {
        try
        {
            var s = Refs.Shooter;
            if (Util.Alive(s) && s.Pointer == __instance.Pointer) Combo.AfterShooterFixedUpdate(__instance);
        }
        catch (Exception e) { Util.Warn("attack-speed", e); }
    }

    /// <summary>The jump attack drives her down after the game's own move.</summary>
    private static void MovementPostfix(PlayerMovement __instance)
    {
        try { RestoreSpeed(__instance); }
        catch (Exception e) { Util.Warn("move-speed", e); }
        try { Plunge.AfterMove(__instance); }
        catch (Exception e) { Util.Warn("jump-attack", e); }
        try { HookZip.AfterMove(__instance); } // the hook's cord pulling her, after the game's own move
        catch (Exception e) { Util.Warn("hook-zip", e); }
        try { Special.AfterMove(__instance); } // a right-click special's dash or spin carrying her
        catch (Exception e) { Util.Warn("special", e); }
        try { StabDash.AfterMove(__instance); } // the Sabre's stab carrying her forward
        catch (Exception e) { Util.Warn("stab-dash", e); }
    }

    private static void MovementPrefix(PlayerMovement __instance)
    {
        long t = Prof.Start();
        try { Swing.Restore(); }
        catch (Exception e) { Util.Warn("swing-restore", e); }
        try { SlowDown(__instance); }
        catch (Exception e) { Util.Warn("move-speed", e); }
        try { HookZip.BeforeMove(__instance); } // the hook's cord carrying her: the game's own fall held at zero
        catch (Exception e) { Util.Warn("hook-zip", e); }
        Prof.Stop(Prof.Move, t);
    }

    // ------------------------------------------------------------------ two-handed swords: heavier on her feet

    private static PlayerMovement _slowed;
    private static float _speedWas, _speedSet;

    /// <summary>
    /// With a two-handed sword in her hands she moves at [General] TwoHandedMoveSpeed. The game moves her from
    /// PlayerMovement.characterSpeed (its sprint and crouch speeds are worked out from it in the same update), so it
    /// is scaled just for the game's movement update and put back right after: nothing else ever sees it changed.
    /// </summary>
    private static void SlowDown(PlayerMovement pm)
    {
        if (!Refs.InLevel || Refs.Movement.Pointer != pm.Pointer || pm.onMainMenu) return;
        float k = Math.Clamp(Plugin.TwoHandedMoveSpeed.Value, 0.3f, 1f);
        if (!Plugin.Enabled.Value || k >= 0.999f || !Block.TwoHandedDrawn || Refs.Health.dead) return;
        _slowed = pm;
        _speedWas = pm.characterSpeed;
        _speedSet = _speedWas * k;
        pm.characterSpeed = _speedSet;
    }

    private static void RestoreSpeed(PlayerMovement pm)
    {
        if (_slowed is null) return;
        if (Util.Alive(_slowed) && _slowed.Pointer == pm.Pointer)
        {
            // If the game changed it meanwhile, keep its change (unscaled).
            float now = pm.characterSpeed;
            pm.characterSpeed = Math.Abs(now - _speedSet) < 1e-5f ? _speedWas : now / Math.Clamp(_speedSet / Math.Max(1e-5f, _speedWas), 0.3f, 1f);
        }
        _slowed = null;
    }

    private static void BeforeSaveOrLoad()
    {
        try { Block.Suspend(); }
        catch (Exception e) { Util.Warn("save-hook", e); }
    }
}
