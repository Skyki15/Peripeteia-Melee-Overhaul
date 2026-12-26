using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The Katana attack editor's side of the combo (KatanaEditor, attack mode; the user's wishes, 2026-12-07: 1.7.0 attack
/// 1, 1.8.0 all four attacks, 1.9.0 putting it away and the dash cut).
///  - The four attacks have four keys each: wind-up, start, middle and end of the cut (KatanaHits; attack 1's wind-up
///    with the sword already out is RiseWind). The cut out of the sheath uses attack 1's start, middle and end.
///  - Putting it away (Noto): the blade swung round to her left side (NotoSide), two poses on the way (NotoMid,
///    1.15.0), then her body as her hand reaches the
///    sheath (KatanaHits' draw-cut wind-up: only its turn, lean and weight count, her hand and the blade go where the
///    sheath is). The draw cut out of the sheath winds up with that same body.
///  - The dash cut (Special, right click): the stance, start, middle and end of the cut (DashKeys), then where it
///    settles while held (DashSettle). Drawn from the sheath its stance has her hand at the sheath.
/// While the editor is open she holds the picked key (every change shows at once), or replays the move slowly.
/// </summary>
internal static partial class Combo
{
    internal const int EditSheathe = 4, EditDash = 5, EditMoves = 6;
    // (1.26.0) The Sabre editor's moves (KatanaMoves): its two slashes (Hits), the perfect-parry swing (ParryKeys),
    // the guard (Block.GuardPlace/GuardTurn) and the low carry (Carry.BladeTurn).
    internal const int SabreSlash1 = 10, SabreSlash2 = 11, SabreParry = 12, SabreGuard = 13, SabreCarry = 14;
    // (1.29.0) The Sword of Stalingrad's (TwoHandedHits: its two slashes and the jump attack; the spin cut's wind-up and
    // held-out pose, SpinWind/SpinOut; its guard, Block.StalGuardPlace/Turn) and the hook's (HookHits; its fingers at rest).
    internal const int StalSlash1 = 15, StalSlash2 = 16, StalJump = 17, StalSpin = 18, StalGuard = 19,
                       HookSlash1 = 20, HookSlash2 = 21, HookRest = 22,
                       SabreHip = 23, HookHip = 24, // (1.34.0: where the Sabre / the hook hangs at her hip, Hip)
                       StalBack = 25,               // (1.35.0: where the Sword of Stalingrad hangs on her back, Hip)
                       StalHold = 26,               // (1.40.0: how she holds it, not attacking: Block.StalHold*, her hands on it)
                       HookCharge = 27, HookThrow = 28, // (1.41.2: the hook's cord: its charge (whirling) and the throw)
                       KatanaGuardMove = 29,            // (1.43.0: the Katana's guard: KatanaGuardKeyNow, KatanaGuardCurl)
                       SabreStab = 30,                  // (1.5.8: the Sabre's stab: ComboStab's own poses, StabPoses)
                       SabreParry2 = 31,                // (1.5.8: the Sabre's follow-up parry, the swing back: Parry2Keys)
                       KatanaParry = 32, KatanaParry2 = 33; // (1.5.8: the Katana's parry swings: KatanaParryKeys, KatanaParry2Keys, KatanaParryCurl)
    internal static readonly string[] EditAttackNames = { "1 Rising", "2 Diag.", "3 L>R", "4 R>L", "Sheathing", "Dash cut" };
    private static readonly string[] CutKeyNames = { "Wind-up", "Start", "Middle", "End" };
    internal static readonly string[][] EditKeyNames =
    {
        CutKeyNames, CutKeyNames, CutKeyNames, CutKeyNames,
        new[] { "To her side", "Swing down", "Over the sheath", "At the sheath" },
        new[] { "Stance", "Start", "Middle", "End", "Settle" },
    };

    internal static int EditKeyCount(int a) => a >= SabreSlash1
        ? a switch { SabreGuard or SabreCarry or StalGuard or HookRest or SabreHip or HookHip or StalBack or HookCharge or HookThrow or KatanaGuardMove => 1, StalSpin or StalHold or SabreStab => 2, SabreParry2 or KatanaParry2 => 5, _ => 4 }
        : EditKeyNames[Math.Clamp(a, 0, EditMoves - 1)].Length;

    // ------------------------------------------------------------------ the fingers of each pose (1.13.0)

    /// <summary>
    /// Per pose of each move: how much each finger closes more (+) or less (-) than the hand's usual curl
    /// (KatanaHands: the grip on the hilt; for the left hand in a one-handed move, the sheathed idle's, as it hangs
    /// free then). Lines: right index/middle/ring, right little/thumb, left index/middle/ring, left little/thumb.
    /// Then (1.14.0) the hands: 4 the right hand's turn on the hilt (degrees, sword frame, on top of the grip's),
    /// 5 the left hand's place and 6 its turn: on the hilt as the grip's slide/turn (sword frame), or, in a
    /// one-handed move (1.18.0), where it holds the sheath (Sheath.LeftGrip: metres in the sheath's frame, X across,
    /// Y along it toward its end, Z toward its edge; degrees about those).
    /// Then (1.16.0) the arms: 7 the elbows (degrees round the shoulder-hand line, x right, y left; + = out),
    /// 8 the forearms' roll (degrees round the forearm, x right, y left; the hand stays as it is, the sleeve turns).
    /// Then (1.17.0) the sheath: 9 moved from where it rests (metres in her body), 10 turned from its rest turn (as
    /// sheath's turn: X tilt, Y out, Z round).
    /// Then (1.19.0) 11 the blade's twist: x = degrees round its own length (+ = clockwise seen from the hilt).
    /// Then (1.22.0) 12 in the sheath: x = 1 puts the sword into the sheath in that pose (Glued), 0 = off.
    /// All 0 = as usual.
    /// </summary>
    internal static readonly Vector3[][][] PoseCurl = MakePoseCurl(), PoseCurlDefaults = MakePoseCurl();

    /// <summary>(1.5.8) One of the Katana's parry swings.</summary>
    internal static bool KatanaParryMove(int a) => a is KatanaParry or KatanaParry2;

    /// <summary>A move of the Katana's posed by the editor beyond its first ones (EditMoves): its guard (1.43.0) and parries.</summary>
    internal static bool KatanaPosed(int a) => a == KatanaGuardMove || KatanaParryMove(a);

    /// <summary>
    /// (1.5.8) The Katana's parry swings' own lines, per swing and pose, as an attack pose's (PoseCurl's; in one hand, so 5 and
    /// 6 are her left hand on the sheath; 12 unused). Both are the user's.
    /// </summary>
    internal static readonly Vector3[][][] KatanaParryCurl = MakeParryCurl(), KatanaParryCurlDefaults = MakeParryCurl();

    private static Vector3[][][] MakeParryCurl()
    {
        var all = new Vector3[2][][];
        for (int s = 0; s < 2; s++)
        {
            all[s] = new Vector3[EditKeyCount(KatanaParry + s)][];
            for (int k = 0; k < all[s].Length; k++) all[s][k] = new Vector3[13];
        }
        // Parry 1, the user's (2026-12-26): her left hand further along the sheath (5) and the blade's twist (11).
        var p = all[0];
        p[0][5] = new Vector3(-0.0004f, 0.0142f, -0.0154f);
        p[0][11] = new Vector3(154.5f, 0f, 0f);
        p[1][5] = new Vector3(0.0014f, 0.009f, -0.0161f);
        p[1][11] = new Vector3(168.75f, 0f, 0f);
        p[2][5] = new Vector3(0.0001f, 0.0081f, -0.0183f);
        p[3][5] = new Vector3(0.0003f, 0.0083f, -0.0155f);
        p[3][11] = new Vector3(76.75f, 0f, 0f);
        // Parry 2, the user's too (2026-12-26): her left hand on the sheath, her elbow (7) as the swing ends, the twists.
        p = all[1];
        p[0][5] = new Vector3(0.0011f, 0.0104f, -0.017f);
        p[0][11] = new Vector3(138f, 0f, 0f);
        p[1][5] = new Vector3(0.0006f, 0.0101f, -0.0162f);
        p[1][11] = new Vector3(105f, 0f, 0f);
        p[2][5] = new Vector3(0.0003f, 0.011f, -0.0173f);
        p[2][7] = new Vector3(99.5f, 0f, 0f);
        p[2][11] = new Vector3(-12f, 0f, 0f);
        p[3][5] = new Vector3(0.0011f, 0.009f, -0.0153f);
        p[3][11] = new Vector3(159f, 0f, 0f);
        p[4][5] = new Vector3(0.002f, 0.0091f, -0.016f);
        p[4][11] = new Vector3(180f, 0f, 0f);
        return all;
    }

