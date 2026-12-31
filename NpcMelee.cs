using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// People who fight with a sword move like she does (1.5.8, the user's wish, 2026-12-26): the first is Iskander with his Sword
/// of Stalingrad. In a fight he stands ready, winds up and strikes her own two slashes in turn, one to three in a row, and
/// puts his guard up against her blows (EnemyGuard decides that); from a few metres away he stabs (NpcStab) or shoots his shotgun
/// (NpcShotgun), from far away he leaps at her (NpcLeap) and throws grenades (NpcThrow). The poses are NpcMoves', the Melee Editor changes them.
///
/// To the game the sword is a gun whose "reload" animation is the swing (see BladeBlock). That animation is held back while
/// the sword is moved from here: the animator's Reload is kept off, so it stays in its resting state with the blade's trigger
/// box switched off. The blade is followed from here instead: one slash is one blow, dealt to her torso the way a bullet's
/// is. Anybody else he fights gets it the same way (HurtOther). The game's sounds for that swing are taken off the sword meanwhile (Hush). How he runs up from afar stays the game's.
///
/// The game keeps living people's skeletons simplified (Unity's "optimized" hierarchy): their bones in the scene are only
/// stand-ins that follow the animation, and moving those moves nothing of the body one sees. So a swordsman gets his whole
/// skeleton first (Tick, MakeWhole), as the game does it with everybody who is knocked out, and they keep it when they get up.
///
/// Every frame, after the animation and the game's hand IK (CameraPivot.LateUpdate), his body is posed on top of what the
/// game has him do (NpcMelee.Body.cs), and taken back out before the next time.
/// </summary>
internal static partial class NpcMelee
{
    private const float RunFrom = 5.5f, ShootFrom = 4.5f; // metres: farther than this from her his running and his shotgun are the game's
    private const float StartReach = 2.9f, ChainReach = 3.3f; // metres to her: a slash begins, the next one follows
    private const float Reach = 2.2f, StepSpeed = 2.6f; // his blade is sure to reach that far: from farther away he steps in with the slash (metres a second)
    private const float StartAngle = 60f;
    // Seconds, her own with this sword: the wind-up (the first one and between two slashes), the cut, back into the stance.
    private const float WindFirst = 0.42f, WindNext = 0.28f, CutTime = 0.3125f, BackTime = 0.4f;
    private const float MissHold = 0.4f; // the end of a slash that has missed her, held: he's open then (Exposed)
    private const float RaiseTime = 0.1f, LowerTime = 0.3f;   // the guard
    private const float TakeTime = 0.2f, LetTime = 0.25f;     // from the game's animation into these poses, and back
    private const float BackAfter = 0.15f; // his guard after a perfect block, then he strikes back
    private const float NextSwing = 0.6f; // back to the game's own swings: with less of its "reload" left it waits for the next
    private const float CutIn = 0.2f, CutMid = 0.6f; // (as Combo's strike)

    private static readonly int Rest = Animator.StringToHash("grenade idle"), GameShot = Animator.StringToHash("shotgunshoot"); // (the names in the sword's animator)

    internal enum Act { Stance, Wind, Cut, Guard, Gather, Air } // (the last two: the leap, NpcLeap)

    /// <summary>Somebody with a sword in his hands.</summary>
    internal sealed class Man
    {
        public NpcMoves.Fighter Who;
        public EnemyController Ec;
        public HealthScript Hp;
        public IKControl Ik;
        public Shoot Sword;
        public Transform Root, Slot;
        public Animator Anim;      // the sword's
        public damagearea Area;    // the blade's (the game's hit)

        public bool Whole, Failed; // his skeleton is a whole one, so he can be posed; it couldn't be made one
        public bool On;            // the sword is moved from here
        public float W;            // how far his body is in these poses (0 the game's animation .. 1)
        public Act Act;
        public int Move;           // the slash (NpcMoves.Slash1, Slash2), the slam or the stab
        public float T = 1f;       // how far this part of it is (0..1)
        public Shape From, Now;    // where it began, and as it is
        public int Row, Left;      // slashes in this row of them, and how many are left
        public float Wait;         // seconds until the next row
        public float Aim;          // degrees down to her
        public float FightAt = -10f, CutAt = -10f;
        public readonly List<IntPtr> Others = new(); // whom else this slash has met
        public readonly Dictionary<IntPtr, Blow> Blows = new(); // the last blow of each of the others at him (EnemyGuard.BlockedBy)
        public bool Struck, Parried;   // this slash has met her; with a perfect parry (only for the log and the jolt)
        public bool Dodged;            // it went through her while she was dodging (DodgeLink): the blow is spent (only for the log)
        public bool HasBlade;
        public Vector3 BladeA, BladeB; // the blade last frame

        // the guard (EnemyGuard)
        public int Attack = -1;    // the attack of hers the verdict is for
        public int OpenTo = -1;    // the one she began while he was busy (Exposed): it gets through
        public int DazedBy = -1;   // the one she began while he was stunned: it doesn't stun him again
        public Guarded Verdict;
        public bool Met;           // the blow has landed on the guard (it's felt once)
        public float Until = -10f; // the guard stays up until then
        public float KickAt = -10f;
        public bool KickOut;       // a perfect block knocks her blade away
        public bool Back;          // ... and he strikes back out of the guard, without waiting
        public bool ForShots;      // it's up against her bullets
        public float ShotsTill = -10f, ShotsFrom = -10f; // his mind about the shooting is made up until then; no guard against it before
        public float ShotAt = -10f, OpenTill = -10f; // her last shot at him; until then he has decided not to guard
        public Shoot ShotWith;     // ... and her gun
        public bool Waited;        // he has held back since his last slash (EnemyGuard.HoldsBack)

        // the duel (Duel)
        public float GuardAt = -1f, LateAt; // since when her guard is up before him; from then on he strikes though it is
        public bool GuardSeen;     // he has noticed it
        public bool Judges, Touched; // he waits to see whether this attack of hers meets him; it has
        public float OverAt = -1f, ChanceTill = -10f; // when that swing was over; she has missed, and until then he can use it
        public float ChargeAt = -1f; // since when she has charged the stab in front of him
        public float ParriedAt = -10f; // her last perfect parry
        public int Cuts;           // attacks of hers in a row
        public float CutsAt = -10f;
        public int CutFrame = -1;  // a blow of hers has got through to him in this frame (Stagger)
        public float CutStuns;     // ... and for so long it stuns him: her special attacks (Stagger)
        public float CriesTill = -10f; // he has cried out, and doesn't again before then
        public float StunTill = -10f;  // a special attack has stunned him until then
        public float Late;         // seconds that this slash still stands still before it cuts
        public bool Quick;         // it's one to use a miss of hers

        // the feints (NpcFeint)
        public bool Fakes;         // this slash or stab is one: he breaks it off
        public float FakeTo;       // ... so far into the wind-up (0..1)
        public float FakedAt = -10f, BiteTill = -10f; // when the last one began; it's over, and until then she can still fall for it
        public bool Evades, Taps;  // she has dodged it; she has put her guard up for it
        public float CalmAt = -10f; // when he took the last one back, and raised his guard without need
        public int FakeRow;        // feints since his last real attack
        public float NextFake = -10f; // he doesn't tempt her to shoot before then

