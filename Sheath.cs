using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// The Katana's sheath (the user's wish, 2026-12-06): while Marie has a Katana (in her hand or her inventory) a black
/// lacquered sheath hangs at her left hip, edge up, its mouth in front and its end behind her, the way a katana is worn.
/// The Katana sits in it whenever it isn't drawn: put away (the game itself never shows a put-away weapon on her), and
/// since 1.4.0 also while it's in her hand but not drawn yet (Iai: the sword in her hand is hidden then). It's empty
/// while the Katana is drawn. The sheath is Melee Overhaul's own model (Models\Sheath, made for the mod to fit the
/// Katana's blade), in the Katana's own item space, so the Katana's model goes into it with no offset.
///
/// It's placed every frame after the animation (CameraPivot.LateUpdate postfix): at her hips bone, turned with her
/// body (the animator's own object), so it follows her crouching, leaning and rolling. It's drawn on the layer of her
/// body, so it shows wherever her body shows (third person; in first person when she looks down).
/// </summary>
internal static class Sheath
{
    private static readonly Model.CustomModel SheathModel = new("Sheath");

    // Where it hangs: the mouth in front of her left hip, the sheath running back and a little down and out from there.
    // Place: where its mouth is, metres from her hips bone in her body's frame (x to her right, y up, z forward).
    // Turn: degrees from running straight back with the edge up: X tilts its end down, Y swings its end out (away from
    // her), Z turns it round its length. Set in game with the sheath editor (KatanaEditor), which can save its own.
    // 1.3.1: placed by the user with the sheath editor (2026-12-06): a little further out, higher and more to the front.
    internal static readonly Vector3 DefaultPlace = new(-0.1514f, 0.1487f, 0.1907f); // the user's (1.12.2)
    internal static readonly Vector3 DefaultTurn = new(-22.15f, -2.54f, 11.25f);
    internal static Vector3 PlaceNow = DefaultPlace, TurnNow = DefaultTurn;
    // 1.25.0: where it hangs while the Katana isn't in her hands (the Katana editor's "Not equipped"); the same as
    // where it rests until set. It eases between the two as she equips or puts the Katana away (Stow).
    // (1.27.1: the user's, set with the editor's "Not equipped"; 1.25.0 started at the idle place/turn.)
    internal static readonly Vector3 DefaultStowPlace = new(-0.1457f, 0.2114f, 0.1396f), DefaultStowTurn = new(21.35f, 4.71f, 3f);
    internal static Vector3 StowPlace = DefaultStowPlace, StowTurn = DefaultStowTurn;
    private static float _stow = -1f; // 0 = where it rests with the Katana in her hands, 1 = not equipped; -1 = not yet shown

    /// <summary>The sheath is on her now.</summary>
    public static bool Showing => Util.Alive(_root) && _root.activeSelf;

    /// <summary>Her body's turn (the frame Place is in), or null.</summary>
    public static Quaternion? BodyRotation => Util.Alive(_body) ? _body.rotation : null;
    // The mouth's middle in the Katana's item space (game axes; Models\Sheath\make_sheath.py prints it).
    private static readonly Vector3 MouthInItem = new(0.0352f, 0.197f, 0.0152f);
    // 1.21.0: the middle of the blade's tip in the item space (make_sheath.py's fit of the blade's middle line, which
    // curves a little): in the sheath the blade runs from MouthInItem to it.
    private static readonly Vector3 TipInItem = new(0.0317f, 0.914f, 0.0005f);

    // (1.19.3 turned the sheath and the sword in it half round their length; that put the Katana's sharp side (its
    // thin side, item +z) down in the sheath, so 1.19.5 took it out again: the sword sits edge up, as made.)

    private static GameObject _root, _sword;
    private static Vector3 _offPlace, _offTurn; // the pose's own sheath place and turn now
    private static IntPtr _animPtr;
    private static Transform _hips, _body;
    private static int _layer = -1;
    private static float _nextScan;
    private static bool _owned, _reported, _failed;

