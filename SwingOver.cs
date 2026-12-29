using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// (1.5.8) Her sword arm down into the low carry. A cut, a stab or a parry ends somewhere in front of her, and the
/// low carry takes the Sabre (or the hook) from there: straight down into her hanging arm. (Every move used to go back into
/// the game's raised hold first, and only from up there her arm sank.)
///
/// The carry has her arm at once (hanging, the sabre in it); how far its joints were turned from there as it took over
/// stays on, less and less: shoulder, elbow and wrist each turn on evenly, so her arm swings down as an arm does, and
/// whatever starts meanwhile goes on from what is shown. Where that would lift the sabre on the way (out of the guard: the
/// blade hangs from her raised hand, and her wrist unbending would swing it once round, over the top), the sabre itself goes
/// the short way instead, and her wrist after it. And where her arm would come through her (from her left side, or from
/// right in front of her), her elbow swings out and her hand goes round her hips, just far enough.
/// </summary>
internal static partial class Swing
{
    /// <summary>An arm as shown: its joints' own turns, and how the sabre sits in the hand (from the game's grip).</summary>
    private struct ArmShown
    {
        public Quaternion Upper, Lower, Hand, Turn, Rot;
        public Vector3 Place, Pos; // (Pos, Rot: the weapon slot in its parent's frame)
    }

    private static ArmShown _shown, _overFrom, _overOff;   // (as shown last frame; as it began; how far off that was)
    private static int _shownFrame = -10;
    private static float _overT = 1f, _overTime = 0.4f;    // 0..1 of the way over, and the seconds it takes (real time)
    private static bool _overNew, _overSabre;              // (sabre: the sabre itself goes the short way, her wrist after it)
    private static bool _overFront;                        // (her upper arm goes over in front of her, by way of _overMid)
    private static Vector3 _overMid;                       // that direction (as the upper arm's parent has it)
    private static float _overRoll;                        // degrees her upper arm rolls about itself on that way
    private static float _overAcross, _overBelow;          // how far across her chest her upper arm began, 0..1; how far below the floor the tip (metres)
    private static Vector3 _handOut, _bladeOut;            // how far her fist (metres) and the blade (radians) are out round her body, as she faces
    private static bool _handHas, _bladeHas;               // (they are, since it began)
    private static float _tipWay;                          // which way the tip points over the floor (degrees, as she faces)
    private static float _overDt;
    private static float _twist0, _lean0, _lunge0, _dip0, _side0, _viewTurn0, _stride0; // her body as it began
    private static bool _bodyOver;                         // ... easing back in step with her arm

    private static readonly Quaternion[] LeftShown = new Quaternion[3], LeftFrom = new Quaternion[3];
    private static float _leftT = 1f, _leftTime = 0.4f;    // her left arm, coming off the hilt after a stab
    private static bool _leftNew;

    /// <summary>How much of what was shown before is still in it (1..0).</summary>
    internal static float Over => _overT >= 1f ? 0f : 1f - Mathf.SmoothStep(0f, 1f, _overT);

    /// <summary>What's shown now can be taken over from (it was noted last frame).</summary>
    internal static bool CanGoOver => Time.frameCount - _shownFrame == 1;

    /// <summary>Her arm goes over into the carry, from what was shown last frame on.</summary>
    internal static bool GoOver(float seconds)
    {
        if (!CanGoOver) return false;
        _overFrom = _shown;
        _overNew = true;
        _overT = 0f;
        _overTime = Math.Max(0.02f, seconds);
        _twist0 = _twist;
        _lean0 = _lean;
        _lunge0 = _lunge;
        _dip0 = _dip;
        _side0 = _side;
        _viewTurn0 = _viewTurn;
        _stride0 = _stride;
        _bodyOver = true;
        Right.T = 1f; // (her elbow goes with it)
        Right.Taken = false;
        if (_both > 0f)
        {
            Array.Copy(LeftShown, LeftFrom, 3);
            _leftNew = true;
            _leftT = 0f;
            _leftTime = _overTime;
            _both = 0f;
        }
        return true;
    }

    internal static void TickOver(float dt)
    {
        _overDt = dt;
        if (_overT < 1f) _overT = Math.Min(1f, _overT + dt / _overTime);
        if (_leftT < 1f) _leftT = Math.Min(1f, _leftT + dt / _leftTime);
    }

    /// <summary>The combo has her arm (or she has no sabre): nothing to go over any more.</summary>
    internal static void EndOver()
    {
        _overT = 1f;
        _bodyOver = false;
    }

