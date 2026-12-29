using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// A sword on a sword that blocks it, hers or an enemy's (the user's sounds, 2026-12-26): Sounds\Clash\clash*.wav, built
/// into the DLL, one picked at random, never the same twice in a row. Files of the same names in a Clash folder next to
/// the DLL override them. Bullets keep the game's clang and the ricochet.
/// </summary>
internal static class ClashSounds
{
    private const string Folder = "Clash";

    private static bool _loaded;
    private static readonly List<AudioClip> Clips = new();
    private static int _last = -1;

    /// <summary>The next one, or null without any (then the game's clang is heard).</summary>
    public static AudioClip Next()
    {
        if (!_loaded)
        {
            _loaded = true;
            foreach (var name in SoundFiles.BuiltInNames(Folder))
            {
                try
                {
                    var clip = SoundFiles.Load(name, "Sword clash " + name.Substring(Folder.Length + 1));
                    if (clip is not null) Clips.Add(clip);
                }
                catch (Exception e) { Plugin.L.LogWarning($"Sword clash {name}: {e.Message}"); }
            }
        }
        if (Clips.Count == 0) return null;
        int i = UnityEngine.Random.Range(0, Clips.Count);
        if (Clips.Count > 1 && i == _last) i = (i + 1 + UnityEngine.Random.Range(0, Clips.Count - 1)) % Clips.Count;
        _last = i;
        return Clips[i];
    }
}