    /// <summary>CameraPivot.LateUpdate postfix.</summary>
    public static void Late(CameraPivot cp)
    {
        bool inHand = KatanaDrawn();
        // (1.5.7) Switched off, only while the Katana is equipped (its draw and put-away need it) or the editor is on it.
        bool worn = Plugin.WeaponsOnBody.Value || Combo.EditAttack == KatanaMoves.Stowed;
        bool show = Plugin.Enabled.Value && Refs.InLevel && (inHand || (worn && Owned())) && Body();
        if (!show)
        {
            if (Util.Alive(_root) && _root.activeSelf) _root.SetActive(false);
            _stow = -1f;
            return;
        }
        if (!Util.Alive(_root) && !Build()) return;
        if (!_root.activeSelf) _root.SetActive(true);
        bool sheathed = !inHand || Iai.Sheathed;
        if (Util.Alive(_sword) && _sword.activeSelf != sheathed) _sword.SetActive(sheathed);
        // Not equipped (or the editor showing "Not equipped"): eased over (unscaled, so it moves with time stopped).
        float stowTo = !inHand || Combo.EditAttack == KatanaMoves.Stowed ? 1f : 0f;
        _stow = _stow < 0f ? stowTo : Mathf.Lerp(_stow, stowTo, 1f - MathF.Exp(-Time.unscaledDeltaTime * 12f));
        if (Math.Abs(_stow - stowTo) < 0.001f) _stow = stowTo;
        Place();
        if (inHand) NoteSlot(cp);
        if (_ontoFrame == Time.frameCount) ReportOnto(cp);
    }

    private static Vector3 _slotPos;
    private static Quaternion _slotRot = Quaternion.identity;
    private static Quaternion _swordInSlot = Quaternion.identity;

    /// <summary>How the Katana sits turned in the weapon slot (as of the last frame it was in her hand).</summary>
    public static Quaternion SwordInSlot => _swordInSlot;
    private static int _slotFrame = -10;
    // (1.21.0) As of the last frame, for SeatFor: the sword in the slot's frame, her hips and body in the slot's parent's.
    private static Vector3 _swordPosInSlot, _hipsInParent;
    private static Quaternion _bodyInParent = Quaternion.identity;

    /// <summary>Metres of the blade inside the sheath when it's all the way in (from the mouth to the tip).</summary>
    public static float BladeIn => (TipInItem - MouthInItem).magnitude;

    /// <summary>The Katana's tip and the way its blade runs into the sheath (mouth to tip), in the weapon slot's frame.</summary>
    public static void BladeInSlot(out Vector3 tip, out Vector3 along)
    {
        tip = _swordPosInSlot + _swordInSlot * TipInItem;
        along = _swordInSlot * (TipInItem - MouthInItem).normalized;
    }

    /// <summary>
    /// 1.21.0: as SlotInSheath, but with the sheath where a pose's own sheath place and turn (offPlace, offTurn: the
    /// Katana editor's sheath lines) put it, so it's right for every pose on the way in, not only for the last frame's;
    /// and the sheath's line there: the middle of its mouth and the way it runs in (toward its end). In the slot's
    /// parent's frame, her body as of the last frame. False until the sheath was seen with the Katana in her hand.
    /// </summary>
    public static bool SeatFor(Vector3 offPlace, Vector3 offTurn, out Vector3 slotPos, out Quaternion slotRot,
                               out Vector3 mouth, out Vector3 inward)
    {
        var rot = _bodyInParent * LocalTurn(TurnNow + offTurn);
        mouth = _hipsInParent + _bodyInParent * (PlaceNow + offPlace);
        inward = rot * (TipInItem - MouthInItem).normalized;
        slotRot = rot * Quaternion.Inverse(_swordInSlot);
        slotPos = mouth - rot * MouthInItem - slotRot * _swordPosInSlot;
        return Time.frameCount - _slotFrame <= 2;
    }

