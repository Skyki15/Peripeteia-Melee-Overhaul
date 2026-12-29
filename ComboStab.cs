using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// (1.5.8) What the Sabre's stab looks like, after the user's two fencing pictures (2026-12-25):
///  1. The stance ("Schluessel"), while right click is held: feet apart, both knees bent, upright, both hands on the
///     hilt close in front of her chest, elbows out, the blade level toward the opponent; drawn back a little further
///     with the charge.
///  2. The thrust ("Langort"), when it's let go: a lunge onto the front foot, the rear leg stretched, leaning into it,
///     both arms straight out in front, the blade level; held a moment, then back to her usual hold.
/// Until then the game's own motion was shown (one arm, standing straight). The game still runs the charge, the strike,
/// what it hits and its damage (Attack.StabTick), and StabDash carries her forward; only the pose is made here.
///
/// Every number is counted in her view, so the blade points where she looks (it has to: stuck in a wall she stands on
/// it), her hands from the middle of her shoulders; they go on as she looks up or down. First person shows the same two
/// poses, only seen from her eye (FromHerEye).
/// Swing.Place puts it on her: the turn and the lean, her feet (Stride), her right hand with the sabre in it (SGrip),
/// her left hand on the hilt (TwoHands). The poses were worked out on her model outside the game (its bones, arm and leg
/// lengths and the measured grip), looking up and down as well.
///
/// The Melee Editor changes them (its move "7 Stab", the user's wish, 2026-12-25): the stance and the lunge (StabPoses),
/// with her feet, both hands, her fingers and the times (StabTimes). One of each for both views, as in every other move
/// (own ones for first person were confusing; the user, the same day).
/// </summary>
internal static partial class Combo
{
    /// <summary>One of the stab's poses.</summary>
    private struct StabShape
    {
        public float Twist, Lean;       // degrees: her chest turned to the right, and leaning forward
        public Vector3 Hand;            // metres: her right hand, from the middle of her shoulders (with Cross from her eye)
        public float WithView;          // how far that place goes up and down with her view (1 = all the way)
        // First person's (FromHerEye), 0 in the poses themselves:
        public float Cross;             // the blade points at the view's middle this many metres ahead
        public float LeanBack;          // degrees she straightens up per degree she looks down
        public float Lunge, Dip, Side;  // metres: her hips forward, down and to her right
        public Vector3 FootL, FootR;    // metres from where her hips were: x to her right, z forward
        public float OutR, OutL;        // degrees that foot is turned out
        public float ElbowR, ElbowL;    // degrees her elbows are swung up and out
        public float Tilt;              // degrees the blade is tipped toward her knuckles (her wrists straighter in the thrust)
        // The Melee Editor's:
        public Vector3 Aim;             // degrees the blade is turned from where it points by itself (down, to her right, round its length)
        public Vector3 InHand, HandTurn; // the sabre moved in her right hand (metres), her hand turned on it (degrees), both in its frame
        public Vector3 LPlace, LTurn;   // her left hand moved and turned on the hilt, in the sabre's frame
        public Vector3 CurlR, CurlR2, CurlL, CurlL2; // her fingers: closed more or less than the usual (CurlBaseOf)
    }

    /// <summary>The stab's two poses: the stance and the thrust (the user's own, saved with the Melee Editor on 2026-12-25).</summary>
    private static readonly StabShape[] StabPoses = MakeStab(), StabDefaults = MakeStab();

    private static StabShape[] MakeStab() => new StabShape[]
    {
        new()
        {
            Twist = 53.25f, Lean = -6.25f, Hand = new(0.2784f, 0.0681f, 0.0941f), WithView = 0.5f, Dip = 0.15f,
            FootL = new(-0.054f, 0f, 0.291f), FootR = new(0.206f, 0f, -0.315f), OutR = 40f, ElbowR = 58f, ElbowL = 52f, Tilt = 5f,
            Aim = new(-14.0318f, -8.6031f, 5.2012f), LPlace = new(-0.0167f, 0.0446f, -0.0039f), LTurn = new(23.75f, 44.25f, -172f),
            CurlR = new(0.07f, 0.07f, 0.07f),
        },
        new()
        {
            Twist = 0f, Lean = 24f, Hand = new(-0.1568f, 0.2206f, 1f), WithView = 1f, Lunge = 0.25f, Dip = 0.17f,
            FootL = new(-0.044f, 0f, 0.311f), FootR = new(0.206f, 0f, -0.36f), OutR = 40f, ElbowR = 20f, ElbowL = 20f, Tilt = 35f,
            Aim = new(-15.1242f, -4.1506f, 1.969f),
        },
    };

