using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Iskander's shotgun (1.5.11, the user's wish, 2026-12-29). In the game's files the Communist Party Shotgun is a part of every
/// Iskander's sword, but its animation keeps it switched off, and only the one of the story (level 6) ever fires it: under 60 %
/// health, from beyond 13 m, out of the sword. Here every Iskander wears it at his left hip and shoots it by hand: the left one lets
/// go of the hilt, draws it, takes aim, fires one barrel or both and puts it back, and takes hold of the hilt again; the sword
/// stays in the right one. The game's own way of shooting it is held back meanwhile.
///
/// It's the game's own gun that fires (its pellets, sound and flash), hung on his thigh or put into his hand here and back
/// where it was before saving, when he dies and when the mod is off. When he dies he leaves one behind, as the one of the story.
///
/// He's open while he does it: no guard, no slash, and he only walks (NpcWalk). So he only does it when she can't shoot him for it (no
/// loaded gun in her hands, or she isn't looking; but for the guessing game, NpcGuess) and her guard is down, from a few metres away on. He follows her with it a little late: running aside or a
/// roll gets her out of most of it, and her blade stops pellets like any bullets. If she gets close to him, he puts it away.
/// When he fires is a question of what she does (NpcAim). Afterwards it always goes back to his hip, with what is left in it; two
/// shells are in it, and when it's empty he reloads it as soon as she's out of his sight for a while (NpcReload).
/// </summary>
internal static partial class NpcMelee
{
    private const float ShotFrom = 3f, ShotMost = 16f;     // metres to the one he fights, when he reaches for it (the user, 2026-12-31: nearer his slash comes first; before from 5 m, and nearer than 3 m
                                                           // he put it away again: she only had to come near. Now he goes through with it however near she is)
    private const float ShotShown = 5f;                    // ... as a feint, and in the guessing game (NpcGuess): not so near
    private const float ShotRoom = 0.7f;                   // the shot begins at least so far before her
    private const float ShotClose = 3f;                    // a feint he breaks off nearer than that; and with nothing more to fire he hurries then
    private const float ShotAngle = 50f;                   // degrees off his front
    // Seconds: the hand to the gun, the gun out and up, aiming before the first and before the second barrel, the gun still up
    // after the last one, back to his hip, the hand back on the hilt.
    private const float ReachTime = 0.3f, DrawTime = 0.36f, AimFirst = 0.35f, AimAgain = 0.6f, ShotStay = 0.2f, BackHome = 0.42f, HiltTime = 0.32f;
    private const float Hurries = 1.7f;                    // so much faster when he breaks it off
    private const float AimLag = 0.1f, AimLagLast = 0.04f; // seconds until his aim has caught up when the one he fights runs another way; and once he pulls the trigger
    private const float PaceSeen = 18f, PaceMost = 15f, Jumped = 2f; // how fast he sees such a change (1/s); m/s; metres in one frame: that was no running
    private const float LostMost = 1f;                     // seconds that he waits with it for her to come out from behind something
    private const float ShotFirst = 2.5f, ShotFirstMost = 6f, ShotAgain = 9f, ShotAgainMost = 14f; // from the beginning of the fight, and from one to the next
    private const float AfterThrow = 5f;                   // after a grenade of his: then he leaps
    private const float BothBarrels = 0.6f;                // so often he fires both
    private const float KickUp = 0.05f, KickDown = 0.38f;  // seconds

    // The gun in its own frame: its grip (where the wrist is), how a left hand is turned on it (the game's right one, mirrored),
    // and a point of its bore.
    private static readonly Vector3 Grip = new(-0.038f, 0.227f, -0.423f), Bore = new(0.001f, 0.291f, 0f);
    private static readonly Quaternion OnGrip = new(-0.851f, 0.033f, 0.033f, -0.523f);

    internal sealed class Shotgun
    {
        public iskandershotgun Script;
        public Shoot Gun;
        public Transform Root, Home;             // on the sword
        public Vector3 HomePos, HomeScale;
        public Quaternion HomeRot;
        public readonly List<Collider> Hard = new(); // its colliders, off while he wears it (nobody picks it off him, nothing hits it)
        public bool Worn, InHand;

        public bool Fake;                        // he only pretends to draw it (NpcFeint)
        public float FakeOut, FakeHold, NextTempt = -10f; // ... and has it so far out then, aimed for so many seconds; he doesn't tempt her with it before then
        public bool Real;                        // he means it, before her loaded gun (NpcGuess)
        public bool Going, Hurry, Due;           // he's about to shoot; he breaks it off; the shot goes off in this frame, once he's posed
        public float Off, Out;                   // his hand: on the hilt 0 .. 1 at the gun; the gun: at his hip 0 .. 1 aimed
        public float Steady, Lost;               // seconds it has been aimed; that he hasn't seen her meanwhile
        public int Left, Fired;                  // barrels still to fire, and fired
        public float Pace, Legs;                 // so fast he goes meanwhile (m/s), and his legs in the animation's blend (NpcWalk)
        public int WalkTick = -10;               // the last Tick in which he did
        public int Loaded = 2;                   // shells in it
        public float KickAt = -10f, Next, FightAt = -10f;
        public Vector3 At;                       // where he aims
        public Vector3 MidAt, MidPace;           // the middle of the one he fights in the last frame, and how that moves (m/s)