    /// <summary>The lines of a pose of the Katana's guard or parry swings (KatanaPosed).</summary>
    internal static Vector3[] PosedLines(int a, int k, bool defaults = false)
    {
        if (a == KatanaGuardMove) return defaults ? KatanaGuardCurlDefaults : KatanaGuardCurl;
        var poses = (defaults ? KatanaParryCurlDefaults : KatanaParryCurl)[a - KatanaParry];
        return poses[Math.Clamp(k, 0, poses.Length - 1)];
    }

    /// <summary>
    /// (1.43.0) The Katana's guard's own lines, as an attack pose's (PoseCurl's: fingers 0-3, right hand turn 4, left
    /// hand place and turn on the hilt 5-6, elbows 7, forearm rolls 8, sheath place and turn 9-10, blade twist 11; 12
    /// unused). All 0 = as before.
    /// </summary>
    internal static readonly Vector3[] KatanaGuardCurl = MakeGuardCurl(), KatanaGuardCurlDefaults = MakeGuardCurl();

    // 1.43.1, the user's guard (2026-12-09): the sheath moved (line 9) and turned (10) while the guard is up.
    private static Vector3[] MakeGuardCurl()
    {
        var g = new Vector3[13];
        g[9] = new Vector3(-0.0035f, 0.0019f, -0.0183f);
        g[10] = new Vector3(36.75f, -1.25f, 0f);
        g[11] = new Vector3(90.75f, 0f, 0f); // (1.5.8, the user's, 2026-12-26)
        return g;
    }

    private static Vector3[][][] MakePoseCurl()
    {
        var all = new Vector3[EditMoves][][];
        for (int a = 0; a < EditMoves; a++)
        {
            all[a] = new Vector3[EditKeyNames[a].Length][];
            for (int k = 0; k < all[a].Length; k++) all[a][k] = new Vector3[13];
        }
        // (1.15.0 had the user's left hand for putting it away here, moved from where it hung; since 1.18.0 a free left
        // hand holds the sheath, so it starts there.)
        // 1.18.3, the user's (2026-12-07): putting it away, to her side: her left hand a little along the sheath, and the
        // sheath tilted and swung out to meet the blade's tip.
        all[EditSheathe][0][5] = new Vector3(-0.0004f, 0.0058f, -0.0196f);
        all[EditSheathe][0][10] = new Vector3(49.5f, 40.5f, 0f); // (1.19.1, was 45, 15.25)
        // 1.19.0, the user's (2026-12-07): the rest of putting it away (sheath place 9, turn 10, left hand 5, elbows 7).
        all[EditSheathe][0][9] = new Vector3(0.0095f, 0.0036f, 0.0011f);
        all[EditSheathe][1][5] = new Vector3(0.0006f, 0.0032f, -0.0165f);
        all[EditSheathe][1][9] = new Vector3(-0.0084f, 0.0062f, -0.0101f);
        all[EditSheathe][1][10] = new Vector3(48.25f, 44.3f, -3f); // (1.19.4; 1.19.1 had 50, 41.05; 1.19.0 46.75, 39.3)
        all[EditSheathe][2][5] = new Vector3(-0.0001f, -0.0018f, -0.0182f);
        all[EditSheathe][2][7] = new Vector3(30.5f, 0f, 0f);
        all[EditSheathe][2][10] = new Vector3(56.5f, 21.75f, 0f); // (1.19.1, was 50, 23.75)
        all[EditSheathe][3][7] = new Vector3(65.5f, 0f, 0f);
        all[EditSheathe][3][10] = new Vector3(55.5f, 29.25f, 0f);
        // 1.19.1, the user's (2026-12-07): the blade twisted round its length on the way in (line 11), so its edge
        // turns to the sheath's before it goes in, not at the end. (1.20.0: counted from the sharp side now, a quarter
        // turn from the flat they were set against: 81.5, 84.5, 79.5 then.)
        all[EditSheathe][0][11] = new Vector3(-8.5f, 0f, 0f);
        all[EditSheathe][1][11] = new Vector3(-5.5f, 0f, 0f);
        all[EditSheathe][2][11] = new Vector3(-10.5f, 0f, 0f);
        // 1.19.4, the user's (2026-12-07): her left elbow out in the first two poses (line 7: R, L), and the sheath a
        // little out, up and back over the sheath (line 9).
        all[EditSheathe][0][7] = new Vector3(0f, 39f, 0f);
        all[EditSheathe][1][7] = new Vector3(0f, 31.5f, 0f);
        all[EditSheathe][2][9] = new Vector3(0.0227f, 0.0234f, -0.0038f);
        // 1.22.1, the user's dash cut (2026-12-08): left hand on the sheath (5), elbows (7), forearm (8), sheath place (9)
        // and turn (10), blade twist (11), and the stance and start in the sheath (12).
        var d = all[EditDash];
        d[0][5] = new Vector3(-0.0013f, -0.0028f, -0.0187f);
        d[0][7] = new Vector3(50f, 0f, 0f);
        d[0][9] = new Vector3(0.0046f, -0.0049f, 0.01f);
        d[0][10] = new Vector3(43.25f, 28.75f, -64f);
        d[0][11] = new Vector3(104.5f, 0f, 0f);
        d[0][12] = new Vector3(1f, 0f, 0f);
        d[1][5] = new Vector3(-0.0001f, -0.0002f, -0.0169f);
        d[1][7] = new Vector3(20.75f, 0f, 0f);
        d[1][9] = new Vector3(-0.0215f, 0.0154f, -0.0292f);
        d[1][10] = new Vector3(25f, 35.75f, -64.75f);
        d[1][11] = new Vector3(-8.5f, 0f, 0f); // (1.24.4; 1.22.1 had 60.75)
        d[1][12] = new Vector3(1f, 0f, 0f);
        d[2][5] = new Vector3(-0.0009f, 0.0002f, -0.0211f);
        d[2][7] = new Vector3(101.75f, 0f, 0f);
        d[2][8] = new Vector3(-0.75f, 0f, 0f);
        d[2][10] = new Vector3(15.75f, 20.75f, -35.25f);
        d[2][11] = new Vector3(-10.75f, 0f, 0f); // (1.24.4; 1.22.1 had -7.25)
        d[3][5] = new Vector3(0.0003f, 0.0044f, -0.0171f); // (1.24.4)
        d[4][5] = new Vector3(0.0006f, 0.0065f, -0.0191f); // (1.24.4)
        d[4][11] = new Vector3(20.25f, 0f, 0f); // (1.24.4; 1.22.1 had -4.25)
        // 1.22.2, the user's rising cut (attack 1, 2026-12-08): left hand on the sheath (5), elbows (7), sheath turn (10),
        // blade twist (11), the wind-up in the sheath (12), and at the end her left little finger/thumb a bit closer (3).
        var r = all[0];
        r[0][5] = new Vector3(0.0025f, 0.0052f, -0.0157f);
        r[0][7] = new Vector3(63f, 0f, 0f);
        r[0][10] = new Vector3(44.75f, 14.75f, -78.75f);
        r[0][11] = new Vector3(124.25f, 0f, 0f);
        r[0][12] = new Vector3(1f, 0f, 0f);
        r[1][5] = new Vector3(0.0013f, 0.0037f, -0.0164f);
        r[1][7] = new Vector3(97.5f, 0f, 0f);
        r[1][10] = new Vector3(42.25f, 9f, -75.25f);
        r[1][11] = new Vector3(-33.5f, 0f, 0f);
        r[3][3] = new Vector3(0.03f, 0.03f, 0f);
        r[3][5] = new Vector3(0.0011f, 0.0095f, -0.0137f);
        r[3][10] = new Vector3(36.5f, 15.5f, 0f);
        r[3][11] = new Vector3(-15.5f, 0f, 0f); // (1.24.7; was -158)
        // 1.24.2, the user's diagonal cut (attack 2, 2026-12-08): elbows (7) and blade twist (11).
        var g = all[1];
        g[0][7] = new Vector3(-79.5f, 74.25f, 0f);
        g[0][11] = new Vector3(-24.5f, 0f, 0f);
        g[1][11] = new Vector3(-13.25f, 0f, 0f);
        g[2][11] = new Vector3(-30.75f, 0f, 0f);
        g[3][7] = new Vector3(80.5f, 12.5f, 0f);
        g[3][11] = new Vector3(-4f, 0f, 0f);
        g[3][9] = new Vector3(-0.0112f, -0.0253f, -0.0243f); // (1.27.1, the user's sheath at the end)
        g[3][10] = new Vector3(39.5f, 2.25f, 0f);
        // 1.24.3, the user's flat cut left to right (attack 3, 2026-12-08): elbows (7) and blade twist (11).
        var f = all[2];
        f[0][7] = new Vector3(67f, 0f, 0f);
        f[0][11] = new Vector3(-3.25f, 0f, 0f);
        f[1][7] = new Vector3(125.5f, 0f, 0f);
        f[1][11] = new Vector3(-17.25f, 0f, 0f);
        f[2][7] = new Vector3(68f, 0f, 0f);
        f[3][7] = new Vector3(0f, 110.25f, 0f);
        f[3][11] = new Vector3(-28.75f, 0f, 0f);
        // 1.24.4, the user's flat cut right to left (attack 4, 2026-12-08): elbows (7), and the sheath at the end (9, 10).
        var h = all[3];
        h[0][7] = new Vector3(0f, 95.25f, 0f);
        h[1][7] = new Vector3(0f, 105f, 0f);
        h[3][7] = new Vector3(77.25f, 0f, 0f);
        h[3][9] = new Vector3(-0.0064f, 0.0094f, -0.0379f);
        h[3][10] = new Vector3(38.25f, 1.5f, 0f);
        return all;
    }

