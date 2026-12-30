using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// What the Katana editor's attack mode can change (KatanaEditor): every "move", its poses and each pose's lines.
/// Moves 0..5 are the combo's poses (ComboEdit.cs: the four attacks, putting it away, the dash cut); then the ready
/// hold (Combo.ReadyHandNow / ReadyTurnNow), the grip on the hilt and the sheathed idle (KatanaHands).
/// </summary>
internal static class KatanaMoves
{
    public const int Ready = 6, Grip = 7, Idle = 8, Stowed = 9, KatanaCount = 10, Count = 42;
    // (1.5.8: last, from 34 on, those of enemies who fight with a sword: NpcMoves.)
    // (1.43.0) The Katana's guard (the block key's hanging guard): an attack pose's lines, one pose; (1.5.8) and its two
    // perfect-parry swings, last.
    public const int Guard = Combo.KatanaGuardMove, Parry = Combo.KatanaParry, Parry2 = Combo.KatanaParry2;
    // (1.26.0) Then the Sabre's (with the Sabre in her hands): its two slashes, the parry swing, the guard, the carry.
    // (1.29.0) Then the Sword of Stalingrad's: two slashes, the jump attack, the spin cut, the guard; and the hook's:
    // two slashes, its fingers at rest.
    public const int SabreFirst = Combo.SabreSlash1, SabreCount = 5, StalFirst = Combo.StalSlash1, StalCount = 5,
                     HookFirst = Combo.HookSlash1, HookCount = 3;

    /// <summary>Whose moves: the Katana's (its sheath's too), the Sabre's, the Sword of Stalingrad's or the hook's; or Iskander's.</summary>
    public enum Weapon { Katana, Sabre, Stalingrad, Hook, Iskander }

    // (1.34.0: then "At her hip" of the Sabre (23) and of the hook (24). 1.5.8: last, the Sabre's stab (30) and its follow-up parry (31).)
    public static Weapon WeaponOf(int a) => NpcMoves.Is(a) ? Weapon.Iskander : a is Combo.StalBack or Combo.StalHold ? Weapon.Stalingrad : a < SabreFirst || Combo.KatanaPosed(a) ? Weapon.Katana : a < StalFirst || a is Combo.SabreHip or Combo.SabreStab or Combo.SabreParry2 ? Weapon.Sabre
                                          : a < HookFirst ? Weapon.Stalingrad : Weapon.Hook;

    private static readonly int[] KatanaMoveList = { 0, 1, 2, 3, 4, 5, Guard, Parry, Parry2, 6, 7, 8, 9 }, SabreMoveList = { 10, 11, 12, 13, 14, Combo.SabreHip, Combo.SabreStab, Combo.SabreParry2 },
        StalMoveList = { 15, 16, 17, 18, 19, Combo.StalBack, Combo.StalHold }, HookMoveList = { 20, 21, 22, Combo.HookHip, Combo.HookCharge, Combo.HookThrow },
        IskanderMoveList = { NpcMoves.First + NpcMoves.Slash1, NpcMoves.First + NpcMoves.Slash2, NpcMoves.First + NpcMoves.Guard, NpcMoves.First + NpcMoves.Stance,
                             NpcMoves.First + NpcMoves.Slam, NpcMoves.First + NpcMoves.Stab, NpcMoves.First + NpcMoves.Shotgun, NpcMoves.First + NpcMoves.Reload };

    /// <summary>A weapon's moves, in the editor's order (Shift+1.. picks them).</summary>
    public static int[] MovesOf(Weapon w) => w switch
    {
        Weapon.Sabre => SabreMoveList, Weapon.Stalingrad => StalMoveList, Weapon.Hook => HookMoveList, Weapon.Iskander => IskanderMoveList,
        _ => KatanaMoveList,
    };

    /// <summary>(1.43.0) The Katana editor's two lines of moves: the combo's (and its guard), then the parries (1.5.8) and the holds.</summary>
    public static readonly int[] KatanaAttackLine = { 0, 1, 2, 3, 4, 5, Guard }, KatanaHoldLine = { Parry, Parry2, Ready, Grip, Idle, Stowed };

    /// <summary>The Sabre's keyed moves (its slashes and parry swings), with per-pose elbow and grip lines (1.38.0).</summary>
    public static bool SabreKeyed(int a) => a >= Combo.SabreSlash1 && a <= Combo.SabreParry || a == Combo.SabreParry2;

    /// <summary>(1.41.0) The Sabre's keyed moves and the hook's slashes: per-pose elbow, in-hand place/turn, settle.</summary>
    public static bool SabreLike(int a) => SabreKeyed(a) || a is Combo.HookSlash1 or Combo.HookSlash2;

    /// <summary>(1.41.2) The hook's cord moves: its charge (whirling) and the throw, one pose each.</summary>
    public static bool HookArmMove(int a) => a is Combo.HookCharge or Combo.HookThrow;

    /// <summary>A move with per-pose elbow and in-hand lines.</summary>
    public static bool PoseGrip(int a) => SabreLike(a) || HookArmMove(a);

    /// <summary>Where it hangs at her hip (1.34.0).</summary>
    public static bool IsHip(int a) => a is Combo.SabreHip or Combo.HookHip or Combo.StalBack; // (1.35.0: + on her back)

    /// <summary>The editor has something to show for move a: the weapon in her hands, or (at her hip) its copy there.</summary>
    public static bool Shows(int a) => IsHip(a) ? Hip.Showing(a) || InHand(a) : InHand(a);

    /// <summary>That weapon is in her hands.</summary>
    public static bool InHand(Weapon w) => w switch
    {
        Weapon.Sabre => Block.SabreInHand, Weapon.Stalingrad => Block.TwoHandedDrawn, Weapon.Hook => Block.HookDrawn, Weapon.Iskander => NpcMelee.EditShows,
        _ => Block.KatanaInHand,
    };
    public static bool InHand(int a) => InHand(WeaponOf(a));

    /// <summary>The weapon other than the Katana in her hands, if any.</summary>
    public static Weapon? OtherInHand => Block.SabreInHand ? Weapon.Sabre : Block.TwoHandedDrawn ? Weapon.Stalingrad : Block.HookDrawn ? Weapon.Hook : null;

    public static string WeaponName(Weapon w) => w switch
    {
        Weapon.Sabre => "the Sabre", Weapon.Stalingrad => "the Sword of Stalingrad", Weapon.Hook => "the hook", Weapon.Iskander => "his sword",
        _ => "the Katana",
    };

    /// <summary>A move of body keys (hand, blade, body, weight in every pose).</summary>
    public static bool HasKeys(int a) => a < Combo.EditMoves || SabreKeyed(a)
                                         || (a >= Combo.StalSlash1 && a <= Combo.StalSpin) || a == Combo.HookSlash1 || a == Combo.HookSlash2 || HookArmMove(a) || Combo.KatanaPosed(a) || a == Combo.SabreStab || NpcMoves.Is(a);

    /// <summary>A move with its own speed line (the slashes and the Sabre's parry swings; the jump attack and the spin keep their timing).</summary>
    public static bool HasSpeed(int a) => NpcMoves.Is(a) ? NpcMoves.HasSpeed(a) : HasKeys(a) && a != Combo.StalJump && !HookArmMove(a) && a != Guard && a != Combo.SabreStab; // (1.43.5: + the spin cut)