    /// <summary>
    /// LateUpdate, after the carry: her arm and the sabre as it put them, and still turned toward what was shown before. True
    /// when the sabre was moved.
    /// </summary>
    internal static bool ArmOver(Transform slot, float floor)
    {
        float o = Over;
        if (o <= 0f || Combo.Driving || !Bones() || !HeldNow(slot, out var place, out var turn)) return false;
        Remember(_upperArm);
        Remember(_lowerArm);
        Remember(_hand);
        var carried = new ArmShown // (Rot: in the world here)
        {
            Upper = _upperArm.localRotation, Lower = _lowerArm.localRotation, Hand = _hand.localRotation,
            Place = place, Turn = turn, Rot = slot.rotation,
        };
        if (_overNew) // (measured once: the way round a joint goes doesn't change under way)
        {
            _overNew = _handHas = _bladeHas = false;
            _tipWay = float.NaN;
            _overOff.Upper = Quaternion.Inverse(carried.Upper) * _overFrom.Upper;
            _overOff.Lower = Quaternion.Inverse(carried.Lower) * _overFrom.Lower;
            _overOff.Hand = Quaternion.Inverse(carried.Hand) * _overFrom.Hand;
            _overOff.Turn = Quaternion.Inverse(turn) * _overFrom.Turn;
            _overOff.Place = _overFrom.Place - place;
            _overFront = false;
            if (Carry.BodyFrame(out var facing) && OverBack(facing, carried.Upper) > 0.1f)
            {
                // Her arm is up above her (the guard in first person) and swung back in the carry, as she runs: the short
                // way down would lead back over her shoulder.
                _overMid = _upperArm.localRotation * Quaternion.Inverse(_upperArm.rotation) * facing * OverFront;
                _overRoll = 0f;
                _overFront = true;
            }
            _overSabre = false;
            _overAcross = 0f;
            float high = TipHeight(slot);
            OverAt(slot, carried, 1f);
            _overBelow = Mathf.Clamp(floor - TipHeight(slot), 0f, 1f);
            _overOff.Rot = Quaternion.Inverse(carried.Rot) * slot.rotation;
            if (Carry.BodyFrame(out var body))
                _overAcross = Mathf.Clamp01(-Vector3.Dot((_lowerArm.position - _upperArm.position).normalized, body * Vector3.right));
            _overSabre = _hand.position.y > _upperArm.position.y && TipHeight(slot) < _hand.position.y - 0.3f; // (the guard)
            high = Math.Max(high, TipHeight(slot)) + LiftMost;
            for (int i = 3; i > 0 && !_overSabre; i--)
            {
                OverAt(slot, carried, i * 0.25f);
                _overSabre = TipHeight(slot) > high;
            }
        }
        OverAt(slot, carried, o, true);
        place = carried.Place + _overOff.Place * o;
        turn = carried.Turn * Part(_overOff.Turn, o);
        if (BladeOff(slot, o)) PutIn(slot, place, turn);

        // Its tip stays off the floor on the way (crouching, the guard's own tip is below it: up from there with her arm).
        if (Carry.TipInSlot(out var tipLocal))
        {
            floor -= _overBelow * o;
            var grip = _hand.position;
            var v = slot.position + slot.rotation * tipLocal - grip;
            float len = v.magnitude;
            // (The blade passing straight below her fist, the way the tip has to go turns round at once: it goes round there
            // over the floor, no faster than TipSpeed.)
            var body = Carry.BodyFrame(out var faces) ? faces : Quaternion.identity;
            var across = Quaternion.Inverse(body) * v;
            bool touches = grip.y + v.y < floor && len > 0.1f;
            float down = touches ? Math.Clamp(floor - grip.y, -len * 0.99f, len * 0.99f) : v.y;
            float wide = MathF.Sqrt(Math.Max(0f, len * len - down * down));
            float points = Mathf.Atan2(across.x, across.z) * Mathf.Rad2Deg, most = TipSpeed * _overDt / Math.Max(0.05f, wide) * Mathf.Rad2Deg;
            _tipWay = float.IsNaN(_tipWay) ? points : _tipWay + Mathf.Clamp(Mathf.DeltaAngle(_tipWay, points), -most, most);
            float late = Mathf.DeltaAngle(points, _tipWay) * Mathf.Clamp01(o * 12f);
            if (touches || Math.Abs(late) > 0.01f)
            {
                float way = (points + late) * Mathf.Deg2Rad;
                var to = body * new Vector3(Mathf.Sin(way), 0f, Mathf.Cos(way)) * wide + Vector3.up * down;
                _hand.rotation = Quaternion.FromToRotation(v, to) * _hand.rotation;
                PutIn(slot, place, turn);
            }
        }
        Seal();
        NoteArm(Right, _upperArm, _lowerArm, _hand, Right.Forward);
        return true;
    }