    /// <summary>
    /// 1.43.7 (the user's video, 2026-12-09: in the Katana editor's Play the blade went in about 5 cm beside the sheath
    /// and stayed beside it). Putting it away (and a pose switched "In the sheath") aims the sword at the sheath as it
    /// hung the frame before, counted in the weapon slot's parent (SeatFor), so whatever moved the two apart since showed
    /// as the blade beside the sheath. Now Swing, before her hand goes on the hilt, puts the sword onto the sheath as it
    /// hangs this very frame (her hips now, the pose's own sheath place and turn), the way Combo's Guide does it: short
    /// of the mouth its line drawn onto the mouth, past it its line through the mouth, lined up with the sheath by
    /// AlignIn. depth: how far in the pose has its tip (metres past the mouth). swordPos/swordRot: the Katana in the
    /// world now; pos/rot: where it goes. False when the blade isn't at the sheath.
    /// </summary>
    public static bool SeatNow(Vector3 swordPos, Quaternion swordRot, float depth, out Vector3 pos, out Quaternion rot)
    {
        pos = swordPos;
        rot = swordRot;
        if (depth < -Combo.GuideFrom || !Util.Alive(_root) || !_root.activeSelf || !Util.Alive(_hips) || !Util.Alive(_body))
            return false;
        Offsets(out var place, out var turn);
        var body = Swing.HipTurn * _body.rotation;
        var sheathRot = body * LocalTurn(TurnNow + turn);
        var mouth = _hips.position + body * (PlaceNow + place);
        var along = (TipInItem - MouthInItem).normalized;
        var way = swordRot * along;
        var tip = swordPos + swordRot * TipInItem;
        // (A blade pointing elsewhere, or lying well away from the mouth, isn't guided, as in Combo.Depth.)
        if (Vector3.Angle(way, sheathRot * along) >= Combo.GuideAngle
            || Vector3.ProjectOnPlane(mouth - tip, way).sqrMagnitude >= Combo.GuideNear * Combo.GuideNear) return false;
        depth = Math.Min(depth, BladeIn);
        if (depth < 0f)
        {
            float w = Smooth(Math.Clamp((depth + Combo.GuideFrom) / Combo.GuideFrom, 0f, 1f));
            pos = Vector3.Lerp(swordPos, mouth + swordRot * (along * depth - TipInItem), w);
        }
        else
        {
            rot = Quaternion.Slerp(swordRot, sheathRot, Smooth(Math.Clamp(depth / Combo.AlignIn, 0f, 1f)));
            pos = mouth + rot * (along * depth - TipInItem);
        }
        if (depth >= BladeIn - 0.005f) // all the way in: how far off it was, for the log (ReportOnto)
        {
            _ontoMove = (pos - swordPos).magnitude;
            _ontoTurn = Quaternion.Angle(rot, swordRot);
            _ontoFrame = Time.frameCount;
        }
        return true;
    }

    private static float Smooth(float x) => x * x * (3f - 2f * x);

    // (1.43.7) For the log: all the way in, how far the put-away's aim was off the sheath as it hung that frame.
    private static float _ontoMove, _ontoTurn, _ontoLast = -100f;
    private static int _ontoFrame = -10, _ontoLogs;