    public static readonly string[] Names =
        { "1 Rising", "2 Diag.", "3 L>R", "4 R>L", "Sheathing", "Dash cut", "Ready hold", "Grip", "Sheathed idle", "Not equipped",
          "1 L>R slash", "2 R>L slash", "3 Parry 1", "4 Guard", "5 Carry",
          "1 R>L slash", "2 L>R slash", "3 Jump attack", "4 Spin cut", "5 Guard",
          "1 Down-right", "2 Down-left", "3 At rest", "6 At her hip", "4 At her hip", "6 On her back", "7 Stance", "5 Charge", "6 Throw", "Guard", "7 Stab", "8 Parry 2", "Parry 1", "Parry 2",
          "1 R>L slash", "2 L>R slash", "3 Guard", "4 Stance", "5 Jump attack", "6 Stab", "7 Shotgun", "8 Reload" };

    /// <summary>The move's name in the file.</summary>
    public static readonly string[] Ids = { "attack1", "attack2", "attack3", "attack4", "sheathe", "dash", "ready", "grip", "idle", "stowed", "sabre1", "sabre2", "sabreparry", "sabreguard", "sabrecarry",
                                                 "stal1", "stal2", "staljump", "stalspin", "stalguard", "hook1", "hook2", "hookrest",
                                                 "sabrehip", "hookhip", "stalback", "stalhold", "hookcharge", "hookthrow", "guard", "sabrestab", "sabreparry2", "parry", "parry2",
                                                 "iskander1", "iskander2", "iskanderguard", "iskanderstance", "iskanderjump", "iskanderstab", "iskandershotgun", "iskanderreload" };

    private static readonly string[] CutKeyIds = { "wind", "start", "middle", "end" };
    private static readonly string[][] KeyIdTable =
    {
        CutKeyIds, CutKeyIds, CutKeyIds, CutKeyIds,
        new[] { "side", "swing", "over", "sheath" },
        new[] { "stance", "start", "middle", "end", "settle" },
        new[] { "hold" },
        new[] { "right", "left" },
        new[] { "right", "left" },
        new[] { "sheath" },
        CutKeyIds, CutKeyIds, new[] { "contact", "sweep", "out", "settle" }, new[] { "guard" }, new[] { "carry" },
        CutKeyIds, CutKeyIds, CutKeyIds, new[] { "wind", "out" }, new[] { "guard" },
        CutKeyIds, CutKeyIds, new[] { "rest" },
        new[] { "hip" }, new[] { "hip" }, new[] { "back" }, new[] { "right", "left" }, new[] { "charge" }, new[] { "throw" },
        new[] { "raised" }, // (1.43.0: the Katana's guard)
        new[] { "stance", "lunge" }, // (1.5.8: the Sabre's stab)
        new[] { "contact", "sweep", "out", "settle", "back" }, // (1.5.8: its follow-up parry)
        new[] { "contact", "sweep", "out", "settle" }, new[] { "contact", "sweep", "out", "settle", "back" }, // (1.5.8: the Katana's)
        CutKeyIds, CutKeyIds, new[] { "guard" }, new[] { "stance" }, CutKeyIds, new[] { "stance", "lunge" }, new[] { "hip", "draw", "aim", "kick" }, new[] { "open", "arm", "coat", "shells", "shut" }, // (1.5.8: Iskander's; 1.5.11: his stab, his shotgun)
    };

    private static readonly string[] ReadyKeys = { "Held ready" }, HandKeys = { "Right hand", "Left hand" }, StowKeys = { "On her hip" },
        ParryKeys = { "Contact", "Sweep", "Out", "Settle" }, Parry2Keys = { "Contact", "Sweep", "Out", "Settle", "Way back" }, GuardKeys = { "Raised" }, CarryKeys = { "Hanging" },
        SpinKeys = { "Wind-up", "Held out" }, RestKeys = { "At rest" }, ChargeKeys = { "Whirling" }, ThrowKeys = { "Thrown" }, HipKeys = { "At her hip" }, BackKeys = { "On her back" },
        StabKeys = { "Stance", "Lunge" }, NpcGuardKeys = { "Raised" }, NpcStanceKeys = { "Ready" }, NpcShotKeys = { "At his hip", "Drawn", "Aimed", "Kick" }, NpcReloadKeys = { "Open", "Under arm", "In coat", "Shells in", "Shut" };

    public static string[] KeyNames(int a) => NpcMoves.Is(a) ? (NpcMoves.Cuts(a) ? Combo.EditKeyNames[0] : NpcMoves.Stabs(a) ? StabKeys : NpcMoves.Reloads(a) ? NpcReloadKeys : NpcMoves.Shoots(a) ? NpcShotKeys : (a - NpcMoves.First) % NpcMoves.PerFighter == NpcMoves.Guard ? NpcGuardKeys : NpcStanceKeys)
        : a >= SabreFirst
        ? a switch
        {
            Combo.SabreParry or Parry => ParryKeys, Combo.SabreParry2 or Parry2 => Parry2Keys, Combo.SabreGuard or Combo.StalGuard or Guard => GuardKeys, Combo.SabreCarry => CarryKeys,
            Combo.StalSpin => SpinKeys, Combo.HookRest => RestKeys, Combo.SabreHip or Combo.HookHip => HipKeys, Combo.StalBack => BackKeys, Combo.StalHold => HandKeys, Combo.HookCharge => ChargeKeys, Combo.HookThrow => ThrowKeys, Combo.SabreStab => StabKeys, _ => Combo.EditKeyNames[0],
        }
        : a < Combo.EditMoves ? Combo.EditKeyNames[a] : a == Ready ? ReadyKeys : a == Stowed ? StowKeys : HandKeys;
    public static string[] KeyIds(int a) => KeyIdTable[Math.Clamp(a, 0, Count - 1)];

    public static string MoveName(int a) => a < 4 ? $"attack {a + 1}" : a switch
    {
        Combo.EditSheathe => "putting it away",
        Combo.EditDash => "the dash cut",
        Ready => "the ready hold",
        Grip => "the grip",
        Stowed => "the sheath, not equipped",
        Combo.SabreSlash1 => "the sabre's slash left to right",
        Combo.SabreSlash2 => "the sabre's slash right to left",
        Combo.SabreParry => "the sabre's parry swing",
        Combo.SabreParry2 => "the sabre's follow-up parry",
        Combo.SabreGuard => "the sabre's guard",
        Combo.SabreCarry => "the sabre's carry",
        Combo.StalSlash1 => "the Stalingrad's slash right to left",
        Combo.StalSlash2 => "the Stalingrad's slash left to right",
        Combo.StalJump => "the Stalingrad's jump attack",
        Combo.StalSpin => "the Stalingrad's spin cut",
        Combo.StalGuard => "the Stalingrad's guard",
        Combo.HookSlash1 => "the hook's slash down to the right",
        Combo.HookSlash2 => "the hook's slash down to the left",
        Combo.HookRest => "the hook at rest",
        Combo.SabreHip => "the sabre at her hip",
        Combo.SabreStab => "the sabre's stab",
        Combo.HookHip => "the hook at her hip",
        Combo.StalBack => "the Stalingrad on her back",
        Combo.StalHold => "the Stalingrad as she holds it",
        Combo.HookCharge => "the hook's charge (whirling it)",
        Combo.HookThrow => "the hook's throw",
        Guard => "the guard",
        Parry => "the parry swing",
        Parry2 => "the follow-up parry",
        NpcMoves.First + NpcMoves.Slash1 => "his slash right to left",
        NpcMoves.First + NpcMoves.Slash2 => "his slash left to right",
        NpcMoves.First + NpcMoves.Guard => "his guard",
        NpcMoves.First + NpcMoves.Stance => "his stance",
        NpcMoves.First + NpcMoves.Slam => "his jump attack",
        NpcMoves.First + NpcMoves.Stab => "his stab",
        NpcMoves.First + NpcMoves.Shotgun => "his shotgun",
        NpcMoves.First + NpcMoves.Reload => "his shotgun's reload",
        _ => "the sheathed idle",
    };