    /// <summary>She's seen from her own eye now (not from outside, by the Melee Editor's free camera).</summary>
    private static bool FromEye => _firstPerson && !FreeView.Active;

    /// <summary>One of the two poses as it's shown now.</summary>
    private static StabShape StabNow(int k) => FromEye ? FromHerEye(StabPoses[k], k > 0) : StabPoses[k];

    /// <summary>
    /// A pose as first person shows it. The game draws only her arms there, from an eye up behind her shoulders: so her
    /// hands come up into the picture (counted from her eye, the thrust's further ahead), the blade points at the picture's
    /// middle, and she turns, leans and lunges less and holds her elbows lower, which keeps the cut-off ends of her arms
    /// below the picture's edge. (Worked out on her model for the first two poses; what the Melee Editor changes goes along.)
    /// </summary>
    private static StabShape FromHerEye(StabShape p, bool thrust)
    {
        p.Hand += thrust ? new Vector3(-0.01f, -0.27f, 0.23f) : new Vector3(-0.01f, -0.26f, 0.05f);
        p.Cross = thrust ? 2.6f : 2.4f;
        p.LeanBack = 0.75f;
        p.Twist = Mathf.Clamp(p.Twist * 0.68f, -15f, 15f); // (turned further, the end of that arm would come into the picture)
        p.Lean *= 0.125f;
        p.Lunge *= 0.56f;
        p.ElbowR *= thrust ? 0.75f : 0.43f;
        p.ElbowL *= thrust ? 0.75f : 0.48f;
        return p;
    }

    // The full charge draws the stance back this much further: her hands, her turn to the right, her lean back.
    private const float ChargeHand = 0.03f, ChargeTwist = 6f, ChargeLean = 2f;

    // Seconds (game time): into the stance (x), the thrust's end held (y), back to her usual hold (z). The thrust itself
    // takes StabDash.Seconds; the dash of a charged stab goes on a little while she holds its end.
    internal static readonly Vector3 StabTimesDefault = new(0.28f, 0.13f, 0.3f);
    internal static Vector3 StabTimes = StabTimesDefault;
    private const float StabLegsHeld = 0.25f; // (however long its end is held: after this many seconds her legs may walk)
    private const float StabToGuard = 0.15f; // (seconds, as the guard itself goes up) over into the guard, when block is pressed

    // Straight up from the low carry her hand and the hilt would go through her belly and close by her shoulder: they go
    // this far out in front of her and to her right on the way (metres).
    private const float StanceArc = 0.2f, StanceAside = 0.2f;

    // The Sabre's hilt in the weapon slot's frame (measured on its model): the line of its middle, the point of it in the
    // middle of her right fist, and how much nearer the pommel her left fist is.
    private const float HiltX = 0.035f, HiltRight = 0.092f, HiltLeft = HiltRight - 0.077f;
    // The middle of her fists in the frames of her hand bones (metres).
    private static readonly Vector3 FistR = new Vector3(0.034f, -0.005f, -0.0097f) * 1.159f,
                                    FistL = new Vector3(0.023f, 0.034f, 0.0327f) * 1.159f;

    private enum StabPhase { None, Stance, Thrust, Back, Guard }

    private static StabPhase _sPhase;
    private static Key _sFrom;            // the pose the phase started from
    private static Key _sWound;           // ... and the last thrust
    private static float _sT;             // the phase: the way of the stance and the thrust 0..1, the seconds of the way back
    private static float _sHold;          // the seconds the way back waits first
    private static float _sCharge;        // 0..1
    private static int _sFrame = -10;
    private static bool _sStrike, _sView; // last frame: the game's strike was on, she was seen from her own eye
    private static int _stabLogs;

    // Her body in her view as the game has it (ObserveBody), and how high her hips are above her feet.
    private static Vector3 _hipsV = new(0f, -1.03f, 0.1f), _chestV = new(0f, -0.78f, 0.1f), _upperV = new(0f, -0.6f, 0.1f),
                           _shoulderLV = new(-0.17f, -0.44f, 0.2f);
    private static float _hipHeight = 0.87f;

    /// <summary>Her left arm's reach, shoulder to wrist (metres; Swing measures it), 0 until measured.</summary>
    internal static float ArmReachLeft;

    /// <summary>This frame's pose is the stab's.</summary>
    internal static bool StabPosed => Driving && _sPhase != StabPhase.None && _sFrame == Time.frameCount;