    private const float LiftMost = 0.1f; // metres the sabre's tip may rise on the way down
    private const float KeepFront = 0.31f, KeepLow = 0.36f, KeepSide = 0.18f, KeepSoft = 0.03f, Fist = 0.08f; // metres her fist keeps from the middle of her body
    private const float BladeFront = 0.23f, BladeLow = 0.26f, BladeSide = 0.15f, BladeWay = 0.15f, BladeIn = 12f; // ... and the blade
    private const float HandOutSpeed = 2.5f, BladeOutSpeed = 9f; // a second, that way out changes at most (metres, radians)
    private const float TipSpeed = 16f;  // metres a second the tip goes round over the floor at most (a slash's is over 20)
    private const float ElbowOut = 1f;   // how far her elbow swings out from across her chest

    /// <summary>Her arm with the sabre as far on the way as <paramref name="o"/> says (1: as it began, 0: the carry).</summary>
    private static void OverAt(Transform slot, in ArmShown carried, float o, bool shown = false)
    {
        var turn = carried.Turn * Part(_overOff.Turn, o);
        _upperArm.localRotation = UpperAt(carried.Upper, o);
        _lowerArm.localRotation = carried.Lower * Part(_overOff.Lower, o);
        var wrist = carried.Hand * Part(_overOff.Hand, o);
        KeepOff(o, shown);
        if (_overSabre) _hand.rotation = carried.Rot * SabrePart(o) * Quaternion.Inverse(InHand(turn));
        else _hand.localRotation = wrist;
        PutIn(slot, carried.Place + _overOff.Place * o, turn);
    }

    private static readonly Vector3 OverFront = new Vector3(0.45f, 0.05f, 0.9f).normalized; // to her right, up, ahead of her

    /// <summary>
    /// Her upper arm (its own turn) that far on the way. In front of her: its direction in a bow by way of _overMid, and
    /// its roll about itself apart from that, always round the side it began on.
    /// </summary>
    private static Quaternion UpperAt(Quaternion carried, float o)
    {
        if (!_overFront) return carried * Part(_overOff.Upper, o);
        var along = _lowerArm.localPosition.normalized;
        var across = Vector3.Cross(along, Math.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right);
        Vector3 start = _overFrom.Upper * along, end = carried * along;
        var way = Vector3.Slerp(Vector3.Slerp(end, _overMid, o), Vector3.Slerp(_overMid, start, o), o);
        var there = Quaternion.FromToRotation(end, _overMid) * carried;
        float roll = Vector3.SignedAngle(there * across, Quaternion.FromToRotation(start, _overMid) * _overFrom.Upper * across, _overMid);
        _overRoll += Mathf.DeltaAngle(_overRoll, roll);
        return Quaternion.FromToRotation(_overMid, way) * Quaternion.AngleAxis(_overRoll * o, _overMid) * there;
    }

    /// <summary>How far her raised upper arm points behind her at most on its way over (0: not at all).</summary>
    private static float OverBack(Quaternion body, Quaternion upper)
    {
        var toBody = Quaternion.Inverse(body) * _upperArm.rotation * Quaternion.Inverse(_upperArm.localRotation);
        var along = _lowerArm.localPosition.normalized;
        if ((toBody * (_overFrom.Upper * along)).y < 0.6f) return 0f; // (only from above her)
        float most = 0f;
        for (float o = 0.125f; o < 1f; o += 0.125f)
        {
            var a = toBody * (UpperAt(upper, o) * along); // (x to her right, y up, z ahead of her)
            most = Math.Max(most, (-a.z - 0.4f) * Mathf.SmoothStep(0f, 1f, (a.y + 0.8f) / 0.6f));
        }
        return most;
    }

    /// <summary>Her elbow swung out from across her chest, her fist pushed out from the middle of her body where it comes too near.</summary>
    private static void KeepOff(float o, bool shown)
    {
        if (!Carry.BodyFrame(out var body)) return;
        var along = (_lowerArm.position - _upperArm.position).normalized;
        float swing = ElbowOut * _overAcross * 4f * o * (1f - o);
        if (swing > 0.001f)
            _upperArm.rotation = Quaternion.FromToRotation(along, along + body * new Vector3(0.9f, 0f, 0.45f) * swing) * _upperArm.rotation;
        float w = Mathf.SmoothStep(0f, 1f, o * 12f) * Mathf.SmoothStep(0f, 1f, (1f - o) * 10f); // (not where it began, nor in the carry)
        var hand = _hand.position;
        var push = Out(hand + (hand - _lowerArm.position).normalized * Fist, body * Vector3.forward, KeepFront, KeepLow, KeepSide);
        if (shown) push = body * Smoothly(ref _handOut, ref _handHas, Quaternion.Inverse(body) * push, HandOutSpeed);
        push *= w;
        if (push.sqrMagnitude > 1e-8f) Reach(_upperArm, _lowerArm, _hand, hand + push, _hand.rotation, Vector3.zero, 0f);
    }