    public enum Kind { Hand, Blade, Body, Weight, ReadyHand, ReadyTurn, Slide, Turn, Place, HandTurn, Blend, Elbow, Curl, Curl2, SheathPlace, SheathTurn, PoseR, PoseR2, PoseL, PoseL2, PoseRTurn, PoseLPlace, PoseLTurn, PoseElbows, PoseRolls, PoseSheathPlace, PoseSheathTurn, PoseLSheath, PoseLSheathTurn, PoseTwist, PoseInSheath, MoveSpeed, GuardPlace, GuardTurn, CarryTurn, CarryPlace, CarryGripTurn, HipPlace, HipTurn, Settle, FromGuard, HoldPlace, HoldTurn, GuardRSlide, GuardRTurn, GuardLSlide, GuardLTurn,
                       StabHand, StabAim, StabFootL, StabFootR, StabFeetOut, StabTilt, StabTimes } // (the Sabre's stab, 1.5.8)

    /// <summary>The lines of the Sabre's stab (1.5.8; Combo.StabValue): the times are the whole move's.</summary>
    private static readonly Kind[] StabRows =
    {
        Kind.StabHand, Kind.StabAim, Kind.Body, Kind.Weight, Kind.StabFootL, Kind.StabFootR, Kind.StabFeetOut, Kind.PoseElbows,
        Kind.StabTilt, Kind.CarryPlace, Kind.CarryGripTurn, Kind.PoseLPlace, Kind.PoseLTurn,
        Kind.PoseR, Kind.PoseR2, Kind.PoseL, Kind.PoseL2, Kind.StabTimes,
    };

    // (1.17.1: the sheath's rows are in the ready hold and the grip (its place held ready, from where it rests: the
    // same numbers on both) and the sheathed idle (where it rests); before, a move of its own, "Sheath".)
    public static int Rows(int a) => NpcMoves.Is(a) ? NpcMoves.RowCount(a) : a == Guard ? 16 : Combo.KatanaParryMove(a) ? 17 : a == Combo.SabreStab ? StabRows.Length : a >= SabreFirst
        ? (IsHip(a) ? 2 : a == Combo.StalHold ? 9 : HookArmMove(a) ? 12 : SabreLike(a) ? (a == Combo.SabreParry2 ? 13 : 14) : HasKeys(a) ? (HasSpeed(a) ? 10 : 9) + (StalKeyed(a) ? 1 : 0) : a == Combo.SabreGuard ? 9 : a == Combo.StalGuard ? 11 : a == Combo.HookRest ? 8 : 8) : a < Combo.EditMoves ? 18 : a == Ready ? 5 : a == Grip ? 7 : a == Stowed ? 2 : 8;

    public static Kind RowKind(int a, int row)
    {
        if (NpcMoves.Is(a)) return NpcMoves.RowKind(a, row);
        // (1.43.0) The Katana's guard: an attack pose's lines, as attack 2's (both hands on the hilt), without "In the
        // sheath" and the speed.
        if (a == Guard) return RowKind(1, row);
        // (1.5.8) Its parry swings: as attack 1's (in one hand), without "In the sheath".
        if (Combo.KatanaParryMove(a)) return row >= 16 ? Kind.MoveSpeed : RowKind(0, row);
        if (a == Combo.SabreStab) return StabRows[Math.Clamp(row, 0, StabRows.Length - 1)]; // (1.5.8)
        if (a >= SabreFirst) // (1.26.0; the fingers 1.28.0; the Stalingrad's and the hook's 1.29.0)
        {
            if (IsHip(a)) return row == 0 ? Kind.HipPlace : Kind.HipTurn; // (1.34.0)
            // (1.40.0) The Stalingrad's stance: where it's held, then this hand on its hilt (pose 1 the right, 2 the left).
            if (a == Combo.StalHold) return row switch { 0 => Kind.HoldPlace, 1 => Kind.HoldTurn, 2 => Kind.Slide, 3 => Kind.Turn, < 8 => SabreFinger(row - 4), _ => Kind.PoseElbows }; // (fingers 1.40.1, elbows 1.40.2)
            if (a == Combo.SabreGuard)
                return row switch
                {
                    0 => Kind.GuardPlace, 1 => Kind.GuardTurn, 2 => Kind.CarryPlace, 3 => Kind.CarryGripTurn, 4 => Kind.PoseTwist,
                    _ => SabreFinger(row - 5),
                };
            if (a == Combo.StalGuard) return row switch { 0 => Kind.GuardPlace, 1 => Kind.GuardTurn, 2 => Kind.GuardRSlide, 3 => Kind.GuardRTurn, 4 => Kind.GuardLSlide, 5 => Kind.GuardLTurn, < 10 => SabreFinger(row - 6), _ => Kind.PoseElbows }; // (hands 1.40.3)
            if (a is Combo.SabreCarry or Combo.HookRest) // (the hook's like the sabre's carry, 1.41.0)
                return row switch { 0 => Kind.CarryTurn, 1 => Kind.CarryPlace, 2 => Kind.CarryGripTurn, 3 => Kind.PoseTwist, _ => SabreFinger(row - 4) };
            // (1.38.0) The Sabre's slashes and parry swing: its elbow and how the sabre sits in her hand, per pose; (1.39.0)
            // the slashes' settle after the cut; (1.39.1) the parry swing's "Guard pose" switch (its contact).
            if (HookArmMove(a) && row >= 9) return row == 9 ? Kind.Elbow : row == 10 ? Kind.CarryPlace : Kind.CarryGripTurn; // (1.41.2)
            if (SabreLike(a) && row >= 9)
                return row switch
                {
                    9 => Kind.Elbow, 10 => Kind.CarryPlace, 11 => Kind.CarryGripTurn, 12 => Kind.MoveSpeed,
                    _ => a == Combo.SabreParry ? Kind.FromGuard : Kind.Settle,
                };
            return row switch { 0 => Kind.Hand, 1 => Kind.Blade, 2 => Kind.Body, 3 => Kind.Weight, < 8 => SabreFinger(row - 4), 8 => Kind.PoseTwist, 9 when StalKeyed(a) => Kind.PoseElbows, _ => Kind.MoveSpeed }; // (elbows 1.40.2)
        }
        if (a < Combo.EditMoves)
            return row switch
            {
                0 => Kind.Hand, 1 => Kind.Blade, 2 => Kind.Body, 3 => Kind.Weight,
                // (In a one-handed move her left hand holds the sheath: its lines move it on the sheath, 1.18.0.)
                4 => Kind.PoseRTurn, 5 => Combo.LeftFree(a) ? Kind.PoseLSheath : Kind.PoseLPlace,
                6 => Combo.LeftFree(a) ? Kind.PoseLSheathTurn : Kind.PoseLTurn, 7 => Kind.PoseElbows, 8 => Kind.PoseRolls,
                9 => Kind.PoseR, 10 => Kind.PoseR2, 11 => Kind.PoseL, 12 => Kind.PoseL2,
                13 => Kind.PoseSheathPlace, 14 => Kind.PoseSheathTurn, 15 => Kind.PoseTwist, 16 => Kind.PoseInSheath, // (1.22.0)
                _ => Kind.MoveSpeed, // (1.24.0: the whole move's, the same on every pose)
            };
        if (a == Stowed) return row == 0 ? Kind.SheathPlace : Kind.SheathTurn; // (1.25.0)
        if (a == Ready) return row switch { 0 => Kind.ReadyHand, 1 => Kind.ReadyTurn, 2 => Kind.PoseSheathPlace, 3 => Kind.PoseSheathTurn, _ => Kind.PoseInSheath };
        if (a == Grip)
            return row switch
            {
                0 => Kind.Slide, 1 => Kind.Turn, 2 => Kind.Elbow, 3 => Kind.Curl, 4 => Kind.Curl2, 5 => Kind.PoseSheathPlace,
                _ => Kind.PoseSheathTurn,
            };
        return row switch
        {
            0 => Kind.Place, 1 => Kind.HandTurn, 2 => Kind.Elbow, 3 => Kind.Blend, 4 => Kind.Curl, 5 => Kind.Curl2,
            6 => Kind.SheathPlace, _ => Kind.SheathTurn,
        };
    }