    /// <summary>Once per time it goes all the way in (the first few times): how far off it was, and what's left over
    /// at the end of the frame (after everything else has moved her and the sword).</summary>
    private static void ReportOnto(CameraPivot cp)
    {
        float last = _ontoLast;
        _ontoLast = Time.unscaledTime;
        if (Time.unscaledTime - last < 1f || _ontoLogs >= 8) return;
        var k = Block.DrawnSabre();
        if (k is null || !Util.Alive(_root)) return;
        _ontoLogs++;
        var t = k.transform;
        var s = _root.transform;
        float left = (t.position - s.position).magnitude * 100f, leftDeg = Quaternion.Angle(t.rotation, s.rotation);
        var parent = Util.Alive(cp) && Util.Alive(cp.WeaponSlot) ? cp.WeaponSlot.parent : null;
        string scale = Util.Alive(parent) ? $"{parent.lossyScale.x:F3}, {parent.lossyScale.y:F3}, {parent.lossyScale.z:F3}" : "?";
        Plugin.L.LogInfo($"Katana: all the way into its sheath. As the poses aimed it (at the sheath as it hung the frame " +
                         $"before) it was {_ontoMove * 100f:F1} cm and {_ontoTurn:F1} deg off the sheath as it hangs now, so it " +
                         $"was put onto it; at the end of the frame {left:F1} cm and {leftDeg:F1} deg are left over. " +
                         $"(The weapon slot's parent's scale: {scale}; {Swing.FoldNow}; {(cp.isInFirstPerson ? "first" : "third")} person.)");
    }

    /// <summary>
    /// Where the weapon slot puts the Katana in her hand right into this sheath (in the slot's parent's frame, as of
    /// the last frame): the draw cut winds up to it and putting it away ends there (Combo).
    /// </summary>
    public static bool SlotInSheath(out Vector3 localPos, out Quaternion localRot)
    {
        localPos = _slotPos;
        localRot = _slotRot;
        return Time.frameCount - _slotFrame <= 2;
    }

    private static void NoteSlot(CameraPivot cp)
    {
        var katana = Block.DrawnSabre();
        var slot = Util.Alive(cp) ? cp.WeaponSlot : null;
        var parent = Util.Alive(slot) ? slot.parent : null;
        if (katana is null || !Util.Alive(parent)) return;
        // The sword in its slot's frame; in the sheath it sits as the sheath's own copy does (its item space).
        var inv = Quaternion.Inverse(slot.rotation);
        var t = katana.transform;
        var swordRot = inv * t.rotation;
        _swordInSlot = swordRot;
        var swordPos = inv * (t.position - slot.position);
        var sheath = _root.transform;
        var slotRot = sheath.rotation * Quaternion.Inverse(swordRot);
        var slotPos = sheath.position - slotRot * swordPos;
        _slotPos = parent.InverseTransformPoint(slotPos);
        _slotRot = Quaternion.Inverse(parent.rotation) * slotRot;
        _swordPosInSlot = swordPos;
        _hipsInParent = parent.InverseTransformPoint(_hips.position);
        _bodyInParent = Quaternion.Inverse(parent.rotation) * (Swing.HipTurn * _body.rotation);
        _slotFrame = Time.frameCount;
    }

    private static bool KatanaDrawn()
    {
        var m = Block.DrawnSabre();
        return Util.Alive(m) && Items.Katana.Is(m.GetComponent<ItemInfo>());
    }

    /// <summary>A Katana is in her inventory and on her quickslots (1.36.0) (checked twice a second).</summary>
    private static bool Owned()
    {
        if (Time.unscaledTime < _nextScan) return _owned;
        _nextScan = Time.unscaledTime + 0.5f;
        _owned = false;
        try
        {
            var inv = Refs.Inventory;
            var bar = Hip.Hotbar(inv);
            if (Util.Alive(inv) && inv.itemsInInventory is { } items)
                foreach (var info in items)
                    if (Util.Alive(info) && Items.Katana.Is(info) && bar.Contains(info.Pointer)) { _owned = true; break; }
        }
        catch { }
        return _owned;
    }

    /// <summary>Her hips bone and the body it turns with (found again when her animator changes).</summary>
    private static bool Body()
    {
        var ik = Carry.PlayerIK;
        var anim = Util.Alive(ik) ? ik.animator : null;
        if (!Util.Alive(anim) || !anim.isHuman) return false;
        if (anim.Pointer != _animPtr || !Util.Alive(_hips))
        {
            _animPtr = anim.Pointer;
            _hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            _body = anim.transform;
            _layer = BodyLayer(anim);
            if (Util.Alive(_root)) SetLayer(_root.transform, _layer);
        }
        return Util.Alive(_hips) && Util.Alive(_body);
    }

