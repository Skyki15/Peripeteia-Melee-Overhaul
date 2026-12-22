using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// For other mods, found by name (no reference needed): the Cheat Menu's item preview asks for the model an item
/// shows when it's drawn without starting (Melee Overhaul's Hook and Katana; the same call as Model Replacer's own Api).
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
}