    private static Kind SabreFinger(int i) => i switch { 0 => Kind.PoseR, 1 => Kind.PoseR2, 2 => Kind.PoseL, _ => Kind.PoseL2 };

    /// <summary>A finger line's index (right index/mid/ring 0, little/thumb 1; left 2, 3).</summary>
    private static int CurlLine(Kind k) => k switch { Kind.PoseR => 0, Kind.PoseR2 => 1, Kind.PoseL => 2, _ => 3 };

    public static string RowId(Kind k) => k switch
    {
        Kind.Hand => "hand", Kind.Blade => "blade", Kind.Body => "body", Kind.Weight => "weight",
        Kind.ReadyHand => "hand", Kind.ReadyTurn => "turn", Kind.Slide => "slide", Kind.Turn => "turn",
        Kind.Place => "place", Kind.HandTurn => "turn", Kind.Elbow => "elbow", Kind.Curl => "fingers",
        Kind.Curl2 => "fingers2", Kind.SheathPlace => "sheathplace", Kind.SheathTurn => "sheathturn",
        Kind.PoseR => "rfingers", Kind.PoseR2 => "rfingers2", Kind.PoseL => "lfingers", Kind.PoseL2 => "lfingers2",
        Kind.PoseRTurn => "rturn", Kind.PoseLPlace => "lplace", Kind.PoseLTurn => "lturn",
        Kind.PoseElbows => "elbows", Kind.PoseRolls => "forearms", Kind.PoseSheathPlace => "sheathplace",
        Kind.PoseSheathTurn => "sheathturn", Kind.PoseLSheath => "lsheath", Kind.PoseLSheathTurn => "lsheathturn", Kind.PoseTwist => "edgetwist", Kind.PoseInSheath => "insheath", Kind.MoveSpeed => "speed",
        Kind.GuardPlace => "place", Kind.GuardTurn => "turn", Kind.CarryTurn => "blade", Kind.CarryPlace => "inhand", Kind.CarryGripTurn => "inhandturn",
        Kind.HipPlace => "place", Kind.HipTurn => "turn", Kind.Settle => "settletime", Kind.FromGuard => "fromguard",
        Kind.HoldPlace => "holdplace", Kind.HoldTurn => "holdturn",
        Kind.GuardRSlide => "rhand", Kind.GuardRTurn => "rhandturn", Kind.GuardLSlide => "lhand", Kind.GuardLTurn => "lhandturn",
        Kind.StabHand => "hand", Kind.StabAim => "bladeturn", Kind.StabFootL => "lfoot", Kind.StabFootR => "rfoot",
        Kind.StabFeetOut => "feetturn", Kind.StabTilt => "infists", Kind.StabTimes => "times",
        _ => "blend",
    };

    public static string RowName(Kind k) => k switch
    {
        Kind.Hand => "Hand place", Kind.Blade => "Blade points", Kind.Body => "Turn, lean", Kind.Weight => "Weight",
        Kind.ReadyHand => "Hand place", Kind.ReadyTurn => "Blade turn", Kind.Slide => "Slide on hilt",
        Kind.Turn => "Hand turn", Kind.Place => "Hand place", Kind.HandTurn => "Hand turn", Kind.Elbow => "Elbow",
        Kind.Curl => "Index/mid/ring", Kind.Curl2 => "Little/thumb", Kind.SheathPlace => "Sheath place",
        Kind.SheathTurn => "Sheath turn", Kind.PoseR => "R index/mid/ring", Kind.PoseR2 => "R little/thumb",
        Kind.PoseL => "L index/mid/ring", Kind.PoseL2 => "L little/thumb", Kind.PoseRTurn => "R hand turn",
        Kind.PoseLPlace => "L hand place", Kind.PoseLTurn => "L hand turn", Kind.PoseElbows => "Elbows R, L",
        Kind.PoseRolls => "Forearm roll R, L", Kind.PoseSheathPlace => "Sheath place",
        Kind.PoseSheathTurn => "Sheath turn", Kind.PoseLSheath => "L hand on sheath", Kind.PoseLSheathTurn => "L turn on sheath", Kind.PoseTwist => "Blade twist", Kind.PoseInSheath => "In the sheath", Kind.MoveSpeed => "Move speed",
        Kind.GuardPlace => "Guard place", Kind.GuardTurn => "Guard turn", Kind.CarryTurn => "Blade down/out/roll",
        Kind.CarryPlace => "Sabre in hand", Kind.CarryGripTurn => "Turn in hand",
        Kind.HipPlace => "Hip place", Kind.HipTurn => "Hip turn", Kind.Settle => "Settle time", Kind.FromGuard => "Guard pose",
        Kind.HoldPlace => "Hold place", Kind.HoldTurn => "Hold turn",
        Kind.GuardRSlide => "R hand on sword", Kind.GuardRTurn => "R hand turn", Kind.GuardLSlide => "L hand on sword", Kind.GuardLTurn => "L hand turn",
        Kind.StabHand => "Hand place", Kind.StabAim => "Blade turn", Kind.StabFootL => "Left foot", Kind.StabFootR => "Right foot",
        Kind.StabFeetOut => "Feet turn R, L", Kind.StabTilt => "Blade in fists", Kind.StabTimes => "Times",
        _ => "How much",
    };

    public static int MaxComp(Kind k) => k is Kind.Body or Kind.Curl2 or Kind.PoseR2 or Kind.PoseL2 or Kind.PoseElbows or Kind.PoseRolls or Kind.Settle or Kind.StabFootL or Kind.StabFootR or Kind.StabFeetOut ? 1 : k is Kind.Blend or Kind.Elbow or Kind.StabTilt or Kind.PoseTwist or Kind.PoseInSheath or Kind.FromGuard or Kind.MoveSpeed ? 0 : 2;