    /// <summary>
    /// Each move's speed (1.24.0, the user's wish: every animation's own speed in the editor): 1 = as usual, 2 = twice
    /// as fast. On top of the Katana's attack speed (Plugin.KatanaSpeed) for the attacks; putting it away and the dash
    /// cut take their own times divided by it.
    /// </summary>
    // (1.24.4: Sheathing at the user's 0.745; 1.24.5: 0.75, as the editor showed it.)
    // (1.42.4: the Stalingrad's slashes at attack speed 0.8, the user's wish: 0.8 / its own 0.65.)
    // (1.43.6: the spin cut (18) at the user's 0.75.)
    // (1.5.8: the Sabre's parry swings (12, 31) and the Katana's (32, 33) at the user's 1.5.)
    internal static readonly float[] MoveSpeedDefaults =
        { 1f, 1f, 1f, 1f, 0.75f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1.5f, 1f, 1f, StalSlashSpeed, StalSlashSpeed, 1f, 0.75f, 1f, 1f, 1f, 1f,
          1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1.5f, 1.5f, 1.5f }; // (23-30 have none; 31 the Sabre's follow-up parry; 32, 33 the Katana's parries)
    private const float StalSlashSpeed = 0.8f / 0.65f; // (10-12 the Sabre's, 15-16 the Stalingrad's, 20-21 the hook's)
    internal static readonly float[] MoveSpeed = (float[])MoveSpeedDefaults.Clone();

    /// <summary>
    /// (1.39.0) The Sabre's slashes 1 and 2 settle: seconds (game time) she holds the end pose after the cut (x), then
    /// seconds back to her usual hold (y). The Sabre editor's "Settle time".
    /// </summary>
    internal static readonly Vector3 SabreSettleDefault = new(0.2f, 0.2f, 0f); // (1.39.5, the user's; 0.5 / 0.4 before)
    // (1.41.0) And the hook's slashes (2, 3): by default no hold and straight back, as before.
    internal static readonly Vector3 HookSettleDefault = new(0f, 0.05f, 0f);
    internal static readonly Vector3[] SabreSettle = { SabreSettleDefault, SabreSettleDefault, HookSettleDefault, HookSettleDefault };
    internal static int SettleIndex(int a) => a >= HookSlash1 ? 2 + Math.Clamp(a - HookSlash1, 0, 1) : Math.Clamp(a - SabreSlash1, 0, 1);
    internal static Vector3 SettleDefaultOf(int a) => a >= HookSlash1 ? HookSettleDefault : SabreSettleDefault;
    internal const float MinMoveSpeed = 0.25f, MaxMoveSpeed = 3f;

    /// <summary>Move a's speed, kept within its range.</summary>
    internal static float SpeedOf(int a) => a < 0 || a >= MoveSpeed.Length ? 1f : Math.Clamp(MoveSpeed[a], MinMoveSpeed, MaxMoveSpeed);

    /// <summary>The speed of the Katana attack under way (or last), 1 for anything else.</summary>
    internal static float KatanaMoveSpeed =>
        SpeedOf(_step == DrawStep ? 0 : _step == 0 ? 1 : _step == 1 ? 2 : _step == KatanaLastStep ? 3 : -1);

    /// <summary>The Sabre's slash under way: its editor move speed (1.26.0).</summary>
    internal static float SabreMoveSpeed => SpeedOf(_step == 0 ? SabreSlash1 : _step == 1 ? SabreSlash2 : -1);

    /// <summary>The Stalingrad's or the hook's slash under way: its editor move speed (1.29.0).</summary>
    internal static float StalMoveSpeed => SpeedOf(_step == 0 ? StalSlash1 : _step == 1 ? StalSlash2 : -1);
    internal static float HookMoveSpeed => SpeedOf(_step == 0 ? HookSlash1 : _step == 1 ? HookSlash2 : -1);

    /// <summary>Pose at of move's blade twist (degrees round the blade, line 11), 0 for none (1.19.0).</summary>
    private static float PoseTwist(int move, int at)
    {
        if (KatanaPosed(move)) return Block.KatanaInHand ? PosedLines(move, at)[11].x : 0f; // (1.43.0)
        if (move >= SabreSlash1 && (move <= HookRest || move is HookCharge or HookThrow or SabreParry2)) // (1.31.0: the Sabre's, Stalingrad's and hook's, line 4)
        {
            var mk = MoveCurl[move - SabreSlash1];
            return mk[Math.Clamp(at, 0, mk.Length - 1)][4].x;
        }
        if (move < 0 || move >= EditMoves || !Block.KatanaInHand) return 0f;
        var keys = PoseCurl[move];
        return keys[Math.Clamp(at, 0, keys.Length - 1)][11].x;
    }

