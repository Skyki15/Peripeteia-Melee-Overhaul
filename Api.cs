using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// For other mods, found by name (no reference needed): the Cheat Menu's item preview asks for the model an item
/// shows when it's drawn without starting (Melee Overhaul's Hook and Katana; the same call as Model Replacer's own Api), and
/// Enhanced Combat AI what an enemy is doing with his sword (it decides where he goes, and when he throws a grenade).
/// </summary>
public static class Api
{
    /// <summary>
    /// The meshes this item shows with Melee Overhaul's model, each with its materials and its position, rotation and
    /// scale in the item's own space. Null for any other item (it keeps its own look).
    /// </summary>
    public static List<(Mesh mesh, Material[] materials, Vector3 position, Quaternion rotation, Vector3 scale)> PreviewParts(GameObject item)
    {
        try
        {
            var ours = Util.Alive(item) ? Items.Of(item.GetComponent<ItemInfo>()) : null;
            return ours?.Model.PreviewParts(item);
        }
        catch (Exception e)
        {
            Util.Warn("api-preview", e);
            return null;
        }
    }

    /// <summary>
    /// What this enemy is doing with the moves he has from here: 0 = he has none (he strikes as the game has it), 1 = ready to strike,
    /// 2 = a pause after his last blows, 3 = striking, 4 = his guard is up, 5 = leaping (he's moved from here).
    /// </summary>
    public static int EnemyBlade(EnemyController enemy)
    {
        try
        {
            return Util.Alive(enemy) ? NpcMelee.State(enemy.Pointer) : 0;
        }
        catch (Exception e)
        {
            Util.Warn("api-blade", e);
            return 0;
        }
    }

    /// <summary>
    /// What this enemy sees in her just now, blade against blade: 0 = nothing special, 1 = her guard is up, so he waits before he strikes
    /// (go round her), 2 = she has just swung past him, now is the moment (go in).
    /// </summary>
    public static int EnemySees(EnemyController enemy)
    {
        try
        {
            return Util.Alive(enemy) ? NpcMelee.Sees(enemy.Pointer) : 0;
        }
        catch (Exception e)
        {
            Util.Warn("api-sees", e);
            return 0;
        }
    }

    /// <summary>The pistol she holds in her left hand next to her blade: 0 = there's none, 1 = she can shoot with it, 2 = it's empty or being reloaded.</summary>
    public static int LeftGun()
    {
        try
        {
            return Dual.Left;
        }
        catch (Exception e)
        {
            Util.Warn("api-left", e);
            return 0;
        }
    }

    /// <summary>
    /// He can leap at her once she's more than <paramref name="from"/> metres away (less while she isn't looking at him) and he sees her, in <paramref name="wait"/>
    /// seconds at the earliest. False: he has no leap, or no room for one just now.
    /// </summary>
    public static bool EnemyLeap(EnemyController enemy, out float from, out float wait)
    {
        from = wait = 0f;
        try
        {
            return Util.Alive(enemy) && NpcMelee.Leaps(enemy.Pointer, out from, out wait);
        }
        catch (Exception e)
        {
            Util.Warn("api-leap", e);
            return false;
        }
    }

    /// <summary>
    /// He begins to throw something to <paramref name="to"/> with his left hand, now, and lets go of it in <paramref name="release"/>
    /// seconds (the caller makes it fly from there; no less than 0.4). For <paramref name="noLeap"/> seconds he doesn't leap. The next throw can
    /// begin as soon as he has let go of this one. False: he can't just now, or he has no moves from here.
    /// </summary>
    public static bool EnemyThrows(EnemyController enemy, Vector3 to, float release, float noLeap)
    {
        try
        {
            return Util.Alive(enemy) && NpcMelee.Throw(enemy.Pointer, to, release, noLeap);
        }
        catch (Exception e)
        {
            Util.Warn("api-throw", e);
            return false;
        }
    }

    /// <summary>He doesn't leap for so many seconds from now on, whatever was said before; 0: he may again.</summary>
    public static void EnemyHoldsLeap(EnemyController enemy, float seconds)
    {
        try
        {
            if (Util.Alive(enemy)) NpcMelee.HoldLeap(enemy.Pointer, seconds);
        }
        catch (Exception e)
        {
            Util.Warn("api-hold", e);
        }
    }
}