    public static bool IsAngle(Kind k) => k is Kind.Body or Kind.ReadyTurn or Kind.Turn or Kind.HandTurn or Kind.Elbow or Kind.SheathTurn or Kind.PoseRTurn or Kind.PoseLTurn or Kind.PoseElbows or Kind.PoseRolls or Kind.PoseSheathTurn or Kind.PoseLSheathTurn or Kind.PoseTwist or Kind.GuardTurn or Kind.CarryTurn or Kind.CarryGripTurn or Kind.HipTurn or Kind.HoldTurn or Kind.GuardRTurn or Kind.GuardLTurn or Kind.StabAim or Kind.StabFeetOut or Kind.StabTilt;

    /// <summary>A line of 0..1 amounts.</summary>
    public static bool IsAmount(Kind k) => k is Kind.MoveSpeed or Kind.Settle or Kind.StabTimes or Kind.Blend or Kind.Curl or Kind.Curl2 or Kind.PoseR or Kind.PoseR2 or Kind.PoseL or Kind.PoseL2;

    /// <summary>A line of a pose's own fingers (the attacks, putting it away, the dash cut).</summary>
    public static bool IsPoseCurl(Kind k) => k is Kind.PoseR or Kind.PoseR2 or Kind.PoseL or Kind.PoseL2;

    /// <summary>A line of a pose's own hands or fingers (rows 4 and up of the combo's moves).</summary>
    public static bool IsPoseExtra(Kind k) => IsPoseCurl(k) || k is Kind.PoseRTurn or Kind.PoseLPlace or Kind.PoseLTurn or Kind.PoseElbows or Kind.PoseRolls
                                                             or Kind.PoseSheathPlace or Kind.PoseSheathTurn or Kind.PoseLSheath
                                                             or Kind.PoseLSheathTurn or Kind.PoseTwist or Kind.PoseInSheath or Kind.MoveSpeed;

    public static string Format(Kind k) => k is Kind.PoseInSheath or Kind.FromGuard ? "0" : k == Kind.Blade || IsAmount(k) ? "0.00" : IsAngle(k) ? "0.0" : "0.000";

    // (1.39.1) The Sabre's parry swing: its "Guard pose" switch is a line of its contact only.
    /// <summary>The Stalingrad's keyed moves (slashes, jump attack, spin cut): per-pose elbows (1.40.2).</summary>
    public static bool StalKeyed(int a) => a >= Combo.StalSlash1 && a <= Combo.StalSpin;

    /// <summary>A line that is the whole move's, saved on its first pose only.</summary>
    public static bool FirstPoseOnly(int a, Kind k) =>
        k is Kind.MoveSpeed or Kind.FromGuard or Kind.HoldPlace or Kind.HoldTurn or Kind.StabTimes || (a == Combo.StalHold && (IsPoseCurl(k) || k == Kind.PoseElbows));

    public static bool Used(int a, int k, int row) => a >= Combo.EditMoves
        ? !(a == Combo.SabreParry && k != 0 && RowKind(a, row) == Kind.FromGuard)
        : Combo.EditRowUsed(a, k, row);

    /// <summary>
    /// Pose k of move a's own lines (Combo.MoveCurl: fingers, blade twist, elbow, the sabre in her hand); the Sabre's parry
    /// contact while it is the guard's pose (and as the mod's own): the guard's (1.39.1).
    /// </summary>
    private static Vector3[] PoseLines(int a, int k, bool defaults)
    {
        if (a == Combo.SabreParry && k <= 0 && !defaults && Combo.ParryFromGuard) return Combo.GuardContactLines();
        var p = (defaults ? Combo.MoveCurlDefaults : Combo.MoveCurl)[a - SabreFirst];
        return p[Math.Clamp(k, 0, p.Length - 1)];
    }