    /// <summary>Move a's left hand hangs free (one-handed: attack 1, putting it away, the dash cut, the parry swings).</summary>
    internal static bool LeftFree(int a) => a == 0 || a == EditSheathe || a == EditDash || KatanaParryMove(a);

    /// <summary>The usual curl a pose's finger line is counted from (index/middle/ring or little/thumb).</summary>
    internal static Vector3 PoseCurlBase(int a, int line)
    {
        bool left = line >= 2;
        var c = KatanaHands.CurlOf(left, !left || !LeftFree(a));
        return KatanaHands.CurlRow(c, line % 2);
    }

    /// <summary>
    /// The other weapons' own fingers (the Sabre's 1.28.0, the Stalingrad's and the hook's 1.29.0): for each of their
    /// editor moves (SabreSlash1 on) and pose, the right hand's index/middle/ring and little/thumb (lines 0, 1) and
    /// the left hand's (2, 3), kept as the change from the usual curl (CurlBaseOf).
    /// </summary>
    internal static readonly Vector3[][][] MoveCurl = MakeMoveCurl(), MoveCurlDefaults = MakeMoveCurl();

    private static Vector3[][][] MakeMoveCurl()
    {
        var all = new Vector3[SabreParry2 - SabreSlash1 + 1][][]; // (1.41.2: up to the hook's throw; 1.5.8: to the last move)
        for (int s = 0; s < all.Length; s++)
        {
            all[s] = new Vector3[EditKeyCount(SabreSlash1 + s)][];
            // (line 4: the blade twist, 1.31.0; 5: the elbow, 6, 7: the sabre in her hand, moved and turned, 1.38.0)
            for (int k = 0; k < all[s].Length; k++) all[s][k] = new Vector3[8];
        }
        // 1.39.0, the user's Sabre (2026-12-08, the Sabre editor): fingers (lines 0, 1: the change from the melee grip's
        // 0.6), blade twist (4), elbow (5) and the sabre in her hand (6 moved, 7 turned); the slashes, the parry swing's
        // contact (its guard's since 1.39.0), the guard and the carry.
        var s1 = all[0];
        s1[0][1] = new Vector3(-0.2f, -0.2f, 0f);
        s1[0][6] = new Vector3(0.0093f, 0.0374f, 0.0051f);
        s1[0][7] = new Vector3(0f, -1.25f, 18.75f);
        s1[1][4] = new Vector3(-8.5f, 0f, 0f);
        s1[1][6] = new Vector3(-0.0018f, 0.0583f, -0.0126f);
        s1[1][7] = new Vector3(15.75f, 34.25f, 13.75f);
        s1[2][6] = new Vector3(0.0066f, 0.0339f, -0.002f);
        s1[2][7] = new Vector3(8.25f, 19.25f, 18.5f);
        s1[3][1] = new Vector3(-0.145f, -0.145f, 0f);
        s1[3][5] = new Vector3(45f, 0f, 0f);
        s1[3][6] = new Vector3(0.0043f, 0.0218f, 0.0073f);
        s1[3][7] = new Vector3(0f, 0f, 20f);
        var s2 = all[1];
        s2[0][6] = new Vector3(0.0017f, 0.0328f, -0.0095f);
        s2[0][7] = new Vector3(0f, 0f, 18.5f);
        s2[1][0] = new Vector3(0.08f, 0.08f, 0.08f);
        s2[1][1] = new Vector3(-0.04f, -0.04f, 0f);
        s2[1][6] = new Vector3(0.0077f, 0.0343f, -0.0043f);
        s2[1][7] = new Vector3(0f, 0f, 23f);
        s2[2][1] = new Vector3(-0.085f, -0.085f, 0f);
        s2[2][6] = new Vector3(0.0036f, 0.0306f, 0.0021f);
        s2[2][7] = new Vector3(0f, 0f, 20f);
        s2[3][0] = new Vector3(0.065f, 0.065f, 0.065f);
        s2[3][5] = new Vector3(83.75f, 0f, 0f);
        s2[3][6] = new Vector3(0.0052f, 0.0372f, -0.0097f);
        s2[3][7] = new Vector3(0f, 0f, 17.5f);
        var pc = all[SabreParry - SabreSlash1][0];
        // 1.39.4, the user's whole parry swing (2026-12-09): contact, sweep, out, settle.
        pc[1] = new Vector3(0.06f, 0.06f, 0f);
        pc[4] = new Vector3(176.4914f, 0f, 0f);
        pc[6] = new Vector3(-0.0007f, 0.0347f, -0.0061f);
        pc[7] = new Vector3(6.5288f, 35.008f, 22.2599f);
        var ps = all[SabreParry - SabreSlash1];
        ps[1][1] = new Vector3(-0.085f, -0.085f, 0f);
        ps[1][6] = new Vector3(0.0052f, 0.0378f, 0.005f);
        ps[1][7] = new Vector3(0f, 0f, 21f);
        ps[2][1] = new Vector3(-0.065f, -0.065f, 0f);
        ps[2][4] = new Vector3(-41.5f, 0f, 0f);
        ps[2][6] = new Vector3(0.0061f, 0.0302f, 0.0031f);
        ps[2][7] = new Vector3(0f, 0f, 22f);
        // 1.5.8: settle as out. Its twist is another number for the same look: the edge it's counted from is another (LeadKeys).
        ps[3][1] = ps[2][1];
        ps[3][4] = new Vector3(51.0818f, 0f, 0f);
        ps[3][6] = ps[2][6];
        ps[3][7] = ps[2][7];
        // 1.5.8, the follow-up parry: the sabre in her hand as in the slashes' last poses.
        foreach (var p2 in all[SabreParry2 - SabreSlash1])
        {
            p2[6] = new Vector3(0.005f, 0.034f, 0f);
            p2[7] = new Vector3(0f, 0f, 20f);
        }
        // The user's (2026-12-26): blade twist and elbow of each pose.
        var pf = all[SabreParry2 - SabreSlash1];
        pf[0][4] = new Vector3(50.25f, 0f, 0f);
        pf[0][5] = new Vector3(-62f, 0f, 0f);
        pf[1][4] = new Vector3(96f, 0f, 0f);
        pf[2][4] = new Vector3(45.75f, 0f, 0f);
        pf[2][5] = new Vector3(76.75f, 0f, 0f);
        pf[3][4] = new Vector3(-58.25f, 0f, 0f);
        pf[3][5] = new Vector3(86.75f, 0f, 0f);
        pf[4][4] = new Vector3(-110f, 0f, 0f);
        // 1.40.2, the user's Stalingrad guard (2026-12-09): her left fingers closed more round the hilt.
        // 1.40.3, the user's Stalingrad slash elbows (2026-12-09).
        var t1 = all[StalSlash1 - SabreSlash1];
        t1[0][5] = new Vector3(0f, 95.5f, 0f);
        t1[1][5] = new Vector3(37.5f, 117f, 0f);
        t1[3][5] = new Vector3(89.75f, 0f, 0f);
        var t2 = all[StalSlash2 - SabreSlash1];
        t2[0][5] = new Vector3(65f, 0f, 0f);
        t2[3][5] = new Vector3(0f, 108.25f, 0f);
        // 1.40.4, the user's Stalingrad slashes (2026-12-09): fingers (lines 0-3, from 0.6 right / 0.4 left) and blade twist (4).
        var u1 = all[StalSlash1 - SabreSlash1];
        u1[0][0] = new Vector3(0.13f, 0.13f, 0.13f);
        u1[0][4] = new Vector3(2.5f, 0f, 0f);
        u1[1][0] = new Vector3(0.165f, 0.165f, 0.165f);
        u1[2][0] = new Vector3(0.15f, 0.15f, 0.15f);
        u1[3][0] = new Vector3(0.115f, 0.115f, 0.115f);
        u1[3][2] = new Vector3(0.275f, 0.275f, 0.275f);
        u1[3][3] = new Vector3(0.19f, 0.19f, 0f);
        var u2 = all[StalSlash2 - SabreSlash1];
        u2[0][0] = new Vector3(0.26f, 0.26f, 0.26f);
        u2[0][2] = new Vector3(0.205f, 0.205f, 0.205f);
        u2[1][2] = new Vector3(0.2f, 0.2f, 0.2f);
        u2[2][0] = new Vector3(0.125f, 0.125f, 0.125f);
        u2[3][2] = new Vector3(0.23f, 0.23f, 0.23f);
        u2[3][3] = new Vector3(0.15f, 0.15f, 0f);
        // 1.40.5, the user's Stalingrad jump attack (2026-12-09): fingers (from 0.6 right / 0.4 left), elbows (5).
        var u3 = all[StalJump - SabreSlash1];
        u3[0][0] = new Vector3(0.135f, 0.135f, 0.135f);
        u3[0][2] = new Vector3(0.2f, 0.2f, 0.2f);
        u3[0][3] = new Vector3(0.135f, 0.135f, 0f);
        u3[0][5] = new Vector3(-41.5f, 19.5f, 0f);
        u3[1][0] = new Vector3(0.155f, 0.155f, 0.155f);
        u3[1][2] = new Vector3(0.175f, 0.175f, 0.175f);
        u3[1][3] = new Vector3(0.1f, 0.1f, 0f);
        u3[2][0] = new Vector3(0.17f, 0.17f, 0.17f);
        u3[2][2] = new Vector3(0.32f, 0.32f, 0.32f);
        u3[2][3] = new Vector3(0.2f, 0.2f, 0f);
        u3[2][5] = new Vector3(27.5f, 0f, 0f);
        u3[3][0] = new Vector3(0.13f, 0.13f, 0.13f);
        u3[3][2] = new Vector3(0.3f, 0.3f, 0.3f);
        u3[3][3] = new Vector3(0.19f, 0.19f, 0f);
        // 1.41.1, the user's hook (2026-12-09): right fingers (from 0.6), the hook in her hand (6 moved, 7 turned), per pose;
        // at rest also its blade twist (4).
        var h1 = all[HookSlash1 - SabreSlash1];
        h1[0][0] = new Vector3(0.11f, 0.11f, 0.11f);
        h1[0][6] = new Vector3(0.0258f, 0.024f, -0.0082f);
        h1[0][7] = new Vector3(0f, 0f, 16.75f);
        h1[1][0] = new Vector3(0.095f, 0.095f, 0.095f);
        h1[1][6] = new Vector3(0.0206f, 0.0316f, -0.0086f);
        h1[1][7] = new Vector3(0f, 0f, 23.75f);
        h1[2][0] = new Vector3(0.125f, 0.125f, 0.125f);
        h1[2][1] = new Vector3(0.08f, 0.08f, 0f);
        h1[2][6] = new Vector3(0.0205f, 0.0148f, -0.0102f);
        h1[2][7] = new Vector3(0f, 0f, 27.5f);
        h1[3][0] = new Vector3(0.12f, 0.12f, 0.12f);
        h1[3][1] = new Vector3(0.02f, 0.02f, 0f);
        h1[3][6] = new Vector3(0.0216f, 0.025f, -0.0167f);
        h1[3][7] = new Vector3(0f, 0f, 25.25f);
        var h2 = all[HookSlash2 - SabreSlash1];
        h2[0][0] = new Vector3(0.13f, 0.13f, 0.13f);
        h2[0][6] = new Vector3(0.0153f, 0.03f, -0.0154f);
        h2[0][7] = new Vector3(0f, 0f, 21.5f);
        h2[1][0] = new Vector3(0.13f, 0.13f, 0.13f);
        h2[1][6] = new Vector3(0.0325f, 0.0137f, -0.0134f);
        h2[1][7] = new Vector3(0f, 0f, 26.5f);
        h2[2][0] = new Vector3(0.1f, 0.1f, 0.1f);
        h2[2][6] = new Vector3(0.0221f, 0.0303f, -0.0136f);
        h2[2][7] = new Vector3(0f, 0f, 28f);
        h2[3][6] = new Vector3(0.0226f, 0.0085f, -0.0221f);
        h2[3][7] = new Vector3(0f, 0f, 26.25f);
        var hr = all[HookRest - SabreSlash1][0];
        hr[0] = new Vector3(0.07f, 0.07f, 0.07f);
        hr[4] = new Vector3(-18.25f, 0f, 0f);
        var sg = all[StalGuard - SabreSlash1][0];
        sg[0] = new Vector3(0.15f, 0.15f, 0.15f); // (1.40.4: her right fingers closed more)
        sg[2] = new Vector3(0.24f, 0.24f, 0.24f);
        sg[3] = new Vector3(0.22f, 0.22f, 0f);
        var gd = all[SabreGuard - SabreSlash1][0];
        gd[1] = new Vector3(-0.195f, -0.195f, 0f);
        gd[4] = new Vector3(111f, 0f, 0f);
        var cy = all[SabreCarry - SabreSlash1][0];
        cy[1] = new Vector3(-0.29f, -0.29f, 0f);
        cy[4] = new Vector3(61f, 0f, 0f);
        return all;
    }