        // the guessing game (NpcGuess)
        public bool Real;          // he means this slash or stab, and can't take it back
        public float RoundAt = -10f; // when the last one began (-10: it's settled)
        public bool RoundFake;     // ... and it was a feint
        public float PunishAt = -10f; // she has shot into it: then he strikes back
        public bool Hasty;         // she has dodged or put her guard up before it came
        public float Shoots = 0.5f; // how likely she falls for one, as he sees it (0..1)
        public int OpenHp;         // his health when she caught him; 0: that's over

        // the leap (NpcLeap)
        public Leap Leap;
        public float FarAt = -1f, NextLeap; // since when she is far enough away; not before
        public float AwaySince = -1f;       // since when she hasn't looked his way (-1: she does)
        public int LookFrame = -1;
        public float NoRoomTill = -10f; // there was no room for one a moment ago

        // his answer to a blow of hers that he has thrown back (NpcBack)
        public bool Thrust;                 // it's the thrust
        public float BackAt = -10f;         // when that was (-10: it's settled)
        public float Flees = 0.5f;          // how likely she gets away from him then, as he sees it (0..1)

        // her stab, and a dodge right after it (NpcCatch)
        public float HerStabAt = -1f;       // when she began the last one at him (-1: it's settled)
        public int Tricks;                  // so many times in a row she has dodged right after it
        public float TrickAt = -100f;       // ... the last time then
        public float DodgeAt = -1f, DodgeOver = -100f; // since when she dodges (-1: she doesn't); when the last one was over
        public bool RollOnly, Rolled;       // this dodge began right after a side step, so it's a roll; the last one was one
        public bool Catches, CatchShot;     // he's after her because of it; with his shotgun
        public float CatchAfter;            // so many seconds after she's up again he lunges
        public Vector3 TrickFrom, TrickPace; // where she was last frame, and how she goes (m/s)
        public Vector3 UpFrom;              // where she was on her feet again after her last dodge

        // the stab (NpcStab)
        public float NextStab = -10f;       // not before
        public Vector3 StabAt, StabPace;    // where the one he fights was last frame, and how that one runs (m/s)
        public Vector3 StabWay;             // the way he lunges (length 1)
        public float StabFar;               // metres he goes with it, at most

        // a throw (NpcThrow)
        public float ThrowAt = -10f, ThrowGo; // when it began, and how long until he lets go of it
        public Vector3 ThrowTo;
        public FreeArm Arm, ArmFrom;          // his left arm, and where it was when the throw began
        public float NoLeapTill = -10f;       // not into what he has thrown

        // his shotgun (NpcShotgun)
        public Shotgun Shot;
        public float CureSeen = -100f;        // when he last saw her heal, and used it (NpcAim)
        public bool NoShot;                   // it has been looked for (there's none if Shot is null)

        // the sword's own animation
        public Vector3 AnimPos, ShownPos;
        public Quaternion AnimRot, ShownRot;
        public bool Shown;
        public AudioClip Whoosh;   // the game's sound for his swing (played only if hers can't be)
        public readonly List<(Action<AudioClip> Set, AudioClip Clip)> Hushed = new(); // the game's sounds on his sword, off for now

        public Body Bones;
    }

    internal sealed class Blow
    {
        public float Began;
        public Guarded Verdict;
        public bool Met;
    }

    private static readonly Dictionary<IntPtr, Man> Men = new();
    private static readonly List<Man> Now = new(); // (those of this frame)
    private static float _nextScan;
    private static int _logs, _hits;

    // ------------------------------------------------------------------ who

    /// <summary>The swordsman <paramref name="hs"/> is, with the sword in his hands; else null.</summary>
    public static Man Find(HealthScript hs)
    {
        var ec = hs.enemyC;
        if (!Util.Alive(ec)) return null;
        var sword = ec.attachedGun;
        if (!Util.Alive(sword)) return null;
        if (Men.TryGetValue(ec.Pointer, out var man) && Util.Alive(man.Ec) && Util.Alive(man.Sword) && man.Sword.Pointer == sword.Pointer
            && Util.Alive(man.Anim)) return man;
        string name = sword.gameObject.name;
        NpcMoves.Fighter who = null;
        foreach (var f in NpcMoves.All)
            if (name.StartsWith(f.Weapon, StringComparison.Ordinal)) who = f;
        if (who is null) return null;
        var anim = sword.GetComponent<Animator>();
        if (!Util.Alive(anim)) return null;
        if (man is not null) // (another sword in his hands)
        {
            EndLeap(man);
            PutBack(man);
        }
        if (Men.Count >= 50)
        {
            Reset();
            Men.Clear(); // those of levels long gone
        }
        return Men[ec.Pointer] = new Man
        {
            Who = who, Ec = ec, Hp = hs, Ik = ec.Ik, Sword = sword, Root = sword.transform, Slot = sword.transform.parent, Anim = anim,
            Area = sword.GetComponentInChildren<damagearea>(true),
        };
    }

    /// <summary>
    /// He gets the health of a fighter like him, once: with it he has no less than that any more. A wound he already has stays as
    /// big a part of it. (The game doesn't save an enemy's health, so nothing of this gets into a savegame.)
    /// </summary>
    private static void Toughen(HealthScript hs, NpcMoves.Fighter who)
    {
        int most = hs.maxHP, now = hs.HP;
        if (most <= 0 || most >= who.Health || now <= 0) return;
        hs.maxHP = who.Health;
        hs.HP = Math.Max(1, (int)Math.Round(now * (double)who.Health / most));
        if (_logs++ < 30) Plugin.L.LogInfo($"{hs.gameObject.name}: health {now} of {most} -> {hs.HP} of {hs.maxHP}.");
    }

    /// <summary>The swordsman he's known as, if he is one.</summary>
    public static Man Known(EnemyController ec) => Men.TryGetValue(ec.Pointer, out var man) ? man : null;

    /// <summary>A special attack of hers has got through to him (Stagger): he breaks off what he's doing, and for so long he does nothing.</summary>
    public static void Stun(Man m, float seconds)
    {
        m.StunTill = Time.time + seconds;
        m.Until = Math.Min(m.Until, Time.time);
        m.ChanceTill = -10f;
        m.Back = m.Quick = m.Catches = false;
        StayDown(m, seconds + 0.5f);
        if (!m.On || m.Leap is not null || m.Act is not (Act.Wind or Act.Cut or Act.Guard or Act.Gather)) return; // (in the air he comes down first)
        m.Late = 0f;
        m.Left = 0;
        Enter(m, Act.Stance);
        m.Wait = 0f;
    }

    private const float ScanFar = 100f; // (he fights others too, and can be shot at from far away)