    public static Vector3 Get(int a, int k, int row, bool defaults = false)
    {
        if (NpcMoves.Is(a)) return NpcMoves.Get(a, k, RowKind(a, row), defaults);
        if (Combo.KatanaPosed(a)) // (1.43.0: the Katana's guard, its lines as an attack pose's; 1.5.8: its parry swings)
        {
            if (row < 4) return Combo.EditValue(a, k, row, defaults);
            if (RowKind(a, row) == Kind.MoveSpeed) return new Vector3(defaults ? Combo.MoveSpeedDefaults[a] : Combo.MoveSpeed[a], 0f, 0f);
            int gl = Combo.PoseLine(row);
            var gv = Combo.PosedLines(a, k, defaults)[gl];
            if (gl >= 4) return gv;
            // Its fingers: shown as how far they close (the usual curl plus the pose's own change).
            var gb = Combo.PoseCurlBase(a, gl);
            gv += gb;
            return new Vector3(Math.Clamp(gv.x, 0f, 1f), Math.Clamp(gv.y, 0f, 1f), gl % 2 == 1 ? 0f : Math.Clamp(gv.z, 0f, 1f));
        }
        if (a >= SabreFirst)
        {
            var sk0 = RowKind(a, row);
            if (a == Combo.SabreStab) // (1.5.8; its fingers shown as how far they close)
            {
                var sv = Combo.StabValue(k, sk0, defaults);
                if (!IsPoseCurl(sk0)) return sv;
                int sl = CurlLine(sk0);
                sv += Combo.CurlBaseOf(a, sl);
                return new Vector3(Math.Clamp(sv.x, 0f, 1f), Math.Clamp(sv.y, 0f, 1f), sl % 2 == 1 ? 0f : Math.Clamp(sv.z, 0f, 1f));
            }
            if (sk0 is Kind.GuardRSlide or Kind.GuardRTurn or Kind.GuardLSlide or Kind.GuardLTurn) // (1.40.3)
                return sk0 switch
                {
                    Kind.GuardRSlide => defaults ? Block.StalGuardRightSlideDefault : Block.StalGuardRightSlide,
                    Kind.GuardRTurn => defaults ? Block.StalGuardRightTurnDefault : Block.StalGuardRightTurn,
                    Kind.GuardLSlide => defaults ? Block.StalGuardLeftSlideDefault : Block.StalGuardLeftSlide,
                    _ => defaults ? Block.StalGuardLeftTurnDefault : Block.StalGuardLeftTurn,
                };
            if (a == Combo.StalHold) // (1.40.0)
            {
                bool lh = k > 0;
                if (sk0 == Kind.PoseElbows) return defaults ? Combo.StalHoldElbowsDefault : Combo.StalHoldElbows; // (1.40.2)
                if (IsPoseCurl(sk0)) // (1.40.1: its fingers, shown as how far they close)
                {
                    int ln = CurlLine(sk0);
                    var hc = Combo.CurlBaseOf(a, ln) + (defaults ? Combo.StalHoldCurlDefaults : Combo.StalHoldCurl)[ln];
                    return new Vector3(Math.Clamp(hc.x, 0f, 1f), Math.Clamp(hc.y, 0f, 1f), ln % 2 == 1 ? 0f : Math.Clamp(hc.z, 0f, 1f));
                }
                return sk0 switch
                {
                    Kind.HoldPlace => defaults ? Block.StalHoldPlaceDefault : Block.StalHoldPlace,
                    Kind.HoldTurn => defaults ? Block.StalHoldTurnDefault : Block.StalHoldTurn,
                    Kind.Slide => defaults ? (lh ? Block.StalLeftSlideDefault : Block.StalRightSlideDefault) : lh ? Block.StalLeftSlide : Block.StalRightSlide,
                    _ => defaults ? (lh ? Block.StalLeftTurnDefault : Block.StalRightTurnDefault) : lh ? Block.StalLeftTurn : Block.StalRightTurn,
                };
            }
            bool hookHip = a == Combo.HookHip, back = a == Combo.StalBack;
            if (sk0 == Kind.HipPlace) return back ? (defaults ? Hip.StalPlaceDefault : Hip.StalPlace)
                                         : defaults ? (hookHip ? Hip.HookPlaceDefault : Hip.SabrePlaceDefault) : hookHip ? Hip.HookPlace : Hip.SabrePlace;
            if (sk0 == Kind.HipTurn) return back ? (defaults ? Hip.StalTurnDefault : Hip.StalTurn)
                                        : defaults ? (hookHip ? Hip.HookTurnDefault : Hip.SabreTurnDefault) : hookHip ? Hip.HookTurn : Hip.SabreTurn;
            bool stal = a == Combo.StalGuard;
            if (sk0 == Kind.GuardPlace) return defaults ? (stal ? Block.StalGuardPlaceDefault : Block.SabreGuardPlaceDefault) : stal ? Block.StalGuardPlace : Block.GuardPlace;
            if (sk0 == Kind.GuardTurn) return defaults ? (stal ? Block.StalGuardTurnDefault : Block.SabreGuardTurnDefault) : stal ? Block.StalGuardTurn : Block.GuardTurn;
            bool hr = a == Combo.HookRest; // (1.41.0: the hook's own carry)
            if (sk0 == Kind.CarryTurn) return defaults ? (hr ? Carry.HookBladeTurnDefault : Carry.BladeTurnDefault) : hr ? Carry.HookBladeTurn : Carry.BladeTurn;
            if (sk0 == Kind.PoseTwist) return PoseLines(a, k, defaults)[4];
            if (sk0 == Kind.PoseElbows) return PoseLines(a, k, defaults)[5]; // (the Stalingrad's: x right, y left, 1.40.2)
            if (PoseGrip(a) && sk0 is Kind.Elbow or Kind.CarryPlace or Kind.CarryGripTurn) // (1.38.0: per pose)
                return PoseLines(a, k, defaults)[sk0 == Kind.Elbow ? 5 : sk0 == Kind.CarryPlace ? 6 : 7];
            bool g = a == Combo.SabreGuard; // (the guard's own, 1.33.0)
            if (sk0 == Kind.CarryPlace) return defaults ? (g ? Block.GuardGripPlaceDefault : hr ? Carry.HookGripPlaceDefault : Carry.GripPlaceDefault) : g ? Block.GuardGripPlace : hr ? Carry.HookGripPlace : Carry.GripPlace;
            if (sk0 == Kind.CarryGripTurn) return defaults ? (g ? Block.GuardGripTurnDefault : hr ? Carry.HookGripTurnDefault : Carry.GripTurnDefault) : g ? Block.GuardGripTurn : hr ? Carry.HookGripTurn : Carry.GripTurn;
            if (sk0 == Kind.Settle) return defaults ? Combo.SettleDefaultOf(a) : Combo.SabreSettle[Combo.SettleIndex(a)]; // (1.39.0; the hook's 1.41.0)
            if (sk0 == Kind.FromGuard) return new Vector3((defaults ? Combo.ParryFromGuardDefault : Combo.ParryFromGuard) ? 1f : 0f, 0f, 0f); // (1.39.1)
            if (sk0 == Kind.MoveSpeed) return new Vector3(defaults ? Combo.MoveSpeedDefaults[a] : Combo.MoveSpeed[a], 0f, 0f);
            if (IsPoseCurl(sk0))
            {
                // Shown as how far they close: the usual curl plus the pose's own change.
                int line = CurlLine(sk0);
                var bas = Combo.CurlBaseOf(a, line);
                var c = bas + PoseLines(a, k, defaults)[line];
                return new Vector3(Math.Clamp(c.x, 0f, 1f), Math.Clamp(c.y, 0f, 1f), line % 2 == 1 ? 0f : Math.Clamp(c.z, 0f, 1f));
            }
            return Combo.EditValue(a, k, row, defaults);
        }
        if (a < Combo.EditMoves)
        {
            if (row < 4) return Combo.EditValue(a, k, row, defaults);
            if (RowKind(a, row) == Kind.MoveSpeed) return new Vector3(defaults ? Combo.MoveSpeedDefaults[a] : Combo.MoveSpeed[a], 0f, 0f);
            int line = Combo.PoseLine(row);
            var lines = Combo.PoseCurl[a][Math.Clamp(k, 0, Combo.PoseCurl[a].Length - 1)];
            if (line >= 4) return defaults ? Combo.PoseCurlDefaults[a][Math.Clamp(k, 0, Combo.PoseCurl[a].Length - 1)][line] : lines[line];
            // A pose's fingers: shown as how far they close (the usual curl plus the pose's own change).
            var bas = Combo.PoseCurlBase(a, line);
            if (defaults) return bas;
            var v = bas + lines[line];
            return new Vector3(Math.Clamp(v.x, 0f, 1f), Math.Clamp(v.y, 0f, 1f), line % 2 == 1 ? 0f : Math.Clamp(v.z, 0f, 1f));
        }
        bool left = k > 0;
        var sk = RowKind(a, row);
        if (sk == Kind.PoseInSheath) return new Vector3(defaults ? 0f : Combo.ReadyGlue, 0f, 0f); // (the ready hold's, 1.22.0)
        if (a == Stowed) return sk == Kind.SheathPlace ? (defaults ? Sheath.DefaultStowPlace : Sheath.StowPlace)
                                                       : (defaults ? Sheath.DefaultStowTurn : Sheath.StowTurn);
        if (sk == Kind.SheathPlace) return defaults ? Sheath.DefaultPlace : Sheath.PlaceNow;
        if (sk == Kind.SheathTurn) return defaults ? Sheath.DefaultTurn : Sheath.TurnNow;
        if (sk == Kind.PoseSheathPlace) return defaults ? Combo.DefaultReadySheathPlace : Combo.ReadySheathPlace;
        if (sk == Kind.PoseSheathTurn) return defaults ? Combo.DefaultReadySheathTurn : Combo.ReadySheathTurn;
        if (a == Ready)
            return row == 0 ? (defaults ? Combo.DefaultReadyHand : Combo.ReadyHandNow)
                            : (defaults ? Combo.DefaultReadyTurn : Combo.ReadyTurnNow);
        var kind = RowKind(a, row);
        if (kind == Kind.Elbow)
            return defaults ? new Vector3(a == Grip ? 0f : left ? KatanaHands.IdleLeftElbowDefault : KatanaHands.IdleRightElbowDefault, 0f, 0f)
                 : new Vector3(a == Grip ? (left ? KatanaHands.LeftElbow : KatanaHands.RightElbow)
                                         : (left ? KatanaHands.IdleLeftElbow : KatanaHands.IdleRightElbow), 0f, 0f);
        if (kind is Kind.Curl or Kind.Curl2)
            return KatanaHands.CurlRow(defaults ? KatanaHands.CurlDefaultOf(left, a == Grip) : KatanaHands.CurlOf(left, a == Grip),
                                       kind == Kind.Curl ? 0 : 1);
        if (a == Grip)
        {
            if (defaults)
                return row == 0 ? (left ? KatanaHands.LeftSlideDefault : KatanaHands.RightSlideDefault)
                                : (left ? KatanaHands.LeftTurnDefault : KatanaHands.RightTurnDefault);
            return row == 0 ? (left ? KatanaHands.LeftSlide : KatanaHands.RightSlide)
                            : (left ? KatanaHands.LeftTurn : KatanaHands.RightTurn);
        }
        if (row == 0)
            return defaults ? (left ? KatanaHands.IdleLeftDefault : KatanaHands.IdleRightDefault)
                            : (left ? KatanaHands.IdleLeft : KatanaHands.IdleRight);
        if (row == 1)
            return defaults ? (left ? KatanaHands.IdleLeftTurnDefault : KatanaHands.IdleRightTurnDefault)
                            : left ? KatanaHands.IdleLeftTurn : KatanaHands.IdleRightTurn;
        return defaults ? new Vector3(left ? KatanaHands.IdleBlendDefault : KatanaHands.IdleRightBlendDefault, 0f, 0f) : new Vector3(left ? KatanaHands.IdleLeftBlend : KatanaHands.IdleRightBlend, 0f, 0f);
    }

