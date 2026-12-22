using System;
using System.Reflection;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Dual wield with a gun from the Firearm Expansion mod that's made for one hand (its Winchester 1887): she works its
/// lever by spinning it round her fingers, after every shot and once it's loaded. That mod knows the gun, so it says how
/// her fist holds it, how that hand moves and when it can shoot and load, and where her other hand goes with a shell;
/// Dual does the rest as with any gun. The mod is found by name (its Api class), so neither needs the other: without it,
/// and with every other gun, nothing here does anything.
/// </summary>
internal static class OneHand
{
    private delegate bool FistCall(Shoot gun, out Vector3 middle, out Quaternion turn);
    private delegate bool UpdateCall(Shoot gun, bool hurry, out bool mayShoot, out bool mayLoad);
    private delegate bool HandCall(Shoot gun, out Vector3 move, out Quaternion tilt, out float raised, out Vector3 place, out Quaternion turn, out float loose);
    private delegate bool OtherCall(Shoot gun, ref Vector3 place, ref Quaternion turn);

    private static bool _looked;
    private static FistCall _fist;
    private static UpdateCall _update;
    private static HandCall _hand;
    private static OtherCall _other;

    /// <summary>The gun in her left hand is one of these.</summary>
    public static bool On { get; private set; }

    // This frame (Update, Pose):
    public static bool MayShoot = true, MayLoad = true; // not in the middle of a spin
    public static Vector3 Move;                         // her hand on top of its aim, along the aim's axes (metres)
    public static Quaternion Tilt = Quaternion.identity;
    public static float Raised;                         // 0 at the aim, 1 in front of her chest to be loaded
    public static Vector3 LoadPlace;                    //   there: her wrist from her left shoulder (arm lengths)
    public static Quaternion LoadTurn = Quaternion.identity; // the gun's turn; both from where she faces
    public static float Loose;                          // how far her fingers open, 0 to 1

    /// <summary>Half the thickness of what she holds, as Dual counts it for a fist (metres).</summary>
    public const float Half = 0.019f;

    /// <summary>A gun made for this.</summary>
    public static bool Made(Shoot gun) => Find() && _fist(gun, out _, out _);

    /// <summary>It comes into her left hand: how her fist holds it, in the gun's own frame.</summary>
    public static bool Take(Shoot gun, out Vector3 middle, out Quaternion turn)
    {
        Drop();
        middle = Vector3.zero;
        turn = Quaternion.identity;
        On = Find() && _fist(gun, out middle, out turn);
        return On;
    }

    public static void Drop()
    {
        On = false;
        MayShoot = MayLoad = true;
        Rest();
    }

    private static void Rest()
    {
        Move = Vector3.zero;
        Tilt = Quaternion.identity;
        Raised = Loose = 0f;
    }

    /// <summary>Once a frame, before the gun's own update. <paramref name="hurry"/>: the trigger is held.</summary>
    public static void Update(Shoot gun, bool hurry)
    {
        if (On && !_update(gun, hurry, out MayShoot, out MayLoad)) MayShoot = MayLoad = true;
    }

    /// <summary>How her left hand goes this frame.</summary>
    public static void Pose(Shoot gun)
    {
        if (On && !_hand(gun, out Move, out Tilt, out Raised, out LoadPlace, out LoadTurn, out Loose)) Rest();
    }

    /// <summary>Her right hand (the bone, world) while the gun is loaded; false: it has nothing to do.</summary>
    public static bool Other(Shoot gun, ref Vector3 place, ref Quaternion turn) => On && _other(gun, ref place, ref turn);

    private static bool Find()
    {
        if (_looked) return _other is not null;
        _looked = true;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm.GetName().Name != "FirearmExpansion") continue;
            var api = asm.GetType("FirearmExpansion.Api");
            if (api is null) break; // an older version
            _fist = Call<FistCall>(api, "LeftFist");
            _update = Call<UpdateCall>(api, "LeftUpdate");
            _hand = Call<HandCall>(api, "LeftHand");
            var other = Call<OtherCall>(api, "RightHand");
            if (_fist is not null && _update is not null && _hand is not null) _other = other;
            Plugin.L.LogInfo(_other is not null
                ? "Dual wield: Firearm Expansion found; its one-handed guns go in the left hand too."
                : "Dual wield: this version of Firearm Expansion doesn't say how to hold its guns in one hand.");
            break;
        }
        return _other is not null;
    }

    private static T Call<T>(Type api, string name) where T : Delegate
    {
        var method = api.GetMethod(name, BindingFlags.Public | BindingFlags.Static);
        return method is null ? null : (T)Delegate.CreateDelegate(typeof(T), method, false);
    }
}