    private static void Scan()
    {
        _nextScan = Time.unscaledTime + 0.5f;
        // (18: the layer of their capsules.)
        foreach (var col in Physics.OverlapSphere(Refs.Movement.transform.position, ScanFar, 1 << 18, QueryTriggerInteraction.Ignore))
        {
            if (!Util.Alive(col)) continue;
            var hs = col.GetComponentInParent<HealthScript>();
            if (!Util.Alive(hs) || hs.isPlayer || hs.dead) continue;
            if (Find(hs) is { } m && Plugin.Enabled.Value) Toughen(hs, m.Who);
            NpcTrails.See(hs);
        }
    }

    /// <summary>He's on his feet with the sword in his hands (dead or knocked out it lies on the ground, or in his bag).</summary>
    public static bool Holds(Man m)
    {
        if (!Util.Alive(m.Ec) || !Util.Alive(m.Hp) || !Util.Alive(m.Root) || !Util.Alive(m.Anim) || !Util.Alive(m.Slot)) return false;
        if (m.Hp.dead || m.Hp.unconcious || m.Hp.fallen) return false;
        var gun = m.Ec.attachedGun;
        if (!Util.Alive(gun) || gun.Pointer != m.Sword.Pointer) return false;
        var parent = m.Root.parent;
        return Util.Alive(parent) && parent.Pointer == m.Slot.Pointer;
    }

    public static bool Shaken(Man m) => Util.Alive(m.Ik) && (m.Ik.flinching || m.Ik.shaking);

    /// <summary>He could put his guard up now: not running or shooting, nor so far into a slash that he can't take it back.</summary>
    public static bool Free(Man m) =>
        m.Whole && m.Leap is null && !Throwing(m) && !HasGun(m) && (m.On ? m.Act != Act.Cut && m.T >= 0f && (m.Act != Act.Wind || (m.T < 0.5f && !m.Real) || m.Fakes) : m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash == Rest);

    /// <summary>
    /// He's busy with something else, so he can't get his guard up: too far into a slash or a stab, after one, in his leap, with a grenade
    /// or his shotgun in his hand, stunned, or he hasn't noticed her. Then her special attacks get through as well (the user's
    /// rule, 2026-12-30: they work on him whenever he isn't blocking). Before, a stab right after a slash of his that had missed her
    /// was blocked by a guard that couldn't have been there. At a run he can. And in a feint (NpcFeint): he only looks busy. One he means in the
    /// guessing game (NpcGuess) he can't take back from its beginning on.
    /// </summary>
    public static bool Exposed(Man m)
    {
        if (m.Leap is not null || Throwing(m) || HasGun(m) || Shaken(m) || Time.time < m.StunTill || !InFight(m)) return true;
        if (m.On) return m.Act == Act.Cut || m.T < 0f || (m.Act == Act.Wind && !m.Fakes && (m.T >= 0.5f || m.Quick || m.Real));
        return m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash == GameShot;
    }

    /// <summary>... and against bullets: at a run too. <paramref name="breaksOff"/>: he takes back a slash that has just begun for them.</summary>
    public static bool FreeForShots(Man m, bool breaksOff = false)
    {
        if (!m.Whole || m.Leap is not null || Throwing(m) || HasGun(m) || Recovers(m)) return false;
        if (m.On) return m.Act is Act.Stance or Act.Guard || FakesBlade(m) || (breaksOff && m.Act == Act.Wind && m.T < 0.5f && !m.Real);
        int now = m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash;
        return now == Rest || (now != GameShot && m.Anim.GetBool("RUN"));
    }

    public static IEnumerable<Man> Everyone => Men.Values;
    public static bool Any => Men.Count > 0;

    /// <summary>His sword is moved from here (its trail comes from here too, then).</summary>
    public static bool Moves(IntPtr enemy) => Men.TryGetValue(enemy, out var m) && m.On;

    /// <summary>For other mods (Api.EnemyBlade, which says what the numbers mean).</summary>
    public static int State(IntPtr enemy)
    {
        if (!Plugin.Enabled.Value || !Men.TryGetValue(enemy, out var m) || !m.Whole || m.Failed || !Holds(m)) return 0;
        if (Leaping(m) || Stabbing(m) || (Recovers(m) && m.Move == NpcMoves.Stab)) return 5;
        if (Shooting(m)) return 6;
        if (m.Catches && m.Act is Act.Stance or Act.Guard) return 1; // (after her)
        bool plays = Plays(m);
        if (FakesBlade(m)) return plays ? 3 : Threatened(m) ? 4 : 1; // (no blow: after one he'd be led out of her reach. In the guessing game his feet mustn't tell her which it is.)
        if (plays && m.Act == Act.Guard && m.ForShots) return 1; // (he goes in behind it)
        return m.Act is Act.Wind or Act.Cut || Recovers(m) ? 3 : m.Act == Act.Guard ? 4 : ((m.Wait > 0f || (EnemyGuard.HoldsBack(m) && !plays)) && !Duel.HasChance(m)) || Duel.AtHerGuard(m) ? 2 : 1;
    }

    /// <summary>For other mods (Api.EnemySees, which says what the numbers mean).</summary>
    public static int Sees(IntPtr enemy)
    {
        if (!Plugin.Enabled.Value || !Men.TryGetValue(enemy, out var m) || !m.Whole || m.Failed || !Holds(m)) return 0;
        return Flees(m) ? 4 : Duel.HasChance(m) || m.Catches ? 2 : Heals(m) ? 3 : Duel.AtHerGuard(m) ? 1 : 0;
    }

    /// <summary>Metres over the ground from him to her, whomever he fights.</summary>
    internal static float ToHer(Man m)
    {
        var to = Refs.Movement.transform.position - m.Ec.transform.position;
        to.y = 0f;
        return to.magnitude;
    }

    /// <summary>For the log: what he's doing with the sword.</summary>
    public static string Doing(Man m)
    {
        if (Faking(m)) return $"feinting {(FakesShot(m) ? "with his shotgun" : m.Move == NpcMoves.Stab ? "the stab" : $"slash {m.Move + 1}")} at {(FakesShot(m) ? m.Shot.Out : m.T):F2}";
        if (Leaping(m)) return m.Act == Act.Cut ? $"the slam at {m.T:F2}" : $"leaping ({m.Act} at {m.T:F2})";
        if (Stabbing(m)) return $"the stab, {(m.Act == Act.Wind ? "drawing back" : "lunging")} at {m.T:F2}";
        if (Recovers(m)) return $"open after his {(m.Move == NpcMoves.Stab ? "stab" : "slash has missed")}, {-m.T * BackTime:F2} s more";
        if (Throwing(m)) return $"throwing, {Time.time - m.ThrowAt:F2} s of {m.ThrowGo:F2}";
        if (Shooting(m)) return $"with his shotgun, {(m.Shot.Going ? m.Shot.Lurks ? "waiting for her with it" : m.Shot.Load >= 0f ? "reloading it" : m.Shot.Out < 1f ? "drawing it" : "aiming" : "putting it away")}";
        if (m.On) return m.Act is Act.Wind or Act.Cut ? $"{m.Act} of slash {m.Move + 1} at {m.T:F2}" : $"{m.Act} at {m.T:F2}";
        int now = m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash;
        return now == Rest ? "at rest" : now == GameShot ? "shooting" : "in the game's own animation";
    }

