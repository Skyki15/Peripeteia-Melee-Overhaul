using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The ricochet heard when a bullet is blocked: ricochet.wav next to the mod's DLL (BepInEx\plugins\MeleeOverhaul),
/// loaded once. Without the file there is no ricochet; the clang and the impact sound still play.
/// </summary>
internal static class Ricochet
{
    private static AudioClip _clip;
    private static bool _loaded;

    public static AudioClip Clip
    {
        get
        {
            if (_loaded) return Util.Alive(_clip) ? _clip : null;
            _loaded = true;
            try { _clip = Load(); }
            catch (Exception e) { Plugin.L.LogWarning($"Ricochet sound: {e.Message}"); }
            return _clip;
        }
    }

    private static AudioClip Load()
    {
        // ricochet.wav next to the mod's DLL overrides the one built into it.
        string file = Path.Combine(SoundFiles.ModDir(), "ricochet.wav");
        byte[] bytes = File.Exists(file) ? File.ReadAllBytes(file) : SoundFiles.BuiltIn("ricochet.wav");
        string from = File.Exists(file) ? "ricochet.wav next to the mod" : "built in";
        if (bytes is null)
        {
            Plugin.L.LogInfo("Ricochet sound: none, so blocked bullets only clang.");
            return null;
        }
        if (!Wav.Read(bytes, out var data, out int channels, out int rate, out string error))
        {
            Plugin.L.LogWarning($"Ricochet sound ({from}) can't be played: {error}");
            return null;
        }
        int frames = data.Length / channels;
        var clip = AudioClip.Create("MeleeOverhaul.ricochet", frames, channels, rate, false);
        if (!Util.Alive(clip) || !clip.SetData(data, 0))
        {
            Plugin.L.LogWarning("Ricochet sound: the game wouldn't take it.");
            return null;
        }
        clip.hideFlags = HideFlags.HideAndDontSave;
        Plugin.L.LogInfo($"Ricochet sound ({from}), {frames / (float)rate:0.00} s, {channels} channel(s), {rate} Hz.");
        return clip;
    }
}

/// <summary>
/// The sound of the Katana, the sabre or the Sword of Stalingrad going up into the guard when the block key is pressed
/// (1.27.0): block.wav next to the mod's DLL, or the one built into it.
/// </summary>
internal static class BlockSound
{
    private static AudioClip _clip;
    private static bool _loaded;

    public static AudioClip Clip
    {
        get
        {
            if (_loaded) return Util.Alive(_clip) ? _clip : null;
            _loaded = true;
            try { _clip = SoundFiles.Load("block.wav", "Block sound"); }
            catch (Exception e) { Plugin.L.LogWarning($"Block sound: {e.Message}"); }
            return _clip;
        }
    }
}

/// <summary>The mod's sounds: built into the DLL (embedded resources), or files next to it that override them.</summary>
internal static class SoundFiles
{
    /// <summary>The folder the mod's DLL is in.</summary>
    public static string ModDir()
    {
        string dir = null;
        try { dir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location); } catch { }
        return string.IsNullOrEmpty(dir) ? Path.Combine(BepInEx.Paths.PluginPath, "MeleeOverhaul") : dir;
    }

    /// <summary>A sound file next to the DLL, or the one of that name built into it, as a clip (null if neither works).</summary>
    public static AudioClip Load(string name, string what)
    {
        string file = Path.Combine(ModDir(), name);
        bool own = File.Exists(file);
        byte[] bytes = own ? File.ReadAllBytes(file) : BuiltIn(name);
        string from = own ? name + " next to the mod" : "built in";
        if (bytes is null)
        {
            Plugin.L.LogInfo($"{what}: none.");
            return null;
        }
        if (!Wav.Read(bytes, out var data, out int channels, out int rate, out string error))
        {
            Plugin.L.LogWarning($"{what} ({from}) can't be played: {error}");
            return null;
        }
        int frames = data.Length / channels;
        var clip = AudioClip.Create("MeleeOverhaul." + Path.GetFileNameWithoutExtension(name), frames, channels, rate, false);
        if (!Util.Alive(clip) || !clip.SetData(data, 0))
        {
            Plugin.L.LogWarning($"{what}: the game wouldn't take it.");
            return null;
        }
        clip.hideFlags = HideFlags.HideAndDontSave;
        Plugin.L.LogInfo($"{what} ({from}), {frames / (float)rate:0.00} s, {channels} channel(s), {rate} Hz.");
        return clip;
    }

    /// <summary>A sound built into the DLL ("ricochet.wav", "TwoHandedSwing/swing1.wav"), or null.</summary>
    public static byte[] BuiltIn(string name)
    {
        try
        {
            using var s = typeof(Plugin).Assembly.GetManifestResourceStream(name);
            if (s is null) return null;
            using var mem = new MemoryStream();
            s.CopyTo(mem);
            return mem.ToArray();
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Built-in sound {name}: {e.Message}");
            return null;
        }
    }

    /// <summary>The names of the built-in sounds under a folder ("TwoHandedSwing/"), sorted.</summary>
    public static string[] BuiltInNames(string folder)
    {
        var list = new System.Collections.Generic.List<string>();
        foreach (var res in typeof(Plugin).Assembly.GetManifestResourceNames())
            if (res.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)) list.Add(res);
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list.ToArray();
    }
}