        // What he makes of her with it aimed at her (NpcAim).
        public bool AtOnce;                      // he fires as soon as he has aimed
        public float HoldFor;                    // else he waits no longer than that (seconds)
        public float FireAt = -1f;               // he has made up his mind: then he pulls the trigger
        public string Why;                       // ... because of what (for the log)
        public Vector3 HerAt, HerPace;           // where she was last frame, and how she runs (m/s)
        public float GuardAt = -1f, GuardDown = -10f; // since when her guard is up toward him; when it came down
        public float DodgeAt = -1f, DodgeOver = -1f;  // since when she dodges; when that was over
        public bool Rolled;                      // ... and it was more than a side step
        public float ArmedAt = -1f;              // since when she has a loaded gun out and looks at him
        public float BackAt = -10f;              // when she came out from behind something
        public float NextWay;                    // then he looks again whether she runs for cover

        public int Key = -1;                     // the Melee Editor shows this pose (-1: it doesn't)
        public float Kick = -1f;                 // ... and that much of the recoil

        // The reload (NpcReload).
        public Breech Breech;                    // its barrels and shells (null: he never reloads)
        public weaponforceanim Anim;             // its sounds
        public float Load = -1f, LoadAt, NextLoad; // seconds into it (-1: not), when it began; not before then
        public bool Tucked, Fell;                // the gun is under his arm; the empties are out
        public float Fade = 1f;                  // broken off: 0 .. 1 from there to the rest of the way
        public Vector3 FromAt, FromPole, FromBody, FromElbows, LastAt, LastPole, LastBody, LastElbows, InAt;
        public Quaternion FromTurn, LastTurn, InTurn;
        public float FromOpen;
        public bool Broken;                      // he had to break it off
        public float LedTill = -10f;             // until then somebody else (Enhanced Combat AI) says when he reloads it
        public bool Here;                        // ... and says: now, he's in cover
        public bool AtHer;                       // the last one he had for a target was her
        public float HadAt = -100f;              // ... until then

        // He waits with it for her behind his cover (NpcWait).
        public float WaitTill = -10f;            // until then somebody else (Enhanced Combat AI) says where she'll come out
        public Vector3 WaitAt;                   // ... there
        public bool Keeps;                       // the reload ends with it aimed, not at his hip
        public bool Lurks, Covered;              // he waits with it; something is between his gun and her
        public float LurkAt;                     // since when

        public float LookedAt = -10f, HidAt = -1f, OutAt = -1f; // when he last looked whether something is between them; since when it is; since when not
    }

    private const int ShotLogs = 90;
    private static int _shotLogs;

    /// <summary>He's busy with it: from letting go of the hilt until his hand is back there.</summary>
    private static bool Shooting(Man m) => m.Shot is { Worn: true } s && (s.Going || s.Off > 0f);
    /// <summary>... and not just putting it away as fast as he can, nor pretending to draw it (then his guard may come up).</summary>
    private static bool HasGun(Man m) => Shooting(m) && !m.Shot.Hurry && !FakesShot(m);

    // ------------------------------------------------------------------ where it is

