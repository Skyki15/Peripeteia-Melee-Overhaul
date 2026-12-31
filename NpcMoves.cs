using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The moves of people who fight with a sword (1.5.8; the
/// first is Iskander with his Sword of Stalingrad). A fighter has two slashes, a guard, a stance, a slam (the end of his leap,
/// NpcLeap; its first pose is the sword held over his head on the way) and a stab (NpcStab: drawn back in both hands, and the
/// lunge), his shotgun (NpcShotgun) and its reload (NpcReload); the Melee Editor (KatanaEditor) changes them in game, NpcMelee plays them.
///
/// A pose is counted for somebody of Marie's size, NpcMelee stretches it to his arms: hand = metres from the right shoulder
/// to the right hand, in the turned chest; blade = where it points, seen along the way he faces; both X to his right, Y up,
/// Z ahead. The edge leads a slash by itself, as in her own cuts (Combo.ToKey).
/// </summary>
internal static class NpcMoves
{
    /// <summary>The fighters' moves come after hers in the editor's numbers (KatanaMoves), so many for each.</summary>
    public const int First = 34, PerFighter = 8;
    public const int Slash1 = 0, Slash2 = 1, Guard = 2, Stance = 3, Slam = 4, Stab = 5, Shotgun = 6, Reload = 7;

    public struct Pose
    {
        public Vector3 Hand, Blade;
        public float Twist, Lean;    // his chest turned to the right, leaning ahead (degrees)
        public Vector3 Weight;       // his hips ahead, down, to the right (metres)
        public float EdgeTwist;      // the blade turned round its own length (degrees)
        public Vector3 Elbows;       // the right (x) and left (y) elbow swung out and up (degrees)
        // Only a pose with a stride of its own (the stab's): where his feet stand, in metres from under his hips (X to his right,
        // Z ahead), and how far the right (x) and left (y) one is turned out (degrees).
        public bool Stride;
        public Vector3 FootL, FootR, FeetOut;
        public float Tilt;           // the blade tipped toward his knuckles in his fists (degrees; his wrists are straighter in a thrust)

        public Pose(Vector3 hand, Vector3 blade, float twist, float lean, Vector3 weight, float edgeTwist = 0f, float right = 0f, float left = 0f)
        {
            Hand = hand;
            Blade = blade.normalized;
            Twist = twist;
            Lean = lean;
            Weight = weight;
            EdgeTwist = edgeTwist;
            Elbows = new Vector3(right, left, 0f);
            Stride = false;
            FootL = FootR = FeetOut = Vector3.zero;
            Tilt = 0f;
        }

        /// <summary>The same with his feet there, and the sword so in his fists.</summary>
        public Pose Feet(float leftX, float leftZ, float rightX, float rightZ, float outRight, float outLeft, float tilt)
        {
            Tilt = tilt;
            Stride = true;
            FootL = new Vector3(leftX, 0f, leftZ);
            FootR = new Vector3(rightX, 0f, rightZ);
            FeetOut = new Vector3(outRight, outLeft, 0f);
            return this;
        }
    }

    /// <summary>Somebody with a sword: which, how it lies in his hands, and his moves.</summary>
    public sealed class Fighter
    {
        public string Name, File;       // in the editor; his poses' file
        public string Weapon;           // what the "gun" in his hands is called (its beginning)
        public Vector3 Pommel, Along;   // the sword in its own frame: its end, and from there along the blade
        public Vector3 Edge;            // where its edge faces that leads the cuts (of two: the one on his knuckles' side)
        public float Length, Hilt;      // metres from the pommel to the tip, and to the crossguard
        public int Health;              // what he starts with, if the game gives him less
        public int Damage, SlamDamage, StabDamage, PelletDamage, Pellets; // of one slash, of the slam, of the stab, of one pellet of his shotgun at her, and how many of them
        // How his hands and the sword's grab points (that the game puts them on) are turned to each other, and how a hand
        // sits on its forearm unturned: his skeleton's own.
        public Quaternion RightHand, LeftHand, RightRest, LeftRest;
        public Quaternion RightFlat, LeftFlat; // his feet flat on the ground, the toes straight ahead
        public Quaternion LeftThigh; // that bone as he stands, facing ahead
        public Pose[][] Moves, Defaults;
        public float[] Speed, SpeedDefaults;

        public Fighter Keep()
        {
            Defaults = Array.ConvertAll(Moves, m => (Pose[])m.Clone());
            Speed = Array.ConvertAll(Moves, _ => 1f);
            SpeedDefaults = (float[])Speed.Clone();
            return this;
        }
    }

    public static readonly Fighter Iskander = new Fighter
    {
        Name = "Iskander", File = ".iskander-poses.txt", Weapon = "Sword of Stalingrad",
        // (Measured on the game's own model, Tools\EnemyGuard\pose.)
        Pommel = new Vector3(-0.0128f, 0.0165f, -0.407f), Along = new Vector3(0.13608f, 0.98535f, 0.10281f),
        Edge = new Vector3(-0.20066f, -0.07422f, 0.97685f), Length = 1.598f, Hilt = 0.32f,
        Health = 1000, // (the user's wish, 2026-12-30: his enemy selves, 750 of the prefab and 825 in level 6; his friendly ones have 1400 to 2825)
        Damage = 30, SlamDamage = 150, StabDamage = 50, PelletDamage = 10, Pellets = 9, // (the user's wishes of 2026-12-30, the stab's of 2026-12-31; the game's own blade 75)
        RightHand = new Quaternion(0.4832f, -0.40409f, -0.49671f, 0.59708f), LeftHand = new Quaternion(-0.71994f, 0.54268f, 0.28934f, -0.32166f),
        RightRest = new Quaternion(-0.17032f, -0.01957f, 0.06698f, 0.98292f), LeftRest = new Quaternion(0.17031f, 0.01953f, 0.06699f, 0.98292f),
        RightFlat = new Quaternion(0.79733f, 0.02521f, 0.03339f, 0.60210f), LeftFlat = new Quaternion(0.77902f, -0.04769f, -0.05969f, 0.62233f),
        LeftThigh = new Quaternion(0.99916f, 0.01233f, -0.03889f, -0.00441f),
        Moves = new[]
        {
            // Her own two slashes with the Sword of Stalingrad (Combo.TwoHandedHits, as she stands in them): right to left,
            // then left to right.
            new Pose[]
            {
                new(new(0.0903f, 0.0928f, 0.4267f), new(0.6159f, 0.1551f, -0.7724f), 80f, 1.25f, new(-0.05f, 0.02f, 0.06f)),
                new(new(0.0658f, -0.0557f, 0.5355f), new(0.9656f, 0.0396f, -0.2571f), 38f, 0f, new(0.02f, 0.05f, 0.04f)),
                new(new(-0.157f, 0.0653f, 0.8463f), new(-0.0433f, 0.1779f, 0.9831f), 0f, 6f, new(0.14f, 0.09f, 0f)),
                new(new(-0.4346f, -0.0086f, 0.6441f), new(-0.9284f, 0.0859f, -0.3614f), -69.5f, 1.5f, new(0.12f, 0.07f, -0.06f)),
            },
            new Pose[]
            {
                new(new(-0.7762f, 0.0298f, 1f), new(-0.2416f, -0.0621f, -0.9684f), -56.25f, 0f, new(-0.05f, 0.02f, -0.06f)),
                new(new(-0.1901f, 0.0733f, 0.6957f), new(-0.7293f, 0.1198f, 0.6736f), -38f, 0f, new(0.02f, 0.05f, -0.04f)),
                new(new(-0.1158f, 0.0696f, 1f), new(0.0475f, 0.1008f, 0.9938f), 0f, 6f, new(0.14f, 0.09f, 0f)),
                new(new(0.1059f, 0.0319f, 0.4827f), new(0.9953f, 0.0313f, -0.0916f), 57f, 2f, new(0.12f, 0.07f, 0.06f)),
            },
            new Pose[] { new(new(-0.28f, -0.12f, 0.48f), new(-0.6f, 0.75f, 0.28f), 20f, 2f, new(0f, 0.03f, 0f)) },
            new Pose[] { new(new(-0.1f, -0.2f, 0.32f), new(0.08f, 0.8f, -0.6f), 48f, 0f, new(0f, 0f, 0f)) },
            // Her jump attack with it: over his head, over and through, down on the ground (deeper than hers: he's bigger, and
            // comes from higher up).
            new Pose[]
            {
                new(new(-0.2315f, 0.5418f, 0.2961f), new(0.3580f, 0.5083f, -0.7832f), 0f, -8f, new(-0.03f, 0f, 0f)),
                new(new(-0.1763f, 0.3315f, 0.5386f), new(0.1383f, 0.9105f, 0.3897f), 0f, -4f, new(0f, 0f, 0f)),
                new(new(-0.1326f, 0.1066f, 0.6206f), new(-0.0685f, 0.4815f, 0.8738f), 0f, 15f, new(0.08f, 0.06f, 0f)),
                new(new(-0.126f, -0.5f, 0.47f), new(-0.1205f, -0.5000f, 0.8576f), -0.5f, 58f, new(0.12f, 0.36f, 0f)),
            },
            // The stab, after hers with the Sabre (ComboStab): the sword drawn back in both hands,
            // its point at the opponent, feet apart; then the lunge, both arms straight out, the rear leg stretched.
            new Pose[]
            {
                new Pose(new(0.07f, -0.07f, 0.2f), new(0f, 0f, 1f), 42f, -4f, new(-0.04f, 0.14f, 0f), 20f, 40f, 40f).Feet(-0.08f, 0.32f, 0.2f, -0.36f, 45f, 5f, 0f),
                new Pose(new(-0.24f, -0.02f, 0.9f), new(-0.02f, 0f, 1f), 0f, 22f, new(0.25f, 0.2f, 0f), -20f, 10f, 10f).Feet(-0.06f, 0.46f, 0.18f, -0.5f, 45f, 0f, 35f),
            },
            // His shotgun (NpcShotgun): here "hand" is his left one and "blade" the way the barrels point, and the chest and the
            // elbows are on top of his stance. At his hip (from his thigh bone), drawn, aimed and kicked up (from his left shoulder).
            new Pose[]
            {
                new(new(-0.153f, -0.092f, -0.023f), new(-0.03f, -1f, -0.2f), -6f, 5f, default, -2f),
                new(new(-0.14f, -0.24f, 0.3f), new(-0.05f, -0.35f, 1f), -2f, 2f, default),
                new(new(0f, -0.02f, 0.53f), new(0f, 0f, 1f), 8f, 2f, default),
                new(new(-0.01f, 0.1f, 0.42f), new(0f, 0.5f, 1f), 2f, -5f, default),
            },
            // Its reload (NpcReload), counted as the last three of those: broken open, the barrels under his right arm, his hand at the
            // shells in his coat (as if it held a gun pointing there), the shells just in the barrels, the grip in his hand again and shut.
            new Pose[]
            {
                new(new(0.06f, -0.12f, 0.36f), new(0.1f, 0.97f, 0.25f), 0f, 0f, default, 0f),
                new(new(0.147f, -0.356f, 0.154f), new(0.752f, 0.63f, -0.197f), -13f, 4f, default, 82.3f, 0f, 10f),
                new(new(0.01f, -0.36f, 0.05f), new(0.3f, -0.7f, -0.65f), -12f, 6f, default, -40f, 0f, 20f),
                new(new(0.13f, -0.22f, 0.202f), new(0.8f, 0f, -0.6f), -13f, 4f, default, -20f, 0f, 20f),
                new(new(-0.02f, -0.2f, 0.36f), new(-0.05f, 0.15f, 1f), -4f, 2f, default, 0f),
            },
        },
    }.Keep();

    public static readonly Fighter[] All = { Iskander };

    public static bool Is(int move) => move >= First;
    public static Fighter Of(int move) => All[Math.Clamp((move - First) / PerFighter, 0, All.Length - 1)];
    /// <summary>Which of his moves it is: Slash1, Slash2, Guard, Stance, Slam, Stab, Shotgun, Reload.</summary>
    public static int Of(int move, out Fighter who)
    {
        who = Of(move);
        return (move - First) % PerFighter;
    }

    /// <summary>
    /// Which way the edge faces in pose k: the way the blade sweeps there (the next pose's blade against the one before), in a
    /// pose that goes nowhere to his right, in a stab (its two poses) down; then turned by the pose's own twist.
    /// </summary>
    public static Vector3 EdgeWay(Pose[] keys, int k)
    {
        var blade = keys[k].Blade;
        var way = keys.Length == 2 ? Vector3.down : keys.Length > 1 ? keys[Math.Min(keys.Length - 1, k + 1)].Blade - keys[Math.Max(0, k - 1)].Blade : Vector3.right;
        var edge = Vector3.ProjectOnPlane(way, blade);
        if (edge.sqrMagnitude < 1e-4f) edge = Vector3.ProjectOnPlane(Vector3.right, blade);
        if (edge.sqrMagnitude < 1e-4f) edge = Vector3.ProjectOnPlane(Vector3.up, blade);
        return Quaternion.AngleAxis(keys[k].EdgeTwist, blade) * edge.normalized;
    }

    // ------------------------------------------------------------------ the editor's lines

    private static readonly KatanaMoves.Kind[] Rows =
    {
        KatanaMoves.Kind.Hand, KatanaMoves.Kind.Blade, KatanaMoves.Kind.Body, KatanaMoves.Kind.Weight, KatanaMoves.Kind.PoseTwist,
        KatanaMoves.Kind.PoseElbows, KatanaMoves.Kind.MoveSpeed,
    };
    private static readonly KatanaMoves.Kind[] StabRows =
    {
        KatanaMoves.Kind.Hand, KatanaMoves.Kind.Blade, KatanaMoves.Kind.Body, KatanaMoves.Kind.Weight, KatanaMoves.Kind.StabFootL,
        KatanaMoves.Kind.StabFootR, KatanaMoves.Kind.StabFeetOut, KatanaMoves.Kind.PoseTwist, KatanaMoves.Kind.PoseElbows,
        KatanaMoves.Kind.StabTilt, KatanaMoves.Kind.MoveSpeed,
    };

    private static readonly KatanaMoves.Kind[] ShotRows =
    {
        KatanaMoves.Kind.Hand, KatanaMoves.Kind.Blade, KatanaMoves.Kind.Body, KatanaMoves.Kind.PoseTwist, KatanaMoves.Kind.PoseElbows,
        KatanaMoves.Kind.MoveSpeed,
    };

    public static bool Slash(int move) => (move - First) % PerFighter <= Slash2;
    /// <summary>A cut of four poses.</summary>
    public static bool Cuts(int move) => Slash(move) || (move - First) % PerFighter == Slam;
    public static bool Stabs(int move) => (move - First) % PerFighter == Stab;
    /// <summary>His shotgun: the shot or the reload.</summary>
    public static bool Shoots(int move) => (move - First) % PerFighter >= Shotgun;
    public static bool Reloads(int move) => (move - First) % PerFighter == Reload;
    /// <summary>A move with a speed of its own.</summary>
    public static bool HasSpeed(int move) => Slash(move) || Stabs(move) || Shoots(move);
    private static KatanaMoves.Kind[] RowsOf(int move) => Stabs(move) ? StabRows : Shoots(move) ? ShotRows : Rows;
    /// <summary>(The speed line is the last one.)</summary>
    public static int RowCount(int move) => RowsOf(move).Length - (HasSpeed(move) ? 0 : 1);
    public static KatanaMoves.Kind RowKind(int move, int row) => RowsOf(move)[Math.Clamp(row, 0, RowsOf(move).Length - 1)];

    public static Vector3 Get(int move, int k, KatanaMoves.Kind kind, bool defaults)
    {
        int m = Of(move, out var who);
        var keys = (defaults ? who.Defaults : who.Moves)[m];
        var p = keys[Math.Clamp(k, 0, keys.Length - 1)];
        return kind switch
        {
            KatanaMoves.Kind.Hand => p.Hand,
            KatanaMoves.Kind.Blade => p.Blade,
            KatanaMoves.Kind.Body => new Vector3(p.Twist, p.Lean, 0f),
            KatanaMoves.Kind.Weight => p.Weight,
            KatanaMoves.Kind.PoseTwist => new Vector3(p.EdgeTwist, 0f, 0f),
            KatanaMoves.Kind.PoseElbows => p.Elbows,
            KatanaMoves.Kind.StabFootL => new Vector3(p.FootL.x, p.FootL.z, 0f),
            KatanaMoves.Kind.StabFootR => new Vector3(p.FootR.x, p.FootR.z, 0f),
            KatanaMoves.Kind.StabFeetOut => p.FeetOut,
            KatanaMoves.Kind.StabTilt => new Vector3(p.Tilt, 0f, 0f),
            _ => new Vector3((defaults ? who.SpeedDefaults : who.Speed)[m], 0f, 0f),
        };
    }

    /// <summary>(In range already: KatanaMoves.Set.)</summary>
    public static void Set(int move, int k, KatanaMoves.Kind kind, Vector3 v)
    {
        int m = Of(move, out var who);
        var keys = who.Moves[m];
        ref var p = ref keys[Math.Clamp(k, 0, keys.Length - 1)];
        switch (kind)
        {
            case KatanaMoves.Kind.Hand: p.Hand = v; break;
            case KatanaMoves.Kind.Blade: p.Blade = v; break;
            case KatanaMoves.Kind.Body: p.Twist = v.x; p.Lean = v.y; break;
            case KatanaMoves.Kind.Weight: p.Weight = v; break;
            case KatanaMoves.Kind.PoseTwist: p.EdgeTwist = v.x; break;
            case KatanaMoves.Kind.PoseElbows: p.Elbows = v; break;
            case KatanaMoves.Kind.StabFootL: p.FootL = new Vector3(v.x, 0f, v.y); break;
            case KatanaMoves.Kind.StabFootR: p.FootR = new Vector3(v.x, 0f, v.y); break;
            case KatanaMoves.Kind.StabFeetOut: p.FeetOut = v; break;
            case KatanaMoves.Kind.StabTilt: p.Tilt = v.x; break;
            default: who.Speed[m] = v.x; break;
        }
    }
}
