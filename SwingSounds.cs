using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Swing sounds of the two-handed swords ([General] TwoHandedWeapons): the ones built into the DLL, or the WAV files
/// in a TwoHandedSwing folder next to it if there is one, one picked at random for each strike (never the same twice
/// in a row).
///
/// The game plays a melee weapon's swing sound when the strike starts (meleeWeapon.BecomeSharp: Audio.clip =
/// wooshSound, Audio.Play()), on the weapon's own audio source and mixer group, so the game's effects volume
/// applies. Right before that the chosen clip is put in wooshSound; the weapon's own sound is put back when it no
/// longer counts as a two-handed sword or the setting is off.
/// </summary>
internal static class SwingSounds
{
    private const string Folder = "TwoHandedSwing";

    private static readonly List<AudioClip> Clips = new();
    private static bool _loaded;
    private static int _last = -1;
    private static readonly Dictionary<IntPtr, AudioClip> Originals = new();

    /// <summary>meleeWeapon.BecomeSharp prefix: the strike is starting and its swing sound is about to play.</summary>
    public static void BeforeStrike(meleeWeapon m)
    {
        if (!Util.Alive(m)) return;
        var drawn = Block.DrawnSabre();
        bool held = drawn is not null && drawn.Pointer == m.Pointer;
        // The Katana's cuts have sounds of their own (KatanaSounds).
        if (Plugin.Enabled.Value && held && Block.IsKatana(m) && KatanaSounds.Slash() is { } slash)
        {
            if (!Originals.ContainsKey(m.Pointer)) Originals[m.Pointer] = m.wooshSound;
            m.wooshSound = slash;
            return;
        }
        bool ours = Plugin.Enabled.Value && Plugin.TwoHandedSwingSounds.Value && held && Block.IsSlashOnly(m);
        if (!ours)
        {
            if (Originals.TryGetValue(m.Pointer, out var orig))
            {
                m.wooshSound = orig;
                Originals.Remove(m.Pointer);
            }
            return;
        }
        Load();
        if (Clips.Count == 0) return;
        if (!Originals.ContainsKey(m.Pointer)) Originals[m.Pointer] = m.wooshSound;
        int i = UnityEngine.Random.Range(0, Clips.Count);
        if (Clips.Count > 1 && i == _last) i = (i + 1 + UnityEngine.Random.Range(0, Clips.Count - 1)) % Clips.Count;
        _last = i;
        m.wooshSound = Clips[i];
    }

    /// <summary>How many there are.</summary>
    public static int Count { get { Load(); return Clips.Count; } }

    /// <summary>One of the two-handed swing sounds, not the last one again (null: none, or the setting is off).</summary>
    public static AudioClip Pick()
    {
        if (!Plugin.TwoHandedSwingSounds.Value) return null;
        Load();
        if (Clips.Count == 0) return null;
        int i = UnityEngine.Random.Range(0, Clips.Count);
        if (Clips.Count > 1 && i == _last) i = (i + 1 + UnityEngine.Random.Range(0, Clips.Count - 1)) % Clips.Count;
        _last = i;
        return Clips[i];
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        // A TwoHandedSwing folder next to the DLL with WAVs in it overrides the built-in sounds.
        var sounds = new List<(string name, byte[] bytes)>();
        string dir = Path.Combine(SoundFiles.ModDir(), Folder);
        string from = "built in";
        if (Directory.Exists(dir))
        {
            var files = Directory.GetFiles(dir, "*.wav");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                try { sounds.Add((Path.GetFileName(file), File.ReadAllBytes(file))); }
                catch (Exception e) { Plugin.L.LogWarning($"Two-handed swing sounds: {Path.GetFileName(file)}: {e.Message}"); }
            }
            if (sounds.Count > 0) from = $"the {Folder} folder";
        }
        if (sounds.Count == 0)
            foreach (var res in SoundFiles.BuiltInNames(Folder))
                if (SoundFiles.BuiltIn(res) is { } bytes) sounds.Add((res.Substring(Folder.Length + 1), bytes));
        foreach (var (name, bytes) in sounds)
        {
            try
            {
                if (!Wav.Read(bytes, out var data, out int channels, out int rate, out string error))
                {
                    Plugin.L.LogWarning($"Two-handed swing sounds: {name} can't be played: {error}");
                    continue;
                }
                int frames = data.Length / channels;
                var clip = AudioClip.Create("MeleeOverhaul." + Path.GetFileNameWithoutExtension(name), frames, channels, rate, false);
                if (!Util.Alive(clip) || !clip.SetData(data, 0))
                {
                    Plugin.L.LogWarning($"Two-handed swing sounds: the game wouldn't take {name}.");
                    continue;
                }
                clip.hideFlags = HideFlags.HideAndDontSave;
                Clips.Add(clip);
            }
            catch (Exception e) { Plugin.L.LogWarning($"Two-handed swing sounds: {name}: {e.Message}"); }
        }
        if (Clips.Count == 0)
        {
            Plugin.L.LogInfo("Two-handed swing sounds: none, so the sword keeps its own swing sound.");
            return;
        }
        Plugin.L.LogInfo($"Two-handed swing sounds: {Clips.Count} loaded ({from}).");
    }
}