    // ------------------------------------------------------------------ every frame

    /// <summary>Before the animation of this frame (Update): who is there, and their skeletons made whole.</summary>
    public static void Tick()
    {
        if (!Refs.InLevel || Time.timeScale <= 0f) return;
        _tick++;
        if (Time.unscaledTime >= _nextScan)
        {
            try { Scan(); }
            catch (Exception e) { Util.Warn("npc-scan", e); }
        }
        foreach (var m in Men.Values)
        {
            if (m.Failed || !Util.Alive(m.Ec) || !Holds(m)) continue;
            if (m.Whole)
            {
                try { WearShotgun(m); }
                catch (Exception e)
                {
                    m.Shot = null;
                    Util.Warn("npc-shotgun", e);
                }
                try
                {
                    if (Throwing(m) || EnemyGuard.HoldsBack(m)) m.Anim.SetBool("SHOTGUN", false); // (his script asks for it all the time)
                    SeesHerHeal(m);
                    LeapTick(m, Time.deltaTime);
                    BackTick(m);
                    CatchTick(m, Time.deltaTime);
                    StabTick(m, Time.deltaTime);
                    ShotTick(m);
                    FeintTick(m);
                }
                catch (Exception e) { Util.Warn("npc-leap", e); }
                continue;
            }
            try { MakeWhole(m); }
            catch (Exception e)
            {
                m.Failed = true;
                Util.Warn("npc-skeleton", e);
            }
        }
    }

    /// <summary>After the animation of this frame (CameraPivot.LateUpdate).</summary>
    public static void Late()
    {
        if (!Refs.InLevel || Men.Count == 0) return;
        Now.Clear();
        Now.AddRange(Men.Values);
        foreach (var m in Now)
        {
            if (!Util.Alive(m.Ec) || !Util.Alive(m.Sword))
            {
                foreach (var key in new List<IntPtr>(Men.Keys))
                    if (ReferenceEquals(Men[key], m)) Men.Remove(key);
                continue;
            }
            try { Step(m, Time.deltaTime); }
            catch (Exception e) { Util.Warn("npc-melee", e); }
        }
    }

    private static void Step(Man m, float dt)
    {
        if (!Holds(m))
        {
            if (m.On) Drop(m);
            if (Util.Alive(m.Hp) && !m.Hp.dead && (m.Hp.unconcious || m.Hp.fallen)) Stops(m); // (knocked out he keeps it at his hip)
            else PutBack(m);
            return;
        }
        if (!m.Whole) return;
        Restore(m);
        Sample(m);
        bool edit = EditMove >= 0 && ReferenceEquals(m, EditMan);
        if (!edit)
        {
            Duel.Watch(m);
            EnemyGuard.Spins(m);
            EnemyGuard.Waits(m);
        }
        bool guards = Plugin.Enabled.Value && Time.time < m.Until && m.Leap is null;
        bool throws = !edit && Throwing(m);
        bool wants = edit || guards || throws || m.Leap is not null || Stabbing(m) || Shooting(m) || Fights(m);
        MoveArm(m, dt);
        if (!edit) MoveShot(m, dt);
        if (!wants && m.W <= 0f)
        {
            if (m.On) Release(m);
            Learn(m);
            return;
        }
        if (!m.On) Take(m);
        m.Anim.SetBool("Reload", false); // (the game keeps asking for its own swing)
        m.W = edit ? 1f : Mathf.MoveTowards(m.W, wants ? 1f : 0f, dt / (guards ? RaiseTime : wants ? TakeTime : LetTime));
        m.Now = edit ? Edited(m) : Go(m, dt);
        if (!edit && wants) FaceHer(m, throws);
        ChangeOver(m);
        if (!Pose(m, m.Now, Mathf.SmoothStep(0f, 1f, m.W))) return;
        if (!edit && m.Shot is { Due: true } shot) Fire(m, shot);
        if (m.Shot is { Worn: true, Load: >= 0f } loads) PoseBreech(m, loads);
        if (edit)
        {
            m.HasBlade = false;
            Trail.Forget(m.Ec.Pointer);
        }
        else
        {
            Follow(m);
            if (m.Act == Act.Cut && m.Move == NpcMoves.Slam && m.T >= SlamAt) SlamDown(m); // (as hers, most of the way down)
        }
    }

    /// <summary>He's in a fight, near enough for his sword (or it has only just been one: he flinches, or steps aside).</summary>
    private static bool Fights(Man m)
    {
        if (!Plugin.Enabled.Value) return false;
        var target = m.Ec.currentTarget;
        var status = m.Ec.status;
        if (status is EnemyController.AIStatus.attacking or EnemyController.AIStatus.flinching && Util.Alive(target)) m.FightAt = Time.time;
        else if (Time.time - m.FightAt > 0.5f) return false;
        float far = Distance(m);
        if (far > RunFrom + (m.On ? 1f : 0f) && m.Anim.GetBool("RUN")) return false;
        if (far > ShootFrom && (m.Anim.GetBool("SHOTGUN") || m.Anim.GetCurrentAnimatorStateInfo(0).shortNameHash == GameShot)) return false;
        return true;
    }

    /// <summary>Metres over the ground from him to whom he fights.</summary>
    internal static float Distance(Man m)
    {
        var target = m.Ec.currentTarget;
        if (!Util.Alive(target)) return 100f;
        var to = target.position - m.Ec.transform.position;
        to.y = 0f;
        return to.magnitude;
    }

    private const float FaceFrom = 15f; // degrees

    /// <summary>
    /// His feet go along with her. The game leaves them where they are until she's 70 degrees to the side of them and only twists
    /// his back after her; but these moves turn that from his feet on, so guard and slashes went past her. (Not in the middle of
    /// a slash: that goes where he aimed it.)
    /// </summary>
    private static void FaceHer(Man m, bool throws)
    {
        var target = m.Ec.currentTarget;
        if (throws && !Shaken(m)) // (where he throws it: he may not see her)
        {
            var there = m.ThrowTo - m.Ec.transform.position;
            there.y = 0f;
            if (there.sqrMagnitude > 1f) m.Ec.YRotation = Quaternion.LookRotation(there).eulerAngles.y;
            return;
        }
        if (m.Leap is { } leap && (leap.Flying || leap.Landed)) // (the way he flies: there the slam comes down)
        {
            if (leap.Holds) // (the spot stays now: the game would turn him round to her if she's behind him by then)
            {
                m.Ec.transform.rotation = leap.Facing;
                m.Ec.YRotation = leap.Facing.eulerAngles.y;
                return;
            }
            var way = leap.To - leap.From;
            way.y = 0f;
            if (way.sqrMagnitude > 1f) m.Ec.YRotation = Quaternion.LookRotation(way).eulerAngles.y;
            return;
        }
        if (Stabbing(m) || Recovers(m))
        {
            FaceStab(m);
            return;
        }
        if (HasGun(m) || FakesShot(m))
        {
            FaceShot(m);
            return;
        }
        if (!Util.Alive(target) || Shaken(m) || (m.Act == Act.Cut && (m.T >= 0.3f || m.Move == NpcMoves.Slam)) || Ahead(m, FaceFrom)) return;
        var to = target.position - m.Ec.transform.position;
        to.y = 0f;
        m.Ec.YRotation = Quaternion.LookRotation(to).eulerAngles.y; // (0 to 360, as the game compares it; it turns him there itself)
    }