    /// <summary>The Sabre's carry: its blade twist in her hand (degrees round its length, the Sabre editor's, 1.32.0).</summary>
    internal static float CarryTwist => MoveCurl[SabreCarry - SabreSlash1][0][4].x;

    /// <summary>(1.41.0) The hook's carry: its blade twist in her hand.</summary>
    internal static float HookCarryTwist => MoveCurl[HookRest - SabreSlash1][0][4].x;

    /// <summary>The Sabre's guard: its blade twist in her hand (1.33.0).</summary>
    internal static float GuardTwist => MoveCurl[SabreGuard - SabreSlash1][0][4].x;

    /// <summary>A move of the Sword of Stalingrad's (both hands on its hilt).</summary>
    internal static bool StalMove(int a) => a >= StalSlash1 && a <= StalGuard || a == StalHold;

    /// <summary>(1.40.1) The Stalingrad's stance's fingers: lines 0-3 as MoveCurl's (the change from CurlBaseOf).</summary>
    // 1.40.2: the user's (2026-12-09): her left fingers closed round the hilt more.
    internal static readonly Vector3[] StalHoldCurl = MakeStalHoldCurl(), StalHoldCurlDefaults = MakeStalHoldCurl();

    private static Vector3[] MakeStalHoldCurl() => new[]
    {
        Vector3.zero, Vector3.zero, new Vector3(0.265f, 0.265f, 0.265f), new Vector3(0.195f, 0.195f, 0f),
    };

    /// <summary>(1.40.2) The Stalingrad's stance's elbows (degrees round the shoulder-hand line, x right, y left; + = out).</summary>
    internal static readonly Vector3 StalHoldElbowsDefault = Vector3.zero;
    internal static Vector3 StalHoldElbows = StalHoldElbowsDefault;

    /// <summary>(1.40.2) The Stalingrad's elbows in this frame's pose (the combo's), x right, y left.</summary>
    internal static bool PoseStalElbows(out Vector3 elbows)
    {
        bool on = _curlFrame == Time.frameCount && Block.TwoHandedDrawn;
        elbows = on ? _curl.Elbows : Vector3.zero;
        return on;
    }

    /// <summary>(1.40.2) The Stalingrad's guard's elbows.</summary>
    internal static Vector3 StalGuardElbows => MoveCurl[StalGuard - SabreSlash1][0][5];

