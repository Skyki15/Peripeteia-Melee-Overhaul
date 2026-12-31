using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>What somebody's guard does with a blow.</summary>
internal enum Guarded { No, Normal, Perfect }

/// <summary>
/// Iskander blocks her blows with his Sword of Stalingrad (1.5.8, the user's wish, 2026-12-26), by the same rules as her own
/// guard: an ordinary block takes half of the damage off, a perfect one all of it. Bullets he stops too, whole (Stops). And all of
/// it against anybody else he fights: other enemies' bullets and blades (BlockedBy).
///
/// With each attack of hers he makes up his mind once, when it starts, so that the guard is up when the blow arrives: then
/// what one sees is what counts. He can't when he doesn't know of her, has his side or back to her, is in the middle of a
/// stroke of his own, runs, shoots the shotgun on his sword, or flinches from a hit: those are her openings.
///
/// The Katana's dash cut is different (the user's rule, 2026-12-27): he never falls for it when she begins it in front of him,
/// and always when she begins it behind him (DashStarts). The Sabre's stab is the same, and the turns of
/// the spin he parries whenever he can block at all (his wishes, 2026-12-28). How likely he blocks a cut, and what else he makes of
/// what she does: Duel.
///
/// So is the Bayonet's stab (the user's wish, 2026-12-30), the only blow of that knife he can stop: it's the game's own weapon, and only
/// the mod's own ask here. She may let go of it, then it's a while on its way (KnifeMeets).
///
/// In a feint he only looks busy: his guard can come up at any time, and does for every shot of hers (NpcFeint). A blade and a loaded gun
/// in her hands: then his attacks are a guessing game, and those he means have rules of their own for her bullets (NpcGuess).
///
/// But only when he can get his guard up (the user, 2026-12-30). While he's busy with something else (NpcMelee.Exposed) he blocks nothing
/// at all: what she begins then gets through, the dash cut and the stab before his eyes too, and the first turn of a spin.
///
/// This is only what he decides; how he holds the sword then is one of his moves (NpcMoves.Guard, NpcMelee).
/// </summary>
internal static class EnemyGuard
{
    private const float HoldFor = 0.7f, HoldAfter = 0.35f; // seconds the guard stays up: from her attack's start, and from the blow

    private static int _attack, _logs, _asked;

    private const float DashFar = 10f;  // metres: her dash of 8, and the 1.7 round her path that it cuts
    private const float DashSight = 90f; // degrees off his front: that far she's before his eyes, farther she's behind him
    private const float DashWide = 2.2f, DashWider = 0.25f; // her dash goes past him so near (metres, and more with each metre to him: he moves meanwhile)

    private const float FirstTurn = Special.SpinWind + Special.SpinTime; // seconds: so long a spin begun while he was open gets through

    private const float CutFar = 3.4f;  // metres: a cut begun farther away won't reach him, so his guard stays down (if it does, it comes up then: Lands)

    private static bool _dash, _stab;   // this attack is the dash cut, or the Sabre's stab
    private static bool _knife;         // ... or the Bayonet's
    private static bool _thrown;        // ... or the hook on its cord
    private static float _startedAt = -10f;
    private static Vector3 _dashWay;    // where it goes, along the ground
    private static float _dashFor;      // seconds until it can't hit anybody any more

    /// <summary>She starts an attack that can hit someone up to <paramref name="reach"/> metres away: do they put their guard up?</summary>
    /// <param name="thrown">the hook on its cord: it's on its way for longer than a swing</param>
    public static void AttackStarts(float reach, bool thrown = false)
    {
        _dash = _knife = false;
        _thrown = thrown;
        Starts(reach);
    }