    private static bool Ahead(Man m, float angle)
    {
        var target = m.Ec.currentTarget;
        if (!Util.Alive(target)) return false;
        var to = target.position - m.Ec.transform.position;
        var ahead = m.Ec.transform.forward;
        to.y = ahead.y = 0f;
        return to.sqrMagnitude < 0.01f || Vector3.Angle(to, ahead) <= angle;
    }

    // ------------------------------------------------------------------ what he does

    private static Shape Go(Man m, float dt)
    {
        var moves = m.Who.Moves;
        if (m.Act != Act.Guard && Time.time < m.Until && m.Leap is null) Enter(m, Act.Guard);
        switch (m.Act)
        {
            case Act.Gather: return Gather(m, dt);
            case Act.Air: return InAir(m, dt);
            case Act.Guard:
            {
                var guard = ShapeOf(m.Who, moves[NpcMoves.Guard], 0, 0f);
                m.T = Math.Min(1f, m.T + dt / Math.Max(Calm(m) ? RaiseCalm : RaiseTime, Over(m, guard) / 1500f));
                if (Time.time < m.Until) return Blend(m.From, guard, Ease(m.T));
                Enter(m, Act.Stance);
                m.Wait = m.Back || (m.ForShots && EnemyGuard.SheLoads(m)) ? 0f : UnityEngine.Random.Range(0.15f, 0.5f);
                bool answers = m.Back;
                m.Back = false;
                m.Left = 0;
                if (answers && ThrustsBack(m)) return m.Now;
                break;
            }
            case Act.Wind when m.Move == NpcMoves.Stab: return DrawBack(m, dt);
            case Act.Cut when m.Move == NpcMoves.Stab: return Thrust(m, dt);
            case Act.Wind:
            {
                float time = (m.Quick ? WindNext : m.RoundAt > 0f ? WindGuess : m.Left == m.Row ? WindFirst : WindNext) / Speed(m);
                m.T = Math.Min(1f, m.T + dt / time);
                AimAt(m);
                StepIn(m, dt);
                var wind = Blend(m.From, ShapeOf(m.Who, moves[m.Move], 0, m.Aim * 0.5f), Ease(m.T));
                if (m.Fakes && EnemyGuard.SheLoads(m)) m.Fakes = false; // (now he can strike: he goes through with it)
                if (m.Fakes && (m.T >= m.FakeTo || Duel.HasChance(m)))
                {
                    m.Now = wind;
                    Relents(m);
                    return wind;
                }
                if (m.T < 1f) return wind;
                if (m.Late > 0f) // (Duel: it stands still, so that her parry comes too early)
                {
                    m.Late -= dt;
                    return wind;
                }
                m.Now = wind;
                Enter(m, Act.Cut);
                CutStarts(m);
                Sound(m, SwingSounds.Pick() ?? m.Whoosh); // (hers with this sword)
                return wind;
            }
            case Act.Cut:
                bool slam = m.Move == NpcMoves.Slam;
                m.T = Math.Min(1f, m.T + dt / (slam ? SlamTime : CutTime / Speed(m)));
                if (m.T < 0.3f && !slam) AimAt(m);
                if (m.T < 0.5f && !slam) StepIn(m, dt);
                m.Now = Strike(m, moves[m.Move], m.T);
                if (m.T < 1f) return m.Now;
                if (slam)
                {
                    AfterSlam(m);
                    return m.Now;
                }
                m.Left--; // (a perfect parry of hers stops neither the slash nor the row: the user's rule, nobody is stunned by one)
                bool back = m.Quick && m.Real; // (her wrong guess: he gets both of them in)
                if (m.Left > 0 && Distance(m) < ChainReach && Ahead(m, StartAngle + 20f) && (back || !(EnemyGuard.HoldsBack(m) || Plays(m))))
                {
                    m.Move = m.Move == NpcMoves.Slash1 ? NpcMoves.Slash2 : NpcMoves.Slash1;
                    Enter(m, Act.Wind);
                    if (back) m.Real = true;
                    else if (!m.Quick && Pretends(m, FakeInRow)) Feigns(m);
                }
                else
                {
                    Enter(m, Act.Stance);
                    m.Wait = UnityEngine.Random.Range(0.5f, 1.05f);
                    if ((!m.Struck || m.Dodged) && FightsHer(m))
                    {
                        m.T = -MissHold / BackTime;
                        m.StabWay = Vector3.ProjectOnPlane(m.Ec.transform.forward, Vector3.up);
                    }
                }
                return m.Now;
        }
        // The stance: on his way back into it, or standing ready.
        var stance = ShapeOf(m.Who, moves[NpcMoves.Stance], 0, 0f);
        m.T = Math.Min(1f, m.T + dt / (m.T < 0f ? BackTime : Math.Max(BackTime, Over(m, stance) / 550f)));
        m.Wait = Duel.HasChance(m) ? 0f : m.Wait - dt;
        var now = Blend(m.From, stance, Ease(m.T));
        if (Recovers(m) || m.Wait > 0f || m.W < 1f || m.Catches || Throwing(m) || Shooting(m) || m.Arm.Off > 0f || Distance(m) > (Duel.HasChance(m) ? Duel.ChanceReach : StartReach) || !Ahead(m, StartAngle)
            || Time.time < m.StunTill || ((EnemyGuard.HoldsBack(m) || Plays(m)) && !Duel.HasChance(m)) || Duel.AtHerGuard(m) || Duel.InHerRow(m)) return now;
        m.Now = now;
        if (Plays(m)) // (else Guesses begins them)
        {
            StrikesBack(m, "she has swung past him");
            return now;
        }
        if (Pretends(m))
        {
            m.Row = m.Left = 1;
            m.Move = NpcMoves.Slash1;
            Enter(m, Act.Wind);
            Feigns(m);
            return now;
        }
        EnemyGuard.Strikes(m);
        float luck = UnityEngine.Random.value;
        m.Late = Duel.Begins(m, out m.Quick);
        m.Row = m.Left = luck < 0.25f ? 1 : luck < 0.75f || m.Late > 0f ? 2 : 3;
        m.Move = NpcMoves.Slash1;
        m.Back = false;
        Enter(m, Act.Wind);
        return now;
    }

    /// <summary>A slash (or the slam) begins: whom he fights may have a guard of his own.</summary>
    private static void CutStarts(Man m)
    {
        m.CutAt = Time.time;
        if (Plays(m) && m.Move != NpcMoves.Slam) m.Real = true; // (also one from before she had her gun ready; in his leap and its blow he stays open)
        m.Struck = m.Parried = m.Dodged = false;
        m.Others.Clear();
        if (Whom(m.Ec.currentTarget) is { } hs) EnemyGuard.BlockedBy(hs, m.Ec.Pointer, m.CutAt, m.Ec.transform.position, false, out _);
    }