/// <summary>Reads a WAV file (8/16/24/32-bit PCM or float) into samples for AudioClip.SetData.</summary>
internal static class Wav
{
    public static bool Read(byte[] b, out float[] samples, out int channels, out int rate, out string error)
    {
        samples = null;
        channels = rate = 0;
        if (b.Length < 12 || Tag(b, 0) != "RIFF" || Tag(b, 8) != "WAVE")
        {
            error = "it isn't a WAV file";
            return false;
        }

        int format = -1, bits = 0, block = 0, data = -1, size = 0;
        for (int pos = 12; pos + 8 <= b.Length;)
        {
            string id = Tag(b, pos);
            long len = BitConverter.ToUInt32(b, pos + 4);
            int body = pos + 8;
            if (body + len > b.Length) len = b.Length - body; // cut short: use what's there
            if (id == "fmt " && len >= 16)
            {
                format = BitConverter.ToUInt16(b, body);
                channels = BitConverter.ToUInt16(b, body + 2);
                rate = BitConverter.ToInt32(b, body + 4);
                block = BitConverter.ToUInt16(b, body + 12);
                bits = BitConverter.ToUInt16(b, body + 14);
                if (format == 0xFFFE && len >= 26) format = BitConverter.ToUInt16(b, body + 24); // extensible: its sub-format
            }
            else if (id == "data")
            {
                data = body;
                size = (int)len;
            }
            pos = (int)(body + len + (len & 1));
        }

        if (format < 0 || data < 0)
        {
            error = format < 0 ? "it has no format part" : "it has no sound data";
            return false;
        }
        if (channels < 1 || channels > 8 || rate < 4000 || rate > 192000)
        {
            error = $"{channels} channels at {rate} Hz isn't supported";
            return false;
        }
        bool pcm = format == 1 && (bits == 8 || bits == 16 || bits == 24 || bits == 32);
        bool flt = format == 3 && (bits == 32 || bits == 64);
        if (!pcm && !flt)
        {
            error = $"its sample format ({format}, {bits}-bit) isn't supported; save it as 16-bit PCM";
            return false;
        }
        int bytes = bits / 8;
        if (block < bytes * channels) block = bytes * channels;
        int frames = size / block;
        if (frames < 1)
        {
            error = "it's empty";
            return false;
        }

        samples = new float[frames * channels];
        int k = 0;
        for (int f = 0; f < frames; f++)
        {
            int p = data + f * block;
            for (int c = 0; c < channels; c++, p += bytes)
            {
                samples[k++] = flt
                    ? bits == 32 ? BitConverter.ToSingle(b, p) : (float)BitConverter.ToDouble(b, p)
                    : bits switch
                    {
                        8 => (b[p] - 128) / 128f,
                        16 => BitConverter.ToInt16(b, p) / 32768f,
                        24 => (b[p] | b[p + 1] << 8 | (sbyte)b[p + 2] << 16) / 8388608f,
                        _ => BitConverter.ToInt32(b, p) / 2147483648f,
                    };
            }
        }
        error = null;
        return true;
    }

    private static string Tag(byte[] b, int at) => Encoding.ASCII.GetString(b, at, 4);
}
