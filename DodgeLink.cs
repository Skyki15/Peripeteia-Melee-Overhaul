using System;
using System.Reflection;

namespace MeleeOverhaul;

/// <summary>
/// The mod Dodge, if it's there: a blow of an enemy's sword misses her while she side steps, rolls or dives (the user's wish,
/// 2026-12-27). Dodge itself only knows the game's bullets and its meleeWeapon hits; the slashes and the slam are dealt from
/// NpcMelee. Found by name, so neither mod needs the other.
/// </summary>
internal static class DodgeLink
{
    private static Func<bool> _safe;
    private static Action _evaded;
    private static bool _looked;

    /// <summary>She's in a dodge just now, and nothing hits her.</summary>
    public static bool Dodging
    {
        get
        {
            if (!_looked) Look();
            try { return _safe is not null && _safe(); }
            catch (Exception e)
            {
                Util.Warn("dodge-link", e);
                return false;
            }
        }
    }

    /// <summary>A blow reaches her now: does it miss because she's dodging? (Dodge counts it with the hits she has dodged.)</summary>
    public static bool Misses()
    {
        if (!_looked) Look();
        try
        {
            if (_safe is null || !_safe()) return false;
            _evaded?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            Util.Warn("dodge-link", e);
            return false;
        }
    }

    private static void Look()
    {
        _looked = true;
        try
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name != "DodgeMod") continue;
                var dodge = asm.GetType("DodgeMod.Dodge");
                const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                var safe = dodge?.GetProperty("Invulnerable", any)?.GetGetMethod(true);
                var evaded = dodge?.GetMethod("Evaded", any, null, Type.EmptyTypes, null);
                if (safe is not null) _safe = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), safe);
                if (evaded is not null) _evaded = (Action)Delegate.CreateDelegate(typeof(Action), evaded);
                Plugin.L.LogInfo($"Dodge is there: enemies' swords {(_safe is not null ? "miss her while she dodges" : "still hit her while she dodges (this version doesn't tell)")}.");
                return;
            }
        }
        catch (Exception e) { Util.Warn("dodge-link", e); }
    }
}