    /// <summary>Sets a line (kept in range; a blade made length 1). Placing a sheathed-idle hand switches it on.</summary>
    public static void Set(int a, int k, int row, Vector3 v)
    {
        var kind = RowKind(a, row);
        v = kind switch
        {
            Kind.Hand or Kind.ReadyHand or Kind.Place or Kind.SheathPlace or Kind.HipPlace or Kind.GuardRSlide or Kind.GuardLSlide or Kind.StabHand => Clamp(v, 1f),
            Kind.Blade => v.sqrMagnitude > 1e-6f ? v.normalized : Get(a, k, row),
            Kind.Body => new Vector3(Math.Clamp(Wrap(v.x), -120f, 120f), Math.Clamp(Wrap(v.y), -60f, 60f), 0f),
            Kind.Weight => Clamp(v, 0.5f),
            Kind.Slide or Kind.CarryPlace => Clamp(v, 0.3f),
            Kind.PoseLPlace or Kind.PoseSheathPlace or Kind.PoseLSheath or Kind.GuardPlace or Kind.HoldPlace => Clamp(v, 0.5f),
            Kind.Blend => new Vector3(Math.Clamp(v.x, 0f, 1f), 0f, 0f),
            Kind.Elbow => new Vector3(Math.Clamp(Wrap(v.x), -150f, 150f), 0f, 0f),
            Kind.PoseTwist => new Vector3(Wrap(v.x), 0f, 0f),
            Kind.StabFootL or Kind.StabFootR => new Vector3(Math.Clamp(v.x, -1f, 1f), Math.Clamp(v.y, -1f, 1f), 0f),
            Kind.StabFeetOut => new Vector3(Math.Clamp(Wrap(v.x), -120f, 120f), Math.Clamp(Wrap(v.y), -120f, 120f), 0f),
            Kind.StabTilt => new Vector3(Math.Clamp(Wrap(v.x), -80f, 80f), 0f, 0f),
            Kind.StabTimes => new Vector3(Math.Clamp(v.x, 0.05f, 2f), Math.Clamp(v.y, 0f, 3f), Math.Clamp(v.z, 0.05f, 2f)),
            Kind.PoseInSheath or Kind.FromGuard => new Vector3(v.x >= 0.5f ? 1f : 0f, 0f, 0f),
            Kind.MoveSpeed => new Vector3(Math.Clamp(v.x, Combo.MinMoveSpeed, Combo.MaxMoveSpeed), 0f, 0f),
            Kind.Settle => new Vector3(Math.Clamp(v.x, 0f, 3f), Math.Clamp(v.y, 0.05f, 2f), 0f),
            Kind.PoseElbows => new Vector3(Math.Clamp(Wrap(v.x), -150f, 150f), Math.Clamp(Wrap(v.y), -150f, 150f), 0f),
            Kind.PoseRolls => new Vector3(Math.Clamp(Wrap(v.x), -120f, 120f), Math.Clamp(Wrap(v.y), -120f, 120f), 0f),
            Kind.Curl => new Vector3(Math.Clamp(v.x, 0f, 1f), Math.Clamp(v.y, 0f, 1f), Math.Clamp(v.z, 0f, 1f)),
            Kind.Curl2 or Kind.PoseR2 or Kind.PoseL2 => new Vector3(Math.Clamp(v.x, 0f, 1f), Math.Clamp(v.y, 0f, 1f), 0f),
            Kind.PoseR or Kind.PoseL => new Vector3(Math.Clamp(v.x, 0f, 1f), Math.Clamp(v.y, 0f, 1f), Math.Clamp(v.z, 0f, 1f)),
            _ => new Vector3(Wrap(v.x), Wrap(v.y), Wrap(v.z)),
        };
        if (NpcMoves.Is(a))
        {
            NpcMoves.Set(a, k, kind, v);
            return;
        }
        if (a == Combo.SabreStab) // (1.5.8; its fingers kept as the change from the usual)
        {
            if (IsPoseCurl(kind))
            {
                int sl = CurlLine(kind);
                v -= Combo.CurlBaseOf(a, sl);
                if (sl % 2 == 1) v.z = 0f;
            }
            Combo.SetStabValue(k, kind, v);
            return;
        }
        switch (kind) // (1.40.3: the Stalingrad guard's hands)
        {
            case Kind.GuardRSlide: Block.StalGuardRightSlide = v; return;
            case Kind.GuardRTurn: Block.StalGuardRightTurn = v; return;
            case Kind.GuardLSlide: Block.StalGuardLeftSlide = v; return;
            case Kind.GuardLTurn: Block.StalGuardLeftTurn = v; return;
        }
        if (a == Combo.StalHold) // (1.40.0)
        {
            bool lh = k > 0;
            switch (kind)
            {
                case Kind.PoseElbows: Combo.StalHoldElbows = v; return; // (1.40.2)
                case Kind.PoseR or Kind.PoseR2 or Kind.PoseL or Kind.PoseL2: // (1.40.1)
                {
                    int ln = CurlLine(kind);
                    var d = v - Combo.CurlBaseOf(a, ln);
                    if (ln % 2 == 1) d.z = 0f;
                    Combo.StalHoldCurl[ln] = d;
                    return;
                }
                case Kind.HoldPlace: Block.StalHoldPlace = v; break;
                case Kind.HoldTurn: Block.StalHoldTurn = v; break;
                case Kind.Slide:
                    if (lh) Block.StalLeftSlide = v;
                    else Block.StalRightSlide = v;
                    break;
                default:
                    if (lh) Block.StalLeftTurn = v;
                    else Block.StalRightTurn = v;
                    break;
            }
            if (!lh && kind is Kind.Slide or Kind.Turn) Carry.Recheck(); // (her right hand's grip, for the attacks)
            return;
        }
        if (Combo.KatanaPosed(a)) // (1.43.0; 1.5.8: the parry swings)
        {
            if (row < 4) Combo.SetEditValue(a, k, row, v);
            else if (kind == Kind.MoveSpeed) Combo.MoveSpeed[a] = v.x;
            else
            {
                int gl = Combo.PoseLine(row);
                if (gl >= 4) Combo.PosedLines(a, k)[gl] = v;
                else
                {
                    var gd = v - Combo.PoseCurlBase(a, gl); // (kept as the change from the usual curl)
                    if (gl % 2 == 1) gd.z = 0f;
                    Combo.PosedLines(a, k)[gl] = gd;
                }
            }
            return;
        }
        if (a >= SabreFirst)
        {
            if (kind == Kind.PoseElbows && a - SabreFirst < Combo.MoveCurl.Length) // (1.40.2: the Stalingrad's elbows, per pose)
            {
                var se = Combo.MoveCurl[a - SabreFirst];
                se[Math.Clamp(k, 0, se.Length - 1)][5] = v;
                return;
            }
            if (PoseGrip(a) && kind is Kind.Elbow or Kind.CarryPlace or Kind.CarryGripTurn) // (1.38.0: per pose)
            {
                var sp = Combo.MoveCurl[a - SabreFirst];
                sp[Math.Clamp(k, 0, sp.Length - 1)][kind == Kind.Elbow ? 5 : kind == Kind.CarryPlace ? 6 : 7] = v;
                return;
            }
            switch (kind)
            {
                case Kind.GuardPlace:
                    if (a == Combo.StalGuard) Block.StalGuardPlace = v;
                    else Block.GuardPlace = v;
                    break;
                case Kind.GuardTurn:
                    if (a == Combo.StalGuard) Block.StalGuardTurn = v;
                    else Block.GuardTurn = v;
                    break;
                case Kind.CarryTurn:
                    if (a == Combo.HookRest) Carry.HookBladeTurn = v;
                    else Carry.BladeTurn = v;
                    break;
                case Kind.HipPlace:
                    if (a == Combo.HookHip) Hip.HookPlace = v;
                    else if (a == Combo.StalBack) Hip.StalPlace = v;
                    else Hip.SabrePlace = v;
                    break;
                case Kind.HipTurn:
                    if (a == Combo.HookHip) Hip.HookTurn = v;
                    else if (a == Combo.StalBack) Hip.StalTurn = v;
                    else Hip.SabreTurn = v;
                    break;
                case Kind.CarryPlace:
                    if (a == Combo.SabreGuard) Block.GuardGripPlace = v;
                    else if (a == Combo.HookRest) Carry.HookGripPlace = v;
                    else Carry.GripPlace = v;
                    break;
                case Kind.PoseTwist:
                {
                    var tw = Combo.MoveCurl[a - SabreFirst];
                    tw[Math.Clamp(k, 0, tw.Length - 1)][4] = v;
                    break;
                }
                case Kind.CarryGripTurn:
                    if (a == Combo.SabreGuard) Block.GuardGripTurn = v;
                    else if (a == Combo.HookRest) Carry.HookGripTurn = v;
                    else Carry.GripTurn = v;
                    break;
                case Kind.MoveSpeed: Combo.MoveSpeed[a] = v.x; break;
                case Kind.Settle: Combo.SabreSettle[Combo.SettleIndex(a)] = v; break; // (1.39.0; the hook's 1.41.0)
                case Kind.FromGuard: Combo.ParryFromGuard = v.x >= 0.5f; break; // (1.39.1)
                case Kind.PoseR or Kind.PoseR2 or Kind.PoseL or Kind.PoseL2:
                {
                    int line = CurlLine(kind);
                    var poses = Combo.MoveCurl[a - SabreFirst];
                    var d = v - Combo.CurlBaseOf(a, line);
                    if (line % 2 == 1) d.z = 0f;
                    poses[Math.Clamp(k, 0, poses.Length - 1)][line] = d;
                    break;
                }
                default: Combo.SetEditValue(a, k, row, v); break;
            }
            return;
        }
        if (a < Combo.EditMoves)
        {
            if (row < 4) Combo.SetEditValue(a, k, row, v);
            else if (kind == Kind.MoveSpeed) Combo.MoveSpeed[a] = v.x;
            else
            {
                int line = Combo.PoseLine(row);
                var lines = Combo.PoseCurl[a][Math.Clamp(k, 0, Combo.PoseCurl[a].Length - 1)];
                if (line >= 4) lines[line] = v;
                else
                {
                    // (Kept as the change from the usual curl, so changing the grip's fingers moves every pose's along.)
                    var d = v - Combo.PoseCurlBase(a, line);
                    if (line % 2 == 1) d.z = 0f;
                    lines[line] = d;
                }
            }
            return;
        }
        bool left = k > 0;
        if (a == Stowed)
        {
            if (kind == Kind.SheathPlace) Sheath.StowPlace = v;
            else Sheath.StowTurn = v;
            return;
        }
        switch (kind)
        {
            case Kind.SheathPlace: Sheath.PlaceNow = v; return;
            case Kind.SheathTurn: Sheath.TurnNow = v; return;
            case Kind.PoseSheathPlace: Combo.ReadySheathPlace = v; return;
            case Kind.PoseSheathTurn: Combo.ReadySheathTurn = v; return;
            case Kind.PoseInSheath: Combo.ReadyGlue = v.x; return;
        }
        if (kind is Kind.Curl or Kind.Curl2)
        {
            KatanaHands.SetCurlRow(KatanaHands.CurlOf(left, a == Grip), kind == Kind.Curl ? 0 : 1, v);
            return;
        }
        if (kind == Kind.Elbow && a == Grip)
        {
            if (left) KatanaHands.LeftElbow = v.x;
            else KatanaHands.RightElbow = v.x;
            return;
        }
        if (a == Ready)
        {
            if (row == 0) Combo.ReadyHandNow = v;
            else Combo.ReadyTurnNow = v;
            return;
        }
        if (a == Grip)
        {
            if (row == 0)
            {
                if (left) KatanaHands.LeftSlide = v;
                else KatanaHands.RightSlide = v;
            }
            else if (left) KatanaHands.LeftTurn = v;
            else KatanaHands.RightTurn = v;
            return;
        }
        if (kind == Kind.Elbow)
        {
            if (left) KatanaHands.IdleLeftElbow = v.x;
            else KatanaHands.IdleRightElbow = v.x;
            if (v.x == 0f) return;
        }
        else if (kind == Kind.Blend)
        {
            if (left) KatanaHands.IdleLeftBlend = v.x;
            else KatanaHands.IdleRightBlend = v.x;
            return;
        }
        else if (row == 0)
        {
            if (left) KatanaHands.IdleLeft = v;
            else KatanaHands.IdleRight = v;
        }
        else if (left) KatanaHands.IdleLeftTurn = v;
        else KatanaHands.IdleRightTurn = v;
        // (Moving a hand that's switched off switches it on, so the change shows.)
        if (left && KatanaHands.IdleLeftBlend <= 0f) KatanaHands.IdleLeftBlend = 1f;
        if (!left && KatanaHands.IdleRightBlend <= 0f) KatanaHands.IdleRightBlend = 1f;
    }

    private static Vector3 Clamp(Vector3 v, float m) => new(Math.Clamp(v.x, -m, m), Math.Clamp(v.y, -m, m), Math.Clamp(v.z, -m, m));

    private static float Wrap(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        else if (a <= -180f) a += 360f;
        return a;
    }
}