    /// <summary>The layer her body is drawn on: that of a skinned part of her that's shown (not only a shadow).</summary>
    private static int BodyLayer(Animator anim)
    {
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (!Util.Alive(r) || !r.enabled || r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
            Plugin.L.LogInfo($"Katana sheath: drawn on the layer of her '{r.name}' ({LayerMask.LayerToName(r.gameObject.layer)}, {r.gameObject.layer}).");
            return r.gameObject.layer;
        }
        return anim.gameObject.layer;
    }

    private static bool Build()
    {
        if (_failed) return false;
        var template = Items.Katana.Template;
        if (template is null) return false;
        var materialSource = template.transform;
        var sheath = SheathModel.Parts(materialSource);
        var sword = Items.Katana.Model.PartsFor(template.gameObject);
        if (sheath is null)
        {
            _failed = true;
            Plugin.L.LogWarning("Katana sheath: its model couldn't be built, so there's no sheath.");
            return false;
        }
        _root = new GameObject("MeleeOverhaul.KatanaSheath");
        int n = AddParts(_root.transform, sheath, "Sheath");
        if (sword is { Count: > 0 })
        {
            _sword = new GameObject("Katana");
            _sword.transform.SetParent(_root.transform, false);
            AddParts(_sword.transform, sword, "Katana");
        }
        SetLayer(_root.transform, _layer);
        if (!_reported)
        {
            _reported = true;
            Plugin.L.LogInfo($"Katana sheath: made ({n} part(s), the Katana {(sword is { Count: > 0 } ? "goes into it" : "couldn't be copied into it")}).");
        }
        return true;
    }

    private static int AddParts(Transform parent, List<(Mesh mesh, Material[] materials, Vector3 pos, Quaternion rot, Vector3 scale)> parts, string name)
    {
        int n = 0;
        foreach (var (mesh, materials, pos, rot, scale) in parts)
        {
            if (!Util.Alive(mesh)) continue;
            var go = new GameObject(name + "Part" + n);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            n++;
        }
        return n;
    }

    private static void SetLayer(Transform t, int layer)
    {
        if (layer < 0 || !Util.Alive(t)) return;
        t.gameObject.layer = layer;
        for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
    }

    /// <summary>The way the sheath runs from its mouth, in her body's frame, for a turn (X tilt down, Y out).</summary>
    public static Vector3 Direction(Vector3 turn)
    {
        float tilt = turn.x * (MathF.PI / 180f), outward = turn.y * (MathF.PI / 180f);
        return new Vector3(-MathF.Sin(outward) * MathF.Cos(tilt), -MathF.Sin(tilt), -MathF.Cos(outward) * MathF.Cos(tilt));
    }

    /// <summary>
    /// At her left hip: the item's +y (toward the tip) runs along Direction, its +z (the edge) up, turned by Z. It turns
    /// with her hips when an attack turns her (Swing.HipTurn).
    /// </summary>
    private static void Place()
    {
        // The pose's own sheath (the Katana editor, 1.17.0); once the combo lets go it eases back to where it rests.
        if (Combo.PoseSheath(out var poseP, out var poseT))
        {
            _offPlace = poseP;
            _offTurn = poseT;
        }
        else if (_offPlace != Vector3.zero || _offTurn != Vector3.zero)
        {
            float k = 1f - MathF.Exp(-Time.deltaTime * 10f);
            _offPlace = Vector3.Lerp(_offPlace, Vector3.zero, k);
            _offTurn = Vector3.Lerp(_offTurn, Vector3.zero, k);
            if (_offPlace.sqrMagnitude < 1e-8f && _offTurn.sqrMagnitude < 1e-4f) _offPlace = _offTurn = Vector3.zero;
        }
        var body = Swing.HipTurn * _body.rotation;
        StowOffsets(out var sp, out var st);
        var rot = body * LocalTurn(TurnNow + _offTurn + st);
        var mouth = _hips.position + body * (PlaceNow + _offPlace + sp);
        _root.transform.SetPositionAndRotation(mouth - rot * MouthInItem, rot);
    }

    /// <summary>The same for anything else hung at her hip (Hip, 1.34.0).</summary>
    internal static Quaternion LocalTurnOf(Vector3 turn) => LocalTurn(turn);

    /// <summary>The sheath's turn in her body's frame for a turn (X tilts its end down, Y swings it out, Z round).</summary>
    private static Quaternion LocalTurn(Vector3 turn)
    {
        var dir = Direction(turn);
        var up = Vector3.up - dir.y * dir;
        if (up.sqrMagnitude < 1e-6f) up = Vector3.forward; // hanging straight down: the edge to the front
        up = Quaternion.AngleAxis(turn.z, dir) * up.normalized;
        return Quaternion.LookRotation(up, dir); // z (the edge) up, y along the sheath
    }

    /// <summary>Her body's turn with the hips' share of an attack's turn (the frame the sheath hangs in), or null.</summary>
    public static Quaternion? HipBody => Util.Alive(_body) ? Swing.HipTurn * _body.rotation : null;

    /// <summary>The sheath's turn in the world now, or null (the Katana editor drags her hand along it).</summary>
    public static Quaternion? WorldRotation => Showing ? _root.transform.rotation : null;

    /// <summary>The pose's own sheath place and turn this frame (else what's left of them as they ease back).</summary>
    private static void Offsets(out Vector3 place, out Vector3 turn)
    {
        if (!Combo.PoseSheath(out place, out turn))
        {
            place = _offPlace;
            turn = _offTurn;
        }
        StowOffsets(out var sp, out var st);
        place += sp;
        turn += st;
    }

    /// <summary>How far the not-equipped place and turn move it from where it rests, now (1.25.0).</summary>
    private static void StowOffsets(out Vector3 place, out Vector3 turn)
    {
        float s = Math.Max(0f, _stow);
        place = s * (StowPlace - PlaceNow);
        var d = StowTurn - TurnNow;
        turn = s * new Vector3(Mathf.DeltaAngle(0f, d.x), Mathf.DeltaAngle(0f, d.y), Mathf.DeltaAngle(0f, d.z));
    }

    /// <summary>
    /// Where her left hand holds the sheath this frame (1.18.0, the user's wish: glued to it whenever it's off the
    /// hilt). The grip is the sheathed idle's left hand (KatanaHands.IdleLeft / IdleLeftTurn) counted in the sheath's
    /// own frame where it rests, so wherever a pose moves or turns the sheath her hand goes with it. slide (metres: X
    /// across the sheath, Y along it toward its end, Z toward its edge) and turn (degrees about those) move it on the
    /// sheath. handInBody: her hand's own turn in her body's frame (HipBody), which the idle's turn is counted from.
    /// False without the sheath.
    /// </summary>
    public static bool LeftGrip(Quaternion handInBody, Vector3 slide, Vector3 turn, out Vector3 pos, out Quaternion rot,
                                out Quaternion body)
    {
        pos = default;
        rot = Quaternion.identity;
        body = Quaternion.identity;
        if (!Showing || !Util.Alive(_hips) || !Util.Alive(_body)) return false;
        body = Swing.HipTurn * _body.rotation;
        Offsets(out var op, out var ot);
        var rest = LocalTurn(TurnNow);
        var now = LocalTurn(TurnNow + ot);
        var gripPos = Quaternion.Inverse(rest) * (KatanaHands.IdleLeft - PlaceNow) + slide;
        var gripRot = Quaternion.Euler(turn) * Quaternion.Inverse(rest) * Quaternion.Euler(KatanaHands.IdleLeftTurn) * handInBody;
        pos = _hips.position + body * (PlaceNow + op + now * gripPos);
        rot = body * now * gripRot;
        return true;
    }
}
