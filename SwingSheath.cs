using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// (1.43.7) The Katana going into its sheath. The poses aim the sword at the sheath as it hung the frame before; here,
/// after her body is turned for this frame and before her hand goes on the hilt, the sword is put onto the sheath as
/// it hangs now (Sheath.SeatNow), so it can't go in beside it.
/// </summary>
internal static partial class Swing
{
    private static void OntoSheath(Transform slot, float depth)
    {
        var katana = Block.DrawnSabre();
        if (katana is null) return;
        var t = katana.transform;
        var from = t.position;
        if (!Sheath.SeatNow(from, t.rotation, depth, out var pos, out var rot)) return;
        var turn = rot * Quaternion.Inverse(t.rotation);
        Remember(slot);
        slot.SetPositionAndRotation(pos + turn * (slot.position - from), turn * slot.rotation);
    }
}