    /// <summary>In Update: he wears it (or, with the mod off, the sword has it back).</summary>
    private static void WearShotgun(Man m)
    {
        if (m.Shot is null)
        {
            if (m.NoShot) return;
            m.NoShot = true;
            var script = m.Sword.GetComponent<iskandershotgun>();
            if (!Util.Alive(script) || !Util.Alive(script.iskshot)) return;
            if (!script.started) script.onStart(); // (it notes where the gun belongs)
            var t = script.iskshot.transform;
            m.Shot = new Shotgun
            {
                Script = script, Gun = script.iskshot, Root = t, Home = t.parent, HomePos = t.localPosition, HomeRot = t.localRotation, HomeScale = t.localScale,
                Breech = BreechOf(t), Anim = t.GetComponent<weaponforceanim>(),
            };
        }
        var s = m.Shot;
        if (!Plugin.Enabled.Value)
        {
            PutBack(m);
            return;
        }
        m.Anim.SetBool("SHOTGUN", false); // (his script asks for the game's own way all the time)
        if (s.Worn || !Util.Alive(s.Root) || !Skeleton(m) || m.Bones.LThigh is null) return;
        foreach (var col in s.Root.GetComponentsInChildren<Collider>(true))
        {
            if (!Util.Alive(col) || !col.enabled) continue;
            col.enabled = false;
            s.Hard.Add(col);
        }
        s.Worn = true;
        Hang(m, s);
        Leaves(m);
        if (_shotLogs++ < 40) Plugin.L.LogInfo($"{m.Ec.gameObject.name} wears his shotgun at his hip ({s.Gun.gameObject.name}, {(s.Gun.started ? "ready" : "not ready yet")}{(s.Breech is null ? ", its barrels or shells weren't found, so he never reloads it" : "")}).");
    }

    /// <summary>At his hip: it goes with his thigh.</summary>
    private static void Hang(Man m, Shotgun s)
    {
        s.InHand = s.Tucked = false;
        var b = m.Bones;
        if (b is null || !Util.Alive(b.LThigh) || !Util.Alive(s.Root)) return;
        var p = m.Who.Moves[NpcMoves.Shotgun][0];
        float size = m.Root.lossyScale.x, bone = b.LThigh.lossyScale.x;
        var ahead = Quaternion.Inverse(m.Who.LeftThigh); // (the way he faces, as his thigh has it when he stands)
        var turn = ahead * GunTurn(p);
        s.Root.SetParent(b.LThigh, false);
        s.Root.localScale = Vector3.one * (size / bone);
        s.Root.localRotation = turn;
        s.Root.localPosition = (ahead * p.Hand * (ArmLength(b) / PoseArm) - turn * Grip * size) / bone;
    }

    /// <summary>In his left hand: it goes with that.</summary>
    private static void TakeInHand(Man m, Shotgun s)
    {
        s.InHand = true;
        s.Tucked = false;
        var hand = m.Bones.LHand;
        float size = m.Root.lossyScale.x / hand.lossyScale.x;
        var turn = Quaternion.Inverse(OnGrip);
        s.Root.SetParent(hand, false);
        s.Root.localScale = Vector3.one * size;
        s.Root.localRotation = turn;
        s.Root.localPosition = turn * Grip * -size;
    }

    /// <summary>Before his body is posed: the gun changes over while his hand is just at it.</summary>
    private static void ChangeOver(Man m)
    {
        if (m.Shot is not { Worn: true } s || !Util.Alive(s.Root) || !Skeleton(m)) return;
        if (UnderArm(s))
        {
            if (s.Tucked) return;
            s.InHand = false;
            s.Tucked = true;
            var chest = m.Bones.Back[^1];
            s.Root.SetParent(chest, false); // (PoseBreech puts it in its place, once he's posed)
            s.Root.localScale = Vector3.one * (m.Root.lossyScale.x / chest.lossyScale.x);
            return;
        }
        bool hand = s.Out > 0f || s.Load > 0f;
        if (hand && !s.InHand) TakeInHand(m, s);
        else if (!hand && (s.InHand || s.Tucked || s.Key == 0)) Hang(m, s); // (the editor moves where it hangs)
    }

    /// <summary>Back on the sword, as the game has it.</summary>
    private static void PutBack(Man m)
    {
        if (m.Shot is not { } s) return;
        Stops(m);
        if (!s.Worn) return;
        s.Worn = false;
        foreach (var col in s.Hard)
            if (Util.Alive(col)) col.enabled = true;
        s.Hard.Clear();
        if (!Util.Alive(s.Root) || !Util.Alive(s.Home)) return;
        s.Root.SetParent(s.Home, false);
        s.Root.localPosition = s.HomePos;
        s.Root.localRotation = s.HomeRot;
        s.Root.localScale = s.HomeScale;
    }

    /// <summary>He's done with it at once (he's down, or the game is saved): at his hip.</summary>
    private static void Stops(Man m)
    {
        if (m.Shot is not { } s) return;
        s.Going = s.Due = s.Hurry = s.Lurks = s.Keeps = false;
        s.Off = s.Out = 0f;
        s.KickAt = -10f;
        s.Key = -1;
        bool held = s.InHand || s.Tucked;
        ShutBreech(s);
        if (held) Hang(m, s);
    }

    private static GameObject _item;

    /// <summary>
    /// He leaves one behind when he dies: his script has a place for the item, but only the one of the story has it filled in.
    /// </summary>
    private static void Leaves(Man m)
    {
        var script = m.Ec.GetComponent<wardencontroller>();
        if (!Util.Alive(script) || !script.swordsman || Util.Alive(script.shotgunplayer)) return;
        string name = m.Shot.Gun.gameObject.name;
        if (Util.Alive(script.pistol) && script.pistol.name.StartsWith(name, StringComparison.Ordinal)) return; // (he has one to leave)
        if (!Util.Alive(_item))
        {
            _item = null;
            foreach (var go in CustomItem.LoadedPrefabs())
                if (go.name == name && Util.Alive(go.GetComponent<Shoot>())) _item = go;
        }
        if (_item is not null) script.shotgunplayer = _item;
        else if (_shotLogs++ < 40) Plugin.L.LogInfo($"{m.Ec.gameObject.name}: the item '{name}' wasn't found, so he won't leave his shotgun behind.");
    }

    private const float NearlyThere = 0.001f;
    private static int _heldLogs;

    /// <summary>
    /// wardencontroller.FixedUpdate, before the game's own. The end of that script frees an Iskander who's stuck: whoever has a shotgun
    /// to leave behind (Leaves) and exactly 0 m left to go is put at his place times the script's teleportvalue, and sent after her. The
    /// story's Iskander has 1 there, so he stays where he is. The one of the Cheat Menu has 0: he was thrown to the middle of the map,
    /// every time a stun took his way from him (found 2026-12-31), and the script broke off
    /// with an error because he has no place to be sent to. So for him it never sees that he has nothing left to go.
    /// </summary>
    /// <returns>true: HoldEnds afterwards</returns>
    public static bool Holds(wardencontroller script)
    {
        if (!Util.Alive(script) || script.teleportvalue >= 0.5f) return false;
        var ec = script.ec;
        if (!Util.Alive(ec) || ec.distanceToDestination != 0f || !Util.Alive(script.shotgunplayer)) return false;
        ec.distanceToDestination = NearlyThere;
        if (script.angery && _heldLogs++ < 5) Plugin.L.LogInfo($"{ec.gameObject.name}: the game's script would have put him in the middle of the map now ({ec.status}); he stays where he is.");
        return true;
    }

    public static void HoldEnds(wardencontroller script)
    {
        var ec = Util.Alive(script) ? script.ec : null;
        if (Util.Alive(ec) && ec.distanceToDestination == NearlyThere) ec.distanceToDestination = 0f;
    }

    // ------------------------------------------------------------------ whom he has it for

    private const float HadFor = 10f;            // seconds that he remembers her by himself

    /// <summary>
    /// The one he fights, for his shotgun. The game takes his target from him in the very frame in which he doesn't see her any more
    /// (SuppressionTime: 0 for Iskander, 16 s for a soldier). So behind his cover he had nobody to reload it for and put it away again: he
    /// never got it loaded there (the user, 2026-12-30). Enhanced Combat AI knows where she is as long as it asks about it
    /// (Api.EnemyLoads); without it he remembers her for a while.
    /// </summary>
    private static Transform Quarry(Man m)
    {
        var target = m.Ec.currentTarget;
        if (m.Shot is not { } s) return target;
        if (Util.Alive(target))
        {
            s.AtHer = IsHer(target);
            s.HadAt = Time.time;
            return target;
        }
        return s.AtHer && (Time.time < s.LedTill || Time.time < s.HadAt + HadFor) ? Refs.Movement.transform : null;
    }

    private static bool ForHer(Man m) => Quarry(m) is { } target && Util.Alive(target) && IsHer(target);

    /// <summary>As InFight, but he may have lost sight of her. (The game sends him after her then: following.)</summary>
    private static bool StillFights(Man m) =>
        InFight(m) || (!Util.Alive(m.Ec.currentTarget) && Util.Alive(Quarry(m)) && m.Ec.status is EnemyController.AIStatus.attacking or EnemyController.AIStatus.following);

    /// <summary>Metres over the ground from him to that one.</summary>
    private static float FarFrom(Man m)
    {
        var target = Quarry(m);
        if (!Util.Alive(target)) return 100f;
        var to = target.position - m.Ec.transform.position;
        to.y = 0f;
        return to.magnitude;
    }

    // ------------------------------------------------------------------ when

    /// <summary>In Update, before the animation: begins it, and keeps him where he is meanwhile.</summary>
    private static void ShotTick(Man m)
    {
        if (m.Shot is not { Worn: true } s) return;
        Quarry(m); // (he keeps in mind whom he fights)
        if (Shooting(m))
        {
            if (s.Load >= 0f || (s.Lurks && s.Covered)) Halt(m);
            else Walks(m, s);
            m.FightAt = s.FightAt = Time.time;
            return;
        }
        if (m.Catches && !m.CatchShot) return; // (NpcCatch: his stab gets to her)
        bool load = Empty(s);
        if (m.Catches && load) return;
        if (!(load ? WantsLoad(m, s) : WantsShot(m, s))) return;
        Draws(m, s, load, !load && Pretends(m));
        if (m.Catches) s.Left = 1; // (right after her roll: one shot, she comes back for the next stab)
        m.Catches = false;
    }

    /// <summary>His hand goes to it: to shoot, to reload it, or as a feint.</summary>
    private static void Draws(Man m, Shotgun s, bool load, bool fake)
    {
        if (!m.On) Take(m);
        s.Fake = fake;
        s.Real = false;
        s.FakeHold = 0f;
        s.Going = true;
        s.Hurry = s.Due = s.Lurks = false;
        s.Off = s.Out = s.Steady = s.Lost = 0f;
        s.Fired = 0;
        s.Left = load ? 0 : Math.Min(s.Loaded, UnityEngine.Random.value < BothBarrels ? 2 : 1);
        s.At = s.MidAt = ShotTarget(m);
        s.MidPace = Vector3.zero;
        m.Left = 0;
        m.Back = m.Quick = false;
        PlansShot(m, s, false);
        if (fake)
        {
            s.FakeOut = UnityEngine.Random.Range(DrawsTo, DrawsToMost);
            s.Next = Math.Max(s.Next, Time.time + UnityEngine.Random.Range(ShotSoon, ShotSoonMost));
            BeginsFeint(m);
        }
        else EnemyGuard.Strikes(m);
        if (load)
        {
            Halt(m);
            BeginLoad(m, s);
            return;
        }
        var agent = m.Ec.agent;
        s.Pace = Util.Alive(agent) ? agent.velocity.magnitude : 0f;
        Walks(m, s);
        if (fake)
        {
            if (_feintLogs++ < FeintLogs)
                Plugin.L.LogInfo($"{m.Ec.gameObject.name} feints with his shotgun, {FarFrom(m):F1} m away{(Threatened(m) ? ", before her loaded gun" : "")}.");
        }
        else if (_shotLogs++ < ShotLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} draws his shotgun, {FarFrom(m):F1} m away, for {(s.Left == 1 ? "one shot" : "two shots")}" +
                             $"{(!ForHer(m) ? "" : s.AtOnce ? ", the first at once" : $"; waits up to {s.HoldFor:F1} s to see what she does")}.");
    }