    /// <summary>
    /// The usual curl a finger line of move a counts from: the melee grip (Flexible Finger Bones') for the right hand; for the left
    /// the support grip on the Stalingrad's hilt, a fist on the Sabre's in its stab, else open.
    /// </summary>
    internal static Vector3 CurlBaseOf(int a, int line) => line switch
    {
        0 => new Vector3(Plugin.MeleeIndex.Value, Plugin.MeleeFingers.Value, Plugin.MeleeFingers.Value),
        1 => new Vector3(Plugin.MeleeFingers.Value, Plugin.MeleeThumb.Value, 0f),
        2 => StalMove(a) ? new Vector3(Plugin.SupportIndex.Value, Plugin.SupportFingers.Value, Plugin.SupportFingers.Value)
           : a == SabreStab ? new Vector3(Fist(Plugin.SupportIndex.Value), Fist(Plugin.SupportFingers.Value), Fist(Plugin.SupportFingers.Value)) : Vector3.zero,
        _ => StalMove(a) ? new Vector3(Plugin.SupportFingers.Value, Plugin.SupportThumb.Value, 0f)
           : a == SabreStab ? new Vector3(Fist(Plugin.SupportFingers.Value), Fist(Plugin.SupportThumb.Value), 0f) : Vector3.zero,
    };

    private static float Fist(float grip) => Math.Max(grip, StabFist); // (as Fingers has it round the Sabre's thin hilt)

    /// <summary>
    /// This frame's fingers of the Sabre, the Stalingrad or the hook (changes from the usual curl) added to
    /// <paramref name="into"/> (index, middle, ring, little, thumb): the posed move's (a slash, the parry swing, the
    /// jump attack, the spin cut); else the guard's while it's up; else the Sabre's carry as far as she carries it, or
    /// the hook's at rest. In the editor its picked guard, carry or rest.
    /// </summary>
    internal static void AddMoveCurl(bool left, float[] into)
    {
        Vector3 a, b;
        if (_curlFrame == Time.frameCount)
        {
            a = left ? _curl.CurlL : _curl.CurlR;
            b = left ? _curl.CurlL2 : _curl.CurlR2;
        }
        else
        {
            int m = -1;
            float w = 1f;
            bool ed = KatanaEditor.Open;
            Vector3[] c = null;
            if (Block.SabreInHand)
            {
                if (ed && (EditAttack == SabreGuard || EditAttack == SabreCarry)) m = EditAttack;
                else if (Block.Blocking) m = SabreGuard;
                else
                {
                    m = SabreCarry;
                    w = Carry.Amount;
                }
            }
            else if (Block.TwoHandedDrawn)
            {
                if ((ed && EditAttack == StalGuard) || Block.Blocking) m = StalGuard;
                else c = StalHoldCurl; // (1.40.1: its stance's)
            }
            else if (Block.HookDrawn) m = HookRest;
            if (m < 0 && c is null) return;
            c ??= MoveCurl[m - SabreSlash1][0];
            a = c[left ? 2 : 0] * w;
            b = c[left ? 3 : 1] * w;
        }
        into[0] += a.x;
        into[1] += a.y;
        into[2] += a.z;
        into[3] += b.x;
        into[4] += b.y;
    }

    private static void PoseCurlInto(int move, int at, ref Key key)
    {
        if (move >= SabreSlash1 && !KatanaPosed(move)) // (1.28.0: the Sabre's, 1.29.0 the Stalingrad's and the hook's; fingers only)
        {
            if (move > HookRest && move is not (HookCharge or HookThrow or SabreParry2)) return;
            var sk = MoveCurl[move - SabreSlash1];
            var sc = sk[Math.Clamp(at, 0, sk.Length - 1)];
            key.CurlR = sc[0];
            key.CurlR2 = sc[1];
            key.CurlL = sc[2];
            key.CurlL2 = sc[3];
            key.Elbows = new Vector3(sc[5].x, sc[5].y, 0f); // (y: the Stalingrad's left elbow, 1.40.2)
            key.SGrip = sc[6];
            key.SGripTurn = sc[7];
            return;
        }
        Vector3[] c;
        if (KatanaPosed(move)) c = PosedLines(move, at); // (1.43.0: the Katana's guard, 1.5.8: its parries)
        else
        {
            if (move < 0 || move >= EditMoves) return;
            var keys = PoseCurl[move];
            c = keys[Math.Clamp(at, 0, keys.Length - 1)];
        }
        key.CurlR = c[0];
        key.CurlR2 = c[1];
        key.CurlL = c[2];
        key.CurlL2 = c[3];
        key.RTurn = c[4];
        key.LPlace = c[5];
        key.LTurn = c[6];
        key.Elbows = c[7];
        key.Rolls = c[8];
        key.SheathPlace = c[9];
        key.SheathTurn = c[10];
        key.Glue = c[12].x;
    }

    /// <summary>
    /// The editor's line (4 and up) of a combo move as a line of PoseCurl: rows 4-6 = right hand turn, left hand
    /// place, left hand turn (lines 4-6); 7-8 = elbows and forearm rolls (lines 7-8); rows 9-12 = the fingers
    /// (lines 0-3); rows 13-14 = the sheath's place and turn (lines 9-10); row 15 = the blade's twist (line 11).
    /// </summary>
    internal static int PoseLine(int row) => row <= 8 ? row : row <= 12 ? row - 9 : row - 4;

    /// <summary>A line of a key that counts: at the sheath, her hand and the blade go where the sheath is.</summary>
    internal static bool EditRowUsed(int a, int k, int row) => !(a == EditSheathe && (row == 16 || k == NotoAtSheath && (row < 2 || row == 15)));

    /// <summary>The editor shows this move (0..3 = attacks 1 to 4, then EditSheathe, EditDash); -1 = the editor isn't open.</summary>
    internal static int EditAttack = -1;

    /// <summary>The key shown (0 = the first of the move).</summary>
    internal static int EditKey = 3;

    /// <summary>Seconds (real time) into the editor's slowed replay of the move; below 0 = not playing.</summary>
    internal static float EditPlay = -1f;

    // The replay: from the ready hold into the wind-up, the cut, then its end held (seconds, real time).
    private const float EditWind = 0.6f, EditCut = 0.9f, EditHold = 0.8f, EditNoto = 1.5f;
    private static int _editFrame = -1;

    /// <summary>The combo's step of the Katana's attack a (attack 1 is DrawStep, then 0, 1 and KatanaLastStep).</summary>
    private static int AttackStep(int a) => a <= 0 ? DrawStep : a == 1 ? 0 : a == 2 ? 1 : KatanaLastStep;

    private static int Index(int a, int k) => AttackStep(a) * 4 + Math.Clamp(k, 0, 3);

    /// <summary>
    /// (1.39.1) The Sabre's parry contact is the guard's pose (the editor shows the guard's numbers on its lines); off = a
    /// pose of its own (ParryKeys[0] and its MoveCurl lines), which the editor starts as the guard's (ContactFromGuard).
    /// </summary>
    internal static bool ParryFromGuard = false; // (1.39.4: the user's own contact is the mod's own)
    internal const bool ParryFromGuardDefault = false;

    /// <summary>Key k of move a as the editor shows it: the parry's contact while it is the guard's (and as the mod's own).</summary>
    private static BodyKey EditKeyShown(int a, int k, bool defaults = false) =>
        a == SabreParry && k <= 0 && !defaults && ParryFromGuard ? GuardContactKey() : EditKeyAt(a, k, defaults);