    /// <summary>Not in the thrust (or its end held): her legs may walk (Swing takes the stride back while she moves).</summary>
    internal static bool StabLegsFree => _sPhase != StabPhase.Thrust && !(_sPhase == StabPhase.Back && _sT < Math.Min(_sHold, StabLegsHeld))
                                         && _sEditFrame != Time.frameCount;

    /// <summary>This frame's pose's feet, left hand and lean, for Swing (nothing of it in any other move).</summary>
    internal static void PoseStab(out float stride, out Vector3 footL, out Vector3 footR, out Vector3 feetOut, out float twoHands, out float straight)
    {
        bool on = _curlFrame == Time.frameCount;
        stride = on ? _curl.Stride : 0f;
        footL = _curl.FootL;
        footR = _curl.FootR;
        feetOut = _curl.FeetOut;
        twoHands = on ? _curl.TwoHands : 0f;
        straight = on ? _curl.Straight : 0f;
    }

    /// <summary>
    /// Drive: the stab at this moment. <paramref name="can"/>: clicked attacks, nothing else posing her; false when there
    /// is none (or it's over, or a cut starts winding up from where it was).
    /// </summary>
    private static bool StabPose(bool can, bool winding, PlayerShootScript s, in Key rest, float dt, out Key pose)
    {
        pose = default;
        if (Time.frameCount - _sFrame > 1) // something else posed her meanwhile, or she had no sabre
        {
            _sPhase = StabPhase.None;
            _sStrike = false;
        }
        _sFrame = Time.frameCount;

        bool stab = can && Attack.Stabbing && Carry.Grip(out _, out _);
        bool strike = stab && s.isSwinging && s.stab;
        bool charging = stab && !strike && !s.meleeAttack;
        bool starts = strike && !_sStrike;
        _sStrike = strike;
        // The block key: over into the guard, which Block shows from there on. (It blocks from the first moment.)
        if (!can && _sPhase != StabPhase.None && (Block.Blocking || Block.GuardRaised > 0f))
        {
            if (_sPhase != StabPhase.Guard) StabBegin(StabPhase.Guard, rest);
            _sT = Math.Min(1f, _sT + Time.unscaledDeltaTime / StabToGuard);
            if (_sT < 1f || s.isSwinging || s.meleeAttack) // (what's left of the game's own strike would show in the guard)
            {
                pose = Straight(_sFrom, SabreGuardKey(Block.GuardRaised), Ease(_sT), true, ref _stabSide);
                Knocked(ref pose);
                return true;
            }
            _haveLast = false; // (she's in it: nothing more to bring over)
        }
        if (!can || (winding && !stab) || (_sPhase == StabPhase.None && !starts && !charging))
        {
            _sPhase = StabPhase.None;
            return false;
        }

        if (starts)
        {
            StabBegin(StabPhase.Thrust, rest);
            _sWound = _sFrom;
        }
        else if (charging && _sPhase != StabPhase.Stance && _sPhase != StabPhase.Thrust)
        {
            StabBegin(StabPhase.Stance, rest);
            _sCharge = 0f;
        }
        else if (_sPhase == StabPhase.Guard || (_sPhase == StabPhase.Stance && !charging)) // let go, but the game started no strike
        {
            StabBegin(StabPhase.Back, rest);
            _sHold = 0f;
        }

        if (_sPhase == StabPhase.Stance)
        {
            if (_sView != FromEye) StabBegin(StabPhase.Stance, rest); // (the view was switched: over into how it's shown there)
            _sT = Math.Min(1f, _sT + dt / Math.Max(0.02f, StabTimes.x));
            // (The game drops its charge the moment the button is let go, which may be before the strike shows here.)
            _sCharge = Math.Max(_sCharge, Mathf.InverseLerp(0.05f, 1f, s.swingStrength));
            var target = ToKey(Charged(StabNow(0), _sCharge));
            pose = _sT >= 1f ? target : Straight(_sFrom, target, Ease(_sT), true, ref _stabSide, true);
            return true;
        }

        if (_sPhase == StabPhase.Thrust)
        {
            // Fast out, slowing into the stretch, all the way even when the game's strike ended early on what it hit.
            _sT = Math.Min(1f, _sT + dt / StabDash.Seconds);
            pose = Straight(_sFrom, ToKey(StabNow(1)), StabOut(_sT), false);
            if (_sT < 1f) return true;
            _sPhase = StabPhase.Back;
            _sFrom = pose;
            _sT = 0f;
            _sHold = StabTimes.y;
            _sReport = true;
            return true;
        }

        _sT += dt;
        float back = (_sT - _sHold) / Math.Max(0.02f, StabTimes.z);
        // (1.5.8) Nothing else wanted: both arms straight down from there.
        if (back > 0f && !Attack.Queued && LetDown(DownAfterStab))
        {
            _sPhase = StabPhase.None;
            return false;
        }
        if (back >= 1f && !(stab && s.meleeAttack)) // (back already, but the game still draws its own strike back: she waits)
        {
            _sPhase = StabPhase.None;
            return false;
        }
        pose = back <= 0f ? _sFrom : Straight(_sFrom, rest, Ease(Math.Min(1f, back)), true);
        return true;
    }

