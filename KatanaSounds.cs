using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The Katana's own sounds (the user's, 2026-12-06), built into the DLL (Sounds\Katana): drawn from the sheath
/// (draw.wav), its cuts (slash*.wav, one picked at random for each, never the same twice in a row) and put back in
/// the sheath (sheath.wav). WAV files of the same names in a Katana folder next to the DLL override them.
///
/// The cuts play the way the game plays a swing sound (SwingSounds: the clip put in wooshSound right before the strike
/// starts); the draw and the sheath play on sources of our own, through the Katana's mixer group (the game's volume).
/// </summary>
internal static class KatanaSounds
{
    private const string Folder = "Katana";

    private static bool _loaded;
    private static AudioClip _draw, _sheath;
    private static readonly List<AudioClip> Slashes = new();
    private static int _lastSlash = -1;
    private static readonly AudioSource[] DrawVoices = new AudioSource[2];
    private static readonly AudioSource[] SheathVoices = new AudioSource[2];
    private const float Volume = 1.5f; // the draw and the sheath (the user: too quiet at 1)

    /// <summary>A cut's sound, or null (then the sword keeps its own).</summary>
    public static AudioClip Slash()
    {
        Load();
        if (Slashes.Count == 0) return null;
        int i = UnityEngine.Random.Range(0, Slashes.Count);
        if (Slashes.Count > 1 && i == _lastSlash) i = (i + 1 + UnityEngine.Random.Range(0, Slashes.Count - 1)) % Slashes.Count;
        _lastSlash = i;
        return Slashes[i];
    }

    /// <summary>Out of the sheath (Iai.Draw).</summary>
    public static void Draw(meleeWeapon katana)
    {
        Load();
        Play(DrawVoices, "KatanaDraw", katana, _draw);
    }

    /// <summary>Into the sheath (the last stretch of putting it away: Combo.Noto).</summary>
    public static void Sheathe(meleeWeapon katana)
    {
        Load();
        Play(SheathVoices, "KatanaSheath", katana, _sheath);
    }

    private static void Play(AudioSource[] voices, string name, meleeWeapon katana, AudioClip clip)
    {
        if (!Plugin.Enabled.Value || clip is null) return;
        try { Block.PlayLayered(voices, name, Util.Alive(katana) ? katana.Audio : null, clip, Volume, UnityEngine.Random.Range(0.97f, 1.03f)); }
        catch (Exception e) { Util.Warn("katana-sound", e); }
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        string dir = Path.Combine(SoundFiles.ModDir(), Folder);
        var names = new List<string>();
        foreach (var res in SoundFiles.BuiltInNames(Folder)) // (the Katana's model is built in under Katana/ too)
            if (res.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) names.Add(res.Substring(Folder.Length + 1));
        if (Directory.Exists(dir))
            foreach (var file in Directory.GetFiles(dir, "*.wav"))
            {
                string n = Path.GetFileName(file);
                if (!names.Exists(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) names.Add(n);
            }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        int fromFolder = 0;
        foreach (var name in names)
        {
            var clip = Clip(dir, name, ref fromFolder);
            if (clip is null) continue;
            string key = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            if (key == "draw") _draw = clip;
            else if (key == "sheath") _sheath = clip;
            else if (key.StartsWith("slash")) Slashes.Add(clip);
        }
        Plugin.L.LogInfo($"Katana sounds: draw {(_draw is null ? "none" : "yes")}, {Slashes.Count} cut(s), sheath {(_sheath is null ? "none" : "yes")}" +
                         (fromFolder > 0 ? $" ({fromFolder} from the {Folder} folder next to the mod)." : " (built in)."));
    }

    private static AudioClip Clip(string dir, string name, ref int fromFolder)
    {
        try
        {
            string file = Path.Combine(dir, name);
            byte[] bytes;
            if (File.Exists(file))
            {
                bytes = File.ReadAllBytes(file);
                fromFolder++;
            }
            else bytes = SoundFiles.BuiltIn(Folder + "/" + name);
            if (bytes is null) return null;
            if (!Wav.Read(bytes, out var data, out int channels, out int rate, out string error))
            {
                Plugin.L.LogWarning($"Katana sounds: {name} can't be played: {error}");
                return null;
            }
            var clip = AudioClip.Create("MeleeOverhaul.Katana." + Path.GetFileNameWithoutExtension(name), data.Length / channels, channels, rate, false);
            if (!Util.Alive(clip) || !clip.SetData(data, 0))
            {
                Plugin.L.LogWarning($"Katana sounds: the game wouldn't take {name}.");
                return null;
            }
            clip.hideFlags = HideFlags.HideAndDontSave;
            return clip;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Katana sounds: {name}: {e.Message}");
            return null;
        }
    }
}
