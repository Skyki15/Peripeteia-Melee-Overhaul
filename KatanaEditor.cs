using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The Katana editor (End in game): moves and turns, live and with the mouse, the poses of the Katana's four attacks
/// ([Debug] KatanaAttackEditor, with the Katana in her hands; the user's wish, 2026-12-07: 1.7.0 attack 1, 1.8.0 all of
/// them and a free camera, V, FreeView.cs; 1.9.0 putting it away and the dash cut;
/// 1.10.0 the ready hold, the hands' grip on the hilt and the sheathed idle; ComboEdit.cs, KatanaMoves.cs), or how she holds the Katana ready
/// ([Debug] KatanaHoldEditor, with the Katana in her hands; the user's wish, 2026-12-06) or its sheath at her hip
/// ([Debug] SheathEditor, while the sheath shows), like Marie's Wardrobe's sleeve editor. With more than one on, the attacks
/// come first, then the hold. While the hold is open the Katana stays out of its sheath, held ready (Combo.HoldEditing). The game keeps
/// running behind it (T stops time) and doesn't read the mouse or keys while it's open. Saved to
/// BepInEx\config\community.peripeteia.meleeoverhaul.katana-hold.txt / .sheath.txt (and written to the log), read at
/// start; without the files the mod's own places stand (Combo.DefaultReadyHand / DefaultReadyTurn, Sheath.DefaultPlace /
/// DefaultTurn).
///
/// The panel only PAINTS (labels on coloured backgrounds, during Repaint): this game build was stripped of most of
/// Unity's IMGUI, so clicks and drags are read from the raw mouse in Update, hit-testing what was painted last frame.
/// Dragging in the view (not on the panel) changes the picked line: the cursor is put back where the drag began every
/// frame (an endless drag), scaled to a 1080p screen; Shift x10, Alt x50, Ctrl x0.1; with one of X/Y/Z picked,
/// dragging up/down changes only that number; click a picked box again (or Enter) to type one.
///
/// While it's open Unity's input answers "not pressed" to everyone but the editor (Input.GetKey*/GetMouseButton*/
/// GetAxis*, hooked the first time it opens), so the game doesn't swing, shoot or turn the camera; the mouse is free.
/// </summary>
internal static class KatanaEditor
{
    private static readonly KeyCode Key = KeyCode.End;
    private static string SheathFile => Path.Combine(Paths.ConfigPath, Plugin.Guid + ".sheath.txt");
    private static string HoldFile => Path.Combine(Paths.ConfigPath, Plugin.Guid + ".katana-hold.txt");
    private static string AttackFile => Path.Combine(Paths.ConfigPath, Plugin.Guid + ".katana-attacks.txt");
    // (1.26.0) The Sabre editor: the same attack mode with the Sabre in her hands, saved apart.
    // (1.29.0) And the Sword of Stalingrad's and the hook's.
    private static string FileOf(KatanaMoves.Weapon w) => Path.Combine(Paths.ConfigPath, Plugin.Guid + w switch
    {
        KatanaMoves.Weapon.Stalingrad => ".stalingrad-poses.txt", KatanaMoves.Weapon.Hook => ".hook-poses.txt",
        KatanaMoves.Weapon.Iskander => NpcMoves.Iskander.File, _ => ".sabre-poses.txt",
    });
    private static string FileShownOf(KatanaMoves.Weapon w) => @"BepInEx\config\community.peripeteia.meleeoverhaul" + w switch
    {
        KatanaMoves.Weapon.Stalingrad => ".stalingrad-poses.txt", KatanaMoves.Weapon.Hook => ".hook-poses.txt",
        KatanaMoves.Weapon.Iskander => NpcMoves.Iskander.File, _ => ".sabre-poses.txt",
    };
    private const string AttackFileShown = @"BepInEx\config\community.peripeteia.meleeoverhaul.katana-attacks.txt";
    // 1.7.0's file (attack 1 only, lines without "attack1."): still read, before the new one.
    private static string OldAttackFile => Path.Combine(Paths.ConfigPath, Plugin.Guid + ".katana-attack1.txt");
    private const string OldAttackFileShown = @"BepInEx\config\community.peripeteia.meleeoverhaul.katana-attack1.txt";
    private const string SheathFileShown = @"BepInEx\config\community.peripeteia.meleeoverhaul.sheath.txt";
    private const string HoldFileShown = @"BepInEx\config\community.peripeteia.meleeoverhaul.katana-hold.txt";
    private static bool _dirty;

    // What the editor has open: the Katana's sheath, its ready hold, or its attacks.
    private const int MSheath = 0, MHold = 1, MAttack = 2;
    private static int _mode;
    private static bool _hold => _mode == MHold;
    private static bool _attack => _mode == MAttack;
    /// <summary>The editor has another weapon's moves open (the Sabre's, the Stalingrad's or the hook's), not the Katana's.</summary>
    private static bool Other => _attack && KatanaMoves.WeaponOf(_atk) != KatanaMoves.Weapon.Katana; // (1.43.0: the Katana's guard is move 29)
    private static KatanaMoves.Weapon Wpn => KatanaMoves.WeaponOf(_atk);
    /// <summary>(1.5.8) It has an enemy's moves open (Iskander's), not hers.</summary>
    private static bool Npc => _attack && NpcMoves.Is(_atk);
    private static string WpnShort => Npc ? NpcMoves.Of(_atk).Name : Wpn switch { KatanaMoves.Weapon.Stalingrad => "Stalingrad", KatanaMoves.Weapon.Hook => "Hook", _ => "Sabre" };
    private static string FileShown => Other ? FileShownOf(Wpn) : _attack ? AttackFileShown : _hold ? HoldFileShown : SheathFileShown;
    private static string Thing => Other ? $"{WpnShort} poses" : _attack ? "Katana attacks" : _hold ? "Katana hold" : "Katana sheath";

    // The moves: the move and pose picked (KatanaMoves) and their lines.
    private static int _atk, _key = 3;
    private static int KeyCount => KatanaMoves.KeyNames(_atk).Length;
    private static string MoveName(int a) => KatanaMoves.MoveName(a);
    private const int KHand = 0, KBlade = 1, KBody = 2, KWeight = 3;
    private static KatanaMoves.Kind RowKind(int row) => KatanaMoves.RowKind(_atk, row);
    private static int RowCount => _attack ? KatanaMoves.Rows(_atk) : 2;
    private static int MaxComp(int row) => _attack ? KatanaMoves.MaxComp(RowKind(row)) : 2;

    // ------------------------------------------------------------------ the saved values

    /// <summary>At start: what's saved in the files over the mod's own.</summary>
    public static void Load()
    {
        int read = ReadFile(SheathFile, SheathFileShown, (name, v) =>
        {
            if (name == "place") Sheath.PlaceNow = v;
            else if (name == "turn") Sheath.TurnNow = v;
            else return false;
            return true;
        });
        if (read >= 0) Plugin.L.LogInfo($"Katana sheath: {read} value(s) read from {SheathFileShown}: {Describe(MSheath)}.");
        read = ReadFile(HoldFile, HoldFileShown, (name, v) =>
        {
            if (name == "hand") Combo.ReadyHandNow = v;
            else if (name == "turn") Combo.ReadyTurnNow = v;
            else return false;
            return true;
        });
        if (read >= 0) Plugin.L.LogInfo($"Katana hold: {read} value(s) read from {HoldFileShown}: {Describe(MHold)}.");
        read = ReadFile(OldAttackFile, OldAttackFileShown, TakeAttack);
        if (read >= 0) Plugin.L.LogInfo($"Katana attack 1: {read} value(s) read from {OldAttackFileShown} (1.7.0's file).");
        // (Twice: a pose's fingers are kept as the change from the grip's, which comes later in the file.)
        ReadFile(AttackFile, AttackFileShown, TakeAttack);
        read = ReadFile(AttackFile, AttackFileShown, TakeAttack);
        if (read >= 0) Plugin.L.LogInfo($"Katana attacks: {read} value(s) read from {AttackFileShown}: {Describe(MAttack)}.");
        foreach (var w in new[] { KatanaMoves.Weapon.Sabre, KatanaMoves.Weapon.Stalingrad, KatanaMoves.Weapon.Hook, KatanaMoves.Weapon.Iskander })
        {
            read = ReadFile(FileOf(w), FileShownOf(w), TakeAttack);
            if (read >= 0) Plugin.L.LogInfo($"{w} poses: {read} value(s) read from {FileShownOf(w)}.");
        }
    }

    /// <summary>A line of the attacks' file: attackN.key.line (1.7.0's file: key.line, attack 1).</summary>
    private static bool TakeAttack(string name, Vector3 v)
    {
        var parts = name.Split('.');
        if (parts.Length == 3 && parts[0].Trim() == "sheath" && parts[1].Trim() == "place")
        {
            // (Before 1.17.1 the sheath was a move of its own: sheath.place.place / .turn.)
            if (parts[2].Trim() == "place") Sheath.PlaceNow = v;
            else if (parts[2].Trim() == "turn") Sheath.TurnNow = v;
            else return false;
            return true;
        }
        int a = 0;
        if (parts.Length == 3)
        {
            a = Array.IndexOf(KatanaMoves.Ids, parts[0].Trim());
            parts = new[] { parts[1], parts[2] };
        }
        if (parts.Length != 2 || a < 0) return false;
        int k = Array.IndexOf(KatanaMoves.KeyIds(a), parts[0].Trim());
        if (k < 0) return false;
        string rowId = parts[1].Trim();
        if (rowId == "twist")
        {
            // (Before 1.20.0 a pose's blade twist was counted from the Katana's flat; now from its sharp side, a
            // quarter turn on. A twist set then is kept as it looked; an unset one leads with the sharp side now.)
            if (v.x != 0f) v.x -= 90f;
            rowId = KatanaMoves.RowId(KatanaMoves.Kind.PoseTwist);
        }
        for (int row = 0; row < KatanaMoves.Rows(a); row++)
        {
            if (KatanaMoves.RowId(KatanaMoves.RowKind(a, row)) != rowId) continue;
            KatanaMoves.Set(a, k, row, v);
            return true;
        }
        return false;
    }