    /// <summary>
    /// The blade turned out round her, about her fist, where it would pass through her body (out of the guard, as she runs
    /// into it). True when it was.
    /// </summary>
    private static bool BladeOff(Transform slot, float o)
    {
        if (!Carry.BodyFrame(out var body) || !Carry.TipInSlot(out var tipLocal)) return false;
        var blade = slot.position + slot.rotation * tipLocal - _hand.position;
        float len = blade.magnitude, w = Mathf.SmoothStep(0f, 1f, o * 12f) * Mathf.SmoothStep(0f, 1f, (1f - o) * BladeIn);
        if (len < 0.1f || w <= 0f) return false;
        Vector3 most = Vector3.zero, ahead = body * Vector3.forward, across = body * new Vector3(0.7f, 0f, 0.7f) * BladeWay;
        for (int i = 2; i <= 10; i++)
        {
            var arm = blade * (i * 0.1f);
            var by = Vector3.Cross(arm, Out(_hand.position + arm, ahead, BladeFront, BladeLow, BladeSide, across)) / arm.sqrMagnitude;
            if (by.sqrMagnitude > most.sqrMagnitude) most = by;
        }
        var turn = Quaternion.Inverse(body) * (most.normalized * MathF.Atan(most.magnitude));
        most = body * Smoothly(ref _bladeOut, ref _bladeHas, turn, BladeOutSpeed);
        float angle = most.magnitude * w;
        if (angle < 1e-4f) return false;
        _hand.rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, most.normalized) * _hand.rotation;
        return true;
    }

    /// <summary>
    /// A way out round her body from one frame to the next, at most so fast. (Where the blade comes past the middle of her,
    /// the way out changes from one side of her to the other at once, and the sabre jerked over: as she runs or walks
    /// crouched, her arm swings through there on the way down.)
    /// </summary>
    private static Vector3 Smoothly(ref Vector3 now, ref bool has, Vector3 want, float speed)
    {
        var by = want - now;
        float far = by.magnitude, most = speed * _overDt;
        now = !has || far <= most ? want : now + by * (most / far);
        has = true;
        return now;
    }

    /// <summary>
    /// How far out from her body (her hips up to her chest, as she leans) that place still has to go: straight away from her
    /// middle, turned toward <paramref name="rather"/> the nearer it is to it.
    /// </summary>
    private static Vector3 Out(Vector3 p, Vector3 ahead, float front, float below, float side, Vector3 rather = default)
    {
        Vector3 low = _hips.position, high = Util.Alive(_upperChest) ? _upperChest.position : low + Vector3.up * 0.4f;
        float up = Mathf.Clamp01((p.y - low.y) / Math.Max(0.1f, high.y - low.y));
        var from = p - Vector3.Lerp(low, high, up);
        from.y = 0f;
        float far = from.magnitude;
        if (far < 0.01f && rather == Vector3.zero) return Vector3.zero;
        float keep = Mathf.Lerp(Mathf.Lerp(below, front, up * 3f), side, Mathf.SmoothStep(0f, 1f, (Vector3.Angle(ahead, from) - 45f) / 75f));
        float past = (far - keep) / KeepSoft;
        if (past > 5f) return Vector3.zero;
        float over = Mathf.SmoothStep(0f, 1f, (p.y - high.y - 0.2f) / 0.25f); // (her head ends there: above it, nothing to keep off)
        float to = keep + KeepSoft * MathF.Log(1f + MathF.Exp(past));         // (eased in, no corner)
        var way = (from + rather).normalized;
        float along = Vector3.Dot(from, way);
        return way * ((MathF.Sqrt(Math.Max(0f, to * to - far * far + along * along)) - along) * (1f - over));
    }

    /// <summary>
    /// The sabre's own turn that far on the way: the blade swings over the short way and rolls about its length meanwhile.
    /// (In one single turn it would swing out wide, round behind her neck: out of the guard it rolls half round.)
    /// </summary>
    private static Quaternion SabrePart(float o)
    {
        if (!Carry.TipInSlot(out var tip) || !Carry.GripInSlot(out var hand)) return Part(_overOff.Rot, o);
        var blade = (tip - hand).normalized;
        var swing = Quaternion.FromToRotation(blade, _overOff.Rot * blade);
        return Part(swing, o) * Part(Quaternion.Inverse(swing) * _overOff.Rot, o);
    }

    private static Quaternion Part(Quaternion q, float part) => Quaternion.Slerp(Quaternion.identity, q, part);

    private static float TipHeight(Transform slot) =>
        Carry.TipInSlot(out var tip) ? (slot.position + slot.rotation * tip).y : slot.position.y;

    /// <summary>LateUpdate, last: how her arms and the sabre are shown this frame.</summary>
    internal static void NoteShown(Transform slot)
    {
        if (!Bones() || !HeldNow(slot, out _shown.Place, out _shown.Turn)) return;
        _shown.Upper = _upperArm.localRotation;
        _shown.Lower = _lowerArm.localRotation;
        _shown.Hand = _hand.localRotation;
        _shown.Pos = slot.localPosition;
        _shown.Rot = slot.localRotation;
        if (Carry.LeftArmBones(out var upper, out var lower, out var hand))
        {
            LeftShown[0] = upper.localRotation;
            LeftShown[1] = lower.localRotation;
            LeftShown[2] = hand.localRotation;
        }
        _shownFrame = Time.frameCount;
    }

    /// <summary>
    /// The weapon slot as it was shown last frame (in its parent's frame), how the sabre sat in her hand (from the game's
    /// grip, in the sword's own frame), and her body as it's still turned and moved.
    /// </summary>
    internal static bool LastShown(out Vector3 pos, out Quaternion rot, out Vector3 place, out Quaternion turn,
                                   out float twist, out float lean, out Vector3 weight, out float viewTurn, out float straight)
    {
        pos = _shown.Pos;
        rot = _shown.Rot;
        place = _shown.Place;
        turn = _shown.Turn;
        twist = _twist;
        lean = _lean;
        weight = new Vector3(_lunge, _dip, _side);
        viewTurn = _viewTurn;
        straight = _straight;
        return CanGoOver;
    }

    private static bool HeldNow(Transform slot, out Vector3 place, out Quaternion turn)
    {
        place = Vector3.zero;
        turn = Quaternion.identity;
        if (!Carry.Grip(out var gPos, out var gRot)) return false;
        var inv = Quaternion.Inverse(_hand.rotation);
        var sf = gRot * Combo.SwordFrame;
        var q = inv * slot.rotation * Quaternion.Inverse(gRot);
        turn = Quaternion.Inverse(sf) * q * sf;
        place = Quaternion.Inverse(sf) * (Quaternion.Inverse(q) * (inv * (slot.position - _hand.position)) - gPos);
        return true;
    }

    /// <summary>The sabre's turn in her hand's frame.</summary>
    private static Quaternion InHand(Quaternion turn)
    {
        Carry.Grip(out _, out var gRot);
        var sf = gRot * Combo.SwordFrame;
        return sf * turn * Quaternion.Inverse(sf) * gRot;
    }

    private static void PutIn(Transform slot, Vector3 place, Quaternion turn)
    {
        Carry.Grip(out var gPos, out var gRot);
        var sf = gRot * Combo.SwordFrame;
        var q = sf * turn * Quaternion.Inverse(sf);
        var h = _hand.rotation;
        slot.SetPositionAndRotation(_hand.position + h * (q * (gPos + sf * place)), h * (q * gRot));
    }

    /// <summary>Before anything poses her left arm: still on its way down from the hilt after a stab.</summary>
    private static void LeftOver()
    {
        if (_leftT >= 1f || !Carry.LeftArmBones(out var upper, out var lower, out var hand)) return;
        float o = 1f - Mathf.SmoothStep(0f, 1f, _leftT);
        Remember(upper);
        Remember(lower);
        Remember(hand);
        if (_leftNew) // (measured once, like her right arm's: running, the short way changes sides under way)
        {
            _leftNew = false;
            LeftFrom[0] = Quaternion.Inverse(upper.localRotation) * LeftFrom[0];
            LeftFrom[1] = Quaternion.Inverse(lower.localRotation) * LeftFrom[1];
            LeftFrom[2] = Quaternion.Inverse(hand.localRotation) * LeftFrom[2];
        }
        upper.localRotation *= Part(LeftFrom[0], o);
        lower.localRotation *= Part(LeftFrom[1], o);
        hand.localRotation *= Part(LeftFrom[2], o);
    }
}