    private static BodyKey EditKeyAt(int a, int k, bool defaults = false)
    {
        if (a == KatanaGuardMove) return defaults ? KatanaGuardDefault : KatanaGuardKeyNow; // (1.43.0)
        if (a == SabreSlash1 || a == SabreSlash2)
        {
            int i = (a - SabreSlash1) * 4 + Math.Clamp(k, 0, 3);
            return defaults ? SabreDefaults[i] : Hits[i];
        }
        if (a >= StalSlash1 && a <= StalJump)
        {
            int i = (a - StalSlash1) * 4 + Math.Clamp(k, 0, 3);
            return defaults ? TwoHandedDefaults[i] : TwoHandedHits[i];
        }
        if (a == StalSpin) return k <= 0 ? (defaults ? SpinWindDefault : SpinWind) : (defaults ? SpinOutDefault : SpinOut);
        if (a == HookSlash1 || a == HookSlash2)
        {
            int i = (a - HookSlash1) * 4 + Math.Clamp(k, 0, 3);
            return defaults ? HookDefaults[i] : HookHits[i];
        }
        if (a == HookCharge) return defaults ? HookHoldDefault : HookHoldKey; // (1.41.2)
        if (a == HookThrow) return defaults ? HookThrowDefault : HookThrowKey;
        if (a == SabreParry) return defaults ? ParryDefaults[Math.Clamp(k, 0, 3)] : ParryKeys[Math.Clamp(k, 0, 3)];
        if (a == SabreParry2) return (defaults ? Parry2Defaults : Parry2Keys)[Math.Clamp(k, 0, 4)]; // (1.5.8)
        if (a == KatanaParry) return (defaults ? KatanaParryDefaults : KatanaParryKeys)[Math.Clamp(k, 0, 3)];
        if (a == KatanaParry2) return (defaults ? KatanaParry2Defaults : KatanaParry2Keys)[Math.Clamp(k, 0, 4)];
        if (a == EditSheathe)
            return k <= 0 ? (defaults ? NotoSideDefault : NotoSide)
                 : k < NotoAtSheath ? (defaults ? NotoMidDefaults[k - 1] : NotoMid[k - 1])
                 : (defaults ? KatanaDefaults[DrawStep * 4] : KatanaHits[DrawStep * 4]);
        if (a == EditDash)
            return k < 4 ? (defaults ? DashDefaults[Math.Max(0, k)] : DashKeys[Math.Max(0, k)])
                         : (defaults ? DashSettleDefault : DashSettle);
        if (a <= 0 && k <= 0) return defaults ? RiseWindDefault : RiseWind;
        return defaults ? KatanaDefaults[Index(a, k)] : KatanaHits[Index(a, k)];
    }

    private static void SetEditKeyAt(int a, int k, in BodyKey b)
    {
        if (a == KatanaGuardMove) // (1.43.0)
        {
            KatanaGuardKeyNow = b;
            return;
        }
        if (a == SabreSlash1 || a == SabreSlash2)
        {
            Hits[(a - SabreSlash1) * 4 + Math.Clamp(k, 0, 3)] = b;
            return;
        }
        if (a >= StalSlash1 && a <= StalJump)
        {
            TwoHandedHits[(a - StalSlash1) * 4 + Math.Clamp(k, 0, 3)] = b;
            return;
        }
        if (a == StalSpin)
        {
            if (k <= 0) SpinWind = b;
            else SpinOut = b;
            return;
        }
        if (a == HookSlash1 || a == HookSlash2)
        {
            HookHits[(a - HookSlash1) * 4 + Math.Clamp(k, 0, 3)] = b;
            return;
        }
        if (a == HookCharge) // (1.41.2)
        {
            HookHoldKey = b;
            return;
        }
        if (a == HookThrow)
        {
            HookThrowKey = b;
            return;
        }
        if (a == SabreParry)
        {
            ParryKeys[Math.Clamp(k, 0, 3)] = b;
            return;
        }
        if (a == SabreParry2) // (1.5.8)
        {
            Parry2Keys[Math.Clamp(k, 0, 4)] = b;
            return;
        }
        if (a == KatanaParry)
        {
            KatanaParryKeys[Math.Clamp(k, 0, 3)] = b;
            return;
        }
        if (a == KatanaParry2)
        {
            KatanaParry2Keys[Math.Clamp(k, 0, 4)] = b;
            return;
        }
        if (a == EditSheathe)
        {
            if (k <= 0) NotoSide = b;
            else if (k < NotoAtSheath) NotoMid[k - 1] = b;
            else KatanaHits[DrawStep * 4] = b;
        }
        else if (a == EditDash)
        {
            if (k < 4) DashKeys[Math.Max(0, k)] = b;
            else DashSettle = b;
        }
        else if (a <= 0 && k <= 0) RiseWind = b;
        else KatanaHits[Index(a, k)] = b;
    }

    /// <summary>
    /// A line of key k of move a: 0 her hand (metres from her right shoulder, in her turned chest: x right, y up,
    /// z forward), 1 where the blade points (in her view, or her body for the Katana: UseFrame; length 1), 2 her body (turn right, lean forward, degrees;
    /// z unused), 3 her weight (forward, down, to the right, metres). The mod's own with defaults.
    /// </summary>
    internal static Vector3 EditValue(int a, int k, int row, bool defaults = false)
    {
        var b = EditKeyShown(a, k, defaults);
        return row switch
        {
            0 => b.Hand,
            1 => b.Blade,
            2 => new Vector3(b.Twist, b.Lean, 0f),
            _ => new Vector3(b.Lunge, b.Dip, b.Side),
        };
    }

    internal static void SetEditValue(int a, int k, int row, Vector3 v)
    {
        var b = EditKeyAt(a, k);
        var hand = row == 0 ? v : b.Hand;
        var blade = row == 1 && v.sqrMagnitude > 1e-6f ? v : b.Blade; // (the key makes it length 1)
        float twist = row == 2 ? v.x : b.Twist, lean = row == 2 ? v.y : b.Lean;
        var w = row == 3 ? v : new Vector3(b.Lunge, b.Dip, b.Side);
        SetEditKeyAt(a, k, new BodyKey(twist, lean, hand.x, hand.y, hand.z, blade.x, blade.y, blade.z, w.x, w.y, w.z));
    }

    /// <summary>The frame the blade's numbers are counted in, in the world (her view, or her body: UseFrame); null without
    /// the camera pivot.</summary>
    internal static Quaternion? EditViewFrame()
    {
        var cp = Refs.Cam;
        if (!Util.Alive(cp)) return null;
        var slot = cp.WeaponSlot;
        if (!Util.Alive(slot) || !Util.Alive(slot.parent)) return null;
        // (1.5.8: with her hips' turn, which the weapons' parent has already: a drag went up to 33 degrees beside the mouse.)
        return _bodyFramed ? Swing.HipTurn * _bodyWorld : slot.parent.rotation * _eyeRot;
    }

    /// <summary>Key k of move a's hand numbers in the world: her view turned with her chest (as ToKey turns them).</summary>
    internal static Quaternion? EditHandFrame(int a, int k)
    {
        if (a == SabreStab) return StabHandFrame(k); // (1.5.8)
        var view = EditViewFrame();
        if (view is null) return null;
        var key = EditKeyShown(a, k);
        float twist = (key.Twist - Plugin.StanceNow - _chestYaw) * Math.Max(0f, Plugin.BodyTurn.Value);
        return view.Value * Quaternion.AngleAxis(key.Twist - twist * HipShare, _upV);
    }