    /// <summary>
    /// She starts the Katana's dash cut (or lets go of the Sabre's stab) toward <paramref name="way"/>. Before his eyes as she starts it: he blocks it, perfectly and
    /// without fail, if she comes his way; a slash that he has only begun to raise his sword for he breaks off. Behind him, or while he's
    /// busy (NpcMelee.Exposed): he can't, even if he has turned round or has his guard back by the time she's there.
    /// </summary>
    /// <param name="stab">it's the Sabre's stab</param>
    /// <param name="knife">... or the Bayonet's</param>
    public static void DashStarts(Vector3 way, float seconds, bool stab = false, bool knife = false)
    {
        _dash = true;
        _stab = stab;
        _knife = knife;
        _thrown = false;
        _dashWay = way;
        _dashFor = seconds;
        Starts(DashFar);
    }

    /// <summary>The attack that began last can't hit anybody any more.</summary>
    public static bool SwingOver()
    {
        float since = Time.time - _startedAt;
        if (_thrown || since < 0.05f) return false;
        if (_dash) return since > _dashFor;
        return Special.Now != Special.Kind.Spin && !Combo.Cutting && (!Util.Alive(Refs.Shooter) || !Refs.Shooter.isSwinging);
    }

    private static void Starts(float reach)
    {
        _attack++;
        _startedAt = Time.time;
        if (!Plugin.Enabled.Value || !Refs.InLevel) return;
        var at = Refs.Movement.transform.position;
        // (13 and 18: the layers of their hit boxes and of their capsules.)
        foreach (var col in Physics.OverlapSphere(at, reach, 1 << 13 | 1 << 18, QueryTriggerInteraction.Ignore))
        {
            if (!Util.Alive(col)) continue;
            var hs = col.GetComponentInParent<HealthScript>();
            if (!Util.Alive(hs)) continue;
            var man = NpcMelee.Find(hs);
            if (man is not null && man.Attack != _attack) Decide(man);
        }
    }

    /// <summary>
    /// A blow of hers lands on <paramref name="hs"/>: does the guard take it? The same answer for the whole attack, however
    /// many parts of him the blade touches. <paramref name="again"/>: each of these is a blow of its own (the spin's turns): with
    /// this one landed he makes up his mind about the next.
    /// </summary>
    public static Guarded Meets(HealthScript hs, bool again = false)
    {
        if (!Plugin.Enabled.Value || !Util.Alive(hs) || hs.isPlayer || hs.dead) return Guarded.No;
        // (The slashes every time, also if one follows so fast that she began it while he was still stunned: so short a stun can't hold him.)
        float stuns = again ? 0f : Stuns();
        bool slash = stuns <= 0f && !again && Block.IsSlashOnly(Block.DrawnSabre());
        var man = NpcMelee.Find(hs);
        if (man is null)
        {
            // Nobody else has a guard, but her special attacks stun everyone, and the Sword of Stalingrad's slashes a little.
            Stagger.Lands(hs, slash ? Stagger.HeavyStunFor : stuns, slash ? Time.time : _startedAt);
            return Guarded.No;
        }
        if (man.Attack != _attack) Decide(man);
        man.Touched = true;
        man.CutStuns = slash ? Stagger.HeavyStunFor : man.DazedBy == _attack ? 0f : stuns;
        var verdict = Lands(man);
        if (again && verdict != Guarded.Perfect) Decide(man, true); // (a perfect one ends the spin: Stunned)
        return verdict;
    }

    /// <summary>For how many seconds the attack she began last stuns whoever it gets through to; 0: an ordinary one.</summary>
    private static float Stuns() =>
        _dash ? _knife ? Stagger.KnifeStunFor : _stab ? Stagger.StabStunFor : Stagger.DashStunFor : _thrown ? Stagger.StunFor : Combo.KnifeHeavyHit ? Stagger.KnifeStunFor : Combo.JumpAttackHit ? Stagger.JumpStunFor : 0f;

    /// <summary>The number of the attack she began last.</summary>
    public static int Latest => _attack;