    /// <summary>
    /// He's in a fight and has nothing else to do with his hands. (To reload it in his cover he waits neither for his grenade to go off nor
    /// for the pause after his slashes: she used to be there before he had even begun.)
    /// </summary>
    private static bool CanDraw(Man m, Shotgun s, bool load = false)
    {
        float now = Time.time;
        if (!Plugin.Enabled.Value || !StillFights(m)) return false;
        if (now - s.FightAt > 3f)
        {
            s.Next = Math.Max(s.Next, now + UnityEngine.Random.Range(ShotFirst, ShotFirstMost));
            s.NextLoad = Math.Max(s.NextLoad, now + LoadAgain);
        }
        s.FightAt = now;
        return !(m.Leap is not null || Throwing(m) || m.Arm.Off > 0f || (!load && now < m.ThrowAt + AfterThrow) || now < m.Until || now < m.StunTill
                 || (m.On && (m.Act != Act.Stance || (!load && m.Wait > 0f))) || (EditMove >= 0 && ReferenceEquals(m, EditMan)) || Shaken(m) || Recovers(m) || !s.Gun.started);
    }

    /// <summary>She's far enough away for his leap, and he's about to be ready for it.</summary>
    private static bool LeapsRather(Man m) =>
        Distance(m) > FromFor(m) && Distance(m) <= LeapMost && Time.time > Math.Max(Math.Max(m.NextLeap, m.NoLeapTill), m.NoRoomTill) - 0.5f;