    /// <summary>The stance drawn back a little further, as far as the stab is charged (0..1).</summary>
    private static StabShape Charged(StabShape p, float charge)
    {
        p.Hand.z -= ChargeHand * charge;
        p.Twist += ChargeTwist * charge;
        p.Lean -= ChargeLean * charge;
        return p;
    }

    /// <summary>How far the thrust is out, t (0..1) of its time: fast out, slowing into the stretch.</summary>
    private static float StabOut(float t) => 1f - MathF.Pow(1f - t, 2.2f);

    /// <summary>The phase starts from where the sabre is: the last pose shown, the low carry, or the game's own hold.</summary>
    private static void StabBegin(StabPhase phase, in Key rest)
    {
        if (_haveLast) _sFrom = _last;
        else if (!Carry.LastCarry(out _, out _) || !AsShown(out _sFrom)) _sFrom = rest;
        _sPhase = phase;
        _sT = 0f;
        _stabSide = default;
        _sView = FromEye;
    }

    /// <summary>
    /// One of the stab's poses as a key, from her body as the game has it: where her shoulders end up once Swing.Place has
    /// turned, moved and leaned her, both hands within her arms' reach, and the sabre in them; then the hips' part of all
    /// that taken back out, as the weapon slot goes with her hips there.
    /// </summary>
    private static Key ToKey(in StabShape p)
    {
        Vector3 up = _upV, right = _rightV, forward = Vector3.Cross(right, up);
        float down = Mathf.Atan2(-up.z, up.y) * Mathf.Rad2Deg; // how far she looks down (minus = up)
        // Crouched there's no room to sink further or to step out.
        float low = Mathf.Clamp01((_hipHeight - 0.45f) / 0.3f);
        float weight = Math.Max(0f, Plugin.BodyMotion.Value);
        float lunge = p.Lunge * weight * (0.4f + 0.6f * low), dip = p.Dip * weight * low, side = p.Side * weight * low;
        float lean = p.Lean - p.LeanBack * down;
        float twist = p.Twist - _chestYaw, hips = twist * HipShare, turn = twist - hips;
        var hipQ = Quaternion.AngleAxis(hips, up);
        var shift = forward * lunge + right * side - up * dip;

        // Her spine and shoulders as Place moves them: all of her about the hips, then bone by bone.
        Vector3 hipsV = _hipsV;
        Vector3 Moved(Vector3 v) => hipsV + hipQ * (v - hipsV) + shift;
        Vector3 spine = Moved(_spineV), chest = Moved(_chestV), upper = Moved(_upperV);
        Vector3 shR = Moved(_shoulderV), shL = Moved(_shoulderLV);
        var q = SpineBone(turn, 0.3f, 1f, lean, up, right);
        chest = spine + q * (chest - spine);
        upper = spine + q * (upper - spine);
        shR = spine + q * (shR - spine);
        shL = spine + q * (shL - spine);
        q = SpineBone(turn, 0.35f, 0.7f, lean, up, right);
        upper = chest + q * (upper - chest);
        shR = chest + q * (shR - chest);
        shL = chest + q * (shL - chest);
        q = SpineBone(turn, 0.35f, 0.35f, lean, up, right);
        shR = upper + q * (shR - upper);
        shL = upper + q * (shL - upper);

        // (From her eye in first person, which goes a little with her hips: Swing's CameraMotion.)
        var hand = p.Cross > 0f ? p.Hand + shift * Mathf.Clamp01(Plugin.CameraMotion.Value)
                                : (shR + shL) * 0.5f + Quaternion.AngleAxis(-down * (1f - p.WithView), right) * p.Hand;
        // Where the blade points, its edge down; and as the Melee Editor has it turned from there.
        StabAim(p, out var blade, out var edge);
        if (p.Aim.sqrMagnitude > 0f)
        {
            var turned = Quaternion.LookRotation(blade, -edge) * Quaternion.Euler(p.Aim);
            blade = turned * Vector3.forward;
            edge = turned * Vector3.down;
        }
        // Both hands within reach: her left one is a bit nearer than the right.
        float reachR = ArmReach > 0.2f ? ArmReach : 0.593f, reachL = ArmReachLeft > 0.2f ? ArmReachLeft : 0.598f;
        var leftOff = blade * -0.05f + new Vector3(-0.02f, 0f, 0f);
        var moved = p.LPlace + p.InHand; // (on the hilt, and with it)
        if (moved.sqrMagnitude > 0f) leftOff += Quaternion.LookRotation(edge, blade) * moved;
        for (int i = 0; i < 4; i++)
        {
            hand = InReach(hand, Vector3.zero, shR, reachR);
            hand = InReach(hand, leftOff, shL, reachL);
        }

        var rot = Quaternion.LookRotation(edge.normalized, blade) * Quaternion.Inverse(SwordFrame);

        var made = new Key
        {
            Twist = twist, Lean = lean, Lunge = lunge, Dip = dip, Side = side, Bladed = 1f, Straight = 1f,
            Elbows = new Vector3(p.ElbowR, p.ElbowL, 0f), TwoHands = 1f, HiltTilt = p.Tilt,
            Stride = low, FootL = p.FootL, FootR = p.FootR, FeetOut = new Vector3(p.OutR, p.OutL, 0f),
            LPlace = p.LPlace, LTurn = p.LTurn, CurlR = p.CurlR, CurlR2 = p.CurlR2, CurlL = p.CurlL, CurlL2 = p.CurlL2,
        };
        HoldHilt(p, out made.SGrip, out made.SGripTurn);
        Held(made, out var held, out var heldRot);
        var slot = hand + rot * Quaternion.Inverse(heldRot) * held;

        var back = Quaternion.Inverse(hipQ);
        made.Slot = Origin + _frame * (hipsV + back * (slot - shift - hipsV));
        made.Rot = _frame * (back * rot);
        return made;
    }