    /// <summary>
    /// The Bayonet she has stabbed with lands on <paramref name="hs"/>, in her hand or let go of. On a long way she may have begun
    /// something else meanwhile, or his guard is down again: then it counts how he stands now, and her new attack stays what it is.
    /// </summary>
    /// <param name="attack">the number of that stab (Latest)</param>
    /// <param name="began">when she began it: one begun while he was stunned doesn't stun him again</param>
    public static Guarded KnifeMeets(HealthScript hs, int attack, float began, Vector3 way)
    {
        Guarded verdict;
        if (attack == _attack && Time.time - began <= _dashFor) verdict = Meets(hs);
        else
        {
            var now = (_dash, _stab, _knife, _thrown, _dashWay, _dashFor, _startedAt);
            DashStarts(way, 0f, true, true);
            verdict = Meets(hs);
            (_dash, _stab, _knife, _thrown, _dashWay, _dashFor, _startedAt) = now;
            _attack++; // (he makes up his mind about that one anew)
        }
        if (!Util.Alive(hs) || hs.isPlayer) return verdict;
        if (NpcMelee.Find(hs) is not { } man) Stagger.Lands(hs, Stagger.KnifeStunFor, began);
        else if (began < man.StunTill) man.CutStuns = 0f;
        return verdict;
    }

    private static Guarded Lands(NpcMelee.Man man)
    {
        if (man.Verdict != Guarded.No && man.Met) return man.Verdict;
        if (man.Verdict == Guarded.No || !NpcMelee.Holds(man) || (!_dash && (!Facing(man) || NpcMelee.Shaken(man)))) // she's behind him by now, or he's stunned
        {
            man.CutFrame = Time.frameCount;
            return man.Verdict = Guarded.No;
        }
        man.Met = true;
        man.Until = Math.Max(man.Until, Time.time + HoldAfter);
        man.KickAt = Time.time;
        man.KickOut = man.Verdict == Guarded.Perfect;
        if (man.KickOut) Duel.ThrownBack(man);
        var point = Util.Alive(man.Area) ? man.Area.transform.position : man.Root.position;
        var toHer = Refs.Movement.transform.position - man.Ec.transform.position;
        toHer.y = 0f;
        try { Block.Clang(toHer.sqrMagnitude > 0.01f ? toHer.normalized : Vector3.forward, point, man.KickOut); }
        catch (Exception e) { Util.Warn("enemy-guard-clang", e); }
        if (_logs++ < 40)
            Plugin.L.LogInfo($"{man.Ec.gameObject.name} {(man.KickOut ? "blocks her blow perfectly: no damage" : "blocks her blow: half the damage")} " +
                             $"(health {man.Hp.HP}, {NpcMelee.Doing(man)}).");
        return man.Verdict;
    }

    /// <param name="next">for the next turn of a spin: a guard that's up from the last one comes down in its own time</param>
    private static void Decide(NpcMelee.Man man, bool next = false)
    {
        man.Attack = _attack;
        man.Met = false;
        if (!next)
        {
            man.Judges = !_thrown && !_knife;
            man.Touched = false;
            man.OpenTo = NpcMelee.Exposed(man) ? _attack : -1;
            man.DazedBy = Time.time < man.StunTill ? _attack : -1;
            man.OverAt = -1f;
        }
        if (_dash)
        {
            DecideDash(man);
            return;
        }
        float luck = UnityEngine.Random.value, usual = Plugin.EnemyBlockChance.Value, chance = Duel.BlockChance(man, next);
        // (A slash to use a miss of hers he doesn't take back: she'd only have to swing on and on out of his reach.)
        bool ready = Ready(man) && !(man.Quick && man.Act == NpcMelee.Act.Wind), spin = Special.Now == Special.Kind.Spin;
        man.Verdict = !ready ? Guarded.No : spin || Duel.KnowsHer(man) ? Guarded.Perfect : luck >= chance ? Guarded.No
            : luck * usual < Plugin.EnemyPerfectChance.Value * chance ? Guarded.Perfect : Guarded.Normal;
        if (_asked++ < 30)
            Plugin.L.LogInfo($"{man.Ec.gameObject.name}: her {(spin ? "spin" : "attack")} comes, guard {man.Verdict} ({(ready ? spin ? "parries it" : $"{chance * 100f:F0} %, {man.Cuts} in a row" : "can't block now")}; " +
                             $"{man.Ec.status}, facing her {Facing(man)}, shaken {NpcMelee.Shaken(man)}, {NpcMelee.Doing(man)}).");
        if (man.Verdict == Guarded.No)
        {
            if (!next) man.Until = Math.Min(man.Until, Time.time); // a guard that doesn't count comes down
            man.OpenTill = Time.time + HoldFor;
            return;
        }
        if (NpcMelee.ToHer(man) > CutFar) return;
        man.Until = Time.time + HoldFor;
        man.ForShots = false;
    }

