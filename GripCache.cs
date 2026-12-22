using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// How each weapon sits in the hand in the game's own grip, remembered across sessions
/// (BepInEx\config\community.peripeteia.meleeoverhaul.grips.txt). With it, equipping goes straight to the low carry
/// without showing the game's raised grip first. The grip is constant per weapon and character model, so it's
/// measured once and then only re-checked when the game's grip is on screen anyway (blocking, attacking).
/// </summary>
internal static class GripCache
{
    public struct Grip
    {
        public Vector3 SlotPos;     // weapon slot position relative to the hand bone (hand rotation, world units)
        public Quaternion SlotRot;  // weapon slot rotation relative to the hand bone
        public Vector3 Blade;       // blade direction (grip -> tip) relative to the hand bone
        public Vector3 Tip;         // blade tip relative to the hand bone
    }

    private static readonly Dictionary<string, Grip> Grips = new();
    private static bool _loaded;

    private static string FilePath => Path.Combine(Paths.ConfigPath, Plugin.Guid + ".grips.txt");

    public static bool TryGet(string key, out Grip grip)
    {
        Load();
        return Grips.TryGetValue(key, out grip);
    }

    /// <summary>Remembers a measured grip; writes the file only when it's new or noticeably different.</summary>
    public static void Store(string key, Grip grip)
    {
        Load();
        bool known = Grips.TryGetValue(key, out var old);
        if (known && Similar(old, grip)) return;
        Grips[key] = grip;
        Save();
        Plugin.L.LogInfo(known ? $"Updated the remembered grip for {key}." : $"Remembered the grip for {key}.");
    }

    private static bool Similar(Grip a, Grip b) =>
        (a.SlotPos - b.SlotPos).magnitude < 0.005f && (a.Tip - b.Tip).magnitude < 0.01f &&
        Math.Abs(a.SlotRot.x * b.SlotRot.x + a.SlotRot.y * b.SlotRot.y + a.SlotRot.z * b.SlotRot.z + a.SlotRot.w * b.SlotRot.w) > 0.99995f;

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.LastIndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var parts = line.Substring(eq + 1).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 13) continue;
                var f = new float[13];
                bool ok = true;
                for (int i = 0; i < 13 && ok; i++) ok = float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i]);
                if (!ok) continue;
                Grips[key] = new Grip
                {
                    SlotPos = new Vector3(f[0], f[1], f[2]),
                    SlotRot = new Quaternion(f[3], f[4], f[5], f[6]),
                    Blade = new Vector3(f[7], f[8], f[9]),
                    Tip = new Vector3(f[10], f[11], f[12]),
                };
            }
            if (Grips.Count > 0) Plugin.L.LogInfo($"Loaded {Grips.Count} remembered weapon grip(s).");
        }
        catch (Exception e) { Plugin.L.LogWarning($"Couldn't read {FilePath}: {e.Message}"); }
    }

    private static void Save()
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Melee Overhaul: how each weapon sits in the hand (measured in game).");
            sb.AppendLine("# Delete this file to have the grips measured again.");
            foreach (var kv in Grips)
            {
                var g = kv.Value;
                var f = new[]
                {
                    g.SlotPos.x, g.SlotPos.y, g.SlotPos.z, g.SlotRot.x, g.SlotRot.y, g.SlotRot.z, g.SlotRot.w,
                    g.Blade.x, g.Blade.y, g.Blade.z, g.Tip.x, g.Tip.y, g.Tip.z,
                };
                sb.Append(kv.Key).Append(" =");
                foreach (var v in f) sb.Append(' ').Append(v.ToString("R", CultureInfo.InvariantCulture));
                sb.AppendLine();
            }
            File.WriteAllText(FilePath, sb.ToString());
        }
        catch (Exception e) { Plugin.L.LogWarning($"Couldn't write {FilePath}: {e.Message}"); }
    }
}