    private static bool WantsShot(Man m, Shotgun s)
    {
        if (!InFight(m) || !CanDraw(m, s) || Time.time < s.Next) return false; // (he sees that one)
        float far = Distance(m);
        if (far < ShotFrom || far > ShotMost || !Ahead(m, ShotAngle)) return false;
        if (FightsHer(m))
        {
            if (Refs.Health.dead || EnemyGuard.HoldsBack(m) || (!Unseen(m) && EnemyGuard.Armed())) return false;
            if (GuardsAt(m) || LeapsRather(m)) return false;
        }
        if (FreeShot(m, ShotTarget(m))) return true;
        s.Next = Time.time + 0.25f;
        return false;
    }

    /// <summary>The middle of the one he fights.</summary>
    private static Vector3 ShotTarget(Man m)
    {
        var target = Quarry(m);
        if (ForHer(m) && Her(out var low, out var high, out _)) return Vector3.Lerp(low, high, 0.6f);
        if (Whom(target) is { } hs && Util.Alive(hs.enemyC)) return hs.enemyC.transform.position + Vector3.up * 0.25f;
        return target.position;
    }

    /// <summary>Nothing between his gun and there, and nobody on his side.</summary>
    private static bool FreeShot(Man m, Vector3 at)
    {
        var from = m.Ec.transform.position + Vector3.up * (0.45f * Size(m));
        if (Blocked(m, from, at)) return false;
        foreach (var col in Physics.OverlapSphere((from + at) * 0.5f, (at - from).magnitude * 0.5f + 0.5f, 1 << 18, QueryTriggerInteraction.Ignore))
        {
            if (!Util.Alive(col)) continue;
            var hs = col.GetComponentInParent<HealthScript>();
            if (!Util.Alive(hs) || hs.isPlayer || hs.dead || hs.Pointer == m.Hp.Pointer || !Friends(m, hs)) continue;
            var mid = col.bounds.center;
            if (Gap(from, at, mid - Vector3.up * 0.6f, mid + Vector3.up * 0.6f, out _) < 0.8f) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ every frame

    /// <summary>How far he is with it; the shot itself goes off once his body is posed (Fire).</summary>
    private static void MoveShot(Man m, float dt)
    {
        if (m.Shot is not { Worn: true } s) return;
        if (s.Key >= 0) // (the editor has just let go of him)
        {
            s.Key = -1;
            s.Going = s.Lurks = false;
            s.Hurry = true;
            CutLoad(s);
        }
        if (!Shooting(m) || dt <= 0f) return;
        var target = Quarry(m);
        bool her = ForHer(m);
        if (her) WatchHer(m, s, dt);
        bool waits = her && s.Going && (s.Lurks || (s.Load >= 0f && Asked(m, s)));
        s.Covered = waits && Blocked(m, m.Ec.transform.position + Vector3.up * (0.45f * Size(m)), ShotTarget(m));
        if (s.Going && BreaksOff(m, s, her) is { } off) PutAway(m, s, off, true);
        if (FakesShot(m))
        {
            if (EnemyGuard.SheLoads(m)) s.Fake = false; // (now he can: he goes through with it)
            else if (s.Off >= 1f && s.Out >= s.FakeOut && s.Steady >= s.FakeHold)
            {
                PutAway(m, s, "it was a feint", true);
                AfterFeint(m);
            }
        }
        float now = Time.time, speed = Speed(m, NpcMoves.Shotgun) * (s.Hurry ? Hurries : 1f);
        if (Util.Alive(target)) Follow(m, s, dt, waits);
        if (s.Load >= 0f && s.Off >= 1f)
        {
            MoveLoad(m, s, dt * (s.Hurry ? Hurries : 1f) * Speed(m, NpcMoves.Reload));
            return;
        }
        if (s.Going)
        {
            if (s.Off < 1f) s.Off = Math.Min(1f, s.Off + dt * speed / ReachTime);
            else if (s.Out < 1f) s.Out = Math.Min(1f, s.Out + dt * speed / DrawTime);
            else
            {
                s.Steady += dt;
                if (s.Fake) { } // (he only shows it)
                else if (s.Left <= 0) // back to his hip with it, empty or not (NpcReload); with a gun in her hands he needs his guard now
                {
                    // (always in a hurry, so his guard may come up: the user, 2026-12-31. Calmly he stood open to her for 1.1 s after every shot)
                    if (s.Steady >= ShotStay) (s.Going, s.Hurry) = (false, true);
                }
                else if (her)
                {
                    if (!s.Lurks || !StillWaits(m, s)) Judge(m, s, dt);
                }
                else if (s.Steady >= (s.Fired == 0 ? AimFirst : AimAgain) / speed)
                {
                    if (Aimed(m, s) && FreeShot(m, ShotTarget(m)))
                    {
                        s.Due = true;
                        s.Left--;
                        s.Steady = s.Lost = 0f;
                    }
                    else if ((s.Lost += dt) > LostMost) s.Going = false;
                }
            }
            if (s.Due) s.At = DeadOn(m); // (in this very frame: a shot is a ray and takes no time)
            return;
        }
        if (s.Out > 0f) s.Out = Math.Max(0f, s.Out - dt * speed / BackHome);
        else s.Off = Math.Max(0f, s.Off - dt * speed / HiltTime);
        if (s.Off > 0f) return;
        s.Hurry = false;
        if (!s.Fake) s.Next = now + UnityEngine.Random.Range(ShotAgain, ShotAgainMost) * (s.Fired > 0 ? 1f : 0.4f);
        s.Fake = s.Real = false;
        s.NextLoad = now + (s.Broken ? LoadRetry : LoadAgain);
        s.Broken = false;
        m.Wait = Math.Max(m.Wait, 0.15f);
    }

    /// <summary>
    /// His aim goes along with the one he fights, as fast and the same way, and doesn't trail behind; only when that one turns off it
    /// takes him a moment (AimLag). (The user's wish, 2026-12-30: he shot 0.9 m behind her whenever she ran.)
    /// </summary>
    private static void Follow(Man m, Shotgun s, float dt, bool waits)
    {
        var mid = ShotTarget(m);
        var step = mid - s.MidAt;
        s.MidAt = mid;
        s.MidPace = step.sqrMagnitude > Jumped * Jumped ? Vector3.zero
            : Vector3.Lerp(s.MidPace, Vector3.ClampMagnitude(step / dt, PaceMost), 1f - Mathf.Exp(-dt * PaceSeen));
        bool hidden = waits && s.Covered;
        if (!hidden) s.At += s.MidPace * dt;
        s.At = Vector3.Lerp(s.At, hidden ? s.WaitAt : mid, 1f - Mathf.Exp(-dt / (waits ? LurkLag : s.FireAt >= 0f ? AimLagLast : AimLag)));
    }

    /// <summary>
    /// The middle of the one he fights right now. Hers: of the hit boxes of her torso where the shot will find them (they're moved a
    /// little later than she is, and lie elsewhere than her capsule when she slides or leans).
    /// </summary>
    private static Vector3 DeadOn(Man m)
    {
        var mid = ShotTarget(m);
        if (!ForHer(m)) return mid;
        var sum = Vector3.zero;
        int n = 0;
        foreach (var col in Physics.OverlapSphere(Refs.Movement.transform.position, 1.6f, 1 << 8, QueryTriggerInteraction.Collide))
        {
            if (!Util.Alive(col)) continue;
            var hit = col.GetComponent<HitBox>();
            if (!Util.Alive(hit) || !hit.playerHitbox || hit.playerScriptHitboxRef != BladeBlock.Torso) continue;
            sum += col.bounds.center;
            n++;
        }
        return n > 0 ? sum / n : mid;
    }

    /// <summary>What makes him stop it whatever he's at with it (null: nothing).</summary>
    private static string BreaksOff(Man m, Shotgun s, bool her)
    {
        float now = Time.time;
        bool load = s.Load >= 0f;
        if (now < m.Until) return "he needs his guard";
        if (Shaken(m) || now < m.StunTill) return "he's hit";
        if (m.Leap is not null || !StillFights(m) || (her && Refs.Health.dead)) return "the fight is over";
        if (load && her && m.ShotAt > s.LoadAt && !AtTheReady(m, s)) return "he's shot at";
        if (FarFrom(m) < (!load && !s.Fake && s.Left > 0 ? 0f : AtTheReady(m, s) || (load && her && (s.Load >= PocketAt || Hidden(m, s) > 0f)) ? LurkClose : load ? LoadClose : ShotClose)) // (a wall between them, or the shells in his hand: he goes on)
            return "she's too close";
        if (!her) return null;
        if (load) return s.Load < PocketAt && Hidden(m, s) <= 0f && now - s.OutAt >= OutFor ? "she has come out" : null;
        if (s.Out < 1f && s.GuardAt >= 0f && now - s.GuardAt >= GuardFor) return "she keeps her guard up"; // (aimed already: Judge)
        return !s.Fake && !s.Real && s.Fired == 0 && s.Out < DrawnSoFar && s.ArmedAt >= 0f && now - s.ArmedAt >= SeesArmed ? "she has a gun out" : null;
    }

    /// <summary>Back to his hip with it. <paramref name="hurry"/>: as fast as he can, and his guard may come up already.</summary>
    private static void PutAway(Man m, Shotgun s, string why, bool hurry)
    {
        bool load = s.Load >= 0f;
        CutLoad(s);
        s.Broken = load && s.Loaded <= 0;
        s.Going = s.Lurks = false;
        s.Hurry = hurry;
        s.FireAt = -1f;
        if (_shotLogs++ < ShotLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} puts his shotgun away after {s.Fired} shots{(load ? $" ({(s.Loaded > 0 ? "" : "not ")}reloaded)" : "")}: {why} ({FarFrom(m):F1} m away).");
    }

    private static bool Aimed(Man m, Shotgun s)
    {
        Vector3 to = s.At - m.Ec.transform.position, ahead = m.Ec.transform.forward;
        to.y = ahead.y = 0f;
        return Vector3.Angle(to, ahead) < AimSide;
    }

    /// <summary>His feet and all of him after her while he aims.</summary>
    private static void FaceShot(Man m)
    {
        var to = m.Shot.At - m.Ec.transform.position;
        to.y = 0f;
        if (to.sqrMagnitude < 0.01f) return;
        var there = Quaternion.LookRotation(to);
        m.Ec.transform.rotation = Quaternion.RotateTowards(m.Ec.transform.rotation, there, 240f * Time.deltaTime);
        m.Ec.YRotation = there.eulerAngles.y;
    }

    /// <summary>
    /// A shot of the game's begins at the muzzle, and that's up to 1.4 m before him: with her nearer than that it would be in her or behind her,
    /// and the shot would miss (the game takes it back only out of a wall). Then it begins this far before her instead.
    /// </summary>
    private static bool ShortOf(Man m, Vector3 at, Vector3 muzzle, out Vector3 from)
    {
        from = muzzle;
        var to = at - m.Ec.transform.position;
        to.y = 0f;
        float far = to.magnitude;
        if (far < 0.01f) return false;
        to /= far;
        if (Vector3.Dot(at - muzzle, to) >= ShotRoom) return false;
        from = at - to * Mathf.Clamp(far - 0.45f, 0.45f, ShotRoom); // (not out of his own body either)
        return true;
    }

    /// <summary>
    /// The shot, by the game's own gun as the game fires it (iskandershotgun.shootshotgun). At her it's 9 pellets of 10, as
    /// from any 12 gauge (the game's own: 10 of 20, and from near by that would be the end of her twice over).
    /// </summary>
    private static void Fire(Man m, Shotgun s)
    {
        s.Due = false;
        s.Fired++;
        if (s.Breech is not null) s.Loaded--;
        s.KickAt = Time.time;
        var gun = s.Gun;
        bool her = ForHer(m);
        int damage = gun.DMG, pellets = gun.ShotNumber, before = Refs.Health.HP;
        gun.CurrentAmmoCount = 2;
        gun.ShotTimer = 0f;
        gun.Cycled = true;
        gun.reloading = gun.safe = false;
        if (!Util.Alive(gun.owner)) gun.owner = Util.Alive(m.Sword.owner) ? m.Sword.owner : m.Ec.transform;
        var layers = s.Script.ignorelayers; // (what it hits: the level and her)
        if (!her) layers.m_Mask |= 1 << BodyLayer;
        // (9 x 10 like every 12 gauge in Enhanced Combat AI 1.65.0: the user, 2026-12-31; before 70 for the whole shell)
        if (her) (gun.DMG, gun.ShotNumber) = (m.Who.PelletDamage, m.Who.Pellets);
        var muzzle = gun.muzzle;
        bool near = Util.Alive(muzzle);
        Vector3 at = near ? muzzle.localPosition : Vector3.zero, from = Vector3.zero;
        near = near && ShortOf(m, s.At, muzzle.position, out from);
        try
        {
            if (near) muzzle.position = from;
            gun.Fire(s.At, layers, 1);
            gun.releaseTrigger();
            gun.gunUpdate();
        }
        finally
        {
            (gun.DMG, gun.ShotNumber) = (damage, pellets);
            if (near) muzzle.localPosition = at;
        }
        if (_shotLogs++ < ShotLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} fires his shotgun{(her ? $": {s.Why}" : "")}; {FarFrom(m):F1} m away, aimed {(DeadOn(m) - s.At).magnitude:F1} m off, moving at {s.MidPace.magnitude:F1} m/s" +
                             $"{(her ? $"; her health {before} -> {Refs.Health.HP}{(DodgeLink.Dodging ? ", she's dodging" : Block.Blocking ? ", her guard is up" : "")}" : "")}, {(s.Breech is null ? "never empty" : $"{s.Loaded} left in it")}.");
    }

    // ------------------------------------------------------------------ his body

    /// <summary>The gun's turn in a pose: pointing there, and turned round its length; its top is up (pointing down, ahead).</summary>
    private static Quaternion GunTurn(in NpcMoves.Pose p) => Quaternion.AngleAxis(p.EdgeTwist, p.Blade) * Quaternion.FromToRotation(Vector3.forward, p.Blade);

    /// <summary>From a over b (halfway) to c.</summary>
    private static float Over(float a, float b, float c, float t)
    {
        float s = 1f - t, by = 2f * b - (a + c) * 0.5f;
        return a * s * s + by * 2f * s * t + c * t * t;
    }

    private static Vector3 Over(Vector3 a, Vector3 b, Vector3 c, float t) => new(Over(a.x, b.x, c.x, t), Over(a.y, b.y, c.y, t), Over(a.z, b.z, c.z, t));

    /// <summary>The recoil (0..1).</summary>
    private static float Recoil(Shotgun s)
    {
        if (s.Kick >= 0f && s.Key >= 0) return s.Kick;
        float since = Time.time - s.KickAt;
        return since < 0f || since > KickUp + KickDown ? 0f : since < KickUp ? since / KickUp : 1f - Ease((since - KickUp) / KickDown);
    }

    /// <summary>What it does with his body, on top of the pose he's in: his chest's turn and lean, and his elbows.</summary>
    private static void ShotBody(Man m, Shotgun s, ref Shape shape, out float elbow)
    {
        var keys = m.Who.Moves[NpcMoves.Shotgun];
        float off = Ease(s.Off), t = Ease(s.Out), kick = Recoil(s);
        float Now(Func<NpcMoves.Pose, float> of) => Mathf.Lerp(Over(of(keys[0]), of(keys[1]), of(keys[2]), t), of(keys[3]), kick);
        Vector3 body = new(Now(p => p.Twist), Now(p => p.Lean), 0f), elbows = new(Now(p => p.Elbows.x), Now(p => p.Elbows.y), 0f);
        if (s.Load >= 0f) LoadBody(m, s, ref body, ref elbows);
        shape.Twist += body.x * off;
        shape.Lean += body.y * off;
        shape.Elbows.x += elbows.x * off;
        elbow = elbows.y * off;
    }

    private static readonly Vector3 ReachBy = new(-0.06f, -0.3f, 0.26f); // (from his left shoulder) where his hand comes by between the hilt and the gun at his hip
    private static readonly Vector3 HipElbow = new(-0.8f, 0.1f, -0.7f), AimElbow = new(-0.6f, -0.8f, 0f); // where his left elbow goes
    private const float AimSide = 35f, AimHigh = 60f; // degrees that his arm goes to the side of the way he faces, and up or down

    /// <summary>Where his left hand holds the gun now, and how it's turned.</summary>
    private static void ShotHand(Man m, Shotgun s, Quaternion face, float k, out Vector3 at, out Quaternion turn, out Vector3 pole)
    {
        var b = m.Bones;
        var keys = m.Who.Moves[NpcMoves.Shotgun];
        float t = Ease(s.Out), kick = Recoil(s), size = m.Root.lossyScale.x;
        var shoulder = b.LUpper.position;
        // At his hip.
        var thigh = b.LThigh.rotation * Quaternion.Inverse(m.Who.LeftThigh);
        var hung = b.LThigh.position + thigh * keys[0].Hand * k;
        var hungTurn = thigh * GunTurn(keys[0]);
        // Aimed: his arm goes with the way from his shoulder to her, and the barrels point at her.
        var ahead = face;
        if (s.Key < 0)
        {
            var to = Quaternion.Inverse(face) * (s.At - shoulder);
            float side = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -AimSide, AimSide),
                  down = Mathf.Clamp(Mathf.Atan2(-to.y, Mathf.Sqrt(to.x * to.x + to.z * to.z)) * Mathf.Rad2Deg, -AimHigh, AimHigh);
            ahead = face * Quaternion.AngleAxis(side, Vector3.up) * Quaternion.AngleAxis(down, Vector3.right);
        }
        var aimed = shoulder + ahead * keys[2].Hand * k;
        var straight = ahead;
        for (int i = 0; i < 2 && s.Key < 0; i++)
        {
            var way = s.At - (aimed + straight * GunTurn(keys[2]) * (Bore - Grip) * size);
            if (Vector3.Angle(way, ahead * Vector3.forward) < 45f) straight = Quaternion.LookRotation(way, ahead * Vector3.up);
        }
        var aimedTurn = straight * GunTurn(keys[2]);
        var drawnTurn = face * GunTurn(keys[1]);
        at = Over(hung, shoulder + face * keys[1].Hand * k, aimed, t);
        turn = t < 0.5f ? Quaternion.Slerp(hungTurn, drawnTurn, t * 2f) : Quaternion.Slerp(drawnTurn, aimedTurn, t * 2f - 1f);
        if (kick > 0f)
        {
            at = Vector3.Lerp(at, shoulder + ahead * keys[3].Hand * k, kick);
            turn = Quaternion.Slerp(turn, straight * GunTurn(keys[3]), kick);
        }
        turn *= OnGrip;
        pole = Vector3.Slerp(face * HipElbow, ahead * AimElbow, t);
        if (s.Load < 0f) return;
        var back = Quaternion.Inverse(face);
        at = back * (at - shoulder);
        turn = back * turn;
        pole = back * pole;
        if (s.Keeps) LoadHand(m, s, face, k, size, ref at, ref turn, ref pole, back * (aimed - shoulder), back * aimedTurn * OnGrip, back * (ahead * AimElbow));
        else LoadHand(m, s, face, k, size, ref at, ref turn, ref pole, back * (hung - shoulder), back * hungTurn * OnGrip, HipElbow);
        at = shoulder + face * at;
        turn = face * turn;
        pole = face * pole;
    }