    /// <summary>Key k of move a as a pose.</summary>
    private static Key EditPoseKey(int a, int k)
    {
        if (a == KatanaGuardMove) return KatanaGuardPose(); // (1.43.0)
        if (a == SabreStab) return ToKey(StabNow(StabAt(k))); // (1.5.8)
        if (a == SabreSlash1 || a == SabreSlash2) return ToKey(Hits, (a - SabreSlash1) * 4, Math.Clamp(k, 0, 3));
        if (a == SabreParry) // (1.39.0: the contact is the guard; 1.39.1: unless it has a pose of its own)
            return k <= 0 && ParryFromGuard ? SabreGuardKey() : ToKey(ParryKeys, 0, Math.Clamp(k, 0, 3));
        if (a == SabreParry2) return ToKey(Parry2Keys, 0, Math.Clamp(k, 0, 4)); // (1.5.8)
        if (a == KatanaParry) return ToKey(KatanaParryKeys, 0, Math.Clamp(k, 0, 3));
        if (a == KatanaParry2) return ToKey(KatanaParry2Keys, 0, Math.Clamp(k, 0, 4));
        if (a >= StalSlash1 && a <= StalJump) return ToKey(TwoHandedHits, (a - StalSlash1) * 4, Math.Clamp(k, 0, 3));
        if (a == StalSpin) return k <= 0 ? SpinWindKey() : SpinOutKey();
        if (a == HookSlash1 || a == HookSlash2) return ToKey(HookHits, (a - HookSlash1) * 4, Math.Clamp(k, 0, 3));
        if (a == HookCharge) return ToKey(HookHoldKey, HookHoldEdge, HookCharge, 0); // (1.41.2)
        if (a == HookThrow) return ToKey(HookThrowKey, HookThrowEdge, HookThrow, 0);
        if (a == EditSheathe)
        {
            if (k >= NotoAtSheath)
            {
                _inSheathFrame = Time.frameCount;
                return SheathKey();
            }
            // (1.21.0) As putting it away has them: from where the tip reaches the sheath's mouth, along the sheath.
            var pose = NotoPath(NotoSideKey(), Math.Max(0, k), out bool inSheath); // (1.43.8: within reach, aimed)
            if (inSheath) _inSheathFrame = Time.frameCount;
            return pose;
        }
        if (a == EditDash)
            return k < 4 ? ToKey(DashKeys, 0, Math.Max(0, k)) : ToKey(DashSettle, DashKeys[3].Blade - DashKeys[2].Blade, EditDash, 4);
        return a <= 0 && k <= 0 ? RiseWindKey() : ToKey(KatanaHits, AttackStep(a) * 4, Math.Clamp(k, 0, 3));
    }

    // (1.5.8) The replay has come to where she lets the sabre down in the game: the seconds that takes, slowed like the replay.
    private static float _editDown;

    /// <summary>The editor's pose: the picked key held, or the move replayed slowly.</summary>
    private static Key EditPose(in Key rest)
    {
        _editDown = 0f;
        int a = EditAttack >= SabreSlash1 ? EditAttack : Math.Clamp(EditAttack, 0, EditMoves - 1);
        if (EditPlay >= 0f)
        {
            if (_editFrame != Time.frameCount)
            {
                _editFrame = Time.frameCount;
                EditPlay += Time.unscaledDeltaTime;
            }
            if (EditReplay(a, rest, EditPlay, out var played)) return played;
            EditPlay = -1f;
        }
        return EditPoseKey(a, Math.Min(EditKey, EditKeyCount(a) - 1));
    }

    /// <summary>The move at t seconds into its slowed replay; false once it's over.</summary>
    private static bool EditReplay(int a, in Key rest, float t, out Key pose)
    {
        pose = default;
        t *= SpeedOf(a); // (the move's own speed, 1.24.0)
        if (a == SabreStab) return StabReplay(rest, t, out pose); // (1.5.8)
        if (a == KatanaGuardMove) // (1.43.0) from the ready hold up into the guard (slowed), then held
        {
            pose = Blend(rest, EditPoseKey(a, 0), Ease(Math.Min(1f, t / EditWind)));
            return t < EditWind + EditHold;
        }
        if (a is HookCharge or HookThrow) // (1.41.2) into the whirl, held, the throw, held (three times as slow)
        {
            Key hold = EditPoseKey(HookCharge, 0), thrown = EditPoseKey(HookThrow, 0);
            float inT = HookToHold * 3f, outT = HookToThrow * 3f;
            if (t < inT) pose = Blend(rest, hold, Ease(t / inT));
            else if (t < inT + 1f) pose = hold;
            else if (t < inT + 1f + outT)
            {
                float k = (t - inT - 1f) / outT;
                pose = Blend(hold, thrown, 1f - (1f - k) * (1f - k) * (1f - k));
            }
            else pose = thrown;
            return t < inT + outT + 2f;
        }
        if (a is SabreParry or SabreParry2 || KatanaParryMove(a))
        {
            // The parry swing as in game (ParryPath), at 40% (it's over in under a second), from and back to rest; the
            // follow-up (1.5.8) from where the first swing ends, shown a moment first. The Katana's from and back to its guard.
            t *= 0.4f;
            bool second = a is SabreParry2 or KatanaParry2, katana = KatanaParryMove(a);
            var home = katana ? KatanaGuardPose() : rest;
            var from = home;
            if (second)
            {
                from = EditPoseKey(katana ? KatanaParry : SabreParry, 3);
                t = Math.Max(0f, t - 0.12f);
            }
            pose = ParryPath(second, from, home, t);
            if (!katana && t >= ParryOut(second)) _editDown = (0.15f + ParryBack0) / 0.4f;
            return t < ParryOut(second) + 0.15f + ParryBack0 + 0.2f;
        }
        if (a == StalSpin)
        {
            // The spin cut without the turn: into its wind-up, the sword brought out level, held there.
            Key w = EditPoseKey(a, 0), o = EditPoseKey(a, 1);
            if (t < EditWind)
            {
                pose = Blend(rest, w, Ease(t / EditWind));
                return true;
            }
            t -= EditWind;
            if (t < EditCut)
            {
                pose = Blend(w, o, Ease(t / EditCut));
                return true;
            }
            pose = o;
            return t - EditCut < EditHold;
        }
        if (a == EditSheathe)
        {
            // As Noto: round to her left side, through the poses between to just short of the sheath, and in.
            if (t < EditNoto)
            {
                if (t < EditNoto * 0.5f) _editNotoLogged = false;
                pose = NotoPose(rest, t / EditNoto);
                return true;
            }
            if (!_editNotoLogged)
            {
                _editNotoLogged = true;
                LogNoto("the editor's Play");
            }
            pose = SheathKey();
            _inSheathFrame = Time.frameCount;
            return t < EditNoto + EditHold;
        }
        int n = EditKeyCount(a);
        var hit = new Hit { Wind = EditPoseKey(a, 0), Start = EditPoseKey(a, 1), Mid = EditPoseKey(a, 2), End = EditPoseKey(a, 3) };
        if (t < EditWind)
        {
            pose = Blend(rest, hit.Wind, Ease(t / EditWind));
            return true;
        }
        t -= EditWind;
        if (t < EditCut)
        {
            pose = Strike(hit.Wind, hit, t / EditCut);
            return true;
        }
        t -= EditCut;
        if (a == EditDash && n > 4)
        {
            // The dash cut settles while held.
            pose = Blend(hit.End, EditPoseKey(a, 4), Ease(Math.Min(1f, t / EditHold)));
            return t < EditHold * 1.5f;
        }
        if (a is SabreSlash1 or SabreSlash2 or HookSlash1 or HookSlash2)
        {
            // (1.39.0) Then its settle: the end held, then back to her usual hold (both twice as long, slowed like the cut).
            var st = SabreSettle[SettleIndex(a)];
            float hold = st.x * 2f, back = Math.Max(0.05f, st.y) * 2f;
            pose = t < hold ? hit.End : Blend(hit.End, rest, Ease(Math.Min(1f, (t - hold) / back)));
            if (t >= hold) _editDown = DownAfterCut(SettleIndex(a)) * 2f / SpeedOf(a);
            return t < hold + DownAfterCut(SettleIndex(a)) * 2f + 0.3f;
        }
        pose = hit.End;
        return t < EditHold;
    }
}