    /// <summary>
    /// Where a pose's blade points by itself, in her view: straight ahead in third person, at the view's middle some way
    /// ahead in first person (the hilt is a bit left of and above her hand bone); and its edge, down.
    /// </summary>
    private static void StabAim(in StabShape p, out Vector3 blade, out Vector3 edge)
    {
        blade = p.Cross > 0f ? (new Vector3(0.02f, -0.035f, p.Cross) - p.Hand).normalized : Vector3.forward;
        edge = Vector3.ProjectOnPlane(-_upV, blade);
        if (edge.sqrMagnitude < 1e-6f) edge = Vector3.ProjectOnPlane(Vector3.down, blade);
    }

    /// <summary>
    /// A spine bone's own part of the turn and the lean, as Swing.Place gives it: the lean's axis turned back by the turn
    /// still to come (<paramref name="left"/> of it), so altogether she leans straight ahead however she's turned.
    /// </summary>
    private static Quaternion SpineBone(float turn, float share, float left, float lean, Vector3 up, Vector3 right) =>
        Quaternion.AngleAxis(turn * share, up) * Quaternion.AngleAxis(lean * share, Quaternion.AngleAxis(-turn * left, up) * right);

    private static Vector3 InReach(Vector3 hand, Vector3 off, Vector3 shoulder, float reach)
    {
        var v = hand + off - shoulder;
        float d = v.magnitude, most = reach * 0.985f;
        return d > most ? hand - v * ((d - most) / d) : hand;
    }