    /// <summary>He goes the last bit up to her with his slash, on the ground the game lets him walk on.</summary>
    private static void StepIn(Man m, float dt)
    {
        float left = Distance(m) - Reach;
        var agent = m.Ec.agent;
        if (left <= 0f || left > 2f || !Util.Alive(agent) || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        var to = m.Ec.currentTarget.position - m.Ec.transform.position;
        to.y = 0f;
        agent.Move(to.normalized * Math.Min(left, StepSpeed * dt));
    }

    /// <summary>How far the sword is turned over on the way (degrees): that takes its time.</summary>
    private static float Over(Man m, in Shape to) => Math.Abs(to.Roll - m.From.Roll);

    private static float Speed(Man m) => Speed(m, m.Move);
    private static float Speed(Man m, int move) => Math.Clamp(m.Who.Speed[move], 0.25f, 3f);

    private static void Enter(Man m, Act act)
    {
        m.Act = act;
        m.From = m.Now;
        m.T = 0f;
        m.Fakes = false; // (Feigns says so afterwards)
        if (act != Act.Cut) m.Real = false; // (and Means)
    }

    /// <summary>How far down he strikes: from his shoulder to the middle of her (she may crouch).</summary>
    private static void AimAt(Man m)
    {
        var target = m.Ec.currentTarget;
        if (!Util.Alive(target) || m.Bones is null || !Util.Alive(m.Bones.RUpper)) return;
        var from = m.Bones.RUpper.position;
        var at = target.position;
        if (Her(out var low, out var high, out _) && (target.Pointer == Refs.Movement.transform.Pointer || (at - (low + high) * 0.5f).magnitude < 1.2f))
            at = Vector3.Lerp(low, high, 0.65f);
        else if (Whom(target) is { } hs && Util.Alive(hs.enemyC)) at = hs.enemyC.transform.position + Vector3.up * 0.25f; // (that's at his hips)
        else at.y = Mathf.Clamp(at.y, m.Ec.transform.position.y - 0.3f, m.Ec.transform.position.y + 0.5f);
        var to = at - from;
        float down = -to.y;
        to.y = 0f;
        float far = to.magnitude;
        if (m.Move == NpcMoves.Stab) far = Math.Min(far, StabStop); // (as it will be when it gets there)
        m.Aim = Mathf.Clamp(Mathf.Atan2(down, Math.Max(0.8f, far)) * Mathf.Rad2Deg, -25f, 45f);
    }

    private static Shape Strike(Man m, NpcMoves.Pose[] keys, float t)
    {
        float e = t < 0.5f ? 4f * t * t * t : 1f - 4f * (1f - t) * (1f - t) * (1f - t); // ease in and out
        if (e < CutIn) return Blend(m.From, ShapeOf(m.Who, keys, 1, m.Aim), e / CutIn);
        if (e < CutMid) return Blend(ShapeOf(m.Who, keys, 1, m.Aim), ShapeOf(m.Who, keys, 2, m.Aim), (e - CutIn) / (CutMid - CutIn));
        return Blend(ShapeOf(m.Who, keys, 2, m.Aim), ShapeOf(m.Who, keys, 3, m.Aim * 0.5f), (e - CutMid) / (1f - CutMid));
    }

    private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);

    // ------------------------------------------------------------------ the blade

    /// <summary>Her body as an upright capsule: the middle of its two ends, and its radius.</summary>
    private static bool Her(out Vector3 low, out Vector3 high, out float radius)
    {
        low = high = default;
        radius = 0f;
        var cc = Refs.Movement.GetComponent<CharacterController>();
        if (!Util.Alive(cc)) return false;
        radius = Math.Min(cc.radius, 0.28f); // (her body, narrower than the room she takes up)
        var mid = Refs.Movement.transform.position + cc.center;
        float half = Math.Max(0f, cc.height * 0.5f - radius);
        low = mid - Vector3.up * half;
        high = mid + Vector3.up * half;
        return true;
    }

    /// <summary>The cut's blade from where it was last frame to where it is now: it hurts her once, by the game's own rules.</summary>
    private static void Follow(Man m)
    {
        var a = m.Root.TransformPoint(m.Who.Pommel + m.Who.Along * (m.Who.Hilt + 0.1f));
        var b = m.Root.TransformPoint(m.Who.Pommel + m.Who.Along * m.Who.Length);
        Vector3 a0 = m.BladeA, b0 = m.BladeB;
        bool had = m.HasBlade;
        m.BladeA = a;
        m.BladeB = b;
        m.HasBlade = true;
        if (m.Act == Act.Cut) Trail.Emit(m.Ec.Pointer, a, b);
        if (m.Act != Act.Cut || !had || m.W < 1f) return;
        if (!m.Struck && Her(out var low, out var high, out float radius) && Meets(a0, b0, a, b, low, high, radius, out var at)) Hurt(m, at);
        // Anybody else in its way who isn't on his side. (18: the layer of their capsules.)
        foreach (var col in Physics.OverlapSphere(m.Ec.transform.position, 3.5f, 1 << 18, QueryTriggerInteraction.Ignore))
        {
            if (!Util.Alive(col)) continue;
            var hs = col.GetComponentInParent<HealthScript>();
            if (!Util.Alive(hs) || hs.isPlayer || hs.dead || hs.Pointer == m.Hp.Pointer || m.Others.Contains(hs.Pointer) || Friends(m, hs)) continue;
            var body = col.bounds;
            radius = Math.Min(0.28f, Math.Min(body.extents.x, body.extents.z));
            var half = Vector3.up * Math.Max(0f, body.extents.y - radius);
            if (Meets(a0, b0, a, b, body.center - half, body.center + half, radius, out at)) HurtOther(m, hs, at);
        }
    }