    /// <summary>Every frame of her spin: it goes on, so his guard comes up (again) as she gets near him, also when he couldn't as it began.</summary>
    public static void Spins(NpcMelee.Man man)
    {
        if (Special.Now != Special.Kind.Spin || NpcMelee.ToHer(man) > CutFar || !Ready(man)) return;
        if (man.OpenTo == _attack && Time.time - _startedAt < FirstTurn) return;
        if (man.Attack != _attack || man.Verdict == Guarded.No) Decide(man, man.Attack == _attack);
        if (man.Verdict == Guarded.No) return;
        man.Until = Math.Max(man.Until, Time.time + 0.1f);
        man.ForShots = false;
    }

    private static void DecideDash(NpcMelee.Man man)
    {
        bool holds = NpcMelee.Holds(man), sees = Before(man, Refs.Movement.transform.position, DashSight), comes = ComesHisWay(man);
        if (_stab && !_knife && comes) NpcMelee.SheStabs(man);
        man.Verdict = holds && sees && man.OpenTo != _attack ? Guarded.Perfect : Guarded.No;
        if (_asked++ < 30)
            Plugin.L.LogInfo($"{man.Ec.gameObject.name}: her {(_knife ? "stab with the Bayonet" : Special.Now == Special.Kind.Dash ? "dash cut" : "stab")} comes from {(sees ? "in front of" : "behind")} him, {NpcMelee.Distance(man):F0} m away: " +
                             $"{(man.Verdict == Guarded.No ? holds ? "he can't block it" : "he has no sword to block it with" : comes ? "guard up" : "it goes past him")} ({man.Ec.status}, {NpcMelee.Doing(man)}).");
        if (man.Verdict == Guarded.No)
        {
            man.Until = Math.Min(man.Until, Time.time);
            man.OpenTill = Time.time + _dashFor;
            return;
        }
        if (!comes) return; // (if it does meet him, the guard is up then: Lands)
        man.Until = Time.time + _dashFor + 0.1f;
        NpcMelee.StayDown(man, _dashFor + 0.1f);
        man.ForShots = false;
    }

    private static bool ComesHisWay(NpcMelee.Man man)
    {
        var to = man.Ec.transform.position - Refs.Movement.transform.position;
        to.y = 0f;
        float along = Vector3.Dot(to, _dashWay);
        return along > -1f && (to - _dashWay * along).magnitude < DashWide + DashWider * Math.Max(0f, along);
    }

    // ------------------------------------------------------------------ bullets

    private const float ShotsFor = 0.7f;   // seconds that his mind is made up about the shooting
    private const float ShotsAfter = 0.25f; // the guard stays up a little longer: the next shot may be about to come
    private const float ShotsNear = 3.3f, ShotsOpen = 1.3f; // another NPC shoots, and he's so near to his enemy: seconds without a guard after one, to strike
    private const float ShotsPast = 1.6f;  // metres: a bullet that goes past the middle of him as near as that is meant for him
    private const int MaxStreaks = 5;      // of one shotgun blast

    private static int _bulletLogs, _shotLogs, _clangFrame = -1, _streaks;

    /// <summary>
    /// A bullet (each pellet of a shotgun) is on its way, <paramref name="hers"/> or somebody else's: true if his sword stops it, then
    /// it does nothing at all to him (the user's wish, 2026-12-26). Bullets are there at once, so his guard comes up with the first
    /// one. He makes up his mind about the shooting, not about each bullet: for a moment his guard takes everything that comes from
    /// in front of him, or nothing. While it's up it stays up; else he makes up his mind again. Unlike with a blow he can do it at a run, from any
    /// distance, but not in a slash or a leap. While she can go on shooting he doesn't strike (UnderFire).
    ///
    /// The bullet glances off his sword as off hers (Parry.Glance), but only to look at: it hurts nobody.
    /// </summary>
    /// <param name="at">metres to where it would have hit him</param>
    public static bool Stops(Shoot gun, Ray way, int mask, float range, bool hers, out float at)
    {
        at = 0f;
        if (!Plugin.Enabled.Value || !Refs.InLevel) return false;
        bool looked = false, meets = false;
        RaycastHit hit = default;
        foreach (var man in NpcMelee.Everyone)
        {
            if (!Util.Alive(man.Ec) || !NpcMelee.Holds(man) || (!hers && Own(man, gun))) continue;
            var to = man.Ec.transform.position + Vector3.up * 0.3f - way.origin;
            float along = Vector3.Dot(to, way.direction);
            if (along <= 0f || along > range + 1f || (to - way.direction * along).sqrMagnitude > ShotsPast * ShotsPast) continue;
            if (!looked)
            {
                looked = true;
                meets = Physics.Raycast(way, out hit, range, mask);
            }
            if (meets && hit.distance < along - 1.5f) continue; // it ends before it gets to him
            if (hers)
            {
                man.ShotAt = Time.time;
                man.ShotWith = gun;
            }
            DecideShots(man, way.origin, hers);
            if (!meets || !Util.Alive(hit.collider)) continue;
            var who = NpcMelee.Whose(hit.collider);
            if (who is null || who.Pointer != man.Hp.Pointer) continue;
            bool sweeps = hers && NpcMelee.Sweeps(man);
            if ((Time.time >= man.Until && !sweeps) || man.Leap is not null || !Facing(man, way.origin) || NpcMelee.Shaken(man))
            {
                if (hers) NpcMelee.Caught(man);
                return false;
            }
            at = hit.distance;
            GlancesOff(man, gun, way, hit, mask, hers);
            return true;
        }
        return false;
    }

    /// <summary>The gun is his own (the shotgun on his sword).</summary>
    private static bool Own(NpcMelee.Man man, Shoot gun)
    {
        if (!Util.Alive(gun)) return false;
        var him = man.Ec.transform;
        return (Util.Alive(gun.owner) && Util.IsUnder(gun.owner, him)) || Util.IsUnder(gun.transform, him);
    }

    private static void DecideShots(NpcMelee.Man man, Vector3 from, bool hers)
    {
        float now = Time.time;
        bool waits = hers && NpcMelee.FightsHer(man); // (he strikes when she has to reload, not in between)
        if (now < man.ShotsTill || !NpcMelee.FreeForShots(man, waits) || !NpcMelee.InFight(man) || !Facing(man, from) || NpcMelee.Shaken(man)) return;
        bool up = now < man.Until;
        if (up && !man.ForShots) return; // it's up against a blow
        bool rests = !waits && now < man.ShotsFrom;
        if (rests && up) return; // (it comes down by itself in a moment)
        // Once his sword is up it stays up and stops all of it: luck is only for the first shot. (The user, 2026-12-30: a shell from a
        // metre away went through a raised sword.)
        // (And in a feint he has been waiting for just that.)
        bool takes = !rests && (up || (hers && NpcMelee.Faking(man)) || UnityEngine.Random.value < Plugin.EnemyShotChance.Value);
        if (!rests)
        {
            man.ShotsTill = now + ShotsFor;
            if (takes && !waits && NpcMelee.Distance(man) < ShotsNear) man.ShotsFrom = man.ShotsTill + ShotsOpen;
            if (_shotLogs++ < 30)
                Plugin.L.LogInfo($"{man.Ec.gameObject.name}: {(hers ? "she" : "another NPC")} shoots at him, {(from - man.Ec.transform.position).magnitude:F0} m away: {(takes ? "guard up" : "no guard")} " +
                                 $"({man.Ec.status}, {NpcMelee.Doing(man)}).");
        }
        if (takes)
        {
            man.Until = man.ShotsTill + ShotsAfter;
            man.ForShots = true;
        }
        else
        {
            if (up) man.Until = now;
            man.OpenTill = man.ShotsTill;
        }
    }

    // ------------------------------------------------------------------ when she shoots, and when she has to reload

    private const float QuietNear = 4f;   // seconds after her last shot at him: then he strikes though she could go on
    private const float BackTurned = 110f; // degrees that she looks past him: her back is turned, no need to wait
    private const float QuietFar = 0.8f;  // ... and leaps
    private const float WaitNear = 6f;    // metres to her: so near he stays behind his guard between two shots
    private const float SeesLoading = 0.15f; // seconds: then it comes down for his slash
    private const float AfterNade = 7f;   // seconds after a grenade of his: she runs out from it, and he leaps, whatever she does (the user's combo)
    private static int _waitLogs;

    /// <summary>
    /// She has just shot at him and can go on: he'd only run into her bullets now. So he waits behind his guard and strikes when her
    /// magazine is empty or she reloads (the user's wish, 2026-12-27), or when she hasn't shot for a while or turns her back on him.
    /// </summary>
    public static bool HoldsBack(NpcMelee.Man man)
    {
        if (!UnderFire(man, QuietNear)) return false;
        var to = man.Ec.transform.position - Refs.Movement.transform.position;
        to.y = 0f;
        return to.sqrMagnitude < 0.01f || Vector3.Angle(Special.ViewForward(Refs.Movement), to) < BackTurned;
    }

    /// <summary>The same for his leap: seconds until he may.</summary>
    public static float LeapWaits(NpcMelee.Man man) =>
        Time.time > man.ThrowAt + AfterNade && UnderFire(man, QuietFar) ? man.ShotAt + QuietFar - Time.time : 0f;

    private static bool UnderFire(NpcMelee.Man man, float quiet) =>
        Time.time < man.ShotAt + quiet && !Stunned.Now && NpcMelee.FightsHer(man) && CanShoot(man.ShotWith);

    /// <summary>She has shot at him, and now she has to reload (or has put that gun away).</summary>
    public static bool SheLoads(NpcMelee.Man man) => Time.time < man.ShotAt + 6f && NpcMelee.FightsHer(man) && !CanShoot(man.ShotWith);

    /// <summary>There's a gun in her hands that she could shoot with now.</summary>
    public static bool Armed()
    {
        var her = Refs.Shooter;
        return Util.Alive(her) && (Loaded(her.AttachedGun) || Dual.Left == 1);
    }

    /// <summary>(To the game a melee weapon is a gun as well.)</summary>
    private static bool Loaded(Shoot gun) => CanShoot(gun) && !Util.Alive(gun.GetComponent<meleeWeapon>());

    private static bool CanShoot(Shoot gun)
    {
        var her = Refs.Shooter;
        if (!Util.Alive(gun) || !Util.Alive(her) || gun.reloading || her.reloading || gun.CurrentAmmoCount <= 0) return false;
        if (Dual.Holds(gun)) return !Dual.Reloading;
        var held = her.AttachedGun;
        return Util.Alive(held) && held.Pointer == gun.Pointer;
    }

    /// <summary>Every frame: his guard stays up between her shots, and comes down as soon as she has to reload.</summary>
    public static void Waits(NpcMelee.Man man)
    {
        float now = Time.time;
        if (NpcMelee.Faking(man)) return; // (he shows her an opening)
        if (now > man.ShotAt + 6f || (now < man.Until && !man.ForShots)) return;
        if (HoldsBack(man) && !Duel.HasChance(man)) // (she has swung past him: now he strikes, whatever is left in her gun)
        {
            man.Waited = true;
            if (now < man.OpenTill || NpcMelee.Distance(man) > WaitNear || !NpcMelee.FreeForShots(man) || !NpcMelee.InFight(man) || !Facing(man) || NpcMelee.Shaken(man)) return;
            man.Until = Math.Max(man.Until, now + 0.1f);
            man.ForShots = true;
        }
        else if (NpcMelee.Distance(man) < WaitNear && now < man.Until && SheLoads(man)) man.Until = Math.Min(man.Until, now + SeesLoading);
    }

    /// <summary>For the log: he begins a slash after he has waited behind his guard.</summary>
    public static void Strikes(NpcMelee.Man man)
    {
        if (!man.Waited) return;
        man.Waited = false;
        if (_waitLogs++ < 30)
            Plugin.L.LogInfo($"{man.Ec.gameObject.name} strikes now: {(Stunned.Now ? "she's stunned" : Duel.HasChance(man) ? "he has his chance" : SheLoads(man) ? "she has to reload" : "she has stopped shooting")} ({Time.time - man.ShotAt:F1} s after her last shot).");
    }

    private static void GlancesOff(NpcMelee.Man man, Shoot gun, Ray way, RaycastHit hit, int mask, bool hers)
    {
        var point = OnBlade(man, hit.point - way.direction * 1.5f, hit.point);
        if (Time.time - man.KickAt > 0.1f && !NpcMelee.Sweeps(man))
        {
            man.KickAt = Time.time;
            man.KickOut = false;
        }
        if (_clangFrame != Time.frameCount) // (once for all the pellets of a shot)
        {
            _clangFrame = Time.frameCount;
            _streaks = 0;
            float far = (Refs.Movement.transform.position - point).magnitude;
            try { Block.Clang(-way.direction, point, false, true, Loud(far, hers), Util.Alive(gun) ? gun.audioSource : null); }
            catch (Exception e) { Util.Warn("enemy-guard-clang", e); }
            if (_bulletLogs++ < 40)
                Plugin.L.LogInfo($"{man.Ec.gameObject.name} blocks {(hers ? "her" : "another NPC's")} bullet ({(Util.Alive(gun) ? gun.gameObject.name : "?")}, {(way.origin - hit.point).magnitude:F0} m away): no damage " +
                                 $"(health {man.Hp.HP}, {NpcMelee.Doing(man)}).");
        }
        if (!Plugin.Ricochets.Value || _streaks++ >= MaxStreaks) return;
        var off = Parry.RandomInCone(-way.direction, Plugin.RicochetSpread.Value);
        Streaks.Spawn(point, Physics.Raycast(new Ray(point + off * 0.05f, off), out RaycastHit end, 60f, mask) ? end.point : point + off * 60f);
    }

    /// <summary>Where something that comes from <paramref name="a"/> to <paramref name="b"/> meets the blade; with the guard still on its way up, right in front of him.</summary>
    private static Vector3 OnBlade(NpcMelee.Man man, Vector3 a, Vector3 b) =>
        man.HasBlade && man.Act == NpcMelee.Act.Guard && man.T >= 1f && NpcMelee.Gap(man.BladeA, man.BladeB, a, b, out var blade) < 0.6f
            ? blade : b + (a - b).normalized * 0.4f;

    /// <summary>How loud it is from so far away. (Somebody else's fight isn't heard beyond 90 m; that he has blocked hers, always.)</summary>
    private static float Loud(float far, bool hers) => Mathf.Lerp(1f, 0.35f, (far - 8f) / 40f) * (hers ? 1f : Mathf.Clamp01((90f - far) / 40f));

    // ------------------------------------------------------------------ other people's blades

    private static int _blowLogs;

    /// <summary>
    /// Somebody else's blow at him (another swordsman's slash, a bayonet): what does his guard do with it? By the same rules as with
    /// hers, and one answer for each blow, however often it touches him; but a guard that is up already takes it. Nobody is stunned by
    /// it (the user's rule).
    /// </summary>
    /// <param name="by">the one who strikes, or his blade</param>
    /// <param name="began">when that blow began</param>
    /// <param name="lands">it touches him now (else it has only begun, so the guard is up in time)</param>
    /// <param name="first">the first touch of a blow that he blocks</param>
    public static Guarded BlockedBy(HealthScript hs, IntPtr by, float began, Vector3 from, bool lands, out bool first)
    {
        first = false;
        if (!Plugin.Enabled.Value || !Util.Alive(hs) || hs.isPlayer || hs.dead) return Guarded.No;
        var man = NpcMelee.Find(hs);
        if (man is null) return Guarded.No;
        float now = Time.time;
        if (!man.Blows.TryGetValue(by, out var blow) || Math.Abs(began - blow.Began) > 0.3f)
        {
            if (blow is null)
            {
                if (man.Blows.Count >= 20) man.Blows.Clear();
                man.Blows[by] = blow = new NpcMelee.Blow();
            }
            bool up = now < man.Until && man.Leap is null;
            bool ready = NpcMelee.Holds(man) && NpcMelee.InFight(man) && Facing(man, from) && !NpcMelee.Shaken(man) && (up || NpcMelee.Free(man));
            float luck = UnityEngine.Random.value * (up ? Plugin.EnemyBlockChance.Value : 1f);
            blow.Verdict = !ready || luck >= Plugin.EnemyBlockChance.Value ? Guarded.No : luck < Plugin.EnemyPerfectChance.Value ? Guarded.Perfect : Guarded.Normal;
            blow.Met = false;
            if (blow.Verdict != Guarded.No)
            {
                man.Until = Math.Max(man.Until, now + HoldFor);
                man.ForShots = false;
            }
        }
        blow.Began = began;
        if (!lands || (blow.Verdict != Guarded.No && blow.Met)) return blow.Verdict;
        if (blow.Verdict == Guarded.No || !NpcMelee.Holds(man) || !Facing(man, from) || NpcMelee.Shaken(man))
        {
            man.CutFrame = Time.frameCount;
            man.CutStuns = 0f;
            return blow.Verdict = Guarded.No;
        }
        first = blow.Met = true;
        man.Until = Math.Max(man.Until, now + HoldAfter);
        man.KickAt = now;
        man.KickOut = blow.Verdict == Guarded.Perfect;
        var chest = man.Ec.transform.position + Vector3.up * 0.3f;
        from.y = chest.y;
        var point = OnBlade(man, from, chest);
        try { Block.Clang((from - chest).normalized, point, man.KickOut, false, Loud((Refs.Movement.transform.position - point).magnitude, false), man.Sword.audioSource); }
        catch (Exception e) { Util.Warn("enemy-guard-clang", e); }
        if (_blowLogs++ < 30)
            Plugin.L.LogInfo($"{man.Ec.gameObject.name} blocks another NPC's blow{(man.KickOut ? " perfectly: no damage" : ": half the damage")} (health {hs.HP}, {NpcMelee.Doing(man)}).");
        return blow.Verdict;
    }

    public static bool Ready(NpcMelee.Man man) =>
        NpcMelee.Holds(man) && man.Ec.status == EnemyController.AIStatus.attacking && Facing(man) && !NpcMelee.Shaken(man) && NpcMelee.Free(man);

    /// <summary>She's in front of him, by the same angle that counts for her own guard.</summary>
    private static bool Facing(NpcMelee.Man man) => Facing(man, Refs.Movement.transform.position);

    private static bool Facing(NpcMelee.Man man, Vector3 from) => Before(man, from, Plugin.BlockAngle.Value);

    /// <summary>That is in front of him, up to so many degrees to either side.</summary>
    private static bool Before(NpcMelee.Man man, Vector3 from, float angle)
    {
        var him = man.Ec.transform;
        var to = from - him.position;
        var ahead = him.forward;
        to.y = ahead.y = 0f;
        return to.sqrMagnitude < 0.01f || Vector3.Angle(to, ahead) <= angle;
    }
}