    /// <summary>The values of a file (name = x, y, z per line); -1 without the file.</summary>
    private static int ReadFile(string file, string shown, Func<string, Vector3, bool> take)
    {
        if (!File.Exists(file)) return -1;
        int read = 0;
        try
        {
            foreach (var raw in File.ReadAllLines(file))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string name = line.Substring(0, eq).Trim().ToLowerInvariant();
                if (Three(line.Substring(eq + 1), out var v) && take(name, v)) read++;
            }
        }
        catch (Exception e) { Plugin.L.LogWarning($"Melee editor: couldn't read {shown}: {e.Message}"); }
        return read;
    }

    private static bool Three(string text, out Vector3 v)
    {
        v = default;
        var parts = text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3) return false;
        for (int i = 0; i < 3; i++)
        {
            if (!TryNum(parts[i], out float f)) return false;
            v = With(v, i, f);
        }
        return true;
    }

    private static void Save()
    {
        CommitTyping();
        try
        {
            var sb = new StringBuilder();
            if (Other)
            {
                if (Npc)
                {
                    sb.AppendLine($"# Melee Overhaul: how {WpnShort} fights with his sword. Made with the Melee Editor in game (End while you look at him).");
                    sb.AppendLine("# iskander1 = slash right to left, iskander2 = slash left to right: wind = the wind-up, start, middle, end = the cut.");
                    sb.AppendLine("# iskanderguard = his guard, iskanderstance = how he stands ready between his slashes. iskanderjump = the slam of his leap: wind = the sword over his head in the air. All lines are about him, not her.");
                    sb.AppendLine("# elbows = degrees the right / left elbow is swung out and up, the hands stay where they are (the third number isn't used).");
                    sb.AppendLine("# iskandershotgun = his shotgun: hand = his left hand (hip: from his left thigh bone, the others: from his left shoulder), blade = where the barrels point, body and elbows on top of his stance.");
                    sb.AppendLine("# iskanderreload = its reload, in the same numbers (coat, shells: blade = where his empty hand points): open = broken open, arm = under his right arm, coat = at the shells, shells = they're in the barrels, shut = shut again.");
                }
                else if (Wpn == KatanaMoves.Weapon.Stalingrad)
                {
                    sb.AppendLine("# Melee Overhaul: the Sword of Stalingrad's slashes, jump attack, spin cut and guard. Made with the Melee Editor in game (End with it in her hands).");
                    sb.AppendLine("# stal1 = slash right to left, stal2 = slash left to right, staljump = the jump attack: wind = the wind-up, start, middle, end = the cut.");
                    sb.AppendLine("# stalspin = the spin cut (right click): wind = its wind-up, out = the sword held out while she turns.");
                    sb.AppendLine("# stalback: place = metres from her chest bone to its hilt end (X right, Y up, Z forward); turn = degrees: X tilts it down, Y swings it out (90 = along her back), Z round its length.");
                    sb.AppendLine("# stalhold = how she holds it, not attacking: holdplace = metres and holdturn = degrees moved from the game's hold (on its right line); right / left slide = metres that hand sits along the hilt (X across the flat, Y toward the tip, Z toward the edge), turn = degrees it turns there; its fingers on right.");
                }
                else if (Wpn == KatanaMoves.Weapon.Hook)
                {
                    sb.AppendLine("# Melee Overhaul: the hook's slashes and its fingers at rest. Made with the Melee Editor in game (End with the hook in her hands).");
                    sb.AppendLine("# hook1 = slash from top left down to the right, hook2 = from top right down to the left: wind = the wind-up, start, middle, end = the cut.");
                    sb.AppendLine("# hookrest = her fingers on the hook while she isn't attacking.");
                    sb.AppendLine("# hookhip: place = metres from her hips bone to its hilt end (X right, Y up, Z forward); turn = degrees: X tilts it down, Y swings it out, Z round its length.");
                }
                else
                {
                    sb.AppendLine("# Melee Overhaul: the Sabre's slashes, perfect-parry swing, guard and carry. Made with the Melee Editor in game (End with the Sabre in her hands).");
                    sb.AppendLine("# sabre1 = slash left to right, sabre2 = slash right to left: wind = the wind-up, start, middle, end = the cut.");
                    sb.AppendLine("# sabreparry = the swing after a perfect parry: contact, sweep, out, settle. contact.fromguard = 1: its contact is the guard's pose (sabreguard; its contact lines only show it), 0: its own (its contact lines).");
                    sb.AppendLine("# sabreparry2 = the follow-up, the swing back after a second perfect parry within 1.2 seconds: contact, sweep, out, settle, back = on the way back to her guard.");
                    sb.AppendLine("# settletime = after a slash's cut she holds its end pose this many seconds, then goes back to her usual hold in this many (the whole slash's).");
                    sb.AppendLine("# sabrehip: place = metres from her hips bone to its hilt end (X right, Y up, Z forward); turn = degrees: X tilts it down, Y swings it out, Z round its length.");
                    sb.AppendLine("# sabrestab = the stab (right click, her left hand empty): stance = while the button is held, lunge = when it's let go (the same in third and in first person).");
                    sb.AppendLine("#   its hand = metres to her right hand from the middle between her shoulders (first person shows it higher up in the picture); bladeturn = degrees the blade is turned from pointing at the middle of the view (X down, Y to her right, Z round its length).");
                    sb.AppendLine("#   lfoot / rfoot = metres that foot stands from under her hips (to her right, forward; the third number isn't used); feetturn = degrees the right / left foot is turned out; elbows = degrees the right / left elbow is swung out and up.");
                    sb.AppendLine("#   infists = degrees the blade is tipped toward her knuckles in both fists; inhand / inhandturn = the sabre in her right hand, lplace / lturn = her left hand on the hilt, moved (metres) and turned (degrees).");
                    sb.AppendLine("#   times (on its first pose) = seconds into the stance, the lunge held, and back to her usual hold.");
                }
                sb.AppendLine("# hand = metres from her right shoulder to her right hand, in her turned chest (X to her right, Y up, Z forward).");
                sb.AppendLine("# blade = which way the blade points, in her view (X to her right, Y up, Z forward; made length 1).");
                sb.AppendLine("# body = degrees her chest turns to the right and leans forward (the third number isn't used).");
                sb.AppendLine("# weight = metres her hips go forward, down and to the right.");
                sb.AppendLine("# speed = the whole move's speed (on its first pose): 1 = as usual, 2 = twice as fast, 0.5 = half (0.25 to 3).");
                sb.AppendLine("# edgetwist = degrees the blade turns round its own length in that pose; + = clockwise seen from the hilt.");
                sb.AppendLine("# guard: place = metres and turn = degrees the guard moves the sword from where the game holds it.");
                sb.AppendLine("# sabrecarry: blade = degrees the blade points down, out to her right, and turns round itself while it hangs in her hand.");
                sb.AppendLine("# sabreguard: inhand, inhandturn, edgetwist = the same for the sabre in her hand in the guard.");
                sb.AppendLine("# sabrecarry: edgetwist = degrees the sabre turns round its own length in her hanging hand.");
                sb.AppendLine("# sabrecarry: inhand = metres and inhandturn = degrees the sabre sits moved and turned in her hand (X across the flat, Y toward the tip, Z toward the edge).");
                sb.AppendLine("# rfingers / lfingers = how far the right / left index, middle and ring fingers close (0 open .. 1 a tight fist); rfingers2 / lfingers2 = the little finger and thumb.");
                sb.AppendLine("# Delete this file for the mod's own.");
                foreach (int a in KatanaMoves.MovesOf(Wpn))
                    for (int k = 0; k < KatanaMoves.KeyNames(a).Length; k++)
                        for (int row = 0; row < KatanaMoves.Rows(a); row++)
                            if ((k == 0 || !KatanaMoves.FirstPoseOnly(a, KatanaMoves.RowKind(a, row)))
                                && (k == KatanaMoves.KeyNames(a).Length - 1 || KatanaMoves.RowKind(a, row) != KatanaMoves.Kind.Settle))
                                sb.AppendLine($"{KatanaMoves.Ids[a]}.{KatanaMoves.KeyIds(a)[k]}.{KatanaMoves.RowId(KatanaMoves.RowKind(a, row))} = " +
                                              Nums(KatanaMoves.Get(a, k, row), "0.####"));
            }
            else if (_attack)
            {
                sb.AppendLine("# Melee Overhaul: the Katana's attacks, putting it away, its dash cut (right click), its guard and perfect-parry swings, its ready hold, the hands' grip and the sheathed idle. Made with the Melee Editor in game.");
                sb.AppendLine("# attack1 = the rising cut, attack2 = the diagonal cut down, attack3 = flat left to right, attack4 = flat right to left.");
                sb.AppendLine("# sheathe: side = the blade swung round to her left side; swing, over = on the way to the sheath; sheath = her body as her hand reaches the sheath (hand and blade there aren't used).");
                sb.AppendLine("# dash: stance, start, middle, end of the cut, settle = where it settles while held.");
                sb.AppendLine("# guard.raised = the guard (block key): hand, blade, body, weight and the other lines as an attack pose's (edgetwist 0 = the mod's guard).");
                sb.AppendLine("# parry = the swing after a perfect parry: contact, sweep, out, settle; parry2 = the follow-up, the swing back after a second one within 1.2 seconds: contact, sweep, out, settle, back = on the way back to the guard.");
                sb.AppendLine("# wind = the wind-up (attack1's with the sword already out); start, middle, end = the cut (attack1's also out of the sheath).");
                sb.AppendLine("# hand = metres from her right shoulder to her right hand, in her turned chest (X to her right, Y up, Z forward).");
                sb.AppendLine("# blade = which way the blade points, from her body, level (X to her right, Y up, Z forward; made length 1).");
                sb.AppendLine("# body = degrees her chest turns to the right and leans forward (the third number isn't used).");
                sb.AppendLine("# weight = metres her hips go forward, down and to the right.");
                sb.AppendLine("# ready.hold: hand = metres from her eye in first person to her right hand (X right, Y up, Z forward); turn = degrees from the Sword of Stalingrad's hold.");
                sb.AppendLine("# grip.right / grip.left: slide = metres along the sword (X across the flat, Y toward the tip, Z toward the edge); turn = degrees of the hand on the hilt.");
                sb.AppendLine("# idle.right / idle.left (sheathed): place = metres from her hips bone (X right, Y up, Z forward); turn = degrees from the game's hand; blend = 0 (off) to 1.");
                sb.AppendLine("# idle ... sheathplace / sheathturn = where the sheath rests (its mouth, metres from her hips; degrees: X tilts its end down, Y swings it out, Z round).");
                sb.AppendLine("# ready/grip ... sheathplace / sheathturn and every pose's = the sheath moved and turned from where it rests.");
                sb.AppendLine("# stowed.sheath.sheathplace / sheathturn = where the sheath hangs while the Katana isn't in her hands (numbers as idle's).");
                sb.AppendLine("# edgetwist = degrees the blade turns round its own length in that pose, from its sharp side leading the cut (up when putting it away); + = clockwise seen from the hilt.");
                sb.AppendLine("# insheath = 1: in that pose the sword goes into the sheath (her hand there says how far in); 0 = off.");
                sb.AppendLine("# speed = the whole move's speed (on its first pose): 1 = as usual, 2 = twice as fast, 0.5 = half (0.25 to 3).");
                sb.AppendLine("# Delete this file for the mod's own.");
                foreach (int a in KatanaMoves.MovesOf(KatanaMoves.Weapon.Katana)) // (1.43.0: the guard too)
                    for (int k = 0; k < KatanaMoves.KeyNames(a).Length; k++)
                        for (int row = 0; row < KatanaMoves.Rows(a); row++)
                            if (KatanaMoves.Used(a, k, row) && (k == 0 || KatanaMoves.RowKind(a, row) != KatanaMoves.Kind.MoveSpeed))
                                sb.AppendLine($"{KatanaMoves.Ids[a]}.{KatanaMoves.KeyIds(a)[k]}.{KatanaMoves.RowId(KatanaMoves.RowKind(a, row))} = " +
                                              Nums(KatanaMoves.Get(a, k, row), "0.####"));
            }
            else if (_hold)
            {
                sb.AppendLine("# Melee Overhaul: how she holds the Katana ready (between cuts, before she puts it away). Made with the Melee Editor in game.");
                sb.AppendLine("# hand = metres from her eye in first person to her right hand on the grip (X to her right, Y up, Z forward).");
                sb.AppendLine("#   In third person it moves with her weapons, the way the game moves them there.");
                sb.AppendLine("# turn = degrees the sword is turned (about her hand) from the Sword of Stalingrad's hold: about her right (X), up (Y) and forward (Z).");
                sb.AppendLine("# Delete this file for the mod's own.");
                sb.AppendLine($"hand = {Nums(Combo.ReadyHandNow, "0.####")}");
                sb.AppendLine($"turn = {Nums(Combo.ReadyTurnNow, "0.##")}");
            }
            else
            {
                sb.AppendLine("# Melee Overhaul: where the Katana's sheath hangs at her left hip. Made with the sheath editor in game.");
                sb.AppendLine("# place = metres from her hips bone to the sheath's mouth (X to her right, Y up, Z forward).");
                sb.AppendLine("# turn = degrees from running straight back, edge up (X tilts its end down, Y swings its end out, Z turns it round).");
                sb.AppendLine("# Delete this file for the mod's own.");
                sb.AppendLine($"place = {Nums(Sheath.PlaceNow, "0.####")}");
                sb.AppendLine($"turn = {Nums(Sheath.TurnNow, "0.##")}");
            }
            File.WriteAllText(Other ? FileOf(Wpn) : _attack ? AttackFile : _hold ? HoldFile : SheathFile, sb.ToString());
            _dirty = false;
            Flash($"Saved to {FileShown}");
            Plugin.L.LogInfo($"{Thing} saved to {FileShown}: {Describe(_mode)}.");
        }
        catch (Exception e) { Flash($"Couldn't save: {e.Message}"); }
    }

    private static string Describe(int mode)
    {
        if (mode == MHold) return $"hand ({Nums(Combo.ReadyHandNow, "0.####")}) turn ({Nums(Combo.ReadyTurnNow, "0.##")})";
        if (mode == MSheath) return $"place ({Nums(Sheath.PlaceNow, "0.####")}) turn ({Nums(Sheath.TurnNow, "0.##")})";
        var sb = new StringBuilder();
        foreach (int a in KatanaMoves.MovesOf(KatanaMoves.Weapon.Katana)) // (1.43.0: the guard too)
            for (int k = 0; k < KatanaMoves.KeyNames(a).Length; k++)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append($"{MoveName(a)} {KatanaMoves.KeyNames(a)[k].ToLowerInvariant()}:");
                for (int row = 0; row < KatanaMoves.Rows(a); row++)
                {
                    var kind = KatanaMoves.RowKind(a, row);
                    if (KatanaMoves.Used(a, k, row))
                        sb.Append($" {KatanaMoves.RowId(kind)} ({Nums(KatanaMoves.Get(a, k, row), KatanaMoves.Format(kind))})");
                }
            }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ the editor

    private const int KPlace = 0, KTurn = 1;
    /// <summary>(1.42.0) The attacks' speed line shows the real attack speed (the weapon's own times the move's), not the
    /// move's multiplier (saved as before: the multiplier). 0 = not an attack (its line stays "Move speed").</summary>
    private static float AttackSpeedBase(int a) => a is 0 or 1 or 2 or 3 ? Plugin.KatanaSpeed.Value
        : a is Combo.SabreSlash1 or Combo.SabreSlash2 or Combo.HookSlash1 or Combo.HookSlash2 ? Plugin.AttackSpeed.Value
        : a is Combo.StalSlash1 or Combo.StalSlash2 ? Plugin.AttackSpeed.Value * Math.Clamp(Plugin.TwoHandedSpeed.Value, 0.25f, 1f)
        : 0f;

    private static bool IsAttackSpeed(int row) => _attack && RowKind(row) == KatanaMoves.Kind.MoveSpeed && AttackSpeedBase(_atk) > 0f;

    private static Vector3 ShownSpeed(int row, Vector3 v) => IsAttackSpeed(row) ? new Vector3(v.x * AttackSpeedBase(_atk), 0f, 0f) : v;

    private static string RowName(int row) => IsAttackSpeed(row) ? "Attack speed" : _attack ? (_atk == Combo.StalBack && RowKind(row) is KatanaMoves.Kind.HipPlace or KatanaMoves.Kind.HipTurn
                                                         ? (RowKind(row) == KatanaMoves.Kind.HipPlace ? "Back place" : "Back turn")
                                                         : KatanaMoves.WeaponOf(_atk) == KatanaMoves.Weapon.Hook ? KatanaMoves.RowName(RowKind(row)).Replace("Sabre", "Hook") // (1.41.0)
                                                         : KatanaMoves.RowName(RowKind(row)))
                                            : _hold ? (row == KPlace ? "Hand place" : "Blade turn")
                                                    : (row == KPlace ? "Sheath place" : "Sheath turn");

    public static bool Open { get; private set; }
    private static int _sel, _comp = -1;
    private static bool _timeStopped;
    private static float _timeWas = 1f;

    // typing a number
    private static int _editRow = -1, _editComp = -1;
    private static string _editText = "";
    private static bool Typing => _editRow >= 0;

    // dragging
    private static int _dragButton = -1;
    private static bool _warp;
    private static Point _anchor;
    private static Vector2 _lastMouse;
    private static bool Dragging => _dragButton >= 0;

    private const float MoveStep = 0.0002f; // metres per pixel
    private const float TurnStep = 0.25f;   // degrees per pixel

    // messages
    private static string _flash = "", _toast = "";
    private static float _flashUntil, _toastUntil;

    private static void Flash(string text)
    {
        _flash = text;
        _flashUntil = Time.unscaledTime + 6f;
    }

    private static void Toast(string text)
    {
        _toast = text;
        _toastUntil = Time.unscaledTime + 4f;
    }

    private static bool HoldOn => Plugin.HoldEditorOn.Value;
    private static bool SheathOn => Plugin.SheathEditorOn.Value;
    private static bool AttackOn => Plugin.AttackEditorOn.Value;

    /// <summary>Every frame (Update): its key, and while it's open, the mouse and keys.</summary>
    public static void Tick()
    {
        FreeView.Restore(); // (the GUI pass didn't put it back)
        if (!HoldOn && !SheathOn && !AttackOn)
        {
            if (Open) Close();
            return;
        }
        bool pressed;
        Bypass = true;
        try { pressed = Input.GetKeyDown(Key); }
        finally { Bypass = false; }

        if (Npc && Open) { }
        else if (KatanaMoves.OtherInHand is { } held) _lastHeld = held; // (1.34.0: which hip End opens on)
        else if (Block.KatanaInHand) _lastHeld = KatanaMoves.Weapon.Katana;
        if (!Open)
        {
            if (pressed) TryOpen();
            return;
        }
        // Closed with its key, out of the level, its setting switched off, or (the hold) the Katana out of her hands.
        // (1.25.0) The Katana put away with the attack editor open: on to "Not equipped", while the sheath shows.
        // (1.34.0) The Sabre / hook put away with its editor open: on to "At her hip", while it hangs there.
        if (Other && !Npc && !KatanaMoves.IsHip(_atk) && !KatanaMoves.InHand(_atk))
        {
            int hip = Wpn == KatanaMoves.Weapon.Hook ? Combo.HookHip : Wpn == KatanaMoves.Weapon.Sabre ? Combo.SabreHip
                    : Wpn == KatanaMoves.Weapon.Stalingrad ? Combo.StalBack : -1;
            if (hip >= 0 && KatanaMoves.Shows(hip)) PickAttack(hip);
        }
        if (_attack && !Other && !Block.KatanaInHand && _atk != KatanaMoves.Stowed && Sheath.Showing) PickAttack(KatanaMoves.Stowed);
        if (pressed || !Refs.InLevel || (_attack ? !AttackOn || !AttackShows : _hold ? !HoldOn || !Block.KatanaInHand : !SheathOn))
        {
            Close();
            return;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Bypass = true;
        try { ReadInput(); }
        catch (Exception e) { Util.Warn("katana-editor", e); }
        finally { Bypass = false; }
    }

    /// <summary>The attack editor has something to show: the Katana in her hands, or (Not equipped) the sheath.</summary>
    private static bool AttackShows => Other ? KatanaMoves.Shows(_atk) : Block.KatanaInHand || (_atk == KatanaMoves.Stowed && Sheath.Showing);

    private static void TryOpen()
    {
        if (!Refs.InLevel)
        {
            Toast("Melee editor: start or load a game first.");
            return;
        }
        var man = AttackOn ? NpcMelee.LookedAt() : null;
        if (man is not null)
        {
            // (1.5.8) She looks at somebody who fights with a sword: his moves.
            _mode = MAttack;
            int first = NpcMoves.First + Array.IndexOf(NpcMoves.All, man.Who) * NpcMoves.PerFighter;
            if (_atk < first || _atk >= first + NpcMoves.PerFighter) _atk = first;
        }
        else if (AttackOn && KatanaMoves.OtherInHand is { } other)
        {
            // (1.26.0) The Sabre editor: the Sabre's own moves (1.29.0: the Stalingrad's, the hook's).
            _mode = MAttack;
            if (KatanaMoves.WeaponOf(_atk) != other || (_atk == Combo.SabreStab && Dual.Active)) _atk = KatanaMoves.MovesOf(other)[0];
        }
        else if (AttackOn && Block.KatanaInHand)
        {
            _mode = MAttack;
            if (KatanaMoves.WeaponOf(_atk) != KatanaMoves.Weapon.Katana) _atk = 0;
        }
        else if (AttackOn && !(_lastHeld == KatanaMoves.Weapon.Katana && Sheath.Showing) && (Hip.Showing(Combo.SabreHip) || Hip.Showing(Combo.HookHip) || Hip.Showing(Combo.StalBack)))
        {
            // (1.34.0) Nothing in her hands: where the Sabre or the hook hangs at her hip (the one she last held first).
            _mode = MAttack;
            // (1.35.0: or the Stalingrad on her back.)
            bool sabreHip = Hip.Showing(Combo.SabreHip), hookHip = Hip.Showing(Combo.HookHip), back = Hip.Showing(Combo.StalBack);
            int last = _lastHeld switch
            {
                KatanaMoves.Weapon.Hook => Combo.HookHip, KatanaMoves.Weapon.Stalingrad => Combo.StalBack, _ => Combo.SabreHip,
            };
            _atk = Hip.Showing(last) ? last : sabreHip ? Combo.SabreHip : hookHip ? Combo.HookHip : back ? Combo.StalBack : Combo.SabreHip;
            _key = 0;
        }
        else if (AttackOn && Sheath.Showing)
        {
            // (1.25.0) Without the Katana in her hands: only "Not equipped", the sheath where it hangs then.
            _mode = MAttack;
            _atk = KatanaMoves.Stowed;
            _key = 0;
        }
        else if (HoldOn && Block.KatanaInHand) _mode = MHold;
        else if (SheathOn && Sheath.Showing) _mode = MSheath;
        else
        {
            Toast(AttackOn || HoldOn ? "Melee editor: she needs a Katana, the Sabre, the Sword of Stalingrad or a hook (Cheat Menu: Items, Weapons), or look at Iskander."
                         : "Sheath editor: the sheath only shows while she has a Katana (Cheat Menu: Items, Weapons).");
            return;
        }
        if (!HookInput())
        {
            Toast("Melee editor: couldn't hook the mouse and keys (see the log).");
            return;
        }
        _sel = Math.Min(KPlace, RowCount - 1);
        _key = Math.Min(_key, KeyCount - 1);
        _comp = -1;
        _editRow = -1;
        _dragButton = -1;
        _timeStopped = false;
        _dirty = false;
        Open = true;
        Combo.HoldEditing = _hold;
        FreeView.Around(man is not null);
        if (man is not null) NpcMelee.EditOpen(man, _atk, _key);
        ShowPose();
        if (man is not null) ToggleTime(); // (he'd go on fighting her)
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Plugin.L.LogInfo($"Melee editor open ({Thing.ToLowerInvariant()}): {Describe(_mode)}.");
    }

    /// <summary>The pose picked, on whom it is for, and not playing.</summary>
    private static void ShowPose()
    {
        Combo.EditAttack = _attack && !Npc ? _atk : -1;
        Combo.EditKey = _key;
        if (Npc)
        {
            NpcMelee.EditMove = _atk;
            NpcMelee.EditKey = _key;
        }
        PlayAt = -1f;
    }

    /// <summary>Seconds into playing the move, or -1.</summary>
    private static float PlayAt
    {
        get => Npc ? NpcMelee.EditPlay : Combo.EditPlay;
        set
        {
            if (Npc) NpcMelee.EditPlay = value;
            else Combo.EditPlay = value;
        }
    }

    private static KatanaMoves.Weapon _lastHeld = KatanaMoves.Weapon.Katana;

    public static void Close()
    {
        if (!Open) return;
        Hip.Rescan();
        CommitTyping();
        _dragButton = -1;
        if (_timeStopped) Time.timeScale = _timeWas;
        _timeStopped = false;
        Open = false;
        Combo.HoldEditing = false;
        Combo.EditAttack = -1;
        Combo.EditPlay = -1f;
        NpcMelee.EditClose();
        FreeView.Off();
        _closedFrame = Time.frameCount;
        try
        {
            // Back in gameplay: hand the mouse back to the camera.
            if (Refs.InLevel && Time.timeScale > 0f)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
        catch (Exception e) { Util.Warn("katana-editor-close", e); }
        Plugin.L.LogInfo(_dirty ? $"Melee editor closed, not saved: {Describe(_mode)}." : $"Melee editor closed: {Describe(_mode)}.");
        if (_dirty) Toast($"{Thing}: the changes stay until you quit the game; Save (Ctrl+S) in the editor keeps them.");
    }

    private static bool Ctrl => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
    private static bool Shift => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    private static bool Alt => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
    private static float Mult => (Shift ? 10f : 1f) * (Alt ? 50f : 1f) * (Ctrl ? 0.1f : 1f);

    private static void ReadInput()
    {
        if (Typing) TypeKeys();
        else if (Input.GetKeyDown(KeyCode.Escape))
        {
            Close();
            return;
        }
        else Keys();

        var m = MouseGui();
        bool overPanel = _panel.Contains(m);
        if (!Dragging)
        {
            if (Input.GetMouseButtonDown(0))
            {
                if (overPanel) Press(m);
                else BeginDrag(0);
            }
            else if (Input.GetMouseButtonDown(1) && !overPanel) BeginDrag(1);
            else if (Input.GetMouseButtonDown(2) && !overPanel && FreeView.On) BeginDrag(2); // the free view: turn around
        }
        float wheel = Input.mouseScrollDelta.y;
        if (wheel != 0f && !overPanel) FreeView.Zoom(wheel);
        if (Dragging)
        {
            if (!Input.GetMouseButton(_dragButton)) _dragButton = -1;
            else DragStep();
        }
    }

    private static void Keys()
    {
        if (Ctrl && Input.GetKeyDown(KeyCode.S))
        {
            Save();
            return;
        }
        if (Input.GetKeyDown(KeyCode.UpArrow)) Select(_sel - 1, -1);
        if (Input.GetKeyDown(KeyCode.DownArrow)) Select(_sel + 1, -1);
        if (Input.GetKeyDown(KeyCode.LeftArrow)) _comp = Math.Max(-1, _comp - 1);
        if (Input.GetKeyDown(KeyCode.RightArrow)) _comp = Math.Min(MaxComp(_sel), _comp + 1);
        if (_attack)
        {
            // 1-5: the pose; Shift+1-6: the move. Tab: the next pose (Shift+Tab the one before).
            if (Input.GetKeyDown(KeyCode.Tab)) PickKey((_key + (Shift ? KeyCount - 1 : 1)) % KeyCount);
            var digits = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6,
                                 KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0 }; // (Shift+0: Not equipped)
            for (int i = 0; i < digits.Length; i++)
                if (Input.GetKeyDown(digits[i]))
                {
                    if (Shift)
                    {
                        if (!Other) PickAttack(i);
                        else if (i < KatanaMoves.MovesOf(Wpn).Length) PickAttack(KatanaMoves.MovesOf(Wpn)[i]);
                    }
                    else PickKey(i);
                }
            if (!Other && Input.GetKeyDown(KeyCode.G)) PickAttack(KatanaMoves.Guard); // (1.43.0: the guard)
            if (!Other && Input.GetKeyDown(KeyCode.H)) PickAttack(KatanaMoves.Parry); // (1.5.8: its parry swings)
            if (!Other && Input.GetKeyDown(KeyCode.J)) PickAttack(KatanaMoves.Parry2);
            if (Input.GetKeyDown(KeyCode.P)) Play();
        }
        if (!Ctrl && Input.GetKeyDown(KeyCode.V)) Flash(Shift ? FreeView.Reset() : FreeView.Toggle());
        if (!Ctrl) FreeView.Fly(Shift);
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            if (IsToggle(_sel)) ToggleRow(_sel);
            else BeginTyping(_sel, _comp);
        }
        if (!Ctrl && Input.GetKeyDown(KeyCode.T)) ToggleTime();
        if (!Ctrl && (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Delete))) ResetRow();
        int nudge = 0;
        if (Input.GetKeyDown(KeyCode.KeypadPlus) || Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.PageUp)) nudge = 1;
        if (Input.GetKeyDown(KeyCode.KeypadMinus) || Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.PageDown)) nudge = -1;
        if (nudge != 0) Nudge(nudge);
    }

    // (1.22.0) A pose's "In the sheath" line: an on/off switch, clicked (or Enter) to flip it.
    // (1.39.1) And the Sabre parry contact's "Guard pose".
    private static bool IsToggle(int row) => _attack && row >= 0 && row < RowCount && RowKind(row) is KatanaMoves.Kind.PoseInSheath or KatanaMoves.Kind.FromGuard;

    private static void ToggleRow(int row)
    {
        CommitTyping();
        if (!RowUsed(row))
        {
            SetRow(row, Values(row)); // (says why)
            return;
        }
        bool on = Values(row).x < 0.5f;
        PlayAt = -1f;
        SetRow(row, new Vector3(on ? 1f : 0f, 0f, 0f));
        if (RowKind(row) == KatanaMoves.Kind.FromGuard)
            Flash(on ? "Guard pose: on. Contact is the guard's pose again (set it in 4 Guard)."
                     : "Guard pose: off. Contact is its own pose now, starting as the guard's.");
        else Flash(on ? "In the sheath: on. Her hand place there sets how far in." : "In the sheath: off.");
    }

    private static void Select(int row, int comp)
    {
        CommitTyping();
        _sel = (row % RowCount + RowCount) % RowCount;
        _comp = Math.Min(comp, MaxComp(_sel));
    }

    /// <summary>The attacks: show and edit another pose of the picked attack.</summary>
    private static void PickKey(int k)
    {
        CommitTyping();
        if (k >= KeyCount) return;
        _key = Math.Max(0, k);
        ShowPose();
    }

    /// <summary>The attacks: show and edit another attack (the same pose of it).</summary>
    private static void PickAttack(int a)
    {
        CommitTyping();
        a = Math.Clamp(a, 0, KatanaMoves.Count - 1);
        if (KatanaMoves.WeaponOf(a) != KatanaMoves.WeaponOf(_atk)) return; // (each weapon's moves stay apart)
        if (a >= KatanaMoves.SabreFirst && !KatanaMoves.Shows(a))
        {
            Flash($"That one needs {KatanaMoves.WeaponName(KatanaMoves.WeaponOf(a))} in {(Npc ? "his" : "her")} hands.");
            return;
        }
        if (a < KatanaMoves.SabreFirst && a != KatanaMoves.Stowed && !Block.KatanaInHand)
        {
            Flash("That one needs the Katana in her hands (equip it first). Without it: Not equipped (Shift+0).");
            return;
        }
        if (a == Combo.SabreStab && Dual.Active) // (1.5.8: there's no stab then)
        {
            Flash("The stab needs both hands: she has a pistol in her left one now.");
            return;
        }
        _atk = a;
        Hip.Rescan();
        _sel = Math.Min(_sel, KatanaMoves.Rows(_atk) - 1);
        _comp = Math.Min(_comp, MaxComp(_sel));
        _key = Math.Min(_key, KeyCount - 1);
        ShowPose();
    }

    /// <summary>The attacks: play the picked attack slowly, then back to the picked pose.</summary>
    private static void Play()
    {
        CommitTyping();
        if (!KatanaMoves.HasKeys(_atk))
        {
            Flash("Nothing to play: it shows as it is.");
            return;
        }
        PlayAt = 0f;
    }

    private static void ToggleTime()
    {
        if (_timeStopped)
        {
            Time.timeScale = _timeWas;
            _timeStopped = false;
        }
        else
        {
            _timeWas = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            _timeStopped = true;
        }
    }

    // ------------------------------------------------------------------ dragging

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    private static void BeginDrag(int button)
    {
        CommitTyping();
        _dragButton = button;
        _lastMouse = Input.mousePosition;
        try { _warp = GetCursorPos(out _anchor); }
        catch { _warp = false; }
    }

    /// <summary>The mouse's move since last frame (pixels; y down), the cursor put back at the drag's start.</summary>
    private static Vector2 CursorDelta()
    {
        if (_warp)
        {
            try
            {
                if (GetCursorPos(out var p))
                {
                    var d = new Vector2(p.X - _anchor.X, p.Y - _anchor.Y);
                    if (d.x != 0f || d.y != 0f) SetCursorPos(_anchor.X, _anchor.Y);
                    return d;
                }
            }
            catch { _warp = false; }
        }
        Vector2 mp = Input.mousePosition;
        var dd = new Vector2(mp.x - _lastMouse.x, -(mp.y - _lastMouse.y));
        _lastMouse = mp;
        return dd;
    }

    private static void DragStep()
    {
        var d = CursorDelta();
        if (d.x == 0f && d.y == 0f) return;
        float k = 1080f / Math.Max(480f, Screen.height); // the same feel on any screen
        if (_dragButton == 2)
        {
            FreeView.Drag(new Vector2(d.x * k, d.y * k), Shift);
            return;
        }
        if (_attack) ChangeAttack(_sel, _dragButton, d.x * k, d.y * k, Mult);
        else if (_hold) ChangeHold(_sel, _dragButton, d.x * k, d.y * k, Mult);
        else ChangeSheath(_sel, _dragButton, d.x * k, d.y * k, Mult);
    }

    /// <summary>The directions of the view on the screen: the free view's while it's drawn, else the game camera's.</summary>
    private sealed class View
    {
        public Vector3 right, up, forward;
    }

    private static View Cam()
    {
        if (FreeView.Active)
        {
            var r = FreeView.ViewRot;
            return new View { right = r * Vector3.right, up = r * Vector3.up, forward = r * Vector3.forward };
        }
        try
        {
            var c = Camera.main;
            if (!Util.Alive(c)) return null;
            var t = c.transform;
            return new View { right = t.right, up = t.up, forward = t.forward };
        }
        catch { return null; }
    }

    /// <summary>The weapons' frame (the weapon slot's parent): the hold's numbers are counted in it.</summary>
    private static Quaternion? WeaponsFrame()
    {
        var cp = Refs.Cam;
        if (!Util.Alive(cp)) return null;
        var slot = cp.WeaponSlot;
        if (!Util.Alive(slot)) return null;
        var parent = slot.parent;
        return Util.Alive(parent) ? Combo.HoldFrame(parent.rotation) : null; // (her body's, while the Katana goes by it)
    }

    /// <summary>
    /// The hold. Its place: left drag moves her hand on the screen, right drag toward or away from you. Its turn: left
    /// drag turns the blade about her hand so its tip follows the mouse, right drag turns it round its length.
    /// </summary>
    private static void ChangeHold(int row, int button, float dx, float dy, float mult)
    {
        if (row == KPlace)
        {
            var p = Combo.ReadyHandNow;
            if (_comp >= 0) p = With(p, _comp, Get(p, _comp) - dy * MoveStep * mult);
            else
            {
                var cam = Cam();
                var frame = WeaponsFrame();
                if (cam is null || frame is null) return;
                var world = button == 0 ? cam.right * dx + cam.up * -dy : cam.forward * -dy;
                p += Quaternion.Inverse(frame.Value) * (world * (MoveStep * mult));
            }
            Combo.ReadyHandNow = Clamp1(p);
        }
        else
        {
            var t = Combo.ReadyTurnNow;
            if (_comp >= 0) t = With(t, _comp, Wrap(Get(t, _comp) - dy * TurnStep * mult));
            else
            {
                var q = Quaternion.Euler(t);
                var blade = q * Combo.ReadyBladeBase; // where the blade points now, in the weapons' frame
                Quaternion turn;
                if (button == 0)
                {
                    var cam = Cam();
                    var frame = WeaponsFrame();
                    if (cam is null || frame is null) return;
                    var drag = Quaternion.Inverse(frame.Value) * (cam.right * dx + cam.up * -dy);
                    var axis = Vector3.Cross(blade, drag); // turning about this moves the tip the way the mouse went
                    if (axis.sqrMagnitude < 1e-8f) return;
                    turn = Quaternion.AngleAxis(Mathf.Sqrt(dx * dx + dy * dy) * TurnStep * mult, axis.normalized);
                }
                else turn = Quaternion.AngleAxis(dx * TurnStep * mult, blade);
                var e = (turn * q).eulerAngles;
                t = new Vector3(Wrap(e.x), Wrap(e.y), Wrap(e.z));
            }
            Combo.ReadyTurnNow = t;
        }
        _dirty = true;
    }

    /// <summary>
    /// The attacks. Hand: left drag moves it on the screen, right drag toward or away from you. Blade: left drag, its tip
    /// follows the mouse; right drag tips it toward or away from you. Turn, lean: left-right turns her, up-down leans
    /// her. Weight: left drag to her right/left and down/up, right drag forward/back.
    /// </summary>
    private static void ChangeAttack(int row, int button, float dx, float dy, float mult)
    {
        PlayAt = -1f; // (back to the picked pose, to see the change)
        if (!RowUsed(row)) return;
        if (_atk == KatanaMoves.Ready && row < 2)
        {
            ChangeHold(row == 0 ? KPlace : KTurn, button, dx, dy, mult); // (the old hold editor's way)
            return;
        }
        var kind = RowKind(row);
        if (kind is KatanaMoves.Kind.PoseInSheath or KatanaMoves.Kind.FromGuard) return; // (a switch: click it)
        var v = Values(row);
        if (_comp >= 0)
        {
            float step = KatanaMoves.IsAngle(kind) ? TurnStep : kind == KatanaMoves.Kind.Blade ? 0.002f
                       : KatanaMoves.IsAmount(kind) ? 0.005f : MoveStep;
            v = With(v, _comp, Get(v, _comp) - dy * step * mult);
        }
        else
        {
            var cam = Cam();
            if (cam is null) return;
            var world = button == 0 ? cam.right * dx + cam.up * -dy : cam.forward * -dy;
            switch (kind)
            {
                case KatanaMoves.Kind.Hand:
                case KatanaMoves.Kind.StabHand:
                case KatanaMoves.Kind.Slide:
                case KatanaMoves.Kind.Place:
                case KatanaMoves.Kind.PoseLPlace:
                case KatanaMoves.Kind.PoseSheathPlace:
                case KatanaMoves.Kind.SheathPlace:
                case KatanaMoves.Kind.HipPlace:
                case KatanaMoves.Kind.PoseLSheath:
                case KatanaMoves.Kind.GuardPlace:
                case KatanaMoves.Kind.HoldPlace:
                case KatanaMoves.Kind.CarryPlace:
                case KatanaMoves.Kind.GuardRSlide:
                case KatanaMoves.Kind.GuardLSlide:
                {
                    var frame = kind is KatanaMoves.Kind.GuardPlace or KatanaMoves.Kind.HoldPlace ? SlotParentFrame()
                              : kind == KatanaMoves.Kind.CarryPlace ? SwordWorldFrame()
                              : Npc ? NpcMelee.EditChest(_atk, _key)
                              : kind is KatanaMoves.Kind.Hand or KatanaMoves.Kind.StabHand ? Combo.EditHandFrame(_atk, _key)
                              : kind is KatanaMoves.Kind.Slide or KatanaMoves.Kind.PoseLPlace or KatanaMoves.Kind.GuardRSlide or KatanaMoves.Kind.GuardLSlide ? SwordWorldFrame()
                              : kind == KatanaMoves.Kind.PoseLSheath ? Sheath.WorldRotation : BodyWorldFrame();
                    if (frame is null) return;
                    v += Quaternion.Inverse(frame.Value) * (world * (MoveStep * mult));
                    break;
                }
                case KatanaMoves.Kind.Blade:
                {
                    var frame = Npc ? NpcMelee.EditFace : Combo.EditViewFrame();
                    if (frame is null) return;
                    var drag = Quaternion.Inverse(frame.Value) * world;
                    var axis = Vector3.Cross(v, drag); // turning about this moves the tip the way the mouse went
                    if (axis.sqrMagnitude < 1e-8f) return;
                    float amount = button == 0 ? Mathf.Sqrt(dx * dx + dy * dy) : Math.Abs(dy);
                    v = Quaternion.AngleAxis(amount * TurnStep * mult, axis.normalized) * v;
                    break;
                }
                case KatanaMoves.Kind.StabAim: // (1.5.8, as the ready hold's) left drag: the tip follows the mouse, right drag: round its length
                {
                    var frame = Combo.StabAimFrame(_key);
                    if (frame is null) return;
                    var q = Quaternion.Euler(v);
                    var blade = q * Vector3.forward;
                    Quaternion turn;
                    if (button == 0)
                    {
                        var axis = Vector3.Cross(blade, Quaternion.Inverse(frame.Value) * world);
                        if (axis.sqrMagnitude < 1e-8f) return;
                        turn = Quaternion.AngleAxis(Mathf.Sqrt(dx * dx + dy * dy) * TurnStep * mult, axis.normalized);
                    }
                    else turn = Quaternion.AngleAxis(dx * TurnStep * mult, blade);
                    var e = (turn * q).eulerAngles;
                    v = new Vector3(Wrap(e.x), Wrap(e.y), Wrap(e.z));
                    break;
                }
                case KatanaMoves.Kind.StabFootL: // over the ground: left-right on the screen, up = away from you
                case KatanaMoves.Kind.StabFootR:
                {
                    var frame = Npc ? NpcMelee.EditFace : Combo.StabGroundFrame();
                    if (frame is null) return;
                    Vector3 side = cam.right, away = Math.Abs(cam.forward.y) < 0.95f ? cam.forward : cam.up;
                    side.y = away.y = 0f;
                    var step = Quaternion.Inverse(frame.Value) * (side.normalized * dx + away.normalized * -dy) * (MoveStep * mult);
                    v += new Vector3(step.x, step.z, 0f);
                    break;
                }
                case KatanaMoves.Kind.StabTimes: // left drag: into the stance, right drag: the lunge held (right or up = longer)
                    if (button == 0) v.x += (dx - dy) * 0.005f * mult;
                    else v.y += (dx - dy) * 0.005f * mult;
                    break;
                case KatanaMoves.Kind.Body:
                    if (button != 0) return;
                    v.x += dx * TurnStep * mult;
                    v.y += dy * TurnStep * mult;
                    break;
                case KatanaMoves.Kind.Weight:
                    if (button == 0)
                    {
                        v.z += dx * MoveStep * mult;
                        v.y += dy * MoveStep * mult;
                    }
                    else v.x += -dy * MoveStep * mult;
                    break;
                case KatanaMoves.Kind.Blend:
                    v.x += -dy * 0.005f * mult;
                    break;
                case KatanaMoves.Kind.MoveSpeed: // drag right or up: faster
                    v.x += (dx - dy) * 0.005f * mult;
                    break;
                case KatanaMoves.Kind.Settle: // left drag: the hold, right drag: the way back (right or up = longer)
                    if (button == 0) v.x += (dx - dy) * 0.005f * mult;
                    else v.y += (dx - dy) * 0.005f * mult;
                    break;
                case KatanaMoves.Kind.Elbow: // drag right or up: out and up
                case KatanaMoves.Kind.PoseTwist: // drag right or up: clockwise seen from the hilt
                case KatanaMoves.Kind.StabTilt: // drag right or up: toward her knuckles
                    v.x += (dx - dy) * TurnStep * mult;
                    break;
                case KatanaMoves.Kind.PoseSheathTurn:
                case KatanaMoves.Kind.SheathTurn:
                case KatanaMoves.Kind.HipTurn:
                    if (button == 0)
                    {
                        v.y += OutSign() * dx * TurnStep * mult; // left-right: swings the end out or in
                        v.x += dy * TurnStep * mult;             // down-up: tilts the end down or up
                    }
                    else v.z += dx * TurnStep * mult;            // right button: round its length
                    break;
                case KatanaMoves.Kind.PoseElbows: // left drag: the right arm's, right drag: the left arm's
                case KatanaMoves.Kind.PoseRolls:
                case KatanaMoves.Kind.StabFeetOut: // (and the feet's)
                    if (button == 0) v.x += (dx - dy) * TurnStep * mult;
                    else v.y += (dx - dy) * TurnStep * mult;
                    break;
                case KatanaMoves.Kind.Curl:
                case KatanaMoves.Kind.Curl2: // all its fingers at once: up closes them
                case KatanaMoves.Kind.PoseR:
                case KatanaMoves.Kind.PoseR2:
                case KatanaMoves.Kind.PoseL:
                case KatanaMoves.Kind.PoseL2:
                {
                    float d = -dy * 0.005f * mult;
                    v += new Vector3(d, d, KatanaMoves.MaxComp(kind) >= 2 ? d : 0f);
                    break;
                }
                default: // a hand's turn: left drag up-down / left-right, right drag round
                    if (button == 0)
                    {
                        v.x += dy * TurnStep * mult;
                        v.y += dx * TurnStep * mult;
                    }
                    else v.z += dx * TurnStep * mult;
                    break;
            }
        }
        SetRow(row, v);
    }

    /// <summary>The sword's own frame in the world (the grip's numbers), or null.</summary>
    private static Quaternion? SwordWorldFrame()
    {
        var cp = Refs.Cam;
        if (!Util.Alive(cp)) return null;
        var slot = cp.WeaponSlot;
        return Util.Alive(slot) ? slot.rotation * Combo.SwordFrame : null;
    }

    /// <summary>The frame the game's weapon pose numbers are in (the weapon slot's parent), or null (the Sabre's guard).</summary>
    private static Quaternion? SlotParentFrame()
    {
        var cp = Refs.Cam;
        if (!Util.Alive(cp)) return null;
        var slot = cp.WeaponSlot;
        return Util.Alive(slot) && Util.Alive(slot.parent) ? slot.parent.rotation : null;
    }

    /// <summary>Her body's frame in the world (the sheathed idle's numbers), or null.</summary>
    private static Quaternion? BodyWorldFrame()
    {
        var b = Sheath.BodyRotation;
        if (b is not null) return b.Value;
        return Carry.BodyFrame(out var q) ? q : null;
    }

    /// <summary>
    /// +1 or -1: whether swinging the sheath's end out (away from her, to her left) moves it to the right on the
    /// screen, so dragging right always moves the end to the right.
    /// </summary>
    private static float OutSign()
    {
        var cam = Cam();
        var body = Sheath.BodyRotation;
        if (cam is null || body is null) return 1f;
        return Vector3.Dot(cam.right, body.Value * Vector3.left) < 0f ? -1f : 1f;
    }

    private static void ChangeSheath(int row, int button, float dx, float dy, float mult)
    {
        if (row == KPlace)
        {
            var p = Sheath.PlaceNow;
            if (_comp >= 0) p = With(p, _comp, Get(p, _comp) - dy * MoveStep * mult);
            else
            {
                var cam = Cam();
                var body = Sheath.BodyRotation;
                if (cam is null || body is null) return;
                var world = button == 0 ? cam.right * dx + cam.up * -dy : cam.forward * -dy;
                p += Quaternion.Inverse(body.Value) * (world * (MoveStep * mult));
            }
            Sheath.PlaceNow = Clamp1(p);
        }
        else
        {
            var t = Sheath.TurnNow;
            if (_comp >= 0) t = With(t, _comp, Wrap(Get(t, _comp) - dy * TurnStep * mult));
            else if (button == 0)
            {
                t.y = Wrap(t.y + OutSign() * dx * TurnStep * mult); // left-right: swings the end out or in
                t.x = Wrap(t.x + dy * TurnStep * mult);             // down-up: tilts the end down or up
            }
            else t.z = Wrap(t.z + dx * TurnStep * mult);            // right button: round its length
            Sheath.TurnNow = t;
        }
        _dirty = true;
    }

    private static void Nudge(int sign)
    {
        if (_comp < 0)
        {
            Flash("Pick X, Y or Z first (click it, or Left/Right).");
            return;
        }
        // 10 pixels' worth per press
        if (_attack) ChangeAttack(_sel, 0, 0f, -10f * sign, Mult);
        else if (_hold) ChangeHold(_sel, 0, 0f, -10f * sign, Mult);
        else ChangeSheath(_sel, 0, 0f, -10f * sign, Mult);
    }

    private static float Wrap(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        else if (a <= -180f) a += 360f;
        return a;
    }

    private static Vector3 Clamp1(Vector3 p) => new(Math.Clamp(p.x, -1f, 1f), Math.Clamp(p.y, -1f, 1f), Math.Clamp(p.z, -1f, 1f));

    // ------------------------------------------------------------------ values of a line

    // (Vector3's own indexer may be stripped from the game build: these stand in for it.)
    private static float Get(Vector3 v, int i) => i == 0 ? v.x : i == 1 ? v.y : v.z;
    private static Vector3 With(Vector3 v, int i, float f) => i == 0 ? new Vector3(f, v.y, v.z) : i == 1 ? new Vector3(v.x, f, v.z) : new Vector3(v.x, v.y, f);

    private static Vector3 Values(int row) => _attack ? ShownSpeed(row, KatanaMoves.Get(_atk, _key, row)) : _hold ? (row == KPlace ? Combo.ReadyHandNow : Combo.ReadyTurnNow)
                                                    : (row == KPlace ? Sheath.PlaceNow : Sheath.TurnNow);

    private static Vector3 Defaults(int row) => _attack ? ShownSpeed(row, KatanaMoves.Get(_atk, _key, row, true)) : _hold ? (row == KPlace ? Combo.DefaultReadyHand : Combo.DefaultReadyTurn)
                                                      : (row == KPlace ? Sheath.DefaultPlace : Sheath.DefaultTurn);

    private static void SetValue(int row, int c, float v)
    {
        if (_attack)
        {
            SetRow(row, With(Values(row), c, v));
            return;
        }
        if (row == KPlace)
        {
            v = Math.Clamp(v, -1f, 1f);
            if (_hold) Combo.ReadyHandNow = With(Combo.ReadyHandNow, c, v);
            else Sheath.PlaceNow = With(Sheath.PlaceNow, c, v);
        }
        else
        {
            v = Wrap(v);
            if (_hold) Combo.ReadyTurnNow = With(Combo.ReadyTurnNow, c, v);
            else Sheath.TurnNow = With(Sheath.TurnNow, c, v);
        }
        _dirty = true;
    }

    private static string Format(int row) => _attack ? KatanaMoves.Format(RowKind(row))
                                                     : row == KPlace ? "0.000" : "0.0";

    /// <summary>A whole line at once (an attack's blade is made length 1, so its numbers can't be set one by one).</summary>
    private static void SetRow(int row, Vector3 v)
    {
        if (!_attack)
        {
            for (int c = 0; c < 3; c++) SetValue(row, c, Get(v, c));
            return;
        }
        if (!RowUsed(row))
        {
            Flash(_atk == Combo.SabreParry ? "Guard pose is a line of Contact only."
                  : IsToggle(row) ? "Putting it away always goes into the sheath."
                                  : "At the sheath her hand and the blade go where the sheath is (Sheathed idle places it).");
            return;
        }
        // (1.39.1) Changing a line of the parry's contact while it is the guard's pose makes it a pose of its own, starting
        // as the guard's (not its move speed: the whole swing's; nor Guard pose switched on).
        var kind = RowKind(row);
        if (_atk == Combo.SabreParry && _key == 0 && Combo.ParryFromGuard && kind != KatanaMoves.Kind.MoveSpeed
            && (kind != KatanaMoves.Kind.FromGuard || v.x < 0.5f) && (v - Values(row)).sqrMagnitude > 1e-12f)
        {
            Combo.ContactFromGuard();
            Flash("Contact is its own pose now, starting as the guard's (its Guard pose line: on again for the guard's).");
        }
        if (IsAttackSpeed(row)) v = new Vector3(v.x / AttackSpeedBase(_atk), 0f, 0f); // (1.42.0: kept as the move's multiplier)
        KatanaMoves.Set(_atk, _key, row, v);
        _dirty = true;
    }

    /// <summary>The line counts for the pose picked (at the sheath, her hand and the blade go where the sheath is).</summary>
    private static bool RowUsed(int row) => !_attack || KatanaMoves.Used(_atk, _key, row);

    private static void ResetRow()
    {
        SetRow(_sel, Defaults(_sel));
        Flash($"{RowName(_sel)}: back to the mod's own.");
    }

    private static void ResetAll()
    {
        if (_attack)
        {
            int was = _key;
            for (_key = 0; _key < KeyCount; _key++)
                for (int row = 0; row < RowCount; row++)
                    if (RowUsed(row)) SetRow(row, Defaults(row));
            _key = was;
            string what = MoveName(_atk);
            Flash($"{char.ToUpperInvariant(what[0])}{what.Substring(1)}: all poses back to the mod's own (Save to keep it that way).");
            return;
        }
        for (int row = 0; row < 2; row++) SetRow(row, Defaults(row));
        Flash("Back to the mod's own (Save to keep it that way).");
    }

    // ------------------------------------------------------------------ typing

    private static void BeginTyping(int row, int comp)
    {
        _editRow = row;
        _editComp = comp;
        var v = Values(row);
        _editText = comp >= 0 ? Num(Get(v, comp), "0.####") : Nums(v, "0.####");
    }

    private static void TypeKeys()
    {
        foreach (char c in Input.inputString ?? "")
        {
            if (c == '\b')
            {
                if (_editText.Length > 0) _editText = _editText.Substring(0, _editText.Length - 1);
            }
            else if (c == '\n' || c == '\r')
            {
                CommitTyping();
                return;
            }
            else if (!char.IsControl(c) && _editText.Length < 60) _editText += c;
        }
        if (Input.GetKeyDown(KeyCode.Escape)) _editRow = -1; // the typed value dropped
    }

    private static void CommitTyping()
    {
        int row = _editRow, comp = _editComp;
        _editRow = -1;
        if (row < 0) return;
        if (comp >= 0)
        {
            if (TryNum(_editText, out float f)) SetValue(row, comp, f);
            else Flash($"\"{_editText}\" isn't a number.");
            return;
        }
        if (!Three(_editText, out var v))
        {
            Flash($"\"{_editText}\" isn't three numbers (x, y, z).");
            return;
        }
        SetRow(row, v);
    }

    private static bool TryNum(string text, out float f) =>
        float.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out f);

    private static string Num(float v, string format) => v.ToString(format, CultureInfo.InvariantCulture);

    private static string Nums(Vector3 v, string format) => $"{Num(v.x, format)}, {Num(v.y, format)}, {Num(v.z, format)}";

    // ------------------------------------------------------------------ keeping the game out of the mouse and keys

    /// <summary>The editor itself is reading the keyboard and mouse.</summary>
    private static bool Bypass;
    private static int _closedFrame = -100;
    private static bool _hooked, _hookFailed;

    // Blocks one frame past closing, so the Esc that closed it doesn't also open the game's pause menu.
    private static bool Blocking => (Open || Time.frameCount <= _closedFrame + 1) && !Bypass;

    private static bool HookInput()
    {
        if (_hooked) return true;
        if (_hookFailed) return false;
        var harmony = new Harmony(Plugin.Guid + ".katana-editor");
        int keys = 0;
        bool cursor;
        try
        {
            var key = new HarmonyMethod(typeof(KatanaEditor), nameof(InputPrefix)) { priority = Priority.First };
            foreach (var n in new[] { "GetKey", "GetKeyDown", "GetKeyUp" })
                if (TryPatch(harmony, AccessTools.Method(typeof(Input), n, new[] { typeof(KeyCode) }), key)) keys++;
            foreach (var n in new[] { "GetMouseButton", "GetMouseButtonDown", "GetMouseButtonUp" })
                if (TryPatch(harmony, AccessTools.Method(typeof(Input), n, new[] { typeof(int) }), key)) keys++;
            var axis = new HarmonyMethod(typeof(KatanaEditor), nameof(InputAxisPrefix)) { priority = Priority.First };
            foreach (var n in new[] { "GetAxis", "GetAxisRaw" })
                if (TryPatch(harmony, AccessTools.Method(typeof(Input), n, new[] { typeof(string) }), axis)) keys++;
            cursor = TryPatch(harmony, typeof(Cursor).GetProperty(nameof(Cursor.lockState))?.GetSetMethod(),
                         new HarmonyMethod(typeof(KatanaEditor), nameof(LockStatePrefix)))
                     & TryPatch(harmony, typeof(Cursor).GetProperty(nameof(Cursor.visible))?.GetSetMethod(),
                         new HarmonyMethod(typeof(KatanaEditor), nameof(VisiblePrefix)));
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Melee editor: input hooks failed: {e.Message}");
            _hookFailed = true;
            return false;
        }
        Plugin.L.LogInfo($"Melee editor: input hooks {keys}/8, cursor {cursor}.");
        _hooked = keys > 0;
        _hookFailed = !_hooked;
        return _hooked;
    }

    private static bool TryPatch(Harmony harmony, MethodBase method, HarmonyMethod prefix)
    {
        if (method == null) return false;
        try
        {
            harmony.Patch(method, prefix);
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Melee editor: couldn't hook {method.DeclaringType?.Name}.{method.Name}: {e.Message}");
            return false;
        }
    }

    private static bool InputPrefix(ref bool __result)
    {
        if (!Blocking) return true;
        __result = false;
        return false;
    }

    private static bool InputAxisPrefix(ref float __result)
    {
        if (!Blocking) return true;
        __result = 0f;
        return false;
    }

    private static void LockStatePrefix(ref CursorLockMode value)
    {
        if (Open) value = CursorLockMode.None;
    }

    private static void VisiblePrefix(ref bool value)
    {
        if (Open) value = true;
    }

    // ------------------------------------------------------------------ the panel (OnGUI, Repaint only)

    private const float W = 470f, X0 = 16f, Y0 = 56f, Pad = 10f, TitleH = 28f, LineH = 25f, LabelW = 120f, FieldW = 100f;
    private const float InfoH = 70f, HelpH = 66f;

    private static Rect _panel;
    private static Vector2 _mouse;

    private struct Click { public Rect R; public Action Do; }
    private struct Field { public Rect R; public int Row, Comp; }

    private static readonly List<Click> Clicks = new();
    private static readonly List<Field> Fields = new();

    private static float Scale() => Math.Clamp(Screen.height / 1080f, 0.75f, 3f);

    private static Vector2 MouseGui()
    {
        float s = Scale();
        var m = Input.mousePosition;
        return new Vector2(m.x / s, (Screen.height - m.y) / s);
    }

    private static void Press(Vector2 m)
    {
        foreach (var f in Fields)
        {
            if (!f.R.Contains(m)) continue;
            if (IsToggle(f.Row))
            {
                Select(f.Row, 0);
                ToggleRow(f.Row);
                return;
            }
            if (f.Row == _sel && f.Comp == _comp && !Typing) BeginTyping(f.Row, f.Comp);
            else Select(f.Row, f.Comp);
            return;
        }
        CommitTyping();
        for (int i = Clicks.Count - 1; i >= 0; i--)
        {
            if (!Clicks[i].R.Contains(m)) continue;
            try { Clicks[i].Do(); }
            catch (Exception e) { Util.Warn("katana-editor-click", e); }
            return;
        }
    }

    /// <summary>OnGUI: the panel while it's open, a message for a moment after.</summary>
    public static void Paint()
    {
        FreeView.Restore(); // (after drawing: the camera back where the game has it)
        if (!Open && Time.unscaledTime >= _toastUntil) return;
        var ev = Event.current;
        if (ev == null || ev.type != EventType.Repaint) return;
        try
        {
            Ui.Ensure();
            float s = Scale();
            var prev = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            _mouse = MouseGui();
            Clicks.Clear();
            Fields.Clear();
            if (Open) Draw();
            else
            {
                _panel = Rect.zero;
                float w = 640f;
                GUI.Label(new Rect((Screen.width / s - w) / 2f, 40f, w, 34f), _toast, Ui.Toast);
            }
            GUI.matrix = prev;
        }
        catch (Exception e) { Util.Warn("katana-editor-paint", e); }
    }

    private static void Draw()
    {
        float h = TitleH + 6f + 24f + 32f + (_attack ? (Other ? 60f : 88f) : 0f) + RowCount * LineH + 4f + InfoH + 4f + 32f + 22f
                  + (_attack ? HelpH + 42f : HelpH) + Pad * 2f;
        _panel = new Rect(X0, Y0, W, h);
        GUI.Label(_panel, "", Ui.WindowBg);
        GUI.Label(new Rect(X0, Y0, W, TitleH), Other ? $"MELEE EDITOR - {WpnShort.ToUpperInvariant()}" : _attack ? "MELEE EDITOR - KATANA" : _hold ? "KATANA HOLD EDITOR" : "SHEATH EDITOR", Ui.Title);
        GUI.Label(new Rect(X0, Y0, W - 8f, TitleH), $"{Key} / Esc = close", Ui.TitleHint);

        float y = Y0 + TitleH + 6f;
        bool shows = _attack ? AttackShows : _hold ? Block.KatanaInHand : Sheath.Showing;
        string state = _attack
            ? !shows ? (Npc ? "he has no sword in his hands now" : Other ? $"she has no {WpnShort} in her hands now" : "she has no Katana in her hands now")
              : _atk is Combo.SabreGuard or Combo.StalGuard || (_atk == KatanaMoves.Guard && Combo.EditPlay < 0f) ? "showing: the guard (held up while this is open)"
              : _atk == Combo.HookRest ? "showing: the hook as she holds it, not attacking"
              : _atk == Combo.StalHold ? "showing: the Stalingrad as she holds it, not attacking"
              : KatanaMoves.IsHip(_atk) ? $"showing: {MoveName(_atk)} (while it isn't in her hands)"
              : _atk == Combo.SabreCarry ? "showing: the carry (she lets it hang while she isn't attacking)"
              : _atk == KatanaMoves.Stowed ? "showing: the sheath as it hangs while the Katana isn't in her hands"
              : PlayAt >= 0f ? $"playing {MoveName(_atk)} slowly" : $"showing: {MoveName(_atk)}, {KatanaMoves.KeyNames(_atk)[_key].ToLowerInvariant()}"
            : _hold
            ? shows ? "the Katana held ready (she keeps it out while this is open)" : "she has no Katana in her hands now"
            : shows ? "the Katana's sheath at her left hip" : "the sheath isn't showing now (she needs a Katana)";
        GUI.Label(new Rect(X0 + Pad, y, W - 2f * Pad, 18f), _dirty ? $"{state}   ·   unsaved changes" : state,
            _dirty || !shows ? Ui.Warn : Ui.Dim);
        y += 24f;

        Button(new Rect(X0 + Pad, y, 200f, 24f), _timeStopped ? "Time: stopped (T)" : "Time: running (T)", ToggleTime, _timeStopped);
        if (_attack) Button(new Rect(X0 + Pad + 204f, y, 120f, 24f), "Play (P)", Play, PlayAt >= 0f);
        Button(new Rect(X0 + W - Pad - 120f, y, 120f, 24f), FreeView.On ? "View: free (V)" : "View: game (V)",
            () => Flash(FreeView.Toggle()), FreeView.On);
        y += 32f;

        if (_attack)
        {
            // The combo's moves on one line, the holds on the next.
            int keys = KeyCount;
            for (int line = 0; line < (Other ? 1 : 2); line++)
            {
                // (1.43.0: the Katana's guard on the first line, after the dash cut; 1.5.8: its parries on the second, before the holds)
                var list = Other ? KatanaMoves.MovesOf(Wpn) : line == 0 ? KatanaMoves.KatanaAttackLine : KatanaMoves.KatanaHoldLine;
                int count = list.Length;
                var texts = new string[count];
                for (int i = 0; i < count; i++) texts[i] = (line == 1 && list[i] < KatanaMoves.KatanaCount ? $"{(list[i] + 1) % 10} " : "") + KatanaMoves.Names[list[i]];
                var widths = Widths(texts, W - 2f * Pad - 4f * (count - 1));
                float bx = X0 + Pad;
                for (int i = 0; i < count; i++)
                {
                    int a0 = list[i];
                    Button(new Rect(bx, y, widths[i], 24f), texts[i], () => PickAttack(a0), a0 == _atk);
                    bx += widths[i] + 4f;
                }
                y += 28f;
            }
            float kw = (W - 2f * Pad - 4f * (keys - 1)) / keys;
            for (int k = 0; k < keys; k++)
            {
                int k0 = k;
                Button(new Rect(X0 + Pad + k * (kw + 4f), y, kw, 24f), $"{k + 1} {KatanaMoves.KeyNames(_atk)[k]}", () => PickKey(k0), k == _key);
            }
            y += 32f;
        }

        for (int i = 0; i < RowCount; i++)
        {
            DrawRow(i, new Rect(X0 + Pad, y, W - 2f * Pad, LineH - 2f));
            y += LineH;
        }
        y += 4f;

        DrawInfo(new Rect(X0 + Pad, y, W - 2f * Pad, InfoH));
        y += InfoH + 4f;

        float b3 = (W - 2f * Pad - 8f) / 3f;
        Button(new Rect(X0 + Pad, y, b3, 26f), "Reset line (R)", ResetRow);
        Button(new Rect(X0 + Pad + (b3 + 4f), y, b3, 26f), "Reset all", ResetAll);
        Button(new Rect(X0 + Pad + 2f * (b3 + 4f), y, b3, 26f), "Save (Ctrl+S)", Save, _dirty);
        y += 32f;

        if (Time.unscaledTime < _flashUntil) GUI.Label(new Rect(X0 + Pad, y, W - 2f * Pad, 20f), _flash, Ui.Flash);
        y += 22f;

        GUI.Label(new Rect(X0 + Pad, y, W - 2f * Pad, _attack ? HelpH + 42f : HelpH), _attack
            ? (Other ? $"1-{Math.Max(4, KeyCount)} or Tab = pose, Shift+1-{KatanaMoves.MovesOf(Wpn).Length} = move" : "1-5 or Tab = pose, Shift+1-9, Shift+0, G (guard), H, J (parries) = move") + ", P = play it slowly. V = free camera (middle drag turns, " +
              $"Shift+middle slides, wheel zooms, WASD/QE fly). Drag in the view: left button = move {(Npc ? "his" : "her")} hand on the screen / " +
              "the blade's tip follows the mouse / turn (left-right) and lean (up-down); right button = toward-away. " +
              "Shift x10, Alt x50, Ctrl x0.1. Click X/Y/Z to change one number; click it again or Enter to type. " +
              "Up/Down = line, R = reset line."
            : _hold
            ? "Drag in the view: left button = move her hand on the screen / the blade's tip follows the mouse; " +
              "right button = toward-away / turn it round its length. Shift x10, Alt x50, Ctrl x0.1. Click X/Y/Z to " +
              "change one number (drag up/down or +/-); click it again or Enter to type. Up/Down = line, R = reset line."
            : "Drag in the view: left button = move on the screen / swing the end (left-right) and tilt it (up-down); " +
              "right button = toward-away / turn it round its length. Shift x10, Alt x50, Ctrl x0.1. Click X/Y/Z to change " +
              "one number (drag up/down or +/-); click it again or Enter to type. Up/Down = line, R = reset line.", Ui.Help);
    }

    /// <summary>
    /// The widths of a line of buttons, together <paramref name="room"/>: all the same, or, when a text wouldn't fit then,
    /// by their texts (1.5.8: the Sabre has eight moves now). (GUIStyle.CalcSize may be stripped: the letters' own widths.)
    /// </summary>
    private static float[] Widths(string[] texts, float room)
    {
        var w = new float[texts.Length];
        float even = room / w.Length, sum = 0f, most = 0f;
        for (int i = 0; i < w.Length; i++)
        {
            w[i] = 2f; // (the edges)
            foreach (char c in texts[i]) w[i] += 11f * LetterWidth(c);
            sum += w[i];
            most = Math.Max(most, w[i]);
        }
        for (int i = 0; i < w.Length; i++) w[i] = most + 4f <= even ? even : w[i] + (room - sum) / w.Length;
        return w;
    }

    /// <summary>A bold Arial letter's width (1 = the letters' size).</summary>
    private static float LetterWidth(char c) => c switch
    {
        ' ' or '.' or ',' or 'i' or 'j' or 'l' or 'I' => 0.278f,
        'f' or 't' or '-' or '(' or ')' => 0.333f,
        'r' => 0.389f,
        'b' or 'd' or 'g' or 'h' or 'n' or 'o' or 'p' or 'q' or 'u' or 'L' or 'F' or 'T' or 'Z' => 0.611f,
        'E' or 'P' or 'S' or 'V' or 'X' or 'Y' => 0.667f,
        'w' or 'G' or 'O' or 'Q' => 0.778f,
        'm' or 'M' or 'W' => 0.889f,
        >= 'A' and <= 'Z' => 0.722f,
        _ => 0.57f,
    };

    private static void DrawRow(int idx, Rect rect)
    {
        bool sel = idx == _sel;
        var v = Values(idx);
        var d = Defaults(idx);
        bool changed = Math.Abs(v.x - d.x) > 1e-4f || Math.Abs(v.y - d.y) > 1e-4f || Math.Abs(v.z - d.z) > 1e-4f;
        if (sel) GUI.Label(rect, "", Ui.RowSel);
        else if (rect.Contains(_mouse)) GUI.Label(rect, "", Ui.RowHover);
        var labelR = new Rect(rect.x, rect.y, LabelW, rect.height);
        bool used = RowUsed(idx);
        GUI.Label(labelR, RowName(idx), !used ? Ui.Dim : changed ? Ui.RowNameChanged : sel ? Ui.RowNameSel : Ui.RowName);
        int i0 = idx;
        Clicks.Add(new Click { R = labelR, Do = () => Select(i0, -1) });

        float x = rect.x + LabelW + 4f;
        string fmt = Format(idx);
        var looks = new[] { Ui.BoxX, Ui.BoxY, Ui.BoxZ };
        if (!used)
        {
            GUI.Label(new Rect(x, rect.y + 1f, 3f * FieldW + 8f, rect.height - 2f),
                _atk == Combo.SabreParry ? "only on Contact"
                : IsToggle(idx) ? "always, while she puts it away" : "goes where the sheath is", Ui.Dim);
            return;
        }
        if (IsToggle(idx))
        {
            bool on = v.x >= 0.5f, fromGuard = RowKind(idx) == KatanaMoves.Kind.FromGuard;
            DrawField(new Rect(x, rect.y + 1f, 3f * FieldW + 8f, rect.height - 2f), idx, 0,
                fromGuard ? (on ? "On: the guard's pose" : "Off: its own pose") : on ? "On: in the sheath" : "Off",
                on ? Ui.ButtonOn : looks[0]);
            return;
        }
        for (int c = 0; c <= MaxComp(idx); c++)
            DrawField(new Rect(x + c * (FieldW + 4f), rect.y + 1f, FieldW, rect.height - 2f), idx, c, Num(Get(v, c), fmt), looks[c]);
    }

    private static void DrawField(Rect r, int row, int comp, string text, GUIStyle look)
    {
        bool typing = Typing && _editRow == row && (_editComp == comp || _editComp < 0);
        bool picked = row == _sel && _comp == comp;
        if (typing)
        {
            bool caret = (int)(Time.unscaledTime * 2f) % 2 == 0;
            string shown = _editComp < 0 && comp > 0 ? "" : _editText + (caret ? "|" : "");
            GUI.Label(r, shown, Ui.BoxFocus);
        }
        else GUI.Label(r, text, picked ? Ui.BoxPicked : look);
        Fields.Add(new Field { R = r, Row = row, Comp = comp });
    }

    private static void DrawInfo(Rect r)
    {
        GUI.Label(r, "", Ui.Panel);
        string title, now, help;
        // (Past a keyed move's hand, blade, body and weight every line has its own text: 1.39.0 also the Sabre's elbow and grip.)
        if (_attack && (!KatanaMoves.HasKeys(_atk) || RowKind(_sel) is not (KatanaMoves.Kind.Hand or KatanaMoves.Kind.Blade
                                                                             or KatanaMoves.Kind.Body or KatanaMoves.Kind.Weight)))
        {
            AttackInfo(RowKind(_sel), out title, out now, out help);
            if (IsAttackSpeed(_sel)) // (1.42.0)
            {
                float b = AttackSpeedBase(_atk);
                title = "Attack speed (the whole attack, every pose)";
                now = $"the weapon's own is {b:0.##} (the Sabre 1.3); 2 x it = twice as fast ({b * Combo.MinMoveSpeed:0.##} to {b * Combo.MaxMoveSpeed:0.##})";
                help = "How fast this attack plays in game (and in Play). The same on every pose. Drag right or up " +
                       "for faster, or click it and type a number.";
            }
        }
        else if (_attack && _sel == KHand)
        {
            title = "Hand place (metres from her right shoulder)";
            now = "in her turned chest: X to her right, Y up, Z forward";
            help = "Where her right hand is in this pose. Left drag moves it on the screen, right drag toward or away " +
                   "from you.";
        }
        else if (_attack && _sel == KBlade)
        {
            title = "Blade points (from her body, length 1)";
            now = "X to her right, Y up, Z forward (level, wherever the camera is)";
            help = "Which way the blade points from her hand. Left drag: the tip follows the mouse. Right drag tips it " +
                   (_atk == KatanaMoves.Guard ? "toward or away from you. Blade twist turns its edge."
                                              : "toward or away from you. The edge faces the way the cut moves.");
        }
        else if (_attack && _sel == KBody)
        {
            title = "Turn, lean (degrees)";
            now = "X turns her chest to the right, Y leans her forward";
            help = "Left drag: left-right turns her, up-down leans her." +
                   (_atk == Combo.SabreStab ? " In first person she turns and leans less." : "");
        }
        else if (_attack)
        {
            title = "Weight (metres her hips move)";
            now = "X forward, Y down, Z to her right";
            help = "Left drag moves her hips to the side and down, right drag forward or back. Her feet stay put." +
                   (_atk == Combo.SabreStab ? " In first person she goes less far forward." : "");
        }
        else if (_hold && _sel == KPlace)
        {
            title = "Hand place (metres from her eye in first person)";
            now = "X to her right (minus = left), Y up, Z forward";
            help = "Where her right hand holds the grip. Left drag moves it on the screen, right drag toward or away " +
                   "from you. Third person moves it with her weapons, like the game does.";
        }
        else if (_hold)
        {
            title = "Blade turn (degrees from the Stalingrad's hold)";
            now = "turned about her hand: X her right, Y up, Z forward";
            help = "0, 0, 0 = held like the Sword of Stalingrad. Left drag: the blade's tip follows the mouse. " +
                   "Right drag turns it round its length (where the edge faces).";
        }
        else if (_sel == KPlace)
        {
            title = "Sheath place (metres from her hips)";
            now = "X to her right (minus = left), Y up, Z forward";
            help = "Where the sheath's mouth is. Left drag moves it on the screen, right drag toward or away from you.";
        }
        else
        {
            title = "Sheath turn (degrees)";
            now = "X tilts the end down, Y swings the end out, Z turns it round";
            help = "0, 0, 0 = straight back, edge up. Left drag swings the end (left-right) and tilts it (up-down); " +
                   "right drag turns it round its length.";
        }
        if (Npc)
        {
            title = His(title);
            now = His(now);
            help = His(help);
            if (NpcMoves.Shoots(_atk)) ShotInfo(RowKind(_sel), ref title, ref now, ref help);
        }
        GUI.Label(new Rect(r.x + 6f, r.y + 2f, r.width - 12f, 18f), title, Ui.InfoTitle);
        GUI.Label(new Rect(r.x + 6f, r.y + 20f, r.width - 12f, 16f), now, Ui.Info);
        GUI.Label(new Rect(r.x + 6f, r.y + 38f, r.width - 12f, r.height - 40f), help, Ui.Help);
    }

    /// <summary>(1.5.8) The info box's words when they're about him.</summary>
    private static string His(string text) => text.Replace("turns her,", "turns him,").Replace("leans her", "leans him")
        .Replace("Her ", "His ").Replace(" her ", " his ").Replace("she ", "he ");

    /// <summary>(1.5.11) ... and about his shotgun: his left hand and the gun instead of his right one and the sword.</summary>
    private static void ShotInfo(KatanaMoves.Kind kind, ref string title, ref string now, ref string help)
    {
        bool loads = NpcMoves.Reloads(_atk), hip = _key == 0 && !loads, empty = loads && _key is 2 or 3; // (the last: his hand has let go of it)
        switch (kind)
        {
            case KatanaMoves.Kind.Hand:
                title = hip ? "Hand place (metres from his left thigh bone)" : "Hand place (metres from his left shoulder)";
                now = "X to his right, Y up, Z forward";
                help = (hip ? "Where the shotgun hangs, and where his left hand takes hold of it." : empty ? "Where his left hand is with the shells." : "Where his left hand holds the shotgun in this pose.") +
                       " Left drag moves it on the screen, right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.Blade:
                title = empty ? "Hand points (length 1)" : "Barrels point (length 1)";
                help = (empty ? "Which way his fist points with the shells. Left drag: it follows the mouse. Right drag tips it" :
                        loads && _key < 2 ? "Which way the gun points; the open barrels hang down from there. Left drag: it follows the mouse. Right drag tips it" :
                        "Which way the barrels point. Left drag: they follow the mouse. Right drag tips them") + " toward or away from you." +
                       (_key >= 2 && !loads ? " In a fight straight ahead (0, 0, 1) is at the one he shoots at." : "");
                break;
            case KatanaMoves.Kind.Body:
                now = "on top of his stance: X turns his chest to the right, Y leans him forward";
                break;
            case KatanaMoves.Kind.PoseTwist:
                title = "Shotgun twist (degrees)";
                now = "round its length";
                help = "Drag right or up to turn it clockwise, seen from behind it.";
                break;
            case KatanaMoves.Kind.PoseElbows:
                now = "on top of his stance";
                break;
        }
    }

    /// <summary>The info box for the ready hold, the grip and the sheathed idle.</summary>
    private static void AttackInfo(KatanaMoves.Kind kind, out string title, out string now, out string help)
    {
        switch (kind)
        {
            case KatanaMoves.Kind.ReadyHand:
                title = "Hand place (metres from her eye in first person)";
                now = "X to her right (minus = left), Y up, Z forward";
                help = "Where her right hand holds the Katana between cuts. Left drag moves it on the screen, right drag " +
                       "toward or away from you.";
                break;
            case KatanaMoves.Kind.ReadyTurn:
                title = "Blade turn (degrees from the Stalingrad's hold)";
                now = "turned about her hand: X her right, Y up, Z forward";
                help = "Left drag: the blade's tip follows the mouse. Right drag turns it round its length.";
                break;
            case KatanaMoves.Kind.Slide:
                title = "Slide on the hilt (metres)";
                now = "X across the flat, Y toward the tip, Z toward the edge";
                help = "Where this hand holds the hilt (the right hand keeps its place, the sword slides through it). " +
                       "Left drag moves it on the screen, right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.Turn:
                title = "Hand turn (degrees, on the hilt)";
                now = "about X across the flat, Y along the blade, Z toward the edge";
                help = "Turns this hand where it holds the hilt. Left drag: up-down and left-right; right drag turns it " +
                       "round the other way.";
                break;
            case KatanaMoves.Kind.Place:
                title = "Hand place (metres from her hips)";
                now = "X to her right (minus = left), Y up, Z forward";
                help = "With the Katana sheathed: where this hand goes (e.g. the left on the sheath; it holds the sheath " +
                       "this way in the one-handed moves too). Moving it switches it on. Left drag moves it on the screen, " +
                       "right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.HandTurn:
                title = "Hand turn (degrees from the game's own)";
                now = "about her right (X), up (Y) and forward (Z)";
                help = "Left drag: up-down and left-right; right drag turns it round the other way.";
                break;
            case KatanaMoves.Kind.PoseRTurn:
                title = "Right hand turn in this pose (degrees, on the hilt)";
                now = "about X across the flat, Y along the blade, Z toward the edge";
                help = "On top of the Grip's turn, blended through the move. Left drag: up-down and left-right; right " +
                       "drag turns it round the other way.";
                break;
            case KatanaMoves.Kind.StabHand:
                title = "Hand place (metres from between her shoulders)";
                now = "her right hand: X to her right, Y up, Z forward";
                help = "The left one goes along, just under it. Left drag moves it on the screen, right drag toward or away " +
                       "from you. In first person it's shown higher up.";
                break;
            case KatanaMoves.Kind.StabAim:
                title = "Blade turn (degrees from pointing at the crosshair)";
                now = "X tip down, Y tip to her right, Z round its length";
                help = "0, 0, 0 = straight at what she looks at, the edge down. Left drag: the tip follows the mouse. Right " +
                       "drag turns it round its length.";
                break;
            case KatanaMoves.Kind.StabFootL:
            case KatanaMoves.Kind.StabFootR:
                title = (kind == KatanaMoves.Kind.StabFootL ? "Left" : "Right") + " foot (metres from under her hips)";
                now = "X to her right (minus = left), Y forward (minus = back)";
                help = "Where that foot stands. Left drag moves it over the ground: left-right on the screen, up = away from " +
                       "you. The free camera (V) shows her feet.";
                break;
            case KatanaMoves.Kind.StabFeetOut:
                title = "Feet turned out (degrees, X right foot, Y left)";
                now = "0 = straight ahead, + = the toes outward";
                help = "Left drag: the right foot; right drag: the left foot (drag right or up for out). Her knees go along.";
                break;
            case KatanaMoves.Kind.StabTilt:
                title = "Blade in her fists (degrees, both hands)";
                now = "0 = straight up out of them, + = tipped toward her knuckles";
                help = "The blade keeps pointing where it does, her wrists bend: more with her arms stretched out. Drag right " +
                       "or up for +.";
                break;
            case KatanaMoves.Kind.StabTimes:
                title = "Times (seconds, the whole stab)";
                now = "X = into the stance, Y = the lunge held, Z = back to her usual hold";
                help = "The lunge itself takes 0.2, the dash up to 0.28. The same on every pose. Click a number and type it, " +
                       "or drag it up or down.";
                break;
            case KatanaMoves.Kind.PoseLPlace:
                title = "Left hand place in this pose (metres, on the hilt)";
                now = "X across the flat, Y toward the tip, Z toward the edge";
                help = (_atk == Combo.SabreStab ? "From its place just under the right one. Left drag moves "
                                                : "Slides it on the hilt, on top of the Grip's slide, blended through the move. Left drag moves ") +
                       "it on the screen, right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.PoseLTurn:
                title = "Left hand turn in this pose (degrees, on the hilt)";
                now = "about X across the flat, Y along the blade, Z toward the edge";
                help = "Blended through the move. Left drag: up-down and left-right; right drag turns it round the other " +
                       "way.";
                break;
            case KatanaMoves.Kind.PoseLSheath:
                title = "Left hand on the sheath in this pose (metres)";
                now = "X across the sheath, Y along it toward its end, Z toward its edge";
                help = "Her left hand holds the sheath in this move, as in Sheathed idle, and goes with it wherever the " +
                       "Sheath lines move it. 0, 0, 0 = Sheathed idle's hold. Left drag moves it on the screen, right " +
                       "drag toward or away from you.";
                break;
            case KatanaMoves.Kind.PoseLSheathTurn:
                title = "Left hand turn on the sheath in this pose (degrees)";
                now = "about X across the sheath, Y along it, Z toward its edge";
                help = "From Sheathed idle's hold, blended through the move. Left drag: up-down and left-right; right " +
                       "drag turns it round the other way.";
                break;
            case KatanaMoves.Kind.PoseElbows:
                title = "Elbows in this pose (degrees, X right arm, Y left)";
                now = "round the shoulder-hand line: + = out and up, - = tucked in";
                help = "Her hands stay put, the elbows swing round, blended through the move. Left drag: the right " +
                       "arm; right drag: the left arm (drag right or up for out).";
                break;
            case KatanaMoves.Kind.PoseSheathPlace:
                title = "Sheath place in this pose (metres moved)";
                now = "from where it rests (Sheathed idle): X her right, Y up, Z forward";
                help = "Moves the sheath in this pose, blended through the move; it eases back once she stops. Left drag " +
                       "moves it on the screen, right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.PoseSheathTurn:
                title = "Sheath turn in this pose (degrees)";
                now = "from its rest turn: X tilts the end down, Y swings it out, Z round";
                help = "Blended through the move. Left drag swings the end (left-right) and tilts it (up-down); right " +
                       "drag turns it round its length.";
                break;
            case KatanaMoves.Kind.Settle:
                title = "Settle time (seconds, the whole slash)";
                now = "X = she holds the End pose after the cut, Y = then back to her usual hold";
                help = "So she doesn't go straight back after a slash. A click meanwhile carries the combo on from there; " +
                       "the guard ends it. The same on every pose. Left drag: X, right drag: Y (right or up = longer), " +
                       "or click a number and type it.";
                break;
            case KatanaMoves.Kind.MoveSpeed:
                title = "Move speed (the whole move, every pose)";
                now = "1 = as usual, 2 = twice as fast, 0.5 = half as fast (0.25 to 3)";
                help = "How fast this whole move plays in game (and in Play). The same on every pose. Drag right or up " +
                       "for faster, or click it and type a number.";
                break;
            case KatanaMoves.Kind.FromGuard:
                title = "Guard pose (on or off)";
                now = "click it, or Enter, to switch it";
                help = "On: the swing starts in the guard's own pose (4 Guard sets it; the lines here show it). Change any " +
                       "line of Contact and it becomes a pose of its own, starting as the guard's (this goes off). Switch " +
                       "it on again to go back to the guard's.";
                break;
            case KatanaMoves.Kind.PoseInSheath:
                title = "In the sheath (on or off)";
                now = "click it, or Enter, to switch it";
                help = "On: in this pose the sword goes into the sheath along it, as when she puts it away. Her hand " +
                       "place sets how far in. Between poses it slides in and out along the sheath.";
                break;
            case KatanaMoves.Kind.PoseTwist:
                title = "Blade twist in this pose (degrees)";
                now = Other || _atk == KatanaMoves.Guard ? "round the blade's length; 0 = as the mod has it; + = clockwise from the hilt"
                            : "round the blade's length; 0 = sharp side leads the cut (up when putting it away); + = clockwise from the hilt";
                help = _atk is Combo.SabreCarry or Combo.SabreGuard
                    ? "Turns the sabre round its own length in her hand (her hand stays as it is). Drag right or up for +."
                    : "Turns the blade (and her hand on it) round its length, so its edge can face another way, " +
                      "blended through the move. Drag right or up for +.";
                break;
            case KatanaMoves.Kind.PoseRolls:
                title = "Forearm roll in this pose (degrees, X right, Y left)";
                now = "turns the forearm and sleeve round its length";
                help = "The hand keeps its turn, the forearm (and sleeve) rolls, blended through the move. Left drag: " +
                       "the right arm; right drag: the left arm.";
                break;
            case KatanaMoves.Kind.PoseR:
            case KatanaMoves.Kind.PoseR2:
            case KatanaMoves.Kind.PoseL:
            case KatanaMoves.Kind.PoseL2:
            {
                bool left = kind is KatanaMoves.Kind.PoseL or KatanaMoves.Kind.PoseL2;
                title = (left ? "Left" : "Right") + " fingers in this pose: " +
                        (kind is KatanaMoves.Kind.PoseR or KatanaMoves.Kind.PoseL ? "index, middle, ring" : "little, thumb");
                now = KatanaMoves.HasKeys(_atk) ? "0 = open, 1 = a tight fist; blended through the move" : "0 = open, 1 = a tight fist";
                help = "Starts as " + (Other
                                          ? left ? _atk == Combo.SabreStab ? "a fist round the hilt"
                                                 : Combo.StalMove(_atk) ? "the support grip on the hilt (Flexible Finger Bones' [Support hand])"
                                                 : "open (the game's hand; while she holds the pistol in it, it grips the pistol)"
                                                 : "the melee grip (Flexible Finger Bones' [Melee grip])"
                                          : left && Combo.LeftFree(_atk) ? "the sheathed idle's left fingers (her left hand hangs free in this move)"
                                                                         : "the Grip's fingers") +
                       ". Drag up-down moves all of them; click one number to change it alone. R resets it." +
                       (Fingers.Off ? " (Off: her fingers need the mod Flexible Finger Bones.)" : "");
                break;
            }
            case KatanaMoves.Kind.HipPlace:
                bool backP = _atk == Combo.StalBack;
                title = backP ? "Back place (metres from her chest)" : "Hip place (metres from her hips)";
                now = "where its hilt end is: X to her right (minus = left), Y up, Z forward";
                help = (backP ? "Where it hangs on her back" : "Where it hangs at her hip") + " while it isn't in her hands. Left drag moves it on the screen, right drag " +
                       "toward or away from you.";
                break;
            case KatanaMoves.Kind.HipTurn:
                title = _atk == Combo.StalBack ? "Back turn (degrees)" : "Hip turn (degrees)";
                now = _atk == Combo.StalBack ? "X tilts it down, Y swings its end out (90 = along her back), Z turns it round its length"
                                             : "X tilts it down, Y swings its end out, Z turns it round its length";
                help = "Left drag swings the end (left-right) and tilts it (up-down); right drag turns it round its length.";
                break;
            case KatanaMoves.Kind.SheathPlace:
                title = "Sheath place (metres from her hips)";
                now = "X to her right (minus = left), Y up, Z forward";
                help = (_atk == KatanaMoves.Stowed ? "Where the sheath's mouth is while the Katana isn't in her hands. "
                                                   : "Where the sheath's mouth is (she reaches here to draw and put the Katana away). ") +
                       "Left drag moves it on the screen, right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.SheathTurn:
                title = "Sheath turn (degrees)";
                now = "X tilts the end down, Y swings the end out, Z turns it round";
                help = (_atk == KatanaMoves.Stowed ? "While the Katana isn't in her hands. " : "") +
                       "Left drag swings the end (left-right) and tilts it (up-down); right drag turns it round its length.";
                break;
            case KatanaMoves.Kind.Elbow:
                title = "Elbow (degrees round the shoulder-hand line)";
                now = "+ = out and up, away from her body; - = tucked in";
                help = "Her hand stays put, the elbow swings round. Drag right or up for out, left or down for in." +
                       (_atk == KatanaMoves.Idle ? " Moving it switches the hand on."
                        : KatanaMoves.PoseGrip(_atk) ? " In this pose." : " Counts in every pose with the Katana drawn.");
                break;
            case KatanaMoves.Kind.Curl:
            case KatanaMoves.Kind.Curl2:
                title = kind == KatanaMoves.Kind.Curl ? "Fingers: index, middle, ring" : "Fingers: little, thumb";
                now = "0 = open (as the game made the hand), 1 = a tight fist";
                help = (_atk == KatanaMoves.Grip ? "How far each finger closes round the hilt. " : "How far each finger closes, sheathed. ") +
                       "Drag up-down moves all of them; click one number to change it alone." +
                       (Fingers.Off ? " (Off: her fingers need the mod Flexible Finger Bones.)" : "");
                break;
            case KatanaMoves.Kind.GuardPlace:
                title = "Guard place (metres)";
                now = "moved from where the game holds the sword: X, Y, Z of the game's weapon pose";
                help = "Where the sword goes when she raises the guard. Left drag moves it on the screen, right drag toward " +
                       "or away from you.";
                break;
            case KatanaMoves.Kind.HoldPlace:
                title = "Hold place (metres)";
                now = "moved from where the game holds it: X, Y, Z of the game's weapon pose";
                help = "Where she holds the sword when she isn't attacking (the same on both poses). Left drag moves it on " +
                       "the screen, right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.HoldTurn:
                title = "Hold turn (degrees)";
                now = "turned from the game's hold, about the game's weapon pose X, Y, Z";
                help = "How the sword is turned while she holds it (the same on both poses). Left drag: up-down and " +
                       "left-right; right drag turns it round.";
                break;
            case KatanaMoves.Kind.GuardRSlide:
            case KatanaMoves.Kind.GuardLSlide:
                title = "Hand on the sword (metres, moved on from the stance)";
                now = "X across the flat, Y toward the tip, Z toward the edge";
                help = "Where this hand holds the sword in the guard: e.g. the left one up the blade (Y). Left drag " +
                       "moves it on the screen, right drag toward or away from you.";
                break;
            case KatanaMoves.Kind.GuardRTurn:
            case KatanaMoves.Kind.GuardLTurn:
                title = "Hand turn (degrees, in the guard)";
                now = "about X across the flat, Y along the blade, Z toward the edge";
                help = "Turns this hand where it holds the sword. Left drag: up-down and left-right; right drag turns it " +
                       "round the other way.";
                break;
            case KatanaMoves.Kind.GuardTurn:
                title = "Guard turn (degrees)";
                now = "turned from the game's hold, about the game's weapon pose X, Y, Z";
                help = "How the sword is turned in the guard. Left drag: up-down and left-right; right drag turns it round.";
                break;
            case KatanaMoves.Kind.CarryPlace:
                title = "Sabre in hand (metres, moved from the game's grip)";
                now = "X across the flat, Y toward the tip, Z toward the edge";
                help = (_atk == Combo.SabreGuard ? "Slides the sabre in her hand in the guard. "
                        : _atk == Combo.SabreStab ? "Slides the sabre in her right hand in this pose. "
                        : KatanaMoves.PoseGrip(_atk) ? "Slides her hand along the sabre in this pose (the sabre keeps its path). "
                        : "Slides the sabre in her hanging hand. ") + "Left drag moves it on the screen, right drag toward or away " +
                       "from you.";
                break;
            case KatanaMoves.Kind.CarryGripTurn:
                title = "Turn in hand (degrees, about her hand)";
                now = "about the sabre's X (across the flat), Y (along it) and Z (toward the edge)";
                help = (_atk == Combo.SabreGuard ? "Turns the sabre in her hand in the guard. "
                        : _atk == Combo.SabreStab ? "Turns her right hand on the hilt in this pose (the blade keeps pointing where it does). "
                        : KatanaMoves.PoseGrip(_atk) ? "Turns her hand on the sabre in this pose (the sabre keeps its path). "
                        : "Turns the sabre in her hanging hand. ") + "Left drag: up-down and left-right; right drag turns it round.";
                break;
            case KatanaMoves.Kind.CarryTurn:
                title = "Blade down, out, roll (degrees)";
                now = "X points the blade down, Y out to her right, Z turns it round itself";
                help = "How the sabre hangs in her relaxed hand while she isn't attacking or blocking (less down when " +
                       "the tip would touch the floor). Left drag: up-down and left-right; right drag rolls it.";
                break;
            default:
                title = "How much (0 = the game's own arm, 1 = all the way)";
                now = "drag up-down, or type a number";
                help = "0 leaves this hand to the game's animation; 1 puts it where Hand place says.";
                break;
        }
    }

    private static void Button(Rect r, string text, Action onClick, bool on = false)
    {
        GUI.Label(r, text, r.Contains(_mouse) ? Ui.ButtonHover : on ? Ui.ButtonOn : Ui.Button);
        Clicks.Add(new Click { R = r, Do = onClick });
    }

    /// <summary>Dark green, like the sleeve editor: every part is a label with a coloured background.</summary>
    private static class Ui
    {
        public static GUIStyle WindowBg, Title, TitleHint, Dim, Warn, Panel, RowSel, RowHover, RowName, RowNameSel, RowNameChanged,
            BoxX, BoxY, BoxZ, BoxPicked, BoxFocus, Button, ButtonOn, ButtonHover, Info, InfoTitle, Help, Flash, Toast;

        private static Texture2D _keepAlive;

        public static void Ensure()
        {
            if (WindowBg != null && Util.Alive(_keepAlive)) return;
            try
            {
                var green = new Color(0.45f, 1f, 0.55f);
                var text = new Color(0.86f, 0.92f, 0.87f);
                var dim = new Color(0.58f, 0.68f, 0.6f);
                var amber = new Color(1f, 0.83f, 0.4f);

                var bg = Tex(new Color(0.02f, 0.045f, 0.035f, 0.9f));
                _keepAlive = bg;
                WindowBg = Plain(bg);
                Title = Text(green, 14, TextAnchor.MiddleLeft, FontStyle.Bold, Tex(new Color(0.04f, 0.09f, 0.06f, 1f)));
                Title.padding = Pad(10, 6, 0, 0);
                TitleHint = Text(dim, 11, TextAnchor.MiddleRight, FontStyle.Normal, null);
                Dim = Text(dim, 11, TextAnchor.MiddleLeft, FontStyle.Normal, null);
                Warn = Text(amber, 11, TextAnchor.MiddleLeft, FontStyle.Bold, null);
                Panel = Plain(Tex(new Color(0.045f, 0.085f, 0.06f, 1f)));
                RowSel = Plain(Tex(new Color(0.1f, 0.3f, 0.15f, 0.9f)));
                RowHover = Plain(Tex(new Color(0.45f, 1f, 0.55f, 0.07f)));
                RowName = Text(text, 12, TextAnchor.MiddleLeft, FontStyle.Normal, null);
                RowNameSel = Text(Color.white, 12, TextAnchor.MiddleLeft, FontStyle.Bold, null);
                RowNameChanged = Text(amber, 12, TextAnchor.MiddleLeft, FontStyle.Bold, null);

                BoxX = Text(new Color(1f, 0.72f, 0.7f), 12, TextAnchor.MiddleCenter, FontStyle.Normal, Tex(new Color(0.2f, 0.05f, 0.05f, 1f)));
                BoxY = Text(new Color(0.72f, 1f, 0.72f), 12, TextAnchor.MiddleCenter, FontStyle.Normal, Tex(new Color(0.05f, 0.17f, 0.06f, 1f)));
                BoxZ = Text(new Color(0.72f, 0.82f, 1f), 12, TextAnchor.MiddleCenter, FontStyle.Normal, Tex(new Color(0.05f, 0.08f, 0.22f, 1f)));
                BoxPicked = Text(Color.white, 12, TextAnchor.MiddleCenter, FontStyle.Bold, Tex(new Color(0.16f, 0.45f, 0.24f, 1f)));
                BoxFocus = Text(Color.white, 12, TextAnchor.MiddleLeft, FontStyle.Normal, Tex(new Color(0.09f, 0.26f, 0.14f, 1f)));
                BoxFocus.padding = Pad(6, 4, 0, 0);

                Button = Text(text, 11, TextAnchor.MiddleCenter, FontStyle.Normal, Tex(new Color(0.08f, 0.2f, 0.12f, 1f)));
                ButtonOn = Text(Color.white, 11, TextAnchor.MiddleCenter, FontStyle.Bold, Tex(new Color(0.12f, 0.42f, 0.2f, 1f)));
                ButtonHover = Text(Color.white, 11, TextAnchor.MiddleCenter, FontStyle.Normal, Tex(new Color(0.16f, 0.4f, 0.22f, 1f)));
                Button.padding = ButtonOn.padding = ButtonHover.padding = Pad(1, 1, 0, 0); // (centred: room for the text)

                InfoTitle = Text(green, 12, TextAnchor.MiddleLeft, FontStyle.Bold, null);
                Info = Text(text, 11, TextAnchor.MiddleLeft, FontStyle.Normal, null);
                Help = Text(dim, 11, TextAnchor.UpperLeft, FontStyle.Normal, null);
                Help.wordWrap = true;
                Flash = Text(amber, 12, TextAnchor.MiddleLeft, FontStyle.Bold, null);
                Toast = Text(amber, 13, TextAnchor.MiddleCenter, FontStyle.Bold, Tex(new Color(0.02f, 0.045f, 0.035f, 0.9f)));
            }
            catch (Exception e)
            {
                Util.Warn("katana-editor-styles", e);
                WindowBg = Title = Panel = RowSel = RowHover = BoxX = BoxY = BoxZ = BoxPicked = BoxFocus = Button = ButtonOn =
                    ButtonHover = Toast = GUI.skin.box;
                TitleHint = Dim = Warn = RowName = RowNameSel = RowNameChanged = Info = InfoTitle = Help = Flash = GUI.skin.label;
            }
        }

        private static GUIStyle Text(Color color, int size, TextAnchor align, FontStyle font, Texture2D background)
        {
            var s = new GUIStyle(GUI.skin.label);
            s.normal.textColor = color;
            s.fontSize = size;
            s.alignment = align;
            s.fontStyle = font;
            s.padding = Pad(4, 4, 0, 0);
            s.margin = Pad(0, 0, 0, 0);
            s.clipping = TextClipping.Clip;
            if (background != null) s.normal.background = background;
            return s;
        }

        /// <summary>A flat coloured block (stands in for GUI.DrawTexture, which is broken in this build).</summary>
        private static GUIStyle Plain(Texture2D tex)
        {
            var s = new GUIStyle(GUI.skin.label);
            s.normal.background = tex;
            s.padding = Pad(0, 0, 0, 0);
            s.margin = Pad(0, 0, 0, 0);
            return s;
        }

        // RectOffset's (left, right, top, bottom) constructor was stripped from the game build.
        private static RectOffset Pad(int left, int right, int top, int bottom)
        {
            var r = new RectOffset();
            r.left = left;
            r.right = right;
            r.top = top;
            r.bottom = bottom;
            return r;
        }

        private static Texture2D Tex(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }
    }
}