    // ------------------------------------------------------------------ the Melee Editor

    /// <summary>One of its poses, or <paramref name="t"/> seconds into playing it (-1: not). False: it's over.</summary>
    private static bool EditShot(Man m, int key, float t)
    {
        if (m.Shot is not { Worn: true } s) return false;
        s.Going = s.Due = s.Lurks = s.Keeps = false;
        ShutBreech(s);
        s.Key = key;
        s.Off = 1f;
        s.Out = key == 0 ? 0f : key == 1 ? 0.5f : 1f;
        s.Kick = key == 3 ? 1f : 0f;
        if (t < 0f) return true;
        s.Key = 1;
        float speed = Speed(m, NpcMoves.Shotgun);
        t = (t - 0.1f) * speed;
        s.Off = Mathf.Clamp01(t / ReachTime);
        s.Out = Mathf.Clamp01((t -= ReachTime) / DrawTime);
        float since = (t -= DrawTime) - AimFirst;
        s.Kick = since < 0f ? 0f : since < KickUp ? since / KickUp : 1f - Ease((since - KickUp) / KickDown);
        if ((t = since - KickUp - KickDown) <= 0f) return true;
        s.Out = 1f - Mathf.Clamp01(t / BackHome);
        s.Off = 1f - Mathf.Clamp01((t -= BackHome) / HiltTime);
        return t < HiltTime + 0.2f;
    }

    /// <summary>The same for the reload, from his hip and back.</summary>
    private static bool EditLoad(Man m, int key, float t)
    {
        if (m.Shot is not { Worn: true, Breech: not null } s) return false;
        s.Going = s.Due = s.Lurks = s.Keeps = false;
        s.Key = key;
        s.Off = 1f;
        s.Out = s.Kick = 0f;
        s.Fade = 1f;
        s.Fell = true; // (nothing falls to the ground)
        s.Load = key switch { 0 => OpenAt, 1 => TuckAt, 2 => PocketAt, 3 => InAt, _ => ShutAt };
        s.Breech.Moved = true;
        if (t < 0f) return true;
        t -= 0.1f;
        s.Off = Mathf.Clamp01(t / ReachTime);
        s.Load = Mathf.Clamp((t - ReachTime) * Speed(m, NpcMoves.Reload), 0f, HomeAt);
        if (s.Load < HomeAt) return true;
        t -= ReachTime + HomeAt / Speed(m, NpcMoves.Reload);
        s.Off = 1f - Mathf.Clamp01(t / HiltTime);
        return t < HiltTime + 0.2f;
    }
}