    /// <summary>The blade on its way from a0-b0 to a-b touches the upright body.</summary>
    private static bool Meets(Vector3 a0, Vector3 b0, Vector3 a, Vector3 b, Vector3 low, Vector3 high, float radius, out Vector3 at)
    {
        at = default;
        int steps = Math.Clamp((int)Math.Ceiling((b - b0).magnitude / 0.12f), 1, 16);
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            if (Gap(Vector3.Lerp(a0, a, t), Vector3.Lerp(b0, b, t), low, high, out at) <= radius + 0.04f) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ anybody else

    internal const int BodyLayer = 13; // the layer of their hit boxes

    /// <summary>Whose body that is a part of; null: nobody's.</summary>
    internal static HealthScript Whose(Collider col)
    {
        var part = col.GetComponent<HitBox>();
        var hs = Util.Alive(part) && Util.Alive(part.HPScript) ? part.HPScript : col.GetComponentInParent<HealthScript>();
        return Util.Alive(hs) ? hs : null;
    }

    /// <summary>The NPC whom somebody aims at with this target; null: it's her, or nobody.</summary>
    internal static HealthScript Whom(Transform target)
    {
        if (!Util.Alive(target)) return null;
        var hs = target.GetComponentInParent<HealthScript>();
        if (!Util.Alive(hs))
        {
            var part = target.GetComponent<HitBox>();
            hs = Util.Alive(part) ? part.HPScript : null;
        }
        return Util.Alive(hs) && !hs.isPlayer ? hs : null;
    }

    /// <summary>He's on his side (the game's own test: the same faction), and not the one he is fighting.</summary>
    private static bool Friends(Man m, HealthScript hs)
    {
        var other = hs.enemyC;
        if (!Util.Alive(other)) return false;
        string his = m.Ec.Faction ?? "", theirs = other.Faction ?? "";
        bool same = his.Length > 0 || theirs.Length > 0 ? his == theirs : m.Ec.FactionNo == other.FactionNo;
        return same && Whom(m.Ec.currentTarget)?.Pointer != hs.Pointer;
    }

    /// <summary>
    /// This slash meets somebody else: the same damage once. (The game's touch of his blade hurts them too, many times over, but it
    /// doesn't count while the sword is moved from here: Deals.)
    /// </summary>
    private static void HurtOther(Man m, HealthScript hs, Vector3 at)
    {
        m.Others.Add(hs.Pointer);
        var guard = EnemyGuard.BlockedBy(hs, m.Ec.Pointer, m.CutAt, m.Ec.transform.position, true, out _);
        if (guard == Guarded.Perfect && m.Move == NpcMoves.Slam) guard = Guarded.Normal; // (Unparriable)
        if (guard != Guarded.No)
        {
            m.KickAt = Time.time;
            m.KickOut = false;
        }
        int before = hs.HP, damage = guard switch
        {
            Guarded.Perfect => 0, Guarded.Normal => Math.Max(1, (int)Math.Round(Damage(m) * Plugin.BladeBlockLets.Value)), _ => Damage(m),
        };
        if (damage > 0)
        {
            HitBox part = null;
            float least = float.MaxValue;
            foreach (var col in Physics.OverlapSphere(at, 1f, 1 << BodyLayer, QueryTriggerInteraction.Collide))
            {
                if (!Util.Alive(col)) continue;
                var hit = col.GetComponent<HitBox>();
                if (!Util.Alive(hit) || !Util.Alive(hit.HPScript) || hit.HPScript.Pointer != hs.Pointer) continue;
                float off = (col.bounds.center - at).sqrMagnitude;
                if (off >= least) continue;
                least = off;
                part = hit;
            }
            Through(part, hs, damage, Util.Alive(m.Sword.owner) ? m.Sword.owner : m.Ec.transform, at, guard == Guarded.Normal);
        }
        if (guard == Guarded.No && Util.Alive(m.Area) && Util.Alive(m.Area.source)) Sound(m, m.Area.source.clip);
        if (_otherHits++ < 30)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name}: {BlowName(m)} meets '{hs.gameObject.name}', " +
                             $"{(guard == Guarded.Perfect ? "blocked" : $"{damage} damage{(guard == Guarded.Normal ? " through a guard" : "")}")}; health {before} -> {hs.HP}.");
    }

    private static int _otherHits;

    /// <summary>Damage to an NPC; <paramref name="guarded"/>: what is left of it behind a guard draws no blood.</summary>
    internal static void Through(HitBox part, HealthScript hs, int damage, Transform by, Vector3 at, bool guarded)
    {
        Patches.OnGuard = guarded;
        try { MeleeDamage.Deal(part, hs, damage, by, at); }
        finally { Patches.OnGuard = false; }
    }

    /// <summary>The smallest distance between two straight lines from end to end, and where the first one is nearest.</summary>
    internal static float Gap(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out Vector3 at)
    {
        Vector3 u = b - a, v = d - c, w = a - c;
        float uu = Vector3.Dot(u, u), vv = Vector3.Dot(v, v), uv = Vector3.Dot(u, v), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w);
        float det = uu * vv - uv * uv;
        float s = det > 1e-8f ? Mathf.Clamp01((uv * vw - vv * uw) / det) : 0f;
        float t = vv > 1e-8f ? Mathf.Clamp01((uv * s + vw) / vv) : 0f;
        if (uu > 1e-8f) s = Mathf.Clamp01((uv * t - uw) / uu);
        at = a + u * s;
        return (w + u * s - v * t).magnitude;
    }

    private static int Damage(Man m) => m.Move == NpcMoves.Slam ? m.Who.SlamDamage : m.Move == NpcMoves.Stab ? m.Who.StabDamage : m.Who.Damage;

    /// <summary>For the log.</summary>
    private static string BlowName(Man m) => m.Move == NpcMoves.Slam ? "the slam" : m.Move == NpcMoves.Stab ? "the stab" : $"slash {m.Move + 1}";

    private static Man _dealing; // whose blow is being dealt right now

    /// <summary>The blow being dealt right now is his leap: a perfect block is only a usual one against it (the user's wish, 2026-12-30).</summary>
    public static bool Unparriable => _dealing is { Move: NpcMoves.Slam };

    /// <summary>
    /// The blow of this slash. Not by the game's touch of a blade (damagearea.OnTriggerStay): that is made for a swing that
    /// touches many of her parts many times. It takes the damage off the part it touches and then once more off her health,
    /// for some parts only the one or the other, and draws blood on some only; its sound isn't begun again while the last hit's
    /// still plays. So one slash could kill and the next look as if nothing had happened. Here each one is the same: the
    /// fighter's damage once, to her torso as with a blow she blocks (BladeBlock), with blood and the sound of a hit.
    /// </summary>
    private static void Hurt(Man m, Vector3 at)
    {
        m.Struck = true;
        if (!Util.Alive(m.Area)) return;
        if (DodgeLink.Misses()) // (all of this blow: she needn't still be dodging when the rest of the cut comes by)
        {
            m.Dodged = true;
            if (_hits++ < 30)
                Plugin.L.LogInfo($"{m.Ec.gameObject.name}: {BlowName(m)} misses her, {Distance(m):F1} m away: she dodges it.");
            return;
        }
        Collider box = null;
        HitBox part = null;
        float least = float.MaxValue;
        foreach (var col in Physics.OverlapSphere(Refs.Movement.transform.position, 1.6f, 1 << 8, QueryTriggerInteraction.Collide))
        {
            if (!Util.Alive(col)) continue;
            var hit = col.GetComponent<HitBox>();
            if (!Util.Alive(hit) || !hit.playerHitbox) continue; // (her body's own capsule, or a part of her that only looks like one)
            float off = (col.bounds.center - at).sqrMagnitude + (hit.playerScriptHitboxRef == BladeBlock.Torso ? 0f : 100f);
            if (off >= least) continue;
            least = off;
            box = col;
            part = hit;
        }
        if (box is null)
        {
            if (_hits++ < 30) Plugin.L.LogInfo($"{m.Ec.gameObject.name}: {BlowName(m)} meets her, but none of her hit boxes was found.");
            return;
        }
        int before = Refs.Health.HP;
        bool through;
        _dealing = m;
        try
        {
            through = BladeBlock.MayHurt(m.Area, box); // (no: her guard has it)
            if (through) part.dodmg(Damage(m), m.Area.transform, false, false, at, false, true);
        }
        finally { _dealing = null; }
        if (through && Util.Alive(m.Area.source)) Sound(m, m.Area.source.clip);
        if (_hits++ < 30)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name}: {BlowName(m)} meets her at {m.T * 100f:F0} % of the cut, {Distance(m):F1} m away, aimed {m.Aim:F0} deg down" +
                             $"{(m.Parried ? ", parried" : through ? $", {Damage(m)} damage" : ", blocked")}; her health {before} -> {Refs.Health.HP}" +
                             $"{(Stunned.Since < 3f ? $", {Stunned.Since:F2} s after her blow bounced off" : "")}.");
    }

    /// <summary>
    /// The game's touch of a blade that is moved from here doesn't count (false), only the blows dealt from here:
    /// <paramref name="began"/> is then when that slash began, <paramref name="damage"/> what it does. Null: not one of these
    /// blades.
    /// </summary>
    public static bool? Deals(damagearea area, out float began, out int damage)
    {
        began = 0f;
        damage = area.damage;
        foreach (var m in Men.Values)
        {
            if (!m.On || !Util.Alive(m.Area) || m.Area.Pointer != area.Pointer) continue;
            began = m.CutAt;
            damage = Damage(m);
            return ReferenceEquals(_dealing, m);
        }
        return null;
    }

    /// <summary>She has met this slash with a perfect parry: a jolt goes through his sword, and he fights on.</summary>
    public static void Parried()
    {
        if (_dealing is null) return;
        _dealing.Parried = true;
        Duel.Parried(_dealing);
        _dealing.KickAt = Time.time;
        _dealing.KickOut = false;
    }

    private static void Sound(Man m, AudioClip clip)
    {
        var audio = m.Sword.audioSource;
        if (Util.Alive(audio) && Util.Alive(clip)) audio.PlayOneShot(clip); // (the game changes the source's own clip at each "reload")
    }

    // ------------------------------------------------------------------ the sword's own animation

    private static void Take(Man m)
    {
        m.On = true;
        m.W = 0f;
        m.Real = false;
        m.Act = Act.Stance;
        m.T = 1f;
        m.Wait = UnityEngine.Random.Range(0f, 0.35f);
        m.Left = 0;
        m.HasBlade = false;
        m.Arm = default;
        if (m.Bones is not null) m.Bones.RRoll = m.Bones.LRoll = m.Bones.GameRoll = m.Bones.Gaze = float.NaN;
        m.Now = m.From = ShapeOf(m.Who, m.Who.Moves[NpcMoves.Stance], 0, 0f);
        Hush(m);
        if (_logs++ < 12)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} fights with her slashes now ({m.Ec.status}, {Distance(m):F1} m away; " +
                             $"sounds: {SwingSounds.Count} of hers, {m.Hushed.Count} of the game's off ({(m.Whoosh is null ? "none" : m.Whoosh.name)}); {Measures(m)}).");
    }

    /// <summary>
    /// The game's own sounds of his swing off: the sword is a gun, its shot and its reload whoosh, and so do events in its swing
    /// animation (weaponforceanim.magremoved, bolt), which can begin before it's held back.
    /// </summary>
    private static void Hush(Man m)
    {
        if (m.Hushed.Count > 0) return;
        var gun = m.Sword;
        var hand = gun.GetComponent<weaponforceanim>();
        void Off(AudioClip clip, Action<AudioClip> set)
        {
            if (!Util.Alive(clip)) return;
            m.Hushed.Add((set, clip));
            set(null);
        }
        Off(gun.ShotSound, c => gun.ShotSound = c);
        Off(gun.ReloadSound, c => gun.ReloadSound = c);
        if (Util.Alive(hand))
        {
            Off(hand.magout, c => hand.magout = c);
            Off(hand.magin, c => hand.magin = c);
            Off(hand.boltback, c => hand.boltback = c);
            Off(hand.cloth, c => hand.cloth = c);
        }
        m.Whoosh = m.Hushed.Count > 0 ? m.Hushed[0].Clip : null;
    }

    /// <summary>Back to the game: its animation has the sword again.</summary>
    private static void Release(Man m)
    {
        m.Root.localPosition = m.AnimPos;
        m.Root.localRotation = m.AnimRot;
        m.Shown = false;
        // Its own clock for this swing has gone on meanwhile: with little of it left, he waits for the next instead of
        // beginning a swing that breaks off.
        if (m.Sword.reloading && m.Sword.reloadTimer > NextSwing) m.Anim.SetBool("Reload", true);
        Drop(m);
    }

    private static void Drop(Man m)
    {
        EndLeap(m);
        m.On = m.Shown = false;
        m.W = 0f;
        m.Real = m.Fakes = false;
        m.Act = Act.Stance;
        m.Until = m.ThrowAt = -10f;
        m.Arm = default;
        Stops(m);
        m.Bones?.Changed.Clear();
        if (Util.Alive(m.Sword))
            foreach (var (set, clip) in m.Hushed) set(clip);
        m.Hushed.Clear();
    }

    /// <summary>
    /// Where the sword's own animation has it: what is there now, unless that was put there from here (the animation and his
    /// IK pass run in no fixed order, so it's looked at before each time the sword is placed).
    /// </summary>
    private static void Sample(Man m)
    {
        var pos = m.Root.localPosition;
        var rot = m.Root.localRotation;
        if (m.Shown && pos.x == m.ShownPos.x && pos.y == m.ShownPos.y && pos.z == m.ShownPos.z
            && rot.x == m.ShownRot.x && rot.y == m.ShownRot.y && rot.z == m.ShownRot.z && rot.w == m.ShownRot.w) return;
        m.AnimPos = pos;
        m.AnimRot = rot;
    }

    /// <summary>Before the game's IK pass, which lays his hands on the hilt: the sword as its animation has it, so that pass is the game's own.</summary>
    public static void BeforeIK(IKControl ik)
    {
        foreach (var m in Men.Values)
        {
            if (!m.On || !Util.Alive(m.Ik) || m.Ik.Pointer != ik.Pointer) continue;
            if (!Holds(m)) return;
            Sample(m);
            m.Root.localPosition = m.AnimPos;
            m.Root.localRotation = m.AnimRot;
            m.Shown = false;
            return;
        }
    }

    /// <summary>Before saving and loading: him and the sword as the game has them.</summary>
    public static void Reset()
    {
        foreach (var m in Men.Values)
        {
            if (!m.On && m.Shot is not { Worn: true }) continue;
            try
            {
                if (m.On && Holds(m))
                {
                    Restore(m);
                    Release(m);
                }
                else if (m.On) Drop(m);
                PutBack(m);
            }
            catch (Exception e) { Util.Warn("npc-reset", e); }
        }
    }
}