    /// <summary>
    /// How the sabre sits in her right hand (a key's SGrip and SGripTurn: from the game's own grip on it) so that its hilt
    /// goes through the middle of her fist, the blade tipped toward her knuckles by the pose's Tilt; and her hand turned
    /// and the sabre moved from there as the Melee Editor has it.
    /// </summary>
    private static void HoldHilt(in StabShape p, out Vector3 place, out Vector3 turn)
    {
        place = turn = Vector3.zero;
        if (!Carry.Grip(out var gripPos, out var gripRot)) return;
        var sf = gripRot * SwordFrame;
        float a = p.Tilt * Mathf.Deg2Rad;
        // (In the hand bone's frame z runs along the hole of her fist to the thumb's side, y toward her knuckles.)
        var way = Quaternion.Inverse(sf) * new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
        turn = new Vector3(Mathf.Atan2(way.z, way.y) * Mathf.Rad2Deg, 0f, -Mathf.Asin(Mathf.Clamp(way.x, -1f, 1f)) * Mathf.Rad2Deg);
        if (p.HandTurn.sqrMagnitude > 0f)
        {
            var e = (Quaternion.Euler(turn) * Quaternion.Euler(p.HandTurn)).eulerAngles;
            turn = new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.z)); // (-180..180: poses are mixed)
        }
        var t = sf * Quaternion.Euler(turn) * Quaternion.Inverse(sf);
        var at = t * (gripPos + gripRot * new Vector3(HiltX, HiltRight, 0f)); // that point of the hilt in her hand now
        place = Quaternion.Inverse(t * sf) * (FistR - at) + p.InHand;
    }

    /// <summary>The weapon slot in her right hand's frame as a pose holds the sabre (as Swing.Place works it out).</summary>
    private static bool Held(in Key k, out Vector3 pos, out Quaternion rot)
    {
        if (!Carry.Grip(out pos, out rot)) return false;
        var sf = rot * SwordFrame;
        var inv = Quaternion.Inverse(sf);
        var turn = sf * Quaternion.Euler(k.SGripTurn) * inv;
        rot = turn * rot;
        pos = turn * (pos + sf * k.SGrip);
        return true;
    }

    /// <summary>
    /// Between two poses, her right hand going straight across (Blend swings it round her shoulder, for cuts), or in an arc
    /// round her body (<paramref name="arc"/>: StanceArc, less on a short way). Turning evenly: her hand
    /// (<paramref name="byHand"/>, the sabre shifting in it on the way), else the blade, so in the thrust it points ahead
    /// all the way.
    /// </summary>
    private static Key Straight(in Key a, in Key b, float t, bool byHand, bool arc = false)
    {
        WayRound side = default;
        return Straight(a, b, t, byHand, ref side, arc);
    }

    /// <summary>(1.5.8) The same, her hand always turning round the side it began on (Round).</summary>
    private static Key Straight(in Key a, in Key b, float t, bool byHand, ref WayRound side, bool arc = false)
    {
        var k = Mix(a, b, t, Vector3.Lerp(a.Slot, b.Slot, t), Quaternion.Slerp(a.Rot, b.Rot, t));
        if (!Held(a, out var aPos, out var aRot) || !Held(b, out var bPos, out var bRot) || !Held(k, out var pos, out var rot)) return k;
        Quaternion handA = a.Rot * Quaternion.Inverse(aRot), handB = b.Rot * Quaternion.Inverse(bRot);
        Vector3 from = a.Slot - handA * aPos, to = b.Slot - handB * bPos;
        var place = Vector3.Lerp(from, to, t);
        if (arc) place += _frame * (Vector3.Cross(_rightV, _upV) * StanceArc + _rightV * StanceAside) * Arc((to - from).magnitude, t);
        var hand = byHand ? Round(handA, handB, t, ref side) : k.Rot * Quaternion.Inverse(rot);
        k.Rot = hand * rot;
        k.Slot = place + hand * pos;
        return k;
    }

    /// <summary>How far out of the straight a hand's arc is (0..1), t of the way along; less on a short way.</summary>
    internal static float Arc(float way, float t) => Mathf.Clamp01((way - 0.2f) / 0.6f) * 4f * t * (1f - t);

    /// <summary>Part of a pose only one of two poses may have (its weight 0 without): that one's own, else mixed.</summary>
    private static Vector3 PartOf(Vector3 a, float weightA, Vector3 b, float weightB, float t) =>
        weightA <= 0f ? b : weightB <= 0f ? a : Vector3.Lerp(a, b, t);

    private static float PartOf(float a, float weightA, float b, float weightB, float t) =>
        weightA <= 0f ? b : weightB <= 0f ? a : Mathf.Lerp(a, b, t);

    /// <summary>
    /// Where her left hand goes on the Sabre's hilt, in the weapon slot's frame: under her right one, its fist round the
    /// hilt from the other side, tipped as far as the pose tips the right one; and moved and turned about its fist from
    /// there as the Melee Editor has it.
    /// </summary>
    internal static void LeftOnHilt(out Vector3 pos, out Quaternion rot)
    {
        float a = _curl.HiltTilt * Mathf.Deg2Rad;
        var tip = new Vector3(0f, Mathf.Sin(a), -Mathf.Cos(a)); // the blade's way in her left hand bone's frame, then its edge's
        var edge = Vector3.ProjectOnPlane(new Vector3(0.819f, 0.57f, 0f), tip).normalized;
        var inHand = Quaternion.Inverse(Quaternion.LookRotation(edge, tip));
        var sf = SwordFrame;
        if (_curl.LTurn.sqrMagnitude > 0f) inHand = Quaternion.Euler(_curl.LTurn) * inHand;
        rot = sf * inHand;
        pos = sf * (new Vector3(HiltX, HiltLeft, 0f) + _curl.LPlace - inHand * FistL);
    }

    /// <summary>How far this frame's pose swings her left elbow up and out (degrees).</summary>
    internal static float LeftElbow => _curl.Elbows.y;

    private static bool _sReport;
    private static int _sReports;

    /// <summary>Swing.Place, for the log: true for the frame a thrust was fully stretched (the first dozen).</summary>
    internal static bool ReportStab(out string how)
    {
        how = null;
        if (!_sReport) return false;
        _sReport = false;
        if (_sReports++ >= 12) return false;
        how = $"{(_firstPerson ? "first" : "third")} person, charged {_sCharge:P0}, hips {_hipHeight:F2} m above her feet, looking " +
              $"{(int)MathF.Round(Mathf.Atan2(-_upV.z, _upV.y) * Mathf.Rad2Deg)} deg down";
        return true;
    }

    /// <summary>Her eye in the world (the weapons' own, also in third person).</summary>
    internal static Vector3 EyeWorld(Transform pivot) => pivot.TransformPoint(_eye);

    // ------------------------------------------------------------------ in the Melee Editor

    /// <summary>How far a stab's left fist closes round the thin hilt at least (0..1), before the editor's own change.</summary>
    internal const float StabFist = 0.65f;

    private static int _sEditFrame = -10; // the last frame the editor showed the stab
    private static Quaternion _sEditView;  // her view in the world then (the weapons' pivot itself turns with her hips later on)

    /// <summary>
    /// Drive: the Melee Editor shows the stab (this pose of it). It's put on her as in the game, always in the full
    /// stride, and once the editor is closed she eases back out of it as after a stab.
    /// </summary>
    private static void StabEdited(in Key shown, Quaternion view)
    {
        _sEditView = view;
        _sEditFrame = _sFrame = Time.frameCount;
        _sPhase = StabPhase.Stance;
        _sStrike = false;
        _last = shown;
        _haveLast = true;
    }

    private static int StabAt(int k) => Math.Clamp(k, 0, StabPoses.Length - 1);

    /// <summary>
    /// The editor's Play, slowed to 40 % as the parry swing's: into the stance, a moment there (drawing back, as it
    /// charges), the thrust, its end held, and back.
    /// </summary>
    private static bool StabReplay(in Key rest, float t, out Key pose)
    {
        const float slow = 0.4f, charge = 0.3f;
        t *= slow;
        float into = Math.Max(0.02f, StabTimes.x), back = Math.Max(0.02f, StabTimes.z);
        if (t < into)
        {
            pose = Straight(rest, ToKey(StabNow(0)), Ease(t / into), true, true);
            return true;
        }
        t -= into;
        var drawn = ToKey(Charged(StabNow(0), Math.Min(1f, t / charge)));
        if (t < charge)
        {
            pose = drawn;
            return true;
        }
        t -= charge;
        var thrust = ToKey(StabNow(1));
        if (t < StabDash.Seconds)
        {
            pose = Straight(drawn, thrust, StabOut(t / StabDash.Seconds), false);
            return true;
        }
        t -= StabDash.Seconds + StabTimes.y;
        pose = t < 0f ? thrust : Straight(thrust, rest, Ease(Math.Min(1f, t / back)), true);
        if (t >= 0f) _editDown = DownAfterStab / slow;
        return t < DownAfterStab + 0.12f;
    }

    /// <summary>Her view in the world while the editor shows the stab; null when it doesn't.</summary>
    private static Quaternion? StabEditView => Time.frameCount - _sEditFrame <= 2 ? _sEditView : null;

    /// <summary>The frame a pose's hand numbers are counted in, in the world: her view's, in third person as far as they go with it.</summary>
    private static Quaternion? StabHandFrame(int k)
    {
        if (StabEditView is not { } view) return null;
        if (FromEye) return view;
        float down = Mathf.Atan2(-_upV.z, _upV.y) * Mathf.Rad2Deg;
        return view * Quaternion.AngleAxis(-down * (1f - StabPoses[StabAt(k)].WithView), _rightV);
    }

    /// <summary>The frame a pose's blade turn is counted in, in the world: z where the blade points by itself, y its back.</summary>
    internal static Quaternion? StabAimFrame(int k)
    {
        if (StabEditView is not { } view) return null;
        StabAim(StabNow(StabAt(k)), out var blade, out var edge);
        return view * Quaternion.LookRotation(blade, -edge);
    }

    /// <summary>The frame of her feet's numbers in the world: level, the way she looks.</summary>
    internal static Quaternion? StabGroundFrame()
    {
        if (StabEditView is not { } view) return null;
        var forward = view * Vector3.Cross(_rightV, _upV);
        forward.y = 0f;
        return forward.sqrMagnitude < 1e-6f ? null : Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    /// <summary>A line of the stab's pose k (its fingers as the change from the usual, CurlBaseOf); the mod's own with defaults.</summary>
    internal static Vector3 StabValue(int k, KatanaMoves.Kind line, bool defaults = false)
    {
        if (line == KatanaMoves.Kind.StabTimes) return defaults ? StabTimesDefault : StabTimes;
        ref var p = ref (defaults ? StabDefaults : StabPoses)[StabAt(k)];
        return line switch
        {
            KatanaMoves.Kind.StabHand => p.Hand,
            KatanaMoves.Kind.StabAim => p.Aim,
            KatanaMoves.Kind.Body => new Vector3(p.Twist, p.Lean, 0f),
            KatanaMoves.Kind.Weight => new Vector3(p.Lunge, p.Dip, p.Side),
            KatanaMoves.Kind.StabFootL => new Vector3(p.FootL.x, p.FootL.z, 0f),
            KatanaMoves.Kind.StabFootR => new Vector3(p.FootR.x, p.FootR.z, 0f),
            KatanaMoves.Kind.StabFeetOut => new Vector3(p.OutR, p.OutL, 0f),
            KatanaMoves.Kind.PoseElbows => new Vector3(p.ElbowR, p.ElbowL, 0f),
            KatanaMoves.Kind.StabTilt => new Vector3(p.Tilt, 0f, 0f),
            KatanaMoves.Kind.CarryPlace => p.InHand,
            KatanaMoves.Kind.CarryGripTurn => p.HandTurn,
            KatanaMoves.Kind.PoseLPlace => p.LPlace,
            KatanaMoves.Kind.PoseLTurn => p.LTurn,
            KatanaMoves.Kind.PoseR => p.CurlR,
            KatanaMoves.Kind.PoseR2 => p.CurlR2,
            KatanaMoves.Kind.PoseL => p.CurlL,
            KatanaMoves.Kind.PoseL2 => p.CurlL2,
            _ => Vector3.zero,
        };
    }

    internal static void SetStabValue(int k, KatanaMoves.Kind line, Vector3 v)
    {
        ref var p = ref StabPoses[StabAt(k)];
        switch (line)
        {
            case KatanaMoves.Kind.StabTimes: StabTimes = v; break;
            case KatanaMoves.Kind.StabHand: p.Hand = v; break;
            case KatanaMoves.Kind.StabAim: p.Aim = v; break;
            case KatanaMoves.Kind.Body: p.Twist = v.x; p.Lean = v.y; break;
            case KatanaMoves.Kind.Weight: p.Lunge = v.x; p.Dip = v.y; p.Side = v.z; break;
            case KatanaMoves.Kind.StabFootL: p.FootL = new Vector3(v.x, 0f, v.y); break;
            case KatanaMoves.Kind.StabFootR: p.FootR = new Vector3(v.x, 0f, v.y); break;
            case KatanaMoves.Kind.StabFeetOut: p.OutR = v.x; p.OutL = v.y; break;
            case KatanaMoves.Kind.PoseElbows: p.ElbowR = v.x; p.ElbowL = v.y; break;
            case KatanaMoves.Kind.StabTilt: p.Tilt = v.x; break;
            case KatanaMoves.Kind.CarryPlace: p.InHand = v; break;
            case KatanaMoves.Kind.CarryGripTurn: p.HandTurn = v; break;
            case KatanaMoves.Kind.PoseLPlace: p.LPlace = v; break;
            case KatanaMoves.Kind.PoseLTurn: p.LTurn = v; break;
            case KatanaMoves.Kind.PoseR: p.CurlR = v; break;
            case KatanaMoves.Kind.PoseR2: p.CurlR2 = v; break;
            case KatanaMoves.Kind.PoseL: p.CurlL = v; break;
            case KatanaMoves.Kind.PoseL2: p.CurlL2 = v; break;
        }
    }
}
