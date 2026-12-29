using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Two-hit sabre combo, repeating: a flat slash left to right, then a flat slash right to left. Each hit is a
/// whole-body motion: a wind-up, then the cut, with the arm swinging
/// from the shoulder, the hips and chest turning into it, and her weight going back, then forward and down.
///
/// The game's melee swing is procedural. CameraPivot.Update places the weapon slot at
///   position = base - Lerp(Lerp(defaultPosition, swingStartPosition, swingStrength), swingEndPosition, swingTimer)
///   rotation = Euler(Lerp(Lerp(defaultEuler, swingStartEuler, swingStrength), swingEndEuler, swingTimer))
/// with the position smoothed (it lags ~0.1 s behind, which on a 0.13 s strike leaves only the wrist moving).
/// PlayerShootScript starts a swing (isSwinging, meleeAttack, damageMultiplier), swingTimer runs 0 -> 1 in
/// FixedUpdate, then back to 0 while the sword recovers (meleeAttack clears at the end).
///
/// Here each moment of each hit has its own pose: written into the game's pose fields before CameraPivot.Update
/// (so all of its lerps land on it) and put straight onto the slot after it (no lag). Swing.cs turns her chest
/// and fits her arm to the sabre. The game still runs the strike's timing, hit detection and damage. With
/// clicked attacks (Attack.cs) a click first winds up (WindUpTime), then the game is told to strike.
///
/// Every hit has four keys: wind-up, start of the cut, middle, follow-through. A key says how far her chest is
/// turned (degrees, + = to the right) and leaning (+ = forward), where her sword hand is from her right shoulder
/// (metres, in the turned chest's frame: x right, y up, z forward), which way the blade points (in her view:
/// x right, y up, z forward), and where her weight is (hips forward, down, to the right; her feet stay put).
/// The blade's edge leads the way it is sweeping. The Katana's, in third person and while the Katana editor is open, are
/// counted in her body instead: level, turned as her body is (UseFrame, 1.18.2).
/// </summary>
internal static partial class Combo
{
    /// <summary>The game's own pose values of a melee weapon.</summary>
    public struct Poses
    {
        public Vector3 Pos, Euler, StartPos, StartEuler, EndPos, EndEuler;
    }

    private struct Key
    {
        public Vector3 Slot;      // weapon slot position in its parent's frame
        public Quaternion Rot;    // weapon slot rotation in its parent's frame
        public float Twist, Lean; // body turn and chest lean, degrees
        public float Lunge, Dip, Side; // her weight: forward, down, to the right (metres)
        public float Bladed;           // how much of the stance's turn is in Twist (0 at rest, 1 in a hit)
        // (1.43.2) The turn the first-person view follows (Swing, CameraMotion): the hit's own (its key's turn, without
        // the stance); 0 in the Katana's guard, so the view and the crosshair stay put while she blocks.
        public float ViewTurn;
        // The Katana editor's fingers for this pose (1.13.0): added to the hands' usual curls (Fingers.cs).
        // Right index/middle/ring, right little/thumb (z unused), the same for the left.
        public Vector3 CurlR, CurlR2, CurlL, CurlL2;
        // Its hands (1.14.0): the right hand's turn on the hilt, the left hand's place and turn (on the hilt, or
        // free in a one-handed move), on top of the usual (KatanaHands, Swing).
        public Vector3 RTurn, LPlace, LTurn;
        // Its arms (1.16.0): the elbows' swing and the forearms' roll, degrees (x right arm, y left arm).
        public Vector3 Elbows, Rolls;
        // The sheath in this pose (1.17.0): moved and turned from where it rests (Sheath).
        public Vector3 SheathPlace, SheathTurn;
        // In the sheath (1.22.0, the Katana editor's switch): 1 = the sword goes into the sheath in this pose (Glued).
        public float Glue;
        // The Sabre's slashes and parry swing (1.38.0): the sabre in her hand, moved and turned from the game's grip
        // (its own frame: X across the flat, Y toward the tip, Z toward the edge); its elbow is Elbows.x.
        public Vector3 SGrip, SGripTurn;
        // (1.5.8) The Sabre's stab (ComboStab): her feet (metres from her hips: x to her right, z forward) as far as Stride
        // says, turned out by FeetOut degrees (x the right one, y the left one); her left hand on the hilt too as far as
        // TwoHands says, the blade tipped toward her knuckles by HiltTilt degrees; and the lean straight ahead (Straight),
        // however far she is turned.
        public Vector3 FootL, FootR, FeetOut;
        public float Stride, TwoHands, HiltTilt, Straight;
        // (1.5.8) The Sword of Stalingrad on its way into its guard: how far her left hand is up the blade (0..1).
        public float UpBlade;
    }

    private struct Hit
    {
        public Key Wind, Start, Mid, End;
    }

    private readonly struct BodyKey
    {
        public readonly float Twist, Lean, Lunge, Dip, Side;
        public readonly Vector3 Hand, Blade;
        public BodyKey(float twist, float lean, float hx, float hy, float hz, float bx, float by, float bz,
                       float lunge, float dip, float side)
        {
            Twist = twist;
            Lean = lean;
            Hand = new Vector3(hx, hy, hz);
            Blade = new Vector3(bx, by, bz).normalized;
            Lunge = lunge;
            Dip = dip;
            Side = side;
        }
    }

    private static readonly string[] SabreNames = { "slash left to right", "slash right to left" };
    private static readonly string[] TwoHandedNames =
        { "two-handed slash right to left", "two-handed slash left to right", "jump attack: overhead cut down" };

    /// <summary>The jump attack's hit (two-handed swords, attacking in the air): not part of the combo's cycle.</summary>
    private const int PlungeStep = 2;

    /// <summary>The current (or last) hit is the jump attack.</summary>
    public static bool JumpAttackHit => _step == PlungeStep;
    private const float PlungeWindUp = 0.15f; // seconds, whatever the weapon's speed: she's in the air
    private const float PlungeCut = 0.2f;     // seconds: the cut comes down hard the moment she lands
    private static bool _slammed;             // the jump attack's slam effect has played

    /// <summary>
    /// The hit after this one: the combo goes on; after the jump attack it starts over. The Katana has a cycle of its
    /// own, four cuts: the rising cut (DrawStep), then 0, 1 and its last cut (KatanaLastStep), then the rising cut
    /// again (the user's wish, 2026-12-06: until 1.5.1 it came only once, out of the sheath).
    /// </summary>
    private static int NextStep(int step)
    {
        if (Block.KatanaInHand) return step == DrawStep ? 0 : step == 0 ? 1 : step == 1 ? KatanaLastStep : DrawStep;
        return step >= HitCount ? 0 : (step + 1) % HitCount;
    }

    /// <summary>The hit a combo starts with: the Katana's is its rising cut (attack 1), the others' their first.</summary>
    private static int FirstStep => Block.KatanaInHand ? DrawStep : 0;
    private static readonly string[] KnifeNames = { "knife slash right to left", "knife slash left to right", "-", "knife stab" };
    private static readonly string[] HookNames = { "hook: diagonal slash, top left to bottom right", "hook: diagonal slash, top right to bottom left" };
    private static readonly string[] KatanaNames =
    {
        "katana attack 2: diagonal cut, top right to bottom left", "katana attack 3: flat cut, left to right", "-", "-",
        "katana attack 1: rising diagonal cut, bottom left to top right", "katana attack 4: flat cut, right to left",
    };
    private static string[] HitNames => Block.TwoHandedDrawn ? TwoHandedNames : Block.KatanaInHand ? KatanaNames : Block.KnifeDrawn ? KnifeNames : Block.HookDrawn ? HookNames : SabreNames;
    private static int HitCount => 2;
    private static BodyKey[] CurrentHits => Block.TwoHandedDrawn ? TwoHandedHits : Block.KatanaInHand ? KatanaHits : Block.KnifeDrawn ? KnifeHits : Block.HookDrawn ? HookHits : Hits;

    /// <summary>A knife's right-click heavy stab (not part of the combo's cycle).</summary>
    private const int HeavyStep = 3;
    private const float HeavyWindUp = 0.18f; // seconds at normal speed: the knife drawn back for the stab

    /// <summary>The attack under way is the game's own stab (right click), not one of the combo's cuts.</summary>
    public static bool GameStab => _stab || Attack.Stabbing;

    /// <summary>The current (or last) hit is a knife's heavy stab.</summary>
    public static bool KnifeHeavyHit => _step == HeavyStep;

    /// <summary>0..1: how far the knife is turned round in her hand into the reverse grip (Swing.cs shows it).</summary>
    public static float ReverseGrip { get; private set; }

    /// <summary>
    /// The reverse grip as a turn of the knife in its slot's own frame: half a turn about the axis across its flat,
    /// through the point of its axis nearest her hand, so the handle stays in her fist and the blade comes out by
    /// her little finger.
    /// </summary>
    /// <summary>The blade's direction in the slot's own frame (from the measured grip).</summary>
    public static Vector3 BladeLocal => _bladeLocal;

    public static bool ReverseTurn(out Vector3 axis, out Vector3 pivot)
    {
        axis = Vector3.Cross(_bladeLocal, _edgeLocal);
        pivot = _bladeLocal * Vector3.Dot(_gripLocal, _bladeLocal);
        if (axis.sqrMagnitude < 1e-6f) return false;
        axis.Normalize();
        return true;
    }

    // The knife at rest: low in front of her right side, fist forward, the reverse-gripped blade pointing in toward
    // her middle and a little down (in an ordinary grip that hand would point it right and a little up).
    private static readonly BodyKey[] KnifeIdle =
    {
        new(0f, 0f, 0.04f, -0.20f, 0.40f, 0.85f, 0.3f, -0.1f, 0f, 0f, 0f),
        new(0f, 0f, 0.04f, -0.20f, 0.40f, 0.85f, 0.3f, -0.1f, 0f, 0f, 0f),
        new(0f, 0f, 0.04f, -0.20f, 0.40f, 0.85f, 0.3f, -0.1f, 0f, 0f, 0f),
        new(0f, 0f, 0.04f, -0.20f, 0.40f, 0.85f, 0.3f, -0.1f, 0f, 0f, 0f),
    };

    // The Bayonet knife (Plugin.KnifeWeapons), after a first-person knife reference: held forward and up, quick and
    // close to her; a horizontal slash right to left, then a rising slash from low in the middle; right click: the
    // knife turns round into a reverse grip, she raises it and drives it down and forward. Small body turns.
    // The knife is held in a reverse grip throughout (the user's reference picture): the blade directions in the
    // table are the ones her hand would give in an ordinary grip, the knife is turned round in her fist on top of
    // that (ReverseGrip, Swing.cs). At rest it's held low in front of her right side, blade pointing in toward her
    // middle (KnifeIdle).
    private static readonly BodyKey[] KnifeHits =
    {
        // 1: flat slash, right to left. A short draw back to her right (blade pointing forward and out), then the
        //    knife sweeps across in front of her chest to her left, her body turning with it. Close to her: a knife.
        new(30f, 0f, 0.22f, 0.04f, 0.28f, 0.6f, 0.15f, 0.75f, -0.02f, 0.01f, 0.03f),
        new(22f, 0f, 0.18f, 0f, 0.38f, 0.75f, 0f, 0.65f, 0.02f, 0.02f, 0.02f),
        new(0f, 3f, -0.02f, -0.02f, 0.48f, 0f, -0.03f, 1f, 0.07f, 0.04f, 0f),
        new(-30f, 2f, -0.26f, -0.04f, 0.36f, -0.8f, -0.05f, 0.55f, 0.06f, 0.03f, -0.03f),
        // 2: flat slash, left to right: back from her left side across to her right.
        new(-30f, 0f, -0.26f, 0.02f, 0.28f, -0.6f, 0.15f, 0.75f, -0.02f, 0.01f, -0.03f),
        new(-22f, 0f, -0.22f, 0f, 0.38f, -0.75f, 0f, 0.65f, 0.02f, 0.02f, -0.02f),
        new(0f, 3f, -0.02f, -0.02f, 0.48f, 0f, -0.03f, 1f, 0.07f, 0.04f, 0f),
        new(30f, 2f, 0.24f, -0.04f, 0.36f, 0.8f, -0.05f, 0.55f, 0.06f, 0.03f, 0.03f),
        // (3: not used by a knife)
        new(30f, 0f, 0.22f, 0.04f, 0.28f, 0.6f, 0.15f, 0.75f, 0f, 0f, 0f),
        new(22f, 0f, 0.18f, 0f, 0.38f, 0.75f, 0f, 0.65f, 0f, 0f, 0f),
        new(0f, 3f, -0.02f, -0.02f, 0.48f, 0f, -0.03f, 1f, 0f, 0f, 0f),
        new(-30f, 2f, -0.26f, -0.04f, 0.36f, -0.8f, -0.05f, 0.55f, 0f, 0f, 0f),
        // 4 (right click): the stab. The knife pulled back by her right hip, point forward, her weight back; then
        //    thrust straight out ahead at chest height, the arm all the way out, leaning and stepping into it.
        new(15f, -2f, 0.06f, -0.14f, 0.10f, 0.05f, 0.05f, 1f, -0.04f, 0f, 0.02f),
        new(12f, 0f, 0.05f, -0.12f, 0.20f, 0.04f, 0.03f, 1f, 0f, 0.01f, 0.02f),
        new(2f, 8f, 0f, -0.07f, 0.52f, 0f, 0f, 1f, 0.12f, 0.05f, 0f),
        new(-4f, 10f, -0.02f, -0.06f, 0.58f, -0.02f, -0.02f, 1f, 0.15f, 0.06f, 0f),
    };

    // Wind-up, start, middle, end of each hit:
    //   (turn, lean, hand from the right shoulder xyz, blade direction xyz, lunge, dip, weight to the right)
    private static readonly BodyKey[] Hits =
    {
        // 1: flat slash, left to right. Wind up across to the left (turned left, weight back and on the left foot,
        //    hand by the left side, blade pointing back over the left), then unwind: lunge and dip into it, the arm
        //    sweeping out in front, following through to the right with the weight going over.
        //    (1.39.0: both slashes as the user set them with the Sabre editor, 2026-12-08.)
        new(-40f, 0f, -0.4292f, 0.1725f, 0.2741f, -0.3196f, 0.018f, -0.9474f, -0.04f, 0.02f, -0.05f),
        new(-30f, 0f, -0.3069f, 0.0746f, 0.5827f, -0.9853f, 0.1629f, -0.0524f, 0.02f, 0.04f, -0.03f),
        new(0f, 4f, -0.0541f, -0.0108f, 0.6175f, 0f, -0.03f, 0.9996f, 0.12f, 0.07f, 0f),
        new(66.5f, 4.5f, 0.4568f, 0.0308f, 0.4812f, 0.9669f, 0.1616f, 0.1977f, 0.10f, 0.05f, 0.05f),
        // 2: flat slash, right to left. Wind up back to the right (blade back over the right shoulder, weight
        //    back and right), lunge and sweep across to the left, following through by her left side.
        new(88.5f, 6f, 0.3027f, -0.0614f, 0.4742f, 0.7472f, 0.1494f, -0.6476f, -0.04f, 0.02f, 0.05f),
        new(-9.25f, -4.25f, 0.3216f, 0.034f, 0.6056f, 0.9889f, 0f, 0.1483f, 0.02f, 0.04f, 0.03f),
        new(-13f, -0.5f, -0.0906f, -0.0265f, 0.6803f, 0.4387f, 0.0517f, 0.8971f, 0.12f, 0.07f, 0f),
        new(1.75f, 2f, -0.6102f, -0.0213f, 0.0037f, -0.8518f, 0.2797f, 0.4429f, 0.10f, 0.05f, -0.05f),
    };
    private static readonly BodyKey[] SabreDefaults = (BodyKey[])Hits.Clone(); // (the Sabre editor's Reset, 1.26.0)

    // A hook ([General] HookWeapons, the user's wish 2026-11-29): diagonal slashes only, the combo repeating 1, 2.
    // Wind-up, start, middle, end, as for the sabre: (turn, lean, hand from the right shoulder xyz, blade direction
    // xyz, lunge, dip, weight to the right). The hook's point leads the sweep (the blade's edge side).
    private static readonly BodyKey[] HookHits =
    {
        // 1: diagonal, top left to bottom right. Wind up with the hook raised high by her left side (chest turned
        //    left, leaning back a little, blade up and back over her left shoulder, weight back on the left foot),
        //    then cut down through the middle in front of her chest and follow through low past her right hip,
        //    leaning and stepping into it.
        // (1.41.1: both cuts as the user set them in the Hook editor, 2026-12-09)
        new(-35f, -4f, -0.22f, 0.28f, 0.3f, -0.4511f, 0.7018f, -0.5514f, -0.04f, 0f, -0.05f),
        new(-26f, -2f, -0.201f, 0.2121f, 0.5993f, -0.5486f, 0.798f, 0.2494f, 0.02f, 0.02f, -0.03f),
        new(0f, 5f, 0.0457f, -0.0058f, 0.639f, -0.2603f, 0.6656f, 0.6995f, 0.12f, 0.07f, 0f),
        new(57f, 11.5f, 0.2635f, -0.3848f, 0.2864f, 0.4511f, -0.549f, 0.7037f, 0.1f, 0.09f, 0.05f),
        // 2: diagonal, top right to bottom left. Wind up with the hook raised above her right shoulder (chest
        //    turned right, blade up and back over the shoulder), then cut down across her body, following through
        //    low past her left hip.
        new(90f, 1.25f, 0.3857f, 0.3091f, 0.2355f, 0.4511f, 0.7018f, -0.5514f, -0.04f, 0f, 0.05f),
        new(7.25f, -10.5f, 0.0916f, 0.2492f, 0.5252f, 0.698f, 0.6851f, 0.2086f, 0.02f, 0.02f, 0.03f),
        new(-19f, 35.25f, 0.2713f, -0.1263f, 0.6726f, 0.6126f, 0.5547f, 0.5631f, 0.12f, 0.07f, 0f),
        new(-26.25f, 30.5f, -0.2243f, -0.3449f, 0.3842f, -0.5971f, -0.283f, 0.7506f, 0.1f, 0.09f, -0.05f),
    };
    private static readonly BodyKey[] HookDefaults = (BodyKey[])HookHits.Clone(); // (the Hook editor's Reset, 1.29.0)

    // A big two-handed sword ([General] TwoHandedWeapons): both hands on the hilt, so the hands stay in front of
    // her, between her shoulders (in reach of the left arm too), and her body turn does most of the sweep. Square
    // to the front (no fencer's stance), weight going right into each cut.
    private static readonly BodyKey[] TwoHandedHits =
    {
        // 1: right to left. Wind up over the right shoulder (turned right, blade back over it), then unwind: the
        //    hands come through in front of her chest and the blade sweeps flat across to her left.
        // (1.40.4: slashes 1 and 2 as the user set them in the Stalingrad editor, 2026-12-09)
        new(80f, 1.25f, 0.0903f, 0.0928f, 0.4267f, 0.7717f, 0.1551f, -0.6168f, -0.05f, 0.02f, 0.06f),
        new(38f, 0f, 0.0658f, -0.0557f, 0.5355f, 0.9453f, 0.0396f, -0.3238f, 0.02f, 0.05f, 0.04f),
        new(0f, 6f, -0.157f, 0.0653f, 0.8463f, 0.2824f, 0.1779f, 0.9427f, 0.14f, 0.09f, 0f),
        new(-69.5f, 1.5f, -0.4346f, -0.0086f, 0.6441f, -0.8975f, 0.0859f, 0.4325f, 0.12f, 0.07f, -0.06f),
        // 2: left to right. Wind up by the left side (blade back over the left), sweep across to the right.
        new(-56.25f, 0f, -0.7762f, 0.0298f, 1f, -0.8246f, -0.0621f, -0.5623f, -0.05f, 0.02f, -0.06f),
        new(-38f, 0f, -0.1901f, 0.0733f, 0.6957f, -0.2212f, 0.1198f, 0.9678f, 0.02f, 0.05f, -0.04f),
        new(0f, 6f, -0.1158f, 0.0696f, 1f, 0.3717f, 0.1008f, 0.9229f, 0.14f, 0.09f, 0f),
        new(57f, 2f, 0.1059f, 0.0319f, 0.4827f, 0.9991f, 0.0313f, -0.0289f, 0.12f, 0.07f, 0.06f),
        // 3: the jump attack, an overhead cut straight down. Both hands raised above her head, blade back over it and
        //    her chest leaning back; the blade comes over upright, through level in front of her, and on down to
        //    the ground ahead, her chest bending forward into it and her weight dropping.
        // (1.40.5: as the user set it in the Stalingrad editor, 2026-12-09)
        new(0f, -8f, -0.2315f, 0.5418f, 0.2961f, 0.0807f, 0.5083f, -0.8574f, -0.03f, 0f, 0f),
        new(0f, -4f, -0.1763f, 0.3315f, 0.5386f, 0.2588f, 0.9105f, 0.3225f, 0f, 0f, 0f),
        new(0f, 15f, -0.1326f, 0.1066f, 0.6206f, 0.2227f, 0.4815f, 0.8477f, 0.08f, 0.06f, 0f),
        new(-0.5f, 60f, -0.126f, -0.4074f, 0.5767f, 0.117f, -0.2368f, 0.9645f, 0.12f, 0.14f, 0f),
    };
    private static readonly BodyKey[] TwoHandedDefaults = (BodyKey[])TwoHandedHits.Clone(); // (the Stalingrad editor's Reset, 1.29.0)

    // The Katana (1.4.0, Items.Katana), four attacks (the user's wish, 2026-12-06, 1.5.0):
    //   1. out of the sheath (DrawStep, Iai), her right hand alone on the hilt: a rising diagonal cut from the sheath
    //      at her bottom left up to her top right;
    //   2. both hands, a diagonal cut from her top right down to her bottom left;
    //   3. a flat cut, left to right;  4. a flat cut, right to left (the two-handed sword's slashes).
    // Held on, she keeps cutting 1, 2, 3, 4, 1, ... (NextStep; 1.5.3, before only 2, 3, 4 came round again). With the
    // sword already out, attack 1 is the same rising cut, her right hand alone, wound up low at her left hip (RiseWind);
    // only the one out of the sheath is the draw cut (DrawCutHit, its own damage). For 2 to 4 both hands are on the
    // hilt, so the hands stay in reach of the left arm (its shoulder 0.41 m left of the right one, the arm 0.61 m long)
    // and her body turn does the rest.
    // Hits 3 and 4 of the table aren't used (their numbers are the jump attack's and the knife stab's).
    private static readonly BodyKey[] KatanaHits =
    {
        // Attack 2: diagonal, top right to bottom left. Wind up with both hands by the right side of her head (chest
        //    turned right, leaning back a little, the blade up and back over her right shoulder), then cut down
        //    through the middle in front of her and on past her left hip, leaning and stepping into it.
        //    (1.24.2: hands and blades as the user set them with the editor, 2026-12-08; were hands -0.12, 0.34, 0.16 /
        //    -0.10, 0.26, 0.28 / -0.20, 0.02, 0.44 / -0.34, -0.26, 0.34, blades 0.50, 0.80, 0.30 / -0.15, -0.15, 1 /
        //    -0.55, -0.75, -0.35 after the wind-up's.)
        new(50f, -4f, -0.0729f, 0.2735f, 0.4505f, 0.4534f, 0.6549f, -0.6046f, -0.04f, 0f, 0.05f),
        new(38f, -2f, -0.1646f, 0.1216f, 0.55f, 0.7526f, 0.6521f, 0.0913f, 0.02f, 0.02f, 0.03f),
        new(0f, 8f, -0.0783f, -0.0963f, 0.6515f, 0.4139f, 0.0774f, 0.907f, 0.13f, 0.08f, 0f),
        new(-45f, 12f, -0.4503f, -0.3028f, 0.3921f, -0.0523f, -0.0919f, 0.9944f, 0.12f, 0.10f, -0.05f),
        // Attack 3: flat, left to right. (1.24.3: as the user set it with the editor, 2026-12-08; until then the Sword of
        // Stalingrad's own, TwoHandedHits[4..7], which it keeps.)
        new(-50f, 0f, -0.4237f, -0.1089f, 0.6209f, -0.9321f, -0.055f, -0.358f, -0.05f, 0.02f, -0.06f),
        new(-38f, 0f, -0.3839f, 0.0173f, 0.6985f, -0.5184f, 0.0586f, 0.8531f, 0.02f, 0.05f, -0.04f),
        new(0f, 6f, -0.2641f, -0.0303f, 0.5828f, 0f, -0.03f, 0.9996f, 0.14f, 0.09f, 0f),
        new(66.5f, 14.25f, -0.0435f, -0.0743f, 0.4575f, 0.9914f, -0.0254f, -0.128f, 0.12f, 0.07f, 0.06f),
        // (not used)
        TwoHandedHits[0], TwoHandedHits[1], TwoHandedHits[2], TwoHandedHits[3],
        TwoHandedHits[0], TwoHandedHits[1], TwoHandedHits[2], TwoHandedHits[3],
        // Attack 1: the draw cut. Wind-up: her hand on the hilt at the sheath, chest turned left (the sword's own place
        //    in the sheath is used: SheathKey). Out of the sheath the blade comes out low to her left, pointing down
        //    and out, then rises diagonally across in front of her and on up past her right shoulder, her weight
        //    going forward into it and her chest opening up to the right. It ends (and is held) with the blade
    //    standing up, tip back over her right shoulder (1.6.4, the user's video: until then it pointed out to her
    //    right, 0.42, 0.88, -0.12). 1.7.1: the end as the user set it with the attack editor (2026-12-07): her hand
    //    up in front of her right side, the blade pointing ahead and a little up, her chest turned well to the right.
        new(-4.75f, 1.25f, -0.30f, -0.28f, 0.28f, -0.1f, -0.2f, -0.97f, -0.02f, 0.03f, -0.03f), // (1.19.0 body: the user's, was -30, 0)
        // (1.22.2: start and middle as the user set them, 2026-12-08; were -24, 2, -0.22, -0.32, 0.42, -0.60, -0.66, 0.45
        // and hand -0.06, -0.06, 0.55, blade 0.05, 0.22, 1.)
        new(-68.5f, -4.5f, 0.7374f, 0.023f, 0.3068f, -0.8675f, -0.4969f, -0.0224f, 0.04f, 0.06f, -0.02f),
        new(-2f, 4f, 0.0322f, 0.1096f, 0.7008f, 0.294f, 0.3077f, 0.9049f, 0.14f, 0.07f, 0f),
        // (1.24.7: its hand and blade set again by the user, 2026-12-08; were 0.2804, 0.19, 0.4364 and -0.0086, 0.3076, 0.9515.)
        new(41.75f, -2.25f, 0.3138f, 0.2003f, 0.4593f, 0.8532f, 0.3999f, 0.3348f, 0.10f, 0.0916f, 0.0462f),
        // Attack 4: flat, right to left. (1.24.4: as the user set it with the editor, 2026-12-08; until then the Sword of
        // Stalingrad's own, TwoHandedHits[0..3], which it keeps.)
        new(50f, 0f, 0.0967f, -0.0524f, 0.49f, 0.7999f, -0.0365f, -0.599f, -0.05f, 0.02f, 0.06f),
        new(38f, 0f, -0.0224f, 0.0142f, 0.5897f, 0.9597f, 0.0073f, 0.2809f, 0.02f, 0.05f, 0.04f),
        new(0f, 6f, -0.391f, -0.1247f, 0.9999f, 0f, -0.03f, 0.9996f, 0.14f, 0.09f, 0f),
        new(-50f, 3f, -0.5557f, -0.02f, 0.8971f, -0.762f, 0.2541f, 0.5957f, 0.12f, 0.07f, -0.06f),
    };

    /// <summary>The Katana's fourth attack (flat, right to left): after it the cycle goes back to attack 1 (DrawStep).</summary>
    private const int KatanaLastStep = 5;

    // Attack 1 with the sword already out: wound up low at her left hip, her right hand alone on the hilt and the blade
    // trailing down and back to her left (clear of the sheath), then the draw cut's own rising cut.
    // (Not readonly: the Katana attack editor changes it, and the keys of the cuts in KatanaHits.)
    // 1.22.2: hand and blade as the user set them (2026-12-08), was hand -0.30, -0.32, 0.30, blade -0.55, -0.60, -0.58.
    private static BodyKey RiseWind = new(-35f, 2f, 0.0101f, -0.0335f, 0.4102f, -0.6537f, -0.338f, -0.6771f, -0.03f, 0.04f, -0.03f);

    // The Katana's keys as the mod has them: the attack editor's "reset" (ComboEdit.cs). (Here, after KatanaHits and
    // RiseWind, so they're set first.)
    private static readonly BodyKey[] KatanaDefaults = (BodyKey[])KatanaHits.Clone();
    private static readonly BodyKey RiseWindDefault = RiseWind;

    private static Key RiseWindKey() => ToKey(RiseWind, KatanaHits[DrawStep * 4 + 1].Blade - RiseWind.Blade, 0, 0);

    // Attack 1 ends held (the user's wish, 2026-12-06: it went back to the ready hold at once, so it didn't look
    // strong, and her left hand reached up for the hilt meanwhile): the blade stays up at her top right in her right
    // hand a moment, then comes back down slowly into the ready hold, where her left hand takes the hilt again. A cut
    // that comes meanwhile winds up from where the sword is (attack 2's wind-up is up there too).
    // (1.24.0: both divided by attack 1's move speed.)
    private static float RiseHold => 0.5f / SpeedOf(0); // seconds (game time) from the end of the cut
    private static float RiseBack => 0.5f / SpeedOf(0); // seconds (game time): then back to the ready hold
    private const float RiseLeftHand = 0.6f; // share of the way back when her left hand takes the hilt again
    private static float _riseEnd = -100f; // game time attack 1's cut ended
    private static bool _riseBack;         // on the way back (from _riseFrom)
    private static Key _riseFrom;

    /// <summary>Attack 1's finish is held, or on its way back, at this moment (game time).</summary>
    private static bool RiseFinishing(float now) =>
        _step == DrawStep && Block.KatanaInHand && now - _riseEnd >= 0f && now - _riseEnd < RiseHold + RiseBack;

    /// <summary>Attack 1's cut is over: its finish is held from now.</summary>
    private static void RiseEnded(float now)
    {
        if (_step != DrawStep || !Block.KatanaInHand) return;
        _riseEnd = now;
        _riseBack = false;
    }

    /// <summary>Held ready after attack 1: its finish held a moment, then slowly back to the ready hold.</summary>
    private static bool RiseFinish(float now, in Key rest, out Key pose)
    {
        pose = default;
        if (!_haveLast || !RiseFinishing(now))
        {
            _riseBack = false;
            return false;
        }
        float t = now - _riseEnd;
        if (t < RiseHold)
        {
            pose = _last;
            return true;
        }
        if (!_riseBack)
        {
            _riseBack = true;
            _riseFrom = _last;
        }
        pose = Blend(_riseFrom, rest, Ease(Math.Min(1f, (t - RiseHold) / RiseBack)));
        return true;
    }

    // (1.39.0) The Sabre's slashes settle: after the cut she holds its end pose a moment, then goes back to her usual
    // hold (the user's wish, 2026-12-08: she went straight back). How long: the Sabre editor's "Settle time" (SabreSettle).
    // A click meanwhile carries the combo on from there; the guard ends it.
    private static float _settleEnd = -100f; // game time the Sabre's last cut ended
    private static int _settleStep = -1;     // that cut (0 = slash 1, 1 = slash 2); -1 = none
    private static Key _settleFrom;          // its end pose

    /// <summary>The Sabre's cut is over: its end pose is held from now.</summary>
    private static void SettleEnded(float now)
    {
        _settleStep = !_stab && (Block.SabreInHand || Block.HookDrawn) && _step is 0 or 1 ? _step + (Block.HookDrawn ? 2 : 0) : -1; // (the hook's 1.41.0)
        _settleEnd = now;
        _settleFrom = _from;
    }

    /// <summary>The Sabre's last cut's end is held, or on its way back, at this moment (game time).</summary>
    private static bool SabreSettling(float now)
    {
        if (_settleStep < 0 || !(_settleStep >= 2 ? Block.HookDrawn : Block.SabreInHand) || Dual.Reloading) return false;
        var st = SabreSettle[_settleStep];
        float t = now - _settleEnd;
        return t >= 0f && t < st.x + Math.Max(0.05f, st.y);
    }

    /// <summary>The settle at this moment: the end held, then eased back to rest.</summary>
    private static Key SettlePose(float now, in Key rest)
    {
        var st = SabreSettle[Math.Clamp(_settleStep, 0, 3)];
        float t = now - _settleEnd - st.x;
        return t <= 0f ? _settleFrom : Blend(_settleFrom, rest, Ease(Math.Min(1f, t / Math.Max(0.05f, st.y))));
    }

    /// <summary>
    /// (1.5.8) The last move is over and the combo let go of her arm right there, to go straight down into the low carry
    /// (Carry, Swing.GoOver); until the next move. (Every move used to end in the game's raised hold, and her arm sank from
    /// up there.) What's left of the game's own swing isn't shown any more.
    /// </summary>
    public static bool LetGo { get; private set; }

    /// <summary>(1.5.8) The seconds that takes; 0 once she blocked meanwhile.</summary>
    public static float Down { get; private set; }

    private static bool LetDown(float seconds)
    {
        if (!Carry.Takes) return false;
        LetGo = true;
        Down = Math.Max(0.05f, seconds);
        _haveLast = false;
        return true;
    }

    /// <summary>The cut's end has been held as long as it settles (the editor's "Settle time").</summary>
    private static bool SettleHeld(float now) => _settleStep < 0 || Dual.Reloading || now - _settleEnd >= SabreSettle[_settleStep].x;

    // Seconds her arm takes down into the carry: longer than it used to take back to the raised hold (the times of the
    // Melee Editor: "Settle time", the stab's "back"), as it goes all the way.
    private static float DownAfterCut(int settle) => 0.3f + (settle < 0 ? 0f : SabreSettle[settle].y);
    private static float DownAfterStab => 0.25f + StabTimes.z;
    private static float DownAfterParry => 0.15f + ParryBack0 / ParrySpeedNow;

    /// <summary>Where the recovery goes when no next cut is wanted: the settle while it lasts, else rest.</summary>
    private static Key SettleBase(float now, in Key rest) => SabreSettling(now) ? SettlePose(now, rest) : rest;

    // ------------------------------------------------------------------ the Katana's sheath (Iai)

    private const int DrawStep = 4;          // attack 1: the draw cut out of the sheath, or the same cut with it out
    private const float DrawWindUp = 0.22f;  // seconds at normal speed: her hand to the hilt at her hip
    private const float DrawCut = 0.12f;     // seconds: the draw cut (her other cuts take CutTime / AttackSpeed, 0.19 s)
    // Seconds (game time) she keeps it drawn after the last cut or the guard before she puts it away (the user's wish,
    // 2026-12-06: 0.15 s was too quick).
    private const float NotoDelay = 2f;
    private const float NotoTime = 0.5f;     // seconds (game time): back into the sheath
    private const float SettleTime = 0.35f;  // seconds: her arm lets go of the hilt (the low carry's blend time)

    // Putting it away: the blade swings round to her left side (pointing out to the left in front of her belly,
    // edge up, as it sits in the sheath), then back along the sheath.
    // (Changed with the Katana editor, ComboEdit.cs; NotoSideDefault is the mod's own.)
    // 1.15.0: as the user set it with the editor (2026-12-07): out in front of her, her chest turned well left.
    // 1.18.1: its blade (and the swing down's) as the user set them (2026-12-07), was -0.6005, -0.5538, -0.5769.
    // 1.18.3: its blade set again by the user, counted in her body now (1.18.2), the tip on the sheath.
    // 1.19.1: its hand moved by the user (2026-12-07), was 0.6889, -0.0335, 0.7789.
    // 1.19.4: its blade set again by the user (2026-12-07), was -0.5459, -0.5042, -0.6692.
    // 1.21.1: its blade set again by the user with the guided put-away (2026-12-07), was -0.591, -0.4975, -0.635.
    private static BodyKey NotoSide = new(-68.25f, -10f, 0.7244f, -0.1367f, 0.7883f, -0.5622f, -0.5007f, -0.6582f, 0f, 0.02f, -0.02f);
    private static readonly BodyKey NotoSideDefault = NotoSide;

    // Two poses between her side and the sheath (1.15.0, the user's wish: more of the move to edit). The mod's own are
    // a third and two thirds of the way from NotoSide to the sheath's body (KatanaHits' draw-cut wind-up).
    private static readonly BodyKey[] NotoMid =
    {
        // (1.19.0: both as the user set them with the editor, 2026-12-07, counted in her body; 1.19.1: their hands moved
        // by the user, were 0.115, -0.1924, 0.5001 and -0.2533, -0.2631, 0.3623; 1.19.4: the first one's blade set again
        // by the user, was -0.5625, -0.412, -0.7168.)
        new(-42.25f, -6.17f, 0.1351f, -0.2372f, 0.5166f, -0.6185f, -0.4035f, -0.6743f, -0.0067f, 0.0233f, -0.0233f),
        new(-3.5f, 1.17f, -0.255f, -0.3177f, 0.3798f, -0.2791f, -0.5429f, -0.792f, -0.0133f, 0.0267f, -0.0267f),
    };
    private static readonly BodyKey[] NotoMidDefaults = (BodyKey[])NotoMid.Clone();

    /// <summary>(1.43.8) Her right arm's reach, shoulder to wrist (metres; Swing measures it), 0 until measured.</summary>
    internal static float ArmReach;

    /// <summary>
    /// (1.43.8, the user: "To her side" didn't aim at the sheath) Putting it away's first pose. Its hand place was out of
    /// her reach, so the sword sat where her hand got to, not where the pose said, and the guide (which goes by the
    /// pose) couldn't see where it really was. Now her hand is where her arm can reach, and the blade is turned about
    /// her hand so it points at the sheath's mouth: fully while it points within 45 degrees of it, less up to 90 (a
    /// blade set pointing elsewhere is left as set). Its tip is then on the way into the mouth, or in it.
    /// </summary>
    private static Key NotoSideKey()
    {
        var side = ToKey(NotoSide, Vector3.up, EditSheathe, 0, reach: true);
        if (!Sheath.SeatFor(side.SheathPlace, side.SheathTurn, out _, out _, out var mouth, out _)) return side;
        Sheath.BladeInSlot(out var tip, out _);
        var grip = side.Slot + side.Rot * GripLocalNow;
        var toTip = side.Slot + side.Rot * tip - grip;
        var toMouth = mouth - grip;
        if (toTip.sqrMagnitude < 1e-4f || toMouth.sqrMagnitude < 1e-4f) return side;
        float w = 1f - Ease(Math.Clamp((Vector3.Angle(toTip, toMouth) - 45f) / 45f, 0f, 1f));
        if (w <= 0f) return side;
        var q = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(toTip, toMouth), w);
        side.Rot = q * side.Rot;
        side.Slot = grip + q * (side.Slot - grip);
        return side;
    }

    /// <summary>The editor's pose of putting it away at the sheath (the draw cut's wind-up body too).</summary>
    internal const int NotoAtSheath = 3;

    /// <summary>Putting it away, t (0..1) of the way: from where it was round to her side, then on through the two poses
    /// between into the sheath in one stretch, guided along the sheath from its mouth on (NotoPath).</summary>
    private static Key NotoPose(in Key from, float t)
    {
        var side = NotoSideKey(); // (1.43.8: within her reach, aimed at the sheath)
        if (t < 0.45f) return Blend(from, NotoPath(side, 0f, out _), Ease(t / 0.45f));
        var pose = NotoPath(side, Ease((t - 0.45f) / 0.55f) * 3f, out bool inSheath);
        if (inSheath) _inSheathFrame = Time.frameCount;
        return pose;
    }

    // 1.21.0 (the user: she took the sword back out of the sheath and put it in again instead of one clean insert, and
    // however the blade was set to go into the sheath, it was off again after a restart): her hand's poses are counted
    // from her shoulder, but the sheath hangs from her hips, and how the two sit varies (how she stands, the camera's
    // tilt, in first person her view), so a blade set into the sheath came out beside it, and the last stretch pulled
    // it across and in. Now from where the blade's tip reaches the sheath's mouth it's guided (Guide): its middle goes
    // through the mouth, it lines up with the sheath over the first AlignIn and slides along it, and it only ever goes
    // further in. The poses still say how it comes and how far in it is when.
    internal const float GuideFrom = 0.1f; // metres short of the mouth: the tip is drawn onto the mouth from here
    internal const float AlignIn = 0.15f;  // metres into the sheath: by here the blade lies in it as it sits there
    // The tip only counts while the blade points into the sheath (within GuideAngle degrees of its way) and its line
    // runs near the mouth (GuideNear metres): a blade pointing elsewhere, or lying away from it, isn't guided.
    internal const float GuideAngle = 45f, GuideNear = 0.25f;

    private static int _inSheathFrame = -1;
    private static int _guideFrame = -1; // (1.43.7) the frame the guide last drew a blade onto the mouth or into the sheath

    // (1.43.7) This frame's pose going into the sheath: how far its tip is in, as the pose has it (SheathDepth).
    private static float _outDepth;
    private static bool _outDepthOk;
    private static int _outDepthFrame = -1;

    /// <summary>
    /// (1.43.7) This frame's pose has the Katana going into its sheath (drawn onto its mouth, in it, or a pose switched
    /// "In the sheath"): depth = how far its tip is past the mouth (- = short of it) as the pose has it. Swing then puts
    /// the sword onto the sheath as it hangs this very frame, that deep (Sheath.SeatNow).
    /// </summary>
    internal static bool SheathDepth(out float depth)
    {
        depth = _outDepth;
        return _outDepthOk && _outDepthFrame == Time.frameCount;
    }

    /// <summary>This frame's Katana pose has the blade going into its sheath (or in it): out of her hand's reach the
    /// sword then only slides along its own length (Swing), so it stays in the sheath.</summary>
    internal static bool GoingIn => _inSheathFrame == Time.frameCount;

    /// <summary>
    /// Putting it away at u from her side (0) through Swing down (1) and Over the sheath (2) into the sheath (3); guided
    /// along the sheath (Guide) from where the tip first reached its mouth on the way. inSheath: the tip is in it.
    /// </summary>
    private static Key NotoPath(in Key side, float u, out bool inSheath)
    {
        var k1 = ToKey(NotoMid[0], Vector3.up, EditSheathe, 1);
        var k2 = ToKey(NotoMid[1], Vector3.up, EditSheathe, 2);
        var seat = SeatKey();
        // How far in the tip has been so far on the way (it doesn't come back out).
        float deepest = float.NegativeInfinity;
        int n = Math.Max(1, (int)MathF.Ceiling(u * 16f));
        for (int i = 0; i < n; i++)
            if (TipDepth(NotoFree(side, k1, k2, seat, u * i / n), out float d)) deepest = Math.Max(deepest, d);
        return Guide(NotoFree(side, k1, k2, seat, u), deepest, out inSheath);
    }

    /// <summary>Putting it away at u as the poses have it, before the sheath guides it.</summary>
    private static Key NotoFree(in Key side, in Key k1, in Key k2, in Key seat, float u) =>
        u < 1f ? Blend(side, k1, u) : u < 2f ? Blend(k1, k2, u - 1f) : Blend(k2, seat, Math.Min(1f, u - 2f));

    /// <summary>How far a pose's blade tip is past the sheath's mouth (- = short of it), along the sheath as that pose
    /// places it; false without the sheath, or when the blade isn't at it (Depth).</summary>
    private static bool TipDepth(in Key k, out float depth)
    {
        depth = 0f;
        return Sheath.SeatFor(k.SheathPlace, k.SheathTurn, out _, out _, out var mouth, out var inward)
               && Depth(k, mouth, inward, out depth);
    }

    /// <summary>How far the pose's blade tip is past the mouth along the sheath (- = short of it); false when the blade
    /// doesn't point into the sheath or its line runs away from the mouth (GuideAngle, GuideNear).</summary>
    private static bool Depth(in Key k, Vector3 mouth, Vector3 inward, out float depth)
    {
        Sheath.BladeInSlot(out var tip, out var along);
        var at = k.Slot + k.Rot * tip;
        var way = k.Rot * along;
        depth = Vector3.Dot(at - mouth, inward);
        return Vector3.Angle(way, inward) < GuideAngle && Vector3.ProjectOnPlane(mouth - at, way).sqrMagnitude < GuideNear * GuideNear;
    }

    /// <summary>
    /// A pose of putting it away onto the sheath (1.21.0); deepest: how far in the tip has already been on the way.
    /// Short of the mouth the tip is drawn onto it (over the last GuideFrom); past it the blade's middle goes through
    /// the mouth with that much of it inside, turned to lie in the sheath as it sits there by AlignIn. inSheath: it's in.
    /// </summary>
    private static Key Guide(Key free, float deepest, out bool inSheath)
    {
        inSheath = false;
        if (!Sheath.SeatFor(free.SheathPlace, free.SheathTurn, out _, out var seatRot, out var mouth, out var inward)) return free;
        Sheath.BladeInSlot(out var tip, out var along);
        float depth = Depth(free, mouth, inward, out float now) ? Math.Max(deepest, now) : deepest;
        if (float.IsNegativeInfinity(depth)) return free; // (not at the sheath yet)
        depth = Math.Min(depth, Sheath.BladeIn);
        if (depth < 0f)
        {
            float w = Ease(Math.Clamp((depth + GuideFrom) / GuideFrom, 0f, 1f));
            if (w > 0f)
            {
                free.Slot = Vector3.Lerp(free.Slot, mouth + free.Rot * (along * depth - tip), w);
                _guideFrame = Time.frameCount;
            }
            return free;
        }
        inSheath = true;
        _guideFrame = Time.frameCount;
        var rot = Quaternion.Slerp(free.Rot, seatRot, Ease(Math.Clamp(depth / AlignIn, 0f, 1f)));
        free.Rot = rot;
        free.Slot = mouth + rot * (along * depth - tip);
        return free;
    }

    /// <summary>
    /// A pose with the Katana editor's "In the sheath" switched on (1.22.0, the user's wish: any pose can put the sword
    /// into the sheath, as putting it away does): the sword goes into the sheath along it, as far in as her hand in the
    /// pose is (where the blade's root would be, back along the sheath from its mouth). Between a pose that's on and one
    /// that's off (Glue blended) it slides out along the sheath to its tip first (Glue 1 to 0.5), then on to the other
    /// pose; going in the other way round.
    /// </summary>
    private static Key Glued(Key free)
    {
        float g = Math.Clamp(free.Glue, 0f, 1f);
        if (g <= 0.001f || !Block.KatanaInHand
            || !Sheath.SeatFor(free.SheathPlace, free.SheathTurn, out var seatSlot, out var seatRot, out var mouth, out var inward))
            return free;
        Sheath.BladeInSlot(out var tip, out var along);
        var root = free.Slot + free.Rot * (tip - along * Sheath.BladeIn); // the blade's point that's at the mouth when it's in
        float outBy = Math.Clamp(Vector3.Dot(mouth - root, inward), 0f, Sheath.BladeIn);
        float depth = (Sheath.BladeIn - outBy) * Ease(Math.Clamp(g * 2f - 1f, 0f, 1f));
        float w = Ease(Math.Clamp(g * 2f, 0f, 1f));
        free.Slot = Vector3.Lerp(free.Slot, seatSlot - inward * (Sheath.BladeIn - depth), w);
        free.Rot = Quaternion.Slerp(free.Rot, seatRot, w);
        _inSheathFrame = Time.frameCount;
        return free;
    }

    private static int _notoLogs, _notoEndLogs;
    private static float _notoShort; // this time: how far her right hand fell short of the hilt while the blade went in

    /// <summary>
    /// Once in a while (the first few times): putting it away's poses against the sheath, for the log (1.21.0): how far
    /// the blade's tip is in the sheath in each as set (or short of its mouth), and how far the blade there is off the
    /// sheath's line and its way (the guide puts it on).
    /// </summary>
    private static void LogNoto(string where)
    {
        if (_notoLogs++ >= 6) return;
        var side = NotoSideKey();
        var k1 = ToKey(NotoMid[0], Vector3.up, EditSheathe, 1);
        var k2 = ToKey(NotoMid[1], Vector3.up, EditSheathe, 2);
        Plugin.L.LogInfo($"Katana: putting it away ({where}), the poses as set against the sheath: to her side (within her reach, aimed at the mouth) {AtSheath(side)}; " +
                         $"swing down {AtSheath(k1)}; over the sheath {AtSheath(k2)}. From the mouth on, the blade goes along the sheath.");
    }

    private static string AtSheath(in Key k)
    {
        if (!Sheath.SeatFor(k.SheathPlace, k.SheathTurn, out _, out _, out var mouth, out var inward)) return "(no sheath yet)";
        Sheath.BladeInSlot(out var tip, out var along);
        var at = k.Slot + k.Rot * tip;
        var way = k.Rot * along;
        float depth = Vector3.Dot(at - mouth, inward);
        float off = Vector3.ProjectOnPlane(mouth - at, way).magnitude;
        return $"the tip {Math.Abs(depth) * 100f:0} cm {(depth >= 0f ? "in" : "short of the mouth")}, " +
               $"the blade's line {off * 100f:0} cm from the mouth and {Vector3.Angle(way, inward):0} deg off the sheath's way";
    }

    private static bool _editNotoLogged;

    /// <summary>The current (or last) hit is the Katana's draw cut (attack 1 out of the sheath).</summary>
    public static bool DrawCutHit => _step == DrawStep && _drawCut;

    private static bool _drawCut; // attack 1 came out of the sheath (with the sword already out it's a plain cut)

    /// <summary>
    /// The Katana is in one hand now: attack 1 (the draw cut, or the same cut with it out) until its finish is on the
    /// way back (RiseLeftHand), a perfect parry's swing, and putting it away (Iai.OneHanded).
    /// </summary>
    public static bool KatanaOneHanded =>
        _noto || ParryPlaying || BounceOneHanded || Special.OneHanded || EditAttack == 0 || EditAttack == EditSheathe || EditAttack == EditDash || KatanaParryMove(EditAttack) || (_step == DrawStep && !Block.Blocking
                                  && (_winding || _swinging || _follow || _ownRec || _attacking
                                      || Time.time - _riseEnd < RiseHold + RiseBack * RiseLeftHand));

    private static bool ParryPlaying
    {
        get
        {
            // (1.5.8: from when its swing began: one more parry while it's still cutting doesn't start it again.)
            float t = Time.unscaledTime - (Parry.LastParry == _parryFor ? _parryAt : Parry.LastParry);
            return Plugin.ParryFlick.Value && t >= 0f && t <= ParryTotal;
        }
    }

    private static bool _noto;   // the Katana is going back into its sheath
    private static float _notoT; // 0..1
    private static Key _notoFrom;

    /// <summary>The Katana's place in its sheath: the weapon slot's pose that puts the sword in her hand there.</summary>
    private static Key SheathKey()
    {
        var key = ToKey(KatanaHits, DrawStep * 4, 0); // her body for it: turned to her left hip
        if (Sheath.SlotInSheath(out var slot, out var rot))
        {
            key.Slot = slot;
            key.Rot = rot;
        }
        return key;
    }

    /// <summary>SheathKey with the sheath where that pose puts it (not where the last frame had it): putting it away.</summary>
    private static Key SeatKey()
    {
        var key = SheathKey();
        if (Sheath.SeatFor(key.SheathPlace, key.SheathTurn, out var slot, out var rot, out _, out _))
        {
            key.Slot = slot;
            key.Rot = rot;
        }
        return key;
    }

    /// <summary>
    /// The Katana back into its sheath (Iai) once she has stopped: the last cut recovered, the button let go, no guard.
    /// From where it was, the blade swings round to her left, then (NotoPose) back along the sheath to just short of
    /// it, and slides in. At the end the sword is in the sheath (Iai.Sheathe).
    /// </summary>
    private static bool Noto(bool idle, in Key rest, float now, float dt, out Key pose)
    {
        pose = default;
        if (!idle || !Block.KatanaInHand || Iai.Sheathed)
        {
            _noto = false;
            return false;
        }
        if (!_noto)
        {
            if (now - _lastEnd < NotoDelay) return false; // held ready a while after the last cut
            _noto = true;
            _notoT = 0f;
            _notoShort = 0f;
            _notoFrom = _haveLast ? _last : rest;
            if (Plugin.LogHits.Value) Plugin.L.LogInfo("Katana: back into the sheath.");
            LogNoto("in play");
        }
        // (Last frame's reach, while the blade went in.)
        if (_inSheathFrame == Time.frameCount - 1) _notoShort = Math.Max(_notoShort, Swing.RightShort);
        float was = _notoT;
        _notoT = Math.Min(1f, _notoT + dt * SpeedOf(EditSheathe) / NotoTime);
        if (was < 0.8f && _notoT >= 0.8f) KatanaSounds.Sheathe(Block.DrawnSabre()); // the last stretch: it slides home
        pose = NotoPose(_notoFrom, _notoT);
        if (_notoT >= 1f)
        {
            _noto = false;
            _lastEnd = now;
            Iai.Sheathe(SettleTime);
            if (_notoEndLogs++ < 6)
                Plugin.L.LogInfo(_notoShort < 0.005f ? "Katana: in its sheath; her right hand stayed on the hilt all the way in."
                    : $"Katana: in its sheath; her right hand fell up to {_notoShort * 100f:0} cm short of the hilt on the way in " +
                      "(the sword slid along itself toward it, so it stayed in the sheath).");
        }
        return true;
    }

    /// <summary>
    /// Just after the Katana went into its sheath: its hidden sword stays there (in the game's pose fields; the combo
    /// isn't driving, so the low carry can fade in) while her arm lets go of the hilt, so her hand doesn't jump to
    /// where the game would hold it.
    /// </summary>
    public static bool Settle(in Poses orig, out Vector3 pos, out Vector3 euler)
    {
        pos = default;
        euler = default;
        if (!Iai.Settling) return false;
        var key = SheathKey();
        pos = orig.Pos - (key.Slot - RestSlot());
        euler = key.Rot.eulerAngles;
        return true;
    }

    // ------------------------------------------------------------------ the Katana's guard

    // A hanging guard (the user's wish, 2026-12-06): both hands up by the right side of her head, the blade slanting
    // down across in front of her to her left, edge up and out. Her chest turns to the right (a little more than the
    // game's own armed pose has it), so her left hand reaches the hilt up there too, and she leans into it a little.
    // (1.5.8: the user's own place and blade, 2026-12-26; its twist: MakeGuardCurl.)
    private static readonly BodyKey KatanaGuardDefault = new(60f, 4f, -0.2585f, 0.1929f, 0.2831f, -0.5527f, -0.7359f, 0.391f, 0f, 0f, 0f);
    private static BodyKey KatanaGuardKeyNow = KatanaGuardDefault; // (1.43.0: the Katana editor's Guard sets it)
    private static readonly Vector3 KatanaGuardEdge = new(-0.7f, 0.6f, 0.3f); // up and out to her left, a little forward
    private const float GuardFromSheath = 0.18f; // seconds (real time): out of the sheath straight up into the guard

    private static bool _kGuard;   // the Katana's guard is up, or going up
    private static float _kGuardT, _kGuardTime;
    private static Key _kGuardFrom;
    private static bool _kGuardLogged;

    /// <summary>The Katana's guard is all the way up (Swing.cs notes how far her arms reach there).</summary>
    public static bool KatanaGuardUp => _kGuard && _kGuardT >= 1f && Block.Blocking;

    /// <summary>The Katana in her hand takes its own guard here (KatanaGuard), not the other swords' guard offsets.</summary>
    public static bool OwnGuard(meleeWeapon melee) =>
        Plugin.Enabled.Value && Plugin.ComboEnabled.Value && Util.Alive(melee) && Block.DrawnSabre() is { } k
        && k.Pointer == melee.Pointer && Block.IsKatana(k);

    private static Key KatanaGuardPose() => ToKey(KatanaGuardKeyNow, KatanaGuardEdge, KatanaGuardMove, 0, guard: true); // (1.43.0: + its editor lines)

    // Ready: between cuts and before she sheathes it, the Katana is held exactly as the game holds the Sword of
    // Stalingrad at rest (the user's wish, 2026-12-06; the game's own hold of the Katana is the sabre's, and the rest
    // slot measured while idle put it anywhere, even above her head). Measured in game (1.4.6, first person, the
    // Stalingrad standing still), in her view (x right, y up, z forward, from her eye): her right hand on the grip, the
    // blade up and back over her right shoulder, its flat toward her. Her body stays as the game has it.
    private static readonly Vector3 ReadyBlade = new(0.0737f, 0.7313f, -0.6780f);
    private static readonly Vector3 ReadyEdge = new(0.1319f, 0.6667f, 0.7335f);

    // Set in game with the Katana editor (KatanaEditor, the user's wish, 2026-12-06), which can save its own: her right
    // hand on the grip (metres from EyeStanding, x right, y up, z forward), and the sword turned from the Stalingrad's
    // hold (degrees about x, y and z, turned about her hand).
    // 1.4.10: placed by the user with the editor (2026-12-06): lower and further out in front, the blade turned up
    // diagonally to the right (the Stalingrad's own hold was hand (0.1594, -0.2228, 0.1993), turn 0).
    internal static readonly Vector3 DefaultReadyHand = new(0.092f, -0.3777f, 0.4863f);
    internal static readonly Vector3 DefaultReadyTurn = new(58.03f, 10.26f, -59.12f);
    internal static Vector3 ReadyHandNow = DefaultReadyHand, ReadyTurnNow = DefaultReadyTurn;

    /// <summary>The frame the ready hold's numbers are counted in, in the world: the weapons' (pivotRotation), or her
    /// body while the Katana's poses go by it (UseFrame, 1.18.2).</summary>
    internal static Quaternion HoldFrame(Quaternion pivotRotation) => _bodyFramed ? _bodyWorld : pivotRotation;

    /// <summary>Where the blade points in the Stalingrad's hold (the editor turns it from there).</summary>
    internal static Vector3 ReadyBladeBase => ReadyBlade.normalized;

    /// <summary>The Katana editor has the hold open: the Katana stays out, held ready, every change shown at once.</summary>
    internal static bool HoldEditing;

    // Her eye in the weapons' frame in first person, standing (logged the same in several sessions, not turned). The
    // game's hold is fixed in that frame, not to her eye, so the ready hold is counted from this. (1.4.7 used her eye as
    // last seen in first person, so in third person the Katana stayed at its first-person place: above her head.)
    private static readonly Vector3 EyeStanding = new(0f, 0.50f, -0.10f);

    /// <summary>Where the sword goes back to between cuts: the Katana drawn has its ready stance, the rest the game's hold.</summary>
    private static Key Home(in Poses orig) => Block.KatanaInHand && !Iai.Sheathed ? Ready() : RestKey(orig);

    /// <summary>
    /// The Katana held ready: where the game holds the Sword of Stalingrad, in the weapons' frame. In third person the
    /// game holds every weapon somewhere else in that frame (ViewShift), the Stalingrad too, so this moves the same way.
    /// </summary>
    private static Key Ready()
    {
        var rot = Quaternion.Euler(ReadyTurnNow)
                  * Quaternion.LookRotation(ReadyEdge.normalized, ReadyBlade.normalized)
                  * Quaternion.Inverse(Quaternion.LookRotation(_edgeLocal, _bladeLocal));
        var slot = EyeStanding + ReadyHandNow + _viewShift - rot * GripLocalNow;
        // (1.18.2) Counted in her body: held as if she looked straight ahead her body's way, wherever the camera looks.
        if (_bodyFramed)
        {
            slot = _frame * slot;
            rot = _frame * rot;
        }
        return new Key
        {
            Slot = slot, Rot = rot,
            SheathPlace = ReadySheathPlace, SheathTurn = ReadySheathTurn, Glue = ReadyGlue,
        };
    }

    /// <summary>The ready hold's "In the sheath" switch (the Katana editor, 1.22.0): 1 = held with the sword in the sheath.</summary>
    internal static float ReadyGlue;

    /// <summary>The sheath while she holds the Katana ready, moved and turned from where it rests (1.17.1). The defaults
    /// are the user's, set with the Katana editor (hardcoded 2026-12-07, 1.18.1; were 0).</summary>
    internal static readonly Vector3 DefaultReadySheathPlace = new(0.0135f, 0.059f, -0.0333f), DefaultReadySheathTurn = new(38f, 9f, 0f);
    internal static Vector3 ReadySheathPlace = DefaultReadySheathPlace, ReadySheathTurn = DefaultReadySheathTurn;

    /// <summary>
    /// The Katana's guard while the block key is held: from wherever the sword is (out of its sheath, if the block key
    /// has just drawn it) up into the hanging guard, with the knock of each blocked hit on top. Let go, the combo carries
    /// on from the guard: a cut, or putting it away at once (Noto).
    /// </summary>
    private static bool KatanaGuard(in Key rest, float now, out Key pose)
    {
        pose = default;
        if (!Block.Blocking || !Block.KatanaInHand)
        {
            _kGuard = false;
            return false;
        }
        // Still in its sheath (or only just drawn): the guard comes straight out of it. Drawn here, not when the block
        // key is read, so it's in her hand the same frame the guard poses it.
        bool sheathed = Iai.Sheathed;
        if (sheathed) Iai.Draw("the guard");
        if (!_kGuard)
        {
            _kGuard = true;
            _kGuardT = 0f;
            bool fromSheath = sheathed || (!_haveLast && Iai.JustDrawn);
            if (fromSheath)
            {
                // The sword where it sits in the sheath; her body as it was (not turned to the sheath like the draw cut).
                var sheath = SheathKey();
                _kGuardFrom = new Key { Slot = sheath.Slot, Rot = sheath.Rot };
            }
            else _kGuardFrom = _haveLast ? _last : rest;
            float raise = Math.Max(0.01f, Plugin.RaiseTime.Value);
            _kGuardTime = fromSheath ? Math.Max(GuardFromSheath, raise) : raise;
        }
        _kGuardT = Math.Min(1f, _kGuardT + Time.unscaledDeltaTime / _kGuardTime);
        var guard = KatanaGuardPose();
        pose = Blend(_kGuardFrom, guard, Ease(_kGuardT));
        Knocked(ref pose);
        _lastEnd = now; // the block key let go, she holds it ready a while, then puts it away (unless she cuts)
        if (_kGuardT >= 1f && !_kGuardLogged)
        {
            _kGuardLogged = true;
            var hand = Quaternion.Inverse(_frame) * (guard.Slot + guard.Rot * _gripLocal - Origin);
            float up = Mathf.Atan2(hand.y, hand.z) * Mathf.Rad2Deg, right = Mathf.Atan2(hand.x, hand.z) * Mathf.Rad2Deg;
            Plugin.L.LogInfo($"Katana guard: her right hand at {V(hand)} {(_bodyFramed ? "from her body" : "in her view")} ({up:F0} deg up, {right:F0} deg right), " +
                             $"blade {V(KatanaGuardKeyNow.Blade)}.");
        }
        return true;
    }

    // The perfect-parry swing: from the guard, the blade sweeps out to her right and the arm ends fully extended to
    // that side at shoulder height, blade pointing out and a little back, her chest opened to the right and her
    // weight over the right foot. Contact (blade upright in front), sweep, out, settle. (The Katana's own.)
    // (1.5.8: the Melee Editor's Parry 1 of the Katana; 2026-12-26: the user's own poses, contact and sweep up from the
    // hanging guard.)
    private static readonly BodyKey[] KatanaParryKeys =
    {
        new(-10f, 2f, 0.0506f, 0.4135f, 0.1194f, -0.4853f, -0.7051f, 0.517f, 0.02f, 0.02f, 0f),
        new(15f, 0f, -0.0275f, 0.4565f, 0.1854f, -0.7037f, 0.0428f, 0.7092f, 0.03f, 0.03f, 0.02f),
        new(60f, -1f, 0.62f, 0.04f, 0.12f, 0.8575f, 0.1009f, -0.5044f, -0.02f, 0.04f, 0.06f),
        new(55f, -2f, 0.58f, 0f, 0.1f, 0.9062f, 0f, -0.4229f, -0.02f, 0.04f, 0.05f),
    };
    private static readonly BodyKey[] KatanaParryDefaults = (BodyKey[])KatanaParryKeys.Clone();
    // The way its edges lead (LeadKeys): the keys the user set its twists against.
    private static readonly BodyKey[] KatanaParryLead =
    {
        new(-10f, 2f, -0.12f, 0.12f, 0.40f, 0.10f, 1f, 0.20f, 0.02f, 0.02f, 0f),
        new(15f, 0f, 0.22f, 0.10f, 0.42f, 0.80f, 0.50f, 0.30f, 0.03f, 0.03f, 0.02f),
        new(40f, -3f, 0.62f, 0.04f, 0.12f, 0.85f, 0.10f, -0.50f, -0.02f, 0.04f, 0.06f),
        new(34f, -2f, 0.58f, 0.00f, 0.10f, 0.90f, 0.00f, -0.42f, -0.02f, 0.04f, 0.05f),
    };

    // (1.5.8, the user's wish, 2026-12-26) The Katana's follow-up, like the Sabre's (Parry2Keys): a second perfect parry soon
    // after the first swings back, from high on her right down to low on her left, in her right hand alone; then round in
    // front of her up into the hanging guard. Contact, sweep, out, settle, the way back. (2026-12-26: the user's own poses.)
    private static readonly BodyKey[] KatanaParry2Keys =
    {
        new(55f, -3f, 0.4067f, 0.1713f, 0.328f, 0.7682f, 0.3409f, 0.542f, -0.02f, -0.01f, 0.05f),
        new(38f, 4f, -0.321f, 0.0311f, 0.5212f, -0.1269f, 0.3876f, 0.9131f, 0.05f, 0.05f, 0.01f),
        new(-40.5f, 5f, -0.5043f, -0.0199f, 0.4741f, -0.6344f, 0.2097f, 0.7441f, 0.1f, 0.1f, -0.05f),
        new(-40f, 10f, -0.3564f, 0.086f, 0.4751f, -0.0979f, 0.2602f, 0.9606f, 0.1f, 0.1f, -0.05f),
        new(46f, 5f, -0.0804f, 0.2258f, 0.2701f, -0.5646f, -0.7825f, 0.2624f, 0.05f, 0.05f, 0f),
    };
    private static readonly BodyKey[] KatanaParry2Defaults = (BodyKey[])KatanaParry2Keys.Clone();
    // The way its edges lead (LeadKeys): the keys the user set its twists against.
    private static readonly BodyKey[] KatanaParry2Lead =
    {
        new(48f, -3f, 0.1572f, 0.32f, 0.4661f, 0.45f, 0.86f, 0.05f, -0.02f, -0.01f, 0.05f),
        new(38f, 4f, -0.1513f, 0.10f, 0.5712f, 0.35f, 0.35f, 0.87f, 0.05f, 0.05f, 0.01f),
        new(30f, 10f, -0.42f, -0.20f, 0.41f, -0.88f, -0.30f, 0.36f, 0.10f, 0.10f, -0.05f),
        new(30f, 10f, -0.42f, -0.20f, 0.41f, -0.88f, -0.30f, 0.36f, 0.10f, 0.10f, -0.05f),
        new(46f, 5f, -0.25f, 0.12f, 0.46f, -0.70f, -0.50f, 0.50f, 0.05f, 0.05f, 0f),
    };

    // (1.26.0) The Sabre editor changes ParryKeys; the Katana has its own (KatanaParryKeys).
    // 1.39.0: the user's contact (2026-12-08). The Sabre's swing starts from its guard now (SabreGuardKey); 1.39.1: unless
    // the editor gave the contact a pose of its own (ParryFromGuard off; it starts as the guard's, GuardAsContact).
    // 1.39.4: the user's whole swing (2026-12-09, the Sabre editor; its contact a pose of its own, ParryFromGuard off).
    // 1.5.8: settle is the same pose as out, but for her chest, turned further right in both (the user's, 2026-12-26).
    private static readonly BodyKey[] ParryKeys =
    {
        new(-10.9456f, 6.5f, -0.0408f, 0.2679f, 0.3075f, -0.3761f, -0.9244f, 0.063f, 0f, 0f, 0f),
        new(-13.5f, -3.75f, 0.1733f, -0.0027f, 0.2316f, -0.6997f, 0.3396f, 0.6285f, 0.03f, 0.03f, 0.02f),
        new(90f, -3f, 0.2405f, 0.1833f, 0.5851f, 0.8149f, 0.5625f, 0.1401f, -0.02f, 0.04f, 0.06f),
        new(70f, -3f, 0.2405f, 0.1833f, 0.5851f, 0.8149f, 0.5625f, 0.1401f, -0.02f, 0.04f, 0.06f),
    };
    private static readonly BodyKey[] ParryDefaults = (BodyKey[])ParryKeys.Clone();
    // (1.39.3) The way the swing's edges lead (LeadKeys): the keys the user set its twists against (1.39.0's).
    private static readonly BodyKey[] ParryLead =
    {
        new(76.75f, 7.5f, -0.3699f, 0.2683f, 0.3049f, -0.5025f, -0.7871f, 0.3578f, 0.02f, 0.02f, 0f),
        new(15f, 0f, 0.22f, 0.10f, 0.42f, 0.80f, 0.50f, 0.30f, 0.03f, 0.03f, 0.02f),
        new(40f, -3f, 0.62f, 0.04f, 0.12f, 0.85f, 0.10f, -0.50f, -0.02f, 0.04f, 0.06f),
        new(34f, -2f, 0.58f, 0.00f, 0.10f, 0.90f, 0.00f, -0.42f, -0.02f, 0.04f, 0.05f),
    };
    private static BodyKey[] ParryKeysNow => Block.KatanaInHand ? KatanaParryKeys : ParryKeys;
    private static BodyKey[] Parry2KeysNow => Block.KatanaInHand ? KatanaParry2Keys : Parry2Keys;

    // (1.5.8, the user's wish, 2026-12-25) The Sabre's follow-up: a second perfect parry soon after the first swings back
    // the other way, from high on her right down to low on her left (the one the user picked of three example videos).
    // Contact, sweep, out, settle, then a pose on the way back: straight to the guard the blade would cut through her, so
    // it goes round in front of her. Her chest stays turned to the right in all of them: turned to the left, the open end
    // of her upper arm shows in first person. (2026-12-26: the user's own poses, the Melee Editor.)
    private static readonly BodyKey[] Parry2Keys =
    {
        new(70f, -0.25f, 0.1971f, 0.2229f, 0.5742f, 0.5771f, 0.8092f, 0.1101f, -0.02f, -0.01f, 0.05f),
        new(38f, 4f, -0.2003f, 0.0428f, 0.6599f, 0.3497f, 0.3497f, 0.8692f, 0.05f, 0.05f, 0.01f),
        new(-18.25f, 7f, -0.502f, -0.2444f, 0.4803f, -0.9297f, 0.0596f, 0.3634f, 0.1f, 0.1f, -0.05f),
        new(-3.75f, 0.5f, -0.5569f, -0.2238f, 0.2951f, -0.9917f, 0.0377f, 0.1225f, 0.09f, 0.09f, -0.04f),
        new(20f, 4f, 0.0883f, -0.5918f, 0.266f, 0.2364f, -0.487f, 0.8408f, 0.05f, 0.06f, 0f),
    };
    private static readonly BodyKey[] Parry2Defaults = (BodyKey[])Parry2Keys.Clone();
    // The way its edges lead (LeadKeys): the keys the user set its twists against.
    private static readonly BodyKey[] Parry2Lead =
    {
        new(48f, -3f, 0.1572f, 0.32f, 0.4661f, 0.45f, 0.86f, 0.05f, -0.02f, -0.01f, 0.05f),
        new(38f, 4f, -0.1513f, 0.10f, 0.5712f, 0.35f, 0.35f, 0.87f, 0.05f, 0.05f, 0.01f),
        new(40f, 12f, -0.5354f, -0.20f, 0.0468f, -0.80f, -0.38f, 0.46f, 0.10f, 0.10f, -0.05f),
        new(42f, 10f, -0.5287f, -0.21f, 0.0422f, -0.72f, -0.32f, 0.60f, 0.09f, 0.09f, -0.04f),
        new(20f, 4f, -0.2039f, -0.02f, 0.6391f, -0.25f, -0.12f, 0.96f, 0.05f, 0.06f, 0f),
    };
    private const float FollowUpWithin = 1.2f; // it follows a parry at most this long ago (seconds, real time)

    // Their timing (seconds, real time): into the contact pose, the snap out, the hold, the way back (the follow-up's hold
    // and way back are the first swing's).
    private const float ParryIn0 = 0.04f, ParrySnap0 = 0.13f, ParryHold0 = 0.22f, ParryBack0 = 0.35f,
                        Parry2In0 = 0.05f, Parry2Snap0 = 0.15f;

    /// <summary>The follow-up is the swing under way (or was the last one).</summary>
    private static bool SecondParry => _parry2;
    // (1.26.0: at their editor move speed.)
    private static float ParrySpeedNow => Block.KatanaInHand ? SpeedOf(_parry2 ? KatanaParry2 : KatanaParry) : SpeedOf(_parry2 ? SabreParry2 : SabreParry);
    private static float ParryIn => (SecondParry ? Parry2In0 : ParryIn0) / ParrySpeedNow;
    private static float ParrySnap => (SecondParry ? Parry2Snap0 : ParrySnap0) / ParrySpeedNow;
    private static float ParryTotal => ParryIn + ParrySnap + (ParryHold0 + ParryBack0) / ParrySpeedNow;

    /// <summary>The parry swing is snapping out (the trail draws it; the follow-up's from the top on, not on its way up).</summary>
    public static bool ParryCutting
    {
        get
        {
            float t = Time.unscaledTime - _parryAt;
            return Plugin.ParryFlick.Value && t >= (SecondParry ? ParryIn : 0f) && t < ParryIn + ParrySnap + 0.05f;
        }
    }

    /// <summary>Share of the body turn done by her hips (the rest by her spine).</summary>
    public const float HipShare = 0.4f;

    // Share of the strike (swingTimer 0..1) for each part of the cut: into the start, start to middle, to the end.
    private const float CutIn = 0.2f, CutMid = 0.6f;

    /// <summary>True during an attack and shortly after it (keeps the low carry away between hits).</summary>
    public static bool Active =>
        _attacking || _winding || Attack.StabHeld || Time.time - _lastEnd <= Plugin.ComboWindow.Value;

    /// <summary>True while an attack is under way (wind-up, strike, recovery), not in the pause between hits.</summary>
    public static bool Busy => _attacking || _winding || Driving || _follow || _ownRec || Attack.StabHeld;

    /// <summary>The cut is still being shown after the game ended its strike early (no damage then).</summary>
    public static bool Cutting => _follow;

    // A strike the game ended early (it stops after two contacts) still plays to the end, then recovers.
    private static bool _follow, _ownRec;
    private static float _followT, _ownRecT, _cutTime = 0.25f;
    private static Key _strikeFrom;
    private const float RecoverTime = 1f / 3f; // the game's own recovery from a full strike

    /// <summary>This frame's pose, when the combo drives the sabre (slot in its parent's frame, chest turn/lean).</summary>
    public static bool Driving { get; private set; }
    public static Vector3 SlotPos { get; private set; }
    public static Quaternion SlotRot { get; private set; }
    public static float Twist { get; private set; }
    public static float Lean { get; private set; }
    public static float Lunge { get; private set; }
    public static float Dip { get; private set; }
    public static float Side { get; private set; }
    public static float Bladed { get; private set; }
    public static float ViewTurn { get; private set; } // (1.43.2: see Key.ViewTurn)

    /// <summary>An attack is winding up (before the game's strike starts).</summary>
    public static bool Winding => _winding && _step >= 0 && Time.frameCount - _holdFrame <= 2;

    /// <summary>A click is winding up: the game must not start the strike yet (Attack.cs).</summary>
    /// The game reads the click (Attack.cs) often earlier in the frame than the combo updates, so on a click's
    /// first frame this still describes the frame before. "Wound up" therefore only counts for the click it was
    /// wound up for: before, a flag left over from the last attack (set while idle, after the guard, or by a click
    /// that ran out) let a new click through at once, with no wind-up, and a jump attack swung in mid-air.
    /// With a two-handed sword in the air nothing is let through at all: the jump attack's cut waits for the ground.
    public static bool ReleaseOk
    {
        get
        {
            if (Special.Active) return false; // a click waits for the right-click special to end
            if (Attack.ClickMode && (Plunge.Holding || (Block.TwoHandedDrawn && Plunge.InAir))) return false;
            if (Attack.HeavyCharging) return false; // a knife's stab charges while right click is held
            if (Time.frameCount - _holdFrame > 2 || !_inControl) return true;
            // (1.5.8: her arm just coming down from a parry: at once, as during its swing; the click is read before this frame's update)
            if ((LetGo || Block.KatanaInHand) && Time.unscaledTime - Time.unscaledDeltaTime <= _riposteUntil) return true;
            return _woundUp && _windFor == Attack.QueuedAt;
        }
    }

    private static float _windFor = -1f; // the click (Attack.QueuedAt) the wind-up was for
    private static float _riposteUntil = -10f; // (unscaled) a click until then strikes at once: the time the parry takes back into the guard

    private static int _step = -1;
    private static float _lastEnd = -100f;
    private static bool _winding, _swinging, _attacking, _stab;
    private static bool _selected;       // the current attack has its hit chosen
    private static bool _chained;        // ... and it carries the combo on (the last hit ended within ComboWindow)
    private static Key _from, _last;
    private static bool _haveLast;
    private static float _recoverFrom = 1f; // swingTimer when the recovery started (a hit can end the strike early)
    private static float _queue;            // 0..1: next attack wanted, so recover into the next hit's wind-up
    private static float _windT, _windTime; // clicked wind-up progress 0..1 and its length
    private static bool _inControl, _woundUp; // clicked hits wait until the combo has wound up (Attack.cs)
    private static int _holdFrame;

    // Where the slot sits at rest (observed while idle).
    private static Vector3 _restSlot;
    private static bool _haveRest;

    // Her eye in the slot parent's frame (measured in first person, kept for third person).
    private static Vector3 _eye = new(0f, 0.45f, 0f);
    private static Quaternion _eyeRot = Quaternion.identity;
    private static bool _haveEye, _loggedEye;

    // Her body in her view (measured by Swing.cs each frame before it turns her): the bottom of the spine and the
    // right shoulder joint, and the world's up / her flat right in her view.
    private static Vector3 _spineV = new(0f, -0.4f, -0.15f), _shoulderV = new(0.17f, -0.22f, -0.1f);
    private static Vector3 _upV = Vector3.up, _rightV = Vector3.right;
    private static float _chestYaw; // degrees her chest is turned from her view as the game has it (+ = right)
    public static float ChestYaw => _chestYaw;
    private static bool _haveBody, _loggedBody;

    // The frame a pose's numbers are counted in (1.18.2): her view (the camera's way, its tilt up and down too), or for
    // the Katana in third person (and while the Katana editor is open) her body: level, turned as her body is, the frame
    // her sheath hangs in. In her view the same numbers put the sword somewhere else on her whenever the camera looked
    // from elsewhere (the user: the blade's tip set on the sheath came back in her stomach the next time).
    private static bool _bodyFramed, _firstPerson, _observedBodyFramed, _loggedFrame;
    private static Quaternion _frame = Quaternion.identity;     // that frame in the weapons' frame (the slot's parent)
    private static Quaternion _bodyWorld = Quaternion.identity; // her body's frame in the world (while _bodyFramed)

    /// <summary>This frame's frame for the poses (pivot: the weapon slot's parent).</summary>
    private static void UseFrame(Transform pivot)
    {
        _bodyFramed = false;
        _frame = _eyeRot;
        if (!Block.KatanaInHand || (_firstPerson && !KatanaEditor.Open) || !Util.Alive(pivot) || !BodyLevel(out var body)) return;
        _bodyWorld = body;
        _frame = Quaternion.Inverse(pivot.rotation) * body;
        _bodyFramed = true;
        if (_loggedFrame) return;
        _loggedFrame = true;
        var view = pivot.rotation * _eyeRot * Vector3.forward;
        float side = Vector3.SignedAngle(body * Vector3.forward, Vector3.ProjectOnPlane(view, Vector3.up), Vector3.up);
        float tilt = Mathf.Asin(Math.Clamp(view.y, -1f, 1f)) * Mathf.Rad2Deg;
        Plugin.L.LogInfo($"Combo: the Katana's poses are counted in her body (level, turned as she is), not in the camera's " +
                         $"view (which is {side:F0} deg to the side of her and tilted {tilt:F0} deg up just now).");
    }

    /// <summary>Her body, level and turned as her body is (her animator's object: the frame the sheath hangs in).</summary>
    private static bool BodyLevel(out Quaternion body)
    {
        body = Quaternion.identity;
        var ik = Carry.PlayerIK;
        var anim = Util.Alive(ik) ? ik.animator : null;
        if (!Util.Alive(anim)) return false;
        var forward = Vector3.ProjectOnPlane(anim.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-6f) return false;
        body = Quaternion.LookRotation(forward.normalized, Vector3.up);
        return true;
    }

    /// <summary>
    /// Swing.cs, before it measures and turns her: true, with her body's flat right, while the poses are counted in her
    /// body (her turns, lean and weight then go by her body too); false while they're counted in her view.
    /// </summary>
    public static bool FrameRight(CameraPivot cp, Transform pivot, out Vector3 right)
    {
        _firstPerson = cp.isInFirstPerson;
        UseFrame(pivot);
        right = _bodyWorld * Vector3.right;
        return _bodyFramed;
    }

    // This frame's pose in the world, when it's counted in her body: Swing puts the slot there after the game's camera
    // update, so the camera turning in that update doesn't move the sword on her.
    private static bool _outInBody;
    private static Transform _outPivot;
    private static Vector3 _outWorldPos;
    private static Quaternion _outWorldRot = Quaternion.identity;

    /// <summary>Swing.cs, after the game's camera update: where the slot goes in the world when this frame's pose is
    /// counted in her body; false when it goes by the camera (SlotPos/SlotRot, in its parent's frame).</summary>
    public static bool SlotInWorld(out Vector3 pos, out Quaternion rot)
    {
        pos = _outWorldPos;
        rot = _outWorldRot;
        return _outInBody;
    }

    /// <summary>Where her body is measured from, in the weapons' frame: her eye in her view; in her body the weapons'
    /// own middle, which a turn of the camera doesn't move (so what's measured of her stays put).</summary>
    private static Vector3 Origin => _bodyFramed ? Vector3.zero : _eye;

    private static bool _driveBodyFramed;
    private static Quaternion _driveFrame = Quaternion.identity;

    /// <summary>
    /// Drive, after UseFrame: the poses kept from earlier frames (where a move started, the last one put out) are in the
    /// weapons' frame as it was then. Counted in her body they're turned with it, so they stay put on her when the
    /// camera (and so the weapons' frame) or her body turned since.
    /// </summary>
    private static void KeepOnBody()
    {
        bool keep = _bodyFramed && _driveBodyFramed;
        var turn = _frame * Quaternion.Inverse(_driveFrame);
        _driveBodyFramed = _bodyFramed;
        _driveFrame = _frame;
        if (!keep || Quaternion.Angle(turn, Quaternion.identity) < 0.01f) return;
        TurnKey(ref _last, turn);
        TurnKey(ref _from, turn);
        TurnKey(ref _strikeFrom, turn);
        TurnKey(ref _notoFrom, turn);
        TurnKey(ref _riseFrom, turn);
        TurnKey(ref _kGuardFrom, turn);
        TurnKey(ref _parryFrom, turn);
        TurnKey(ref _parryShown, turn);
        TurnKey(ref _spFrom, turn);
        TurnKey(ref _bounceAt, turn);
    }

    private static void TurnKey(ref Key k, Quaternion turn)
    {
        k.Slot = turn * k.Slot;
        k.Rot = turn * k.Rot;
    }

    // The sabre in the slot's own frame: blade direction, edge direction, where the hand holds it.
    private static IntPtr _axesFor;
    private static bool _axesFromGrip;
    private static Vector3 _bladeLocal = Vector3.up, _edgeLocal = Vector3.forward, _gripLocal;

    // The side that cuts (1.20.0, the user's wish: the Katana's sharp side leads its cuts): the Katana's model has its
    // sharp (thin) side on +z of its item space (Models\Katana), but the width measured in Axes is its flat there (its
    // round guard is about as wide as it is deep), so before 1.20.0 the flat led every cut. Its poses (ToKey) turn this
    // side the way they cut; the ready hold, the hands' grips (SwordFrame) and the guard keep _edgeLocal, so they look
    // as the user set them. For other sabres it is _edgeLocal.
    private static Vector3 _cutEdgeLocal = Vector3.forward;

    /// <summary>
    /// The sword's own frame in the weapon slot's frame: Y along the blade toward the tip, Z toward the edge, X across
    /// the flat (KatanaHands counts the grip in it).
    /// </summary>
    internal static Quaternion SwordFrame
    {
        get
        {
            var edge = Vector3.ProjectOnPlane(_edgeLocal, _bladeLocal);
            if (edge.sqrMagnitude < 1e-6f) edge = Vector3.ProjectOnPlane(Vector3.forward, _bladeLocal);
            return edge.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(edge.normalized, _bladeLocal);
        }
    }

    /// <summary>Where her right hand holds the sword (slot frame): the measured grip, slid along the Katana's hilt.</summary>
    private static Vector3 GripLocalNow => Block.KatanaInHand ? _gripLocal + KatanaHands.RightOffsetInSlot : _gripLocal;

    public static void Reset()
    {
        ReverseGrip = 0f;
        _step = -1;
        _winding = _swinging = _attacking = _stab = _selected = false;
        _haveLast = false;
        _lastEnd = -100f;
        _queue = 0f;
        _inControl = _woundUp = false;
        _follow = _ownRec = false;
        _noto = false;
        _kGuard = false;
        _settleStep = -1;
        _sPhase = StabPhase.None;
        _bounce = Bounce.None;
        Driving = LetGo = false;
        Down = 0f;
    }

    public static Poses Read(meleeWeapon m) => new()
    {
        Pos = m.defaultPosition, Euler = m.defaultEuler,
        StartPos = m.swingStartPosition, StartEuler = m.swingStartEuler,
        EndPos = m.swingEndPosition, EndEuler = m.swingEndEuler,
    };

    public static void Write(meleeWeapon m, in Poses p)
    {
        m.defaultPosition = p.Pos;
        m.defaultEuler = p.Euler;
        m.swingStartPosition = p.StartPos;
        m.swingStartEuler = p.StartEuler;
        m.swingEndPosition = p.EndPos;
        m.swingEndEuler = p.EndEuler;
    }

    /// <summary>The weapon slot's position while nothing is driving it (called before CameraPivot.Update).</summary>
    public static void ObserveRest(Vector3 slotLocal)
    {
        _restSlot = _haveRest ? Vector3.Lerp(_restSlot, slotLocal, 0.2f) : slotLocal;
        _haveRest = true;
    }

    /// <summary>
    /// Swing.cs, before it turns her: where her spine and shoulders are, in her view (1.5.8: her hips, chest and upper chest
    /// too, and how high her hips are above her feet, for the Sabre's stab).
    /// </summary>
    public static void ObserveBody(Transform pivot, Vector3 spineWorld, Vector3 shoulderWorld, Vector3 leftShoulderWorld,
                                   Vector3 rightWorld, Vector3 hipsWorld, Vector3 chestWorld, Vector3 upperWorld, float hipHeight)
    {
        if (!Util.Alive(pivot)) return;
        UseFrame(pivot);
        var toView = Quaternion.Inverse(_frame); // (her view, or her body: UseFrame)
        var inv = Quaternion.Inverse(pivot.rotation);
        var origin = Origin;
        var spine = toView * (pivot.InverseTransformPoint(spineWorld) - origin);
        var shoulder = toView * (pivot.InverseTransformPoint(shoulderWorld) - origin);
        // (Straight to it when the frame changed: the numbers before were counted in the other one.)
        float k = _haveBody && _observedBodyFramed == _bodyFramed ? 1f - Mathf.Exp(-Time.unscaledDeltaTime * 15f) : 1f;
        _observedBodyFramed = _bodyFramed;
        _spineV = Vector3.Lerp(_spineV, spine, k);
        _shoulderV = Vector3.Lerp(_shoulderV, shoulder, k);
        var shoulderL = toView * (pivot.InverseTransformPoint(leftShoulderWorld) - origin);
        _shoulderLV = Vector3.Lerp(_shoulderLV, shoulderL, k);
        _hipsV = Vector3.Lerp(_hipsV, toView * (pivot.InverseTransformPoint(hipsWorld) - origin), k);
        _chestV = Vector3.Lerp(_chestV, toView * (pivot.InverseTransformPoint(chestWorld) - origin), k);
        _upperV = Vector3.Lerp(_upperV, toView * (pivot.InverseTransformPoint(upperWorld) - origin), k);
        _hipHeight = Mathf.Lerp(_hipHeight, hipHeight, k);
        _upV = (toView * (inv * Vector3.up)).normalized;
        var right = toView * (inv * rightWorld);
        _rightV = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
        // How far her chest is already turned from her view (in third person she doesn't always face it).
        var across = Vector3.ProjectOnPlane(shoulder - shoulderL, _upV);
        if (across.sqrMagnitude > 1e-4f)
        {
            float yaw = Math.Clamp(Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.right, _upV), across, _upV), -80f, 80f);
            _chestYaw = _haveBody ? Mathf.Lerp(_chestYaw, yaw, k) : yaw;
        }
        _haveBody = true;
        if (!_loggedBody && _haveEye)
        {
            _loggedBody = true;
            Plugin.L.LogInfo($"Combo: {(_bodyFramed ? "from her body" : "in her view")}, spine {V(spine)}, right shoulder {V(shoulder)}, up {V(_upV)}, " +
                             $"chest turned {_chestYaw:F0} deg from the view.");
        }
    }

    /// <summary>
    /// Called right before CameraPivot.Update. Tracks the attack phases every frame; when a combo pose should be
    /// shown (and <paramref name="allowed"/>), returns the pose to write into all three pose fields.
    /// </summary>
    public static bool Drive(CameraPivot cp, meleeWeapon melee, in Poses orig, bool allowed, out Vector3 pos, out Vector3 euler)
    {
        pos = default;
        euler = default;
        _letBefore = Driving ? Letting : 1f;
        Letting = 0f;
        Driving = false;
        _outInBody = false;
        Spin = 0f;
        SpecialCutting = false;
        _inControl = false;
        _holdFrame = Time.frameCount;
        var s = Refs.Shooter;
        var sabre = Block.DrawnSabre();
        bool ours = Plugin.Enabled.Value && Plugin.ComboEnabled.Value && Util.Alive(s)
                    && sabre is not null && sabre.Pointer == melee.Pointer;
        if (!ours)
        {
            if (_step >= 0 || _attacking || _winding) Reset();
            _bounce = Bounce.None;
            RestoreSpeed();
            return false;
        }
        CutSpeed(melee);
        _gameEuler = orig.Euler;
        _gameStart = orig.StartEuler;
        _gamePart = Mathf.Clamp01(cp.swingStrength);
        if (!Block.Blocking || !Block.KatanaInHand) _kGuard = false; // (the next guard rises from where the sword is)
        if (Block.Blocking) Down = 0f;

        var slotT = cp.WeaponSlot;
        if (Util.Alive(slotT))
        {
            WatchEye(cp, slotT.parent);
            Axes(melee, slotT, orig);
        }
        ViewShift(cp);
        _firstPerson = cp.isInFirstPerson;
        _outPivot = Util.Alive(slotT) ? slotT.parent : null;
        UseFrame(_outPivot); // (her view, or her body for the Katana: 1.18.2)
        KeepOnBody();
        // The Katana editor has the hold open: out of the sheath (or not put back), held ready until it closes.
        if (HoldEditing && Block.KatanaInHand)
        {
            _noto = false;
            if (Iai.Sheathed) Iai.Draw("the Melee editor");
            _lastEnd = Time.time; // (closed, she holds it ready the usual 2 seconds, then puts it away)
        }
        // The Sabre editor (KatanaEditor, 1.26.0; the Stalingrad's and the hook's 1.29.0): the picked pose of a move
        // (or it replayed). The guard and the carry are shown by Block and Carry themselves (the guard held up while
        // it's picked), the hook at rest as the game holds it.
        if (EditAttack >= SabreSlash1 && !KatanaPosed(EditAttack) && KatanaMoves.InHand(EditAttack))
        {
            _haveLast = false;
            if (!KatanaMoves.HasKeys(EditAttack)) return false;
            var edited = EditPose(Home(orig));
            if (_editDown > 0f && (LetGo || LetDown(_editDown))) return false; // (1.5.8: a replay's end, as in the game)
            if (EditAttack == SabreStab) StabEdited(edited, cp.WeaponSlot.parent.rotation * _eyeRot); // (1.5.8)
            return Output(edited, orig, out pos, out euler);
        }
        // The attack editor (KatanaEditor): the sword out, in the picked pose of the picked attack (or the cut replayed).
        if (EditAttack >= 0 && Block.KatanaInHand)
        {
            _noto = false;
            _lastEnd = Time.time;
            // The sheathed idle: in its sheath, her hands free (Swing.IdleHands), the combo not driving.
            if (EditAttack == KatanaMoves.Idle || EditAttack == KatanaMoves.Stowed)
            {
                if (!Iai.Sheathed) Iai.Sheathe(SettleTime);
                _haveLast = false;
                return false;
            }
            if (Iai.Sheathed) Iai.Draw("the attack editor");
            // The ready hold and the grip: held ready.
            var shown = EditAttack >= EditMoves && !KatanaPosed(EditAttack) ? Home(orig) : EditPose(Home(orig)); // (1.43.0: the guard posed, 1.5.8: its parries)
            _last = shown;
            _haveLast = true;
            return Output(shown, orig, out pos, out euler);
        }

        // (1.5.8) Her attack has bounced off somebody's guard.
        if (BouncePose(orig, s, melee, out var bouncePose))
        {
            _last = bouncePose;
            _haveLast = true;
            return Output(bouncePose, orig, out pos, out euler);
        }

        // A right-click special (Special: the Katana's dash cut, a two-handed sword's spin cut) has its own poses.
        if (SpecialPose(orig, out var specialPose))
        {
            _last = specialPose;
            _haveLast = true;
            return Output(specialPose, orig, out pos, out euler);
        }

        // A perfect parry plays its own swing, over whatever else (the guard included).
        if (ParrySwing(orig, out var parryPose))
        {
            // The Katana carries on from where the swing is (back in its guard, a cut, or putting it away).
            bool katana = Block.KatanaInHand;
            _haveLast = katana;
            if (katana)
            {
                _last = parryPose;
                _kGuardT = 1f; // (the swing ends in the guard: no rising into it again)
            }
            return Output(parryPose, orig, out pos, out euler);
        }
        // So does the hook's cord: her arm while she swings the hook, throws it and yanks the catch in.
        if (HookArm(orig, out var hookPose))
        {
            _haveLast = false;
            return Output(hookPose, orig, out pos, out euler);
        }

        bool attack = s.meleeAttack, swinging = s.isSwinging;
        float strength = s.swingStrength, timer = s.swingTimer;
        bool click = Attack.ClickMode;
        // (1.5.8) Her arm is on its way down, or down: what's left of the game's own swing isn't shown any more, and the next
        // click winds up at once (the game takes it once its swing is over).
        bool begins = swinging && !_swinging, down = LetGo && !begins;
        // (1.5.8) Clicked as the guard of the Sabre or the Sword of Stalingrad comes down (the block key just let go): the cut
        // goes on from there. (The guard was shown until it was down, and the sword jumped into the middle of the cut.)
        bool riposte = !down && !allowed && !Block.Blocking && attack && !s.stab && (Block.SabreInHand || Block.TwoHandedDrawn);
        if (riposte) allowed = true;
        bool gameReady = !swinging && !attack && timer <= 0f && !_follow && !_ownRec;
        // (1.5.8) The Sword of Stalingrad on its way back from a guard raised in the middle of a cut: the next click winds up
        // from there at once too, in what's left of the game's recovery, and the combo goes on (the block ended that cut).
        bool lowering = Block.TwoHandedDrawn && !Block.Blocking && Time.frameCount - _coverFrame <= 1;
        // Winding up: holding attack (ChargedAttacks), or a click waiting while the wind-up plays.
        bool winding = click ? Attack.Queued && (gameReady || ((down || lowering || _winding) && !swinging && !s.stab)) && allowed : !attack && strength > 0.0501f;
        // Game time: the game's swing and recovery slow down with the world (the reflex augmentation's slow
        // motion), so the wind-up, the combo window and the rest go with them.
        float now = Time.time, dt = Time.deltaTime;
        var rest = Home(orig);
        var current = _haveLast ? _last : riposte && Lowered(out var lowered) ? lowered : rest;

        // (1.5.8) Clicked again while the wind-up already plays in the game's recovery: that click replaces the waiting one, and
        // the wind-up is for it now. (She stayed wound up, and neither of the two struck.)
        if (winding && _winding) _windFor = Attack.QueuedAt;

        // Recovery over (noted first: a waiting click starts its wind-up this same frame and must see it).
        if (!attack && _attacking && !_follow && !_ownRec) _lastEnd = now;
        if (winding && !_winding) // a new attack: the next hit of the combo, or the first
        {
            // Lowered in the carry: the wind-up starts from the sabre as it is shown there, not from the game's
            // raised pose underneath.
            bool fromCarry = Carry.LastCarry(out var carryPos, out var carryRot);
            if (fromCarry) current = AsShown(out var carried) ? carried : new Key { Slot = carryPos, Rot = carryRot };
            float up = fromCarry ? Swing.Over : 0f; // (1.5.8: only just let down from the last move: not all the way up again)
            // (1.5.8) A chain keeps its rhythm, however far down her arm is already: as quick as out of the game's hold.
            float quick = !fromCarry && !Carry.Takes ? 0f : attack ? 1f : Math.Max(up, 1f - Mathf.Clamp01((now - _lastEnd - 0.13f) / 0.15f));
            if (click) s.stab = false; // (still set from the Sabre's last stab: this one is a cut)
            // (Clicked before the big sword's guard was down: the cut comes as soon as the game can, however far the wind-up is.)
            bool through = Block.TwoHandedDrawn && (riposte || (lowering && _woundUp && _windFor == Attack.QueuedAt));
            if (lowering && attack) _lastEnd = now;
            Select(s, now, current);
            _settleStep = -1; // (a new cut: no more settling)
            _windT = 0f;
            _windSide = default;
            _woundUp = through && _step != PlungeStep;
            if (_step >= 0)
            {
                // From far away the full wind-up; already near the wind-up pose (a chained hit) a short one. The
                // first hit from standing draws the arm all the way up and across, so it takes longer.
                float angle = Quaternion.Angle(current.Rot, Build(_step).Wind.Rot);
                float full = _step == PlungeStep ? PlungeWindUp * Plugin.Speed // a fixed short wind-up in the air
                           : _step == HeavyStep ? HeavyWindUp
                           : _step == DrawStep ? DrawWindUp
                           // (The Katana's step 0 is its attack 2, which only ever follows attack 1: no first wind-up.)
                           : fromCarry || (_step == 0 && !(_chained && Block.KatanaInHand))
                               ? Mathf.Lerp(Math.Max(Plugin.WindUpTime.Value, Plugin.FirstWindUpTime.Value), Plugin.WindUpTime.Value, quick)
                               : Plugin.WindUpTime.Value;
                _windTime = Math.Max(0.01f, full) * Math.Clamp(angle / 90f, fromCarry ? Mathf.Lerp(1f, 0.25f, up) : 0.25f, 1f) / Plugin.Speed;
                if (lowering && attack)
                {
                    // (The big sword out of its guard: wound up when she would be in a chain, on the way there until the game's
                    // recovery is over, the rest of it then.)
                    float left = timer / (3f * Plugin.Speed);
                    _windTime = left + full * Math.Clamp(angle / 90f * (1f - left / 0.1f), 0.25f, 1f) / Plugin.Speed;
                }
            }
        }
        if (swinging && !_swinging) // the strike starts
        {
            if (!_haveLast && !riposte && AsShown(out var shownNow)) current = shownNow; // (1.5.8: out of a parry: from where it is)
            if (!_selected) Select(s, now, current); // a quick tap (ChargedAttacks) never showed a wind-up
            _from = current;
            _strikeFrom = current;
            _woundUp = false;
            _follow = _ownRec = false;
            _coverFrame = -10; // (a cut of its own: no more on the way into or out of the guard)
            // (1.5.8) Begun under a parry's swing: drawn from its start all the same.
            if (timer > 0.25f && !_stab && _step >= 0 && Block.SabreInHand)
            {
                _follow = true;
                _followT = 0f;
            }
            _cutTime = click && Plugin.CutTime.Value > 0.01f
                ? (_step == PlungeStep ? PlungeCut : _step == DrawStep ? DrawCut / Plugin.Speed : Plugin.CutTime.Value / Plugin.Speed)
                : 1f / Math.Max(0.1f, (1f + s.swingMultiplier) * Math.Max(0.1f, melee.SwingSpeed));
            // The Katana leaves its sheath as the cut starts (the draw cut; any cut, should it start in the sheath).
            if (Iai.Sheathed) Iai.Draw(_step == DrawStep ? "the draw cut" : "a cut");
            if (!_stab && _step == PlungeStep)
            {
                _slammed = false;
                if (click && !Plunge.Landed)
                    Plugin.L.LogWarning($"Jump attack: the cut started before she landed ({Plunge.Describe()}).");
                if (!click) Plunge.Drop(); // held attacks (ChargedAttacks): no waiting, down at once
            }
            if (_stab && _stabLogs++ < 15)
                Plugin.L.LogInfo($"Sabre stab: charged {s.swingMultiplier:P0}, " +
                                 (melee.isStabbing ? "enough to run through and to stick in a wall." : "a light one."));
            if (!_stab && _step >= 0)
            {
                if (Plugin.LogHits.Value)
                    Plugin.L.LogInfo($"Combo hit {_step + 1}: {(_step < HitNames.Length ? HitNames[_step] : "?")}" +
                                     (Math.Abs(Time.timeScale - 1f) > 0.01f ? $" (time x{Time.timeScale:F2})." : "."));
            }
        }
        // Strike over (or cut short by a hit): the recovery starts. (1.5.8: not if the next click's wind-up has just begun, out of
        // a block: the cut that is over would be carried on instead, and the sword jumped back into it.)
        if (attack && !swinging && _swinging && !_follow && !winding)
        {
            if (timer < 0.95f && _step >= 0 && !_stab && Plugin.FullSwing.Value)
            {
                // Cut short by what it hit: the sabre carries on through to the end of the cut anyway.
                _follow = true;
                _followT = Math.Max(0f, timer);
            }
            else
            {
                _from = current;
                _recoverFrom = Math.Max(0.05f, timer);
                if (!_stab) RiseEnded(now);
                if (!_stab) SettleEnded(now);
            }
        }
        if (!attack && !winding) _selected = false;
        _winding = winding;
        _swinging = swinging;
        _attacking = attack;
        if (click && !attack) _stab = false; // (the Sabre's stab is over)

        // A click is held back from the game until its wind-up has played (the game strikes the moment it sees
        // the click, which is often earlier in the frame than this).
        _inControl = click && allowed;
        if (click && winding && _step >= 0)
        {
            _windT = Math.Min(1f, _windT + dt / _windTime);
            if (_windT >= 1f)
            {
                // The jump attack holds the sword up while she's driven down; the cut waits for the landing.
                if (_step == PlungeStep)
                {
                    Plunge.Drop();
                    _woundUp = Plunge.Landed;
                }
                else _woundUp = true;
            }
        }

        // The Sabre's stab, from its charge until she's back from it: both hands on the hilt, the lunge (ComboStab).
        // (Hanging from a ledge: the game's own.)
        bool free = Util.Alive(Refs.Movement) && !Refs.Movement.LedgeGrab;
        if (StabPose(click && allowed && free, winding, s, rest, dt, out var stabPose))
        {
            _woundUp = false; // (a click made meanwhile winds up once the stab is over)
            _follow = _ownRec = false;
            _settleStep = -1;
            _last = stabPose;
            _haveLast = true;
            return Output(stabPose, orig, out pos, out euler);
        }

        bool held = AttackHeld(s);
        _queue = Mathf.MoveTowards(_queue, held ? 1f : 0f, dt / 0.1f);


        // A knife at rest: held in its guard, low in front of her (the pose eases there from wherever it is).
        if (Plugin.KnifeIdlePose.Value && Block.KnifeDrawn && allowed && !_stab && !winding && !swinging && !attack && !_follow && !_ownRec
            && !(_haveLast && held && now - _lastEnd < 0.3f))
        {
            var idle = ToKey(KnifeIdle, 0, 0);
            var idleFrom = _haveLast ? _last : rest;
            var idlePose = Blend(idleFrom, idle, 1f - Mathf.Exp(-dt * 12f));
            ReverseGrip = Plugin.KnifeReverseGrip.Value ? 1f : 0f;
            _last = idlePose;
            _haveLast = true;
            return Output(idlePose, orig, out pos, out euler);
        }

        // The Katana back into its sheath once she has stopped attacking (Iai).
        bool stopped = allowed && !_stab && !winding && !swinging && !attack && !_follow && !_ownRec && !held && !Attack.FireHeld;
        if (Noto(stopped, rest, now, dt, out var notoPose))
        {
            _last = notoPose;
            _haveLast = true;
            return Output(notoPose, orig, out pos, out euler);
        }
        // Until then the Katana is held ready (its ready stance: Home); from the guard it comes down there smoothly,
        // after attack 1 slowly, once its finish has been held a moment (RiseFinish).
        if (stopped && Block.KatanaInHand && !Iai.Sheathed)
        {
            // (In the editor at once: every change shows, even with the game's time stopped.)
            var ready = !_haveLast || HoldEditing ? rest
                      : RiseFinish(now, rest, out var finish) ? finish
                      : Blend(_last, rest, 1f - Mathf.Exp(-dt * 8f));
            _haveLast = true;
            _last = ready;
            return Output(ready, orig, out pos, out euler);
        }

        // (1.5.8) The block key in the middle of a cut, or the Sabre at her side: over into her guard from there.
        if (!winding && CutToGuard(s, !allowed && (Block.Blocking || Block.GuardRaised > 0f), out var coverPose))
        {
            if (_follow || _ownRec) _lastEnd = now;
            _follow = _ownRec = false;
            _settleStep = -1;
            if (!allowed && Block.TwoHandedDrawn) // (as in the guard itself, below)
            {
                _woundUp = true;
                _windFor = Attack.QueuedAt;
            }
            _last = coverPose;
            _haveLast = true;
            return Output(coverPose, orig, out pos, out euler);
        }
        // Let down: the carry has the sabre, until something else begins.
        if (LetGo && !begins && !winding)
        {
            _woundUp = _follow = _ownRec = _haveLast = false;
            _settleStep = -1;
            return false;
        }

        if (!allowed || _stab || _step < 0)
        {
            _woundUp = true; // nothing to wind up: let the game strike
            _windFor = Attack.QueuedAt;
            if (_follow || _ownRec) _lastEnd = now;
            _follow = _ownRec = false;
            _settleStep = -1; // (the guard or a stab ends the Sabre's settle)
            // The Katana's guard: a pose of the combo's own (the block key is all that holds the combo back for it).
            if (!allowed && KatanaGuard(rest, now, out var guardPose))
            {
                _last = guardPose;
                _haveLast = true;
                return Output(guardPose, orig, out pos, out euler);
            }
            _haveLast = false;
            return false;
        }

        Key pose;
        if (_follow)
        {
            _followT += dt / Math.Max(0.02f, _cutTime);
            if (_followT >= 1f)
            {
                _follow = false;
                _ownRec = true;
                _ownRecT = 0f;
                _from = Strike(_strikeFrom, Build(_step), 1f);
                RiseEnded(now);
                SettleEnded(now);
            }
        }
        // (1.5.8) The cut's end held as long as it settles, and no other attack wanted: straight down from there.
        if (!winding && !swinging && !_follow && !held && (attack || _ownRec || SabreSettling(now)) && SettleHeld(now)
            && LetDown(DownAfterCut(_settleStep)))
        {
            _lastEnd = now;
            _ownRec = false;
            _settleStep = -1;
            return false;
        }
        // Attack 1 holds its finish through the recovery unless the next cut is wanted (RiseFinish goes on from there).
        bool rise = _step == DrawStep && Block.KatanaInHand;
        if (_follow)
        {
            pose = CutPose(_strikeFrom, Build(_step), _followT);
        }
        else if (_ownRec) // the recovery after a cut that was carried on (the game's own has run meanwhile)
        {
            _ownRecT = Math.Min(1f, _ownRecT + dt * Plugin.Speed / RecoverTime);
            var target = Blend(rise ? _from : SettleBase(now, rest), Build(NextStep(_step)).Wind, _queue, ref _nextSide);
            pose = BackFrom(target, held, Ease(rise ? Math.Min(1f, (1f - _ownRecT) / 0.6f) : 1f - _ownRecT));
            if (_ownRecT >= 1f)
            {
                _ownRec = false;
                _lastEnd = now;
            }
        }
        else if (winding)
        {
            float w = click ? _windT : Math.Clamp((strength - 0.05f) / Math.Max(0.01f, Plugin.WindUpTime.Value), 0f, 1f);
            pose = Blend(_from, Build(_step).Wind, Ease(w), ref _windSide);
        }
        else if (swinging)
        {
            pose = CutPose(_strikeFrom, Build(_step), Math.Clamp(timer, 0f, 1f));
        }
        else if (attack) // recovery: swingTimer runs back to 0; with the next attack wanted, head for its wind-up
        {
            // (Attack 1: its finish held the first part of it even when the next cut follows.)
            var target = Blend(rise ? _from : SettleBase(now, rest), Build(NextStep(_step)).Wind, _queue, ref _nextSide);
            float back = Math.Clamp(timer / _recoverFrom, 0f, 1f);
            pose = BackFrom(target, held, Ease(rise ? Math.Min(1f, back / 0.6f) : back));
        }
        else if (_haveLast && held && now - _lastEnd < 0.3f)
        {
            pose = _last; // between hits with the next attack wanted: wait there until it starts
        }
        else if (SabreSettling(now))
        {
            pose = SettlePose(now, rest); // (1.39.0) the Sabre's cut settles: its end held, then back
        }
        else
        {
            _haveLast = false;
            return false;
        }
        // The jump attack's blade meets the ground (most of the way down the cut): the slam.
        if (_step == PlungeStep && !_stab && !_slammed
            && ((swinging && timer >= 0.7f) || (_follow && _followT >= 0.7f) || _ownRec))
        {
            _slammed = true;
            Plunge.Slam();
            Plunge.Done();
        }
        // A knife is held in a reverse grip throughout.
        ReverseGrip = Plugin.KnifeReverseGrip.Value && Block.KnifeDrawn ? 1f : 0f;
        _last = pose;
        _haveLast = true;
        return Output(pose, orig, out pos, out euler);
    }

    private static bool Output(in Key shownPose, in Poses orig, out Vector3 pos, out Vector3 euler)
    {
        var pose = Glued(shownPose); // (1.22.0: a pose switched "In the sheath")
        // (1.43.7) Going into the sheath: how deep, for Swing to put it onto the sheath as it hangs this frame.
        _outDepthOk = (_inSheathFrame == Time.frameCount || _guideFrame == Time.frameCount) && Block.KatanaInHand
                      && TipDepth(pose, out _outDepth);
        _outDepthFrame = Time.frameCount;
        Driving = true;
        LetGo = false;
        Down = 0f;
        SlotPos = pose.Slot;
        SlotRot = pose.Rot;
        Twist = pose.Twist;
        Lean = pose.Lean;
        Lunge = pose.Lunge;
        Dip = pose.Dip;
        Side = pose.Side;
        Bladed = pose.Bladed;
        ViewTurn = pose.ViewTurn;

        _curl = pose;
        _curlFrame = Time.frameCount;

        // Counted in her body: where it is in the world now, kept through the game's camera update (SlotInWorld).
        _outInBody = _bodyFramed && Util.Alive(_outPivot);
        if (_outInBody)
        {
            _outWorldPos = _outPivot.TransformPoint(pose.Slot);
            _outWorldRot = _outPivot.rotation * pose.Rot;
        }

        // The game puts the slot at base - pose position, and base - (rest pose position) is the rest slot.
        pos = orig.Pos - (pose.Slot - RestSlot());
        euler = pose.Rot.eulerAngles;
        return true;
    }

    /// <summary>
    /// The perfect-parry swing at this moment, if one is playing (ParryPath), back to the guard's place in front of her
    /// while blocking, else to the rest pose. (1.5.8) The Sabre and the Katana have two: a second parry soon after the first swings back
    /// the other way, the third is the first swing again, and so on; each starts from where the one before has the sabre.
    /// </summary>
    private static bool ParrySwing(in Poses orig, out Key pose)
    {
        pose = default;
        if (!Plugin.ParryFlick.Value) return false;
        bool katana = Block.KatanaInHand, sabre = !katana && Block.SabreInHand, two = katana || sabre;
        var rest = Home(orig);
        if (Parry.LastParry != _parryFor) // a new parry: it starts from where the sword is (the Katana's own guard)
        {
            float since = Parry.LastParry - _parryFor;
            _parryFor = Parry.LastParry;
            bool shown = two && Time.frameCount - _parryFrame <= 1;
            // (One more parry while she is still cutting: that swing goes on.)
            if (!shown || Parry.LastParry - _parryAt >= ParryIn + ParrySnap)
            {
                _parryFrom = shown ? _parryShown : two && _haveLast ? _last
                           : !sabre ? rest : AsShown(out var drawn) ? drawn : SabreGuardKey(Block.GuardRaised);
                _parryAt = Parry.LastParry;
                _parrySide = default;
                _parryLet = _letBefore;
                _parry2 = two && !_parry2 && since <= FollowUpWithin;
                if (_parry2 && _followUps++ < 5)
                    Plugin.L.LogInfo($"Combo: the follow-up parry, {since:0.00} s after the one before, from {(shown ? "its swing" : "the guard")}.");
            }
        }
        float t = Time.unscaledTime - _parryAt;
        if (t < 0f || t > ParryTotal) return false;
        // (1.5.8) Clicked meanwhile: the game strikes at once, and the cut goes on from where the parry has brought the sabre,
        // as soon as its swing is through. (That cut wasn't shown at all.)
        bool strikes = Refs.Shooter.isSwinging;
        if (two && !strikes) _swinging = false; // (a cut from before the parry is over)
        if (two && strikes && !_swinging && !Refs.Shooter.stab && !Block.Blocking && t >= ParryIn + ParrySnap)
        {
            _parryAt = -10f;
            return false;
        }
        // (1.5.8) Not blocking any more: straight down from where the swing ends.
        if (sabre && !Block.Blocking && t * ParrySpeedNow >= ParryOut(SecondParry) && LetDown(DownAfterParry))
        {
            _riposteUntil = _parryAt + ParryTotal;
            _parryAt = -10f;
            return false;
        }
        // (The Katana: the block key let go on the way back up into her guard: down from there, as out of the guard.)
        if (katana && !Block.Blocking && _parryUp)
        {
            _riposteUntil = _parryAt + ParryTotal;
            _parryAt = -10f;
            _parryUp = false;
            _lastEnd = Time.time;
            return false;
        }
        var home = sabre ? SabreGuardKey(Block.GuardRaised) // (her guard as far as it's up)
                 : !Block.Blocking ? rest : katana && !Iai.Sheathed ? KatanaGuardPose() : Blend(rest, ToKey(ParryKeysNow, 0, 0), 0.6f);
        // (1.5.8) The way back goes on from how it was shown last: letting go of the block key or pressing it again
        // under way (for the next parry) moves home, and from where the swing settled the blade would jump round to it.
        t *= ParrySpeedNow;
        float back = Ease(Mathf.Clamp01((t - ParryOut(SecondParry)) / ParryBack0));
        pose = two && _parryBack > 0f && back >= _parryBack ? ParryHome(SecondParry, _parryShown, home, _parryBack, back)
                                                              : ParryPath(SecondParry, _parryFrom, home, t);
        _parryBack = back;
        _parryUp = back > 0f && Block.Blocking;
        if (sabre) Letting = Math.Max(back, _parryLet * (1f - Ease(Mathf.Clamp01(t / (SecondParry ? Parry2In0 : ParryIn0)))));
        _parryShown = pose;
        _parryFrame = Time.frameCount;
        return true;
    }

    /// <summary>
    /// The parry swing (or the follow-up, the second one) t seconds in at its usual speed: into the contact pose, a
    /// fast sweep out to the side (through the sweep key, the hand arcing round her shoulder), a moment held out there,
    /// then back home (the follow-up round in front of her, over its way-back pose).
    /// </summary>
    private static Key ParryPath(bool second, in Key from, in Key home, float t)
    {
        var keys = second ? Parry2KeysNow : ParryKeysNow;
        float inTime = second ? Parry2In0 : ParryIn0, snap = second ? Parry2Snap0 : ParrySnap0;
        // (1.39.0, the user's wish) The Sabre's swing starts in its guard: its contact is the guard's pose (1.39.1: or a
        // pose of its own, made in the editor: ParryFromGuard off).
        bool guard = !second && ParryFromGuard && !Block.KatanaInHand && Block.SabreInHand;
        var contact = guard ? SabreGuardKey() : ToKey(keys, 0, 0);
        if (t < inTime) return Blend(from, contact, Ease(t / inTime), ref _parrySide);
        t -= inTime;
        var outKey = ToKey(keys, 0, 2);
        if (t < snap)
        {
            float u = 1f - t / snap, e = 1f - u * u * u; // fast out, easing in
            var sweep = ToKey(keys, 0, 1);
            return e < 0.45f ? Blend(contact, sweep, e / 0.45f) : Blend(sweep, outKey, (e - 0.45f) / 0.55f);
        }
        t -= snap;
        var settle = ToKey(keys, 0, 3);
        return t < ParryHold0 ? Blend(outKey, settle, Ease(t / ParryHold0))
                              : ParryHome(second, settle, home, 0f, Ease(Math.Min(1f, (t - ParryHold0) / ParryBack0)));
    }

    /// <summary>
    /// The parry swing's way back, from a pose that far (0..1) along it to further along: straight home, or the follow-up in
    /// a curve past its way-back pose.
    /// </summary>
    private static Key ParryHome(bool second, in Key at, in Key home, float from, float to)
    {
        float step = from < 1f ? (to - from) / (1f - from) : 1f; // (the part of what's left)
        if (!second) return Blend(at, home, step);
        var way = ToKey(Parry2KeysNow, 0, 4);
        if (from > 0f) way = Blend(way, home, from);
        return Blend(Blend(at, way, step), Blend(way, home, step), step);
    }

    /// <summary>Seconds until a parry swing's way back begins (at its usual speed).</summary>
    private static float ParryOut(bool second) => (second ? Parry2In0 + Parry2Snap0 : ParryIn0 + ParrySnap0) + ParryHold0;

    /// <summary>
    /// (1.39.0) The Sabre's guard as a pose, raised e of the way (1 = all the way): where Block puts the sabre (GuardSlot),
    /// turned round its length by its blade twist, as it sits in her hand there (Block.GuardGrip), and its fingers. The
    /// parry swing's contact.
    /// </summary>
    private static Key SabreGuardKey(float e = 1f)
    {
        GuardSlot(e, out var slot, out var rot);
        float twist = GuardTwist * e;
        if (twist != 0f)
        {
            var grip = slot + rot * GripLocalNow;
            rot = Quaternion.AngleAxis(twist, rot * _bladeLocal) * rot;
            slot = grip - rot * GripLocalNow;
        }
        var c = MoveCurl[SabreGuard - SabreSlash1][0];
        GuardInHand(e, out var gp, out var gt);
        return new Key
        {
            Slot = slot, Rot = rot,
            CurlR = c[0] * e, CurlR2 = c[1] * e, CurlL = c[2] * e, CurlL2 = c[3] * e,
            SGrip = gp, SGripTurn = gt,
        };
    }

    /// <summary>
    /// (1.39.2) How the Sabre sits in her hand in its guard, e of the way, as the pose's in-hand lines (Swing.Place): from
    /// her hand as the guard draws it (Block.GuardHand: the change from Carry's grip), else the editor's guard lines.
    /// </summary>
    private static void GuardInHand(float e, out Vector3 place, out Vector3 turn)
    {
        // (Noted while her arm didn't reach the grip, crouching or running, it says nothing: 1.5.8, her hand hopped at the end.)
        if (!Block.GuardHand(out var mPos, out var mRot) || !InHand(mPos, mRot, out place, out turn)
            || (place - Block.GuardGripPlace).sqrMagnitude > 0.0009f)
        {
            place = Block.GuardGripPlace;
            turn = Block.GuardGripTurn;
        }
        place *= e;
        turn *= e;
    }

    /// <summary>The weapon slot in her hand bone's frame as a pose's in-hand lines (moved and turned from Carry's grip).</summary>
    private static bool InHand(Vector3 pos, Quaternion rot, out Vector3 place, out Vector3 turn)
    {
        place = turn = Vector3.zero;
        if (!Carry.Grip(out var gPos, out var gRot)) return false;
        var sf = gRot * SwordFrame;
        var q = rot * Quaternion.Inverse(gRot);
        place = Quaternion.Inverse(sf) * (Quaternion.Inverse(q) * pos - gPos);
        var eu = (Quaternion.Inverse(sf) * q * sf).eulerAngles;
        turn = new Vector3(Wrap180(eu.x), Wrap180(eu.y), Wrap180(eu.z));
        return true;
    }

    /// <summary>
    /// (1.5.8) The Sabre (or the hook) as it was shown last frame out of the combo's hands: in the guard, in the carry, or on
    /// the way from one hold into another; her body as far as it's still turned. A move that starts goes on from there.
    /// </summary>
    private static bool AsShown(out Key key)
    {
        key = default;
        if (!Swing.LastShown(out var slot, out var rot, out var place, out var turn, out float twist, out float lean, out var weight,
                             out float viewTurn, out float straight)) return false;
        var c = MoveCurl[(Block.HookDrawn ? HookRest : Block.GuardRaised > 0.5f ? SabreGuard : SabreCarry) - SabreSlash1][0];
        var t = turn.eulerAngles;
        key = new Key
        {
            Slot = slot, Rot = rot, SGrip = place, SGripTurn = new Vector3(Wrap180(t.x), Wrap180(t.y), Wrap180(t.z)),
            Twist = twist, Lean = lean, Lunge = weight.x, Dip = weight.y, Side = weight.z, ViewTurn = viewTurn, Straight = straight,
            CurlR = c[0], CurlR2 = c[1], CurlL = c[2], CurlL2 = c[3],
        };
        return true;
    }

    /// <summary>(1.5.8) The sword in the guard Block shows, on its way down.</summary>
    private static bool Lowered(out Key key)
    {
        if (!Block.TwoHandedDrawn) return AsShown(out key);
        key = StalGuardKey(Block.GuardRaised);
        Knocked(ref key);
        return true;
    }

    // (1.5.8) Blocking out of a cut, or with the Sabre at her side: from there over into her guard, which Block shows from
    // then on. (The combo used to let go of it at once: it jumped round, and what was left of the game's own swing showed in
    // the guard; and from her side the sabre flipped over as the carry let go.) The block key let go meanwhile: down again.
    // The Sword of Stalingrad out of a cut the same way, back into its stance if the key is let go.
    private static Key _coverFrom;
    private static float _coverT, _coverTime = StabToGuard; // 0..1, and how long it takes (seconds)
    private static int _coverFrame = -10;        // the last frame it was shown in

    /// <summary>(1.5.8) The Sabre or the Sword of Stalingrad is on its way into its guard just now.</summary>
    internal static bool ToGuard => _coverFrame == Time.frameCount;

    /// <summary>(1.5.8) ... or was until last frame, or a cut begins out of the Sword of Stalingrad's guard.</summary>
    internal static bool NearGuard => Time.frameCount - _coverShown <= 1 || UpBlade > 0f;

    private static int _coverShown = -10; // the last frame it was shown in, whatever came after

    private static bool _coverUp;

    private static bool CutToGuard(PlayerShootScript s, bool blocked, out Key pose)
    {
        pose = default;
        bool stal = Block.TwoHandedDrawn;
        if (!stal && !Block.SabreInHand) return false;
        bool on = Time.frameCount - _coverFrame <= 1, up = Block.Blocking;
        if (on && !up && LetDown(Carry.OutOfGuard)) return false; // (straight down, not up into the game's hold first)
        Key carried = default;
        bool atSide = !on && up && !_haveLast && Carry.LastCarry(out _, out _) && AsShown(out carried);
        bool starts = on ? up != _coverUp : blocked && (_haveLast || atSide); // (up into the guard, or the key let go again: from where it is)
        if (!starts && (!on || (_coverT >= 1f && !s.isSwinging && !s.meleeAttack))) return false;
        var guard = stal ? StalGuardKey(up ? 1f : 0f) : SabreGuardKey(up ? 1f : 0f);
        if (starts)
        {
            _coverFrom = atSide ? carried : _last;
            _coverT = 0f;
            _coverSide = default;
            _coverUp = up;
            _coverLet = _letBefore;
            // (The big sword takes longer over a long way: it turns no faster than when her guard goes up from the stance.)
            _coverTime = StabToGuard * (stal ? Math.Max(1f, Quaternion.Angle(_coverFrom.Rot, guard.Rot) / 110f) : 1f);
        }
        _coverFrame = _coverShown = Time.frameCount;
        _coverT = Math.Min(1f, _coverT + Time.unscaledDeltaTime / _coverTime);
        pose = Straight(_coverFrom, guard, Ease(_coverT), true, ref _coverSide, stal); // (the big sword in an arc round her body)
        Knocked(ref pose);
        Letting = Mathf.Lerp(_coverLet, 1f, Ease(_coverT));
        return true;
    }

    /// <summary>
    /// (1.5.8) How far (0..1) her elbow is where the game has it, not the combo (Swing.Place): over to there on the way into
    /// the Sabre's guard, and from there as a parry starts. (It hopped, in first person her whole forearm swung over.)
    /// </summary>
    public static float Letting { get; private set; }
    private static float _letBefore = 1f, _coverLet, _parryLet; // last frame's (1 = the combo didn't have her arm), and where each started

    /// <summary>The knock of a blocked hit (Block.Kick) on a guard the combo shows.</summary>
    private static void Knocked(ref Key pose)
    {
        if (!Block.Kick(out var kickPos, out var kickEuler)) return;
        pose.Slot -= kickPos; // (pose space: the game subtracts pose positions from the slot)
        pose.Rot = Quaternion.Euler(pose.Rot.eulerAngles + kickEuler);
    }

    private static Vector3 _gameEuler, _gameStart; // the game's own turn of the weapon at rest and at its swing's start, this frame (Drive)
    private static float _gamePart;                // ... and how far it blends toward that start (0.05 at rest, never 0)

    /// <summary>
    /// (1.5.8) Where the game puts the slot in the Sabre's guard, before its blade twist: its hold moved and turned by
    /// GuardPlace / GuardTurn, blended toward its own swing's start as always (left out before, so the sabre hopped where a
    /// parry swing ended in the guard). The Sword of Stalingrad's: from its stance.
    /// </summary>
    private static void GuardSlot(float e, out Vector3 slot, out Quaternion rot)
    {
        bool stal = Block.TwoHandedDrawn;
        var place = stal ? Vector3.Lerp(Block.StalHoldPlace, Block.StalGuardPlace, e) : Block.GuardPlace * e;
        var turn = stal ? Vector3.Lerp(Block.StalHoldTurn, Block.StalGuardTurn, e) : Block.GuardTurn * e;
        slot = RestSlot() - place * (1f - _gamePart); // (the game puts the slot at its base minus the pose's place)
        rot = Quaternion.Euler(Vector3.Lerp(_gameEuler + turn, _gameStart, _gamePart));
    }

    /// <summary>
    /// (1.5.8) The Sword of Stalingrad's guard as a pose, raised e of the way from its stance: where Block puts the sword, her
    /// hands on it as Block.StalGrip has them (her left one up the blade), her elbows and fingers.
    /// </summary>
    private static Key StalGuardKey(float e)
    {
        GuardSlot(e, out var slot, out var rot);
        var c = MoveCurl[StalGuard - SabreSlash1][0];
        var key = new Key
        {
            Slot = slot, Rot = rot, UpBlade = e,
            CurlR = Vector3.Lerp(StalHoldCurl[0], c[0], e), CurlR2 = Vector3.Lerp(StalHoldCurl[1], c[1], e),
            CurlL = Vector3.Lerp(StalHoldCurl[2], c[2], e), CurlL2 = Vector3.Lerp(StalHoldCurl[3], c[3], e),
            Elbows = Vector3.Lerp(StalHoldElbows, StalGuardElbows, e),
        };
        // (Her right hand moved or turned on the hilt in the guard, in the Melee Editor: as the pose's in-hand lines.)
        if (Block.GuardMoves(false) && Carry.Grip(out var gPos, out var gRot))
        {
            var hand = Quaternion.Inverse(gRot);
            var at = hand * -gPos;
            Block.GuardHold(false, e, ref at, ref hand);
            InHand(Quaternion.Inverse(hand) * -at, Quaternion.Inverse(hand), out key.SGrip, out key.SGripTurn);
        }
        return key;
    }

    /// <summary>(1.5.8) How far her left hand is up the blade in this frame's pose (0..1).</summary>
    internal static float UpBlade => _curlFrame == Time.frameCount ? _curl.UpBlade : 0f;

    /// <summary>
    /// (1.5.8) The guard, e of the way up, takes the Sabre over from the combo (a parry swing or a stab let go of it last
    /// frame): the slot without the guard's blade twist, about her hand. The game follows on from where the slot was, and
    /// Block.GuardGrip turns it round again: with the twist still in it, the sabre hopped aside and slid back.
    /// </summary>
    public static void IntoGuard(Transform slot, float e)
    {
        if (Time.frameCount - _curlFrame != 1 || !Util.Alive(slot)) return;
        var rot = slot.localRotation;
        var grip = slot.localPosition + rot * GripLocalNow;
        slot.localPosition = grip - Quaternion.AngleAxis(-GuardTwist * e, rot * _bladeLocal) * rot * GripLocalNow;
    }

    /// <summary>
    /// (1.39.1) The Sabre's guard as a key of the parry swing (ToKey turned round), for the editor to show as the contact's
    /// lines and to start a contact of the user's own from: her hand where the guard has it (from her right shoulder, in
    /// her chest as the game turns it: the key's turn is the stance's, so ToKey turns her body no further), the blade
    /// where it points. Lines: the guard's fingers, the blade twist that gives its edge, and the sabre in her hand.
    /// </summary>
    private static void GuardAsContact(out BodyKey key, out Vector3[] lines)
    {
        GuardSlot(1f, out var slot, out var rot);
        var grip = slot + rot * GripLocalNow; // (the guard's twist turns the sabre round this)
        float w = GuardTwist;
        if (w != 0f) rot = Quaternion.AngleAxis(w, rot * _bladeLocal) * rot;
        var look = Quaternion.Inverse(_frame) * rot
                   * Quaternion.Inverse(Quaternion.AngleAxis(Plugin.EdgeRoll.Value, _bladeLocal))
                   * Quaternion.LookRotation(_cutEdgeLocal, _bladeLocal);
        var blade = look * Vector3.up;
        var edge = Vector3.ProjectOnPlane(ParryLead[1].Blade - ParryLead[0].Blade, blade); // (as ToKey leads it, 1.39.3)
        if (edge.sqrMagnitude < 1e-6f) edge = Vector3.ProjectOnPlane(Vector3.right, blade);
        float twist = Vector3.SignedAngle(edge, look * Vector3.forward, blade);
        float turn = Plugin.StanceNow + _chestYaw;
        var hand = Quaternion.Inverse(Quaternion.AngleAxis(turn, _upV))
                   * (Quaternion.Inverse(_frame) * (grip - Origin) - _shoulderV
                      - new Vector3(0f, Plugin.SlashHeight.Value, Plugin.SlashReach.Value));
        key = new BodyKey(turn, 0f, hand.x, hand.y, hand.z, blade.x, blade.y, blade.z, 0f, 0f, 0f);
        var g = MoveCurl[SabreGuard - SabreSlash1][0];
        lines = new Vector3[8];
        for (int i = 0; i < 4; i++) lines[i] = g[i];
        lines[4] = new Vector3(Wrap180(twist), 0f, 0f);
        GuardInHand(1f, out lines[6], out lines[7]); // (1.39.2: as the guard draws her hand)
    }

    private static BodyKey GuardContactKey()
    {
        GuardAsContact(out var key, out _);
        return key;
    }

    /// <summary>(1.39.1) The guard's lines as the parry contact's (MoveCurl lines: fingers, twist, elbow, sabre in hand).</summary>
    internal static Vector3[] GuardContactLines()
    {
        GuardAsContact(out _, out var lines);
        return lines;
    }

    /// <summary>(1.39.1) Makes the parry's contact a pose of its own (ParryKeys[0] and its lines), starting as the guard's.</summary>
    internal static void ContactFromGuard()
    {
        GuardAsContact(out var key, out var lines);
        ParryKeys[0] = key;
        var pc = MoveCurl[SabreParry - SabreSlash1][0];
        for (int i = 0; i < pc.Length && i < lines.Length; i++) pc[i] = lines[i];
        ParryFromGuard = false;
        Plugin.L.LogInfo($"Combo: parry contact made its own from the guard: hand {V(key.Hand)}, blade {V(key.Blade)}, turn {key.Twist:0.0}, twist {lines[4].x:0.0}.");
    }

    // (1.39.3, the user's wish) Which way a pose's edge leads comes from its neighbours' blades (ToKey); for the Sabre's
    // slashes and parry swing from the mod's own keys, so changing one pose in the editor doesn't turn the next.
    private static BodyKey[] LeadKeys(BodyKey[] keys) =>
        ReferenceEquals(keys, Hits) ? SabreDefaults : ReferenceEquals(keys, ParryKeys) ? ParryLead
        : ReferenceEquals(keys, Parry2Keys) ? Parry2Lead
        : ReferenceEquals(keys, KatanaParryKeys) ? KatanaParryLead : ReferenceEquals(keys, KatanaParry2Keys) ? KatanaParry2Lead : keys;

    private static float Wrap180(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        else if (a <= -180f) a += 360f;
        return a;
    }

    private static bool _parryUp; // the swing's on its way back up into the guard
    private static float _parryFor = -10f; // the last parry (Parry.LastParry) the swing knows of
    private static float _parryAt = -10f;  // when the swing under way (or the last one) began
    private static bool _parry2;           // ... it's the follow-up
    private static Key _parryFrom, _parryShown; // where it began, and how it was shown last
    private static float _parryBack;       // how much of its way back is done (0..1)
    private static int _parryFrame = -10, _followUps;

    // ------------------------------------------------------------------ the hook's cord (HookCord)

    // Her arm for the hook's cord, after the user's photos (2026-11-29). Body keys as for the hits: (turn, lean, hand
    // from the right shoulder xyz, blade direction xyz, lunge, dip, weight to the right), each with the way the
    // hidden hook's edge faces (which sets her wrist: palm down for the hold and the throw).
    //  - Hold ("how i want her to hold"): the arm reaching forward and a little out to the right, nearly straight,
    //    the hand low (about her waist) and relaxed, palm down; the hook spins from it.
    //  - Throw ("how i want her to throw"): swung up into a full stretch straight ahead at shoulder height, the hand
    //    open, palm down, leaning into it.
    //  - Yank (pulling the catch in): the hand pulled back by her right hip, elbow bent, leaning back.
    // (1.41.2: the Hook editor's "5 Charge" and "6 Throw")
    // (1.41.3: both as the user set them in the Hook editor, 2026-12-09)
    private static BodyKey HookHoldKey = new(10f, 2f, 0.2042f, -0.2591f, 0.3114f, -0.1086f, 0.1769f, 0.9782f, 0f, 0.02f, 0.02f);
    private static readonly BodyKey HookHoldDefault = HookHoldKey;
    private static readonly Vector3 HookHoldEdge = new(0f, -1f, 0.25f);
    private static BodyKey HookThrowKey = new(-5f, 7f, 0.0476f, 0.1199f, 0.7419f, -0.9621f, 0.1013f, 0.2532f, 0.1f, 0.03f, 0f);
    private static readonly BodyKey HookThrowDefault = HookThrowKey;
    private static readonly Vector3 HookThrowEdge = new(0f, -0.8f, 0.6f);
    private static readonly BodyKey HookYank = new(22f, -5f, 0.15f, -0.20f, 0.18f, 0.1f, 0.7f, 0.7f, -0.06f, 0.02f, 0.03f);
    private static readonly Vector3 HookYankEdge = new(0f, -0.7f, 0.7f);
    // How long each move takes to get there (seconds): into the hold, the throw's swing up, the yank.
    private const float HookToHold = 0.18f, HookToThrow = 0.12f, HookToYank = 0.2f;
    private const float HookHandCircle = 0.03f; // the hand circles with the hook while it spins (metres)

    private static HookCord.Arm _hookArm = HookCord.Arm.None;
    private static Key _hookFrom, _hookLast;
    private static bool _hookHaveLast;

    private static bool HookArm(in Poses orig, out Key pose)
    {
        pose = default;
        var arm = HookCord.ArmNow;
        if (arm == HookCord.Arm.None)
        {
            _hookArm = arm;
            _hookHaveLast = false;
            return false;
        }
        var rest = RestKey(orig);
        if (arm != _hookArm)
        {
            // From wherever the arm is: the last pose shown, else the low carry (the hook was down by her side).
            if (_hookHaveLast) _hookFrom = _hookLast;
            else if (Carry.LastCarry(out _, out _) && AsShown(out var carried)) _hookFrom = carried;
            else _hookFrom = rest;
            _hookArm = arm;
        }
        float t = HookCord.ArmTime;
        Key target;
        float time;
        switch (arm)
        {
            case HookCord.Arm.Hold:
            {
                // The hand circling with the hook (the same turn: forward over the top).
                var c = new Vector3(0f, Mathf.Cos(HookCord.SpinAngle), Mathf.Sin(HookCord.SpinAngle)) * HookHandCircle * HookCord.SpinAmount;
                var h = HookHoldKey;
                target = ToKey(new BodyKey(h.Twist, h.Lean, h.Hand.x + c.x, h.Hand.y + c.y, h.Hand.z + c.z,
                                           h.Blade.x, h.Blade.y, h.Blade.z, h.Lunge, h.Dip, h.Side), HookHoldEdge, HookCharge, 0);
                time = HookToHold;
                break;
            }
            case HookCord.Arm.Throw:
                target = ToKey(HookThrowKey, HookThrowEdge, HookThrow, 0);
                time = HookToThrow;
                break;
            case HookCord.Arm.Yank:
                target = ToKey(HookYank, HookYankEdge);
                time = HookToYank;
                break;
            default: // Back: home to the rest pose as the hook flies back (the carry takes it from there)
                target = rest;
                time = HookCord.ReturnSeconds;
                break;
        }
        float k = Math.Min(1f, t / Math.Max(0.01f, time));
        // The throw snaps up (fast out of the hold, easing at the stretch); the rest ease in and out.
        float e = arm == HookCord.Arm.Throw ? 1f - (1f - k) * (1f - k) * (1f - k) : Ease(k);
        pose = Blend(_hookFrom, target, e);
        _hookLast = pose;
        _hookHaveLast = true;
        return true;
    }

    // The sabre's own swing speed (put back when the combo lets go of it).
    private static meleeWeapon _sped;
    private static float _speed;

    /// <summary>
    /// The game's strike lasts 1 / ((1 + swingStrength) * SwingSpeed) seconds (0.13 s for the sabre at the clicked
    /// strength): too quick for a cut to read as one. While the combo drives the sabre its SwingSpeed is set so a
    /// clicked strike lasts CutTime (damage doesn't depend on it).
    /// </summary>
    private static void CutSpeed(meleeWeapon melee)
    {
        if (!Attack.ClickMode || Plugin.CutTime.Value <= 0.01f)
        {
            RestoreSpeed();
            return;
        }
        if (_sped is null || !Util.Alive(_sped) || _sped.Pointer != melee.Pointer)
        {
            RestoreSpeed();
            _sped = melee;
            _speed = melee.SwingSpeed;
            Plugin.L.LogInfo($"Combo: the sabre's own swing speed is {_speed:F2}.");
        }
        if (Attack.Stabbing) // the Sabre's stab: the strike lasts as long as its dash
        {
            melee.SwingSpeed = StabDash.SwingSpeed(Refs.Shooter);
            return;
        }
        float strength = Math.Clamp(Plugin.ClickStrength.Value, 0.05f, 1f);
        float cut = _step == PlungeStep ? PlungeCut : _step == DrawStep ? DrawCut / Plugin.Speed : Plugin.CutTime.Value / Plugin.Speed;
        melee.SwingSpeed = 1f / (cut * (1f + strength));
    }

    public static void RestoreSpeed()
    {
        if (_sped is not null && Util.Alive(_sped)) _sped.SwingSpeed = _speed;
        _sped = null;
    }

    private static int _floorLogged, _contactLogs;

    /// <summary>
    /// The sabre strikes through its own physics body (meleeWeapon.attachedRb on a joint), which can swing lower
    /// than the blade you see, so low cuts scraped the floor: stone sparks, a chop sound, and the cut counted as a
    /// hit. Contacts of the drawn sabre with a surface facing up that can't be hurt (no HealthScript, no physics
    /// body of its own) are left out.
    /// </summary>
    public static bool IgnoreHit(meleeWeapon melee, Collision collision)
    {
        if (!Plugin.Enabled.Value || collision is null || !Util.Alive(melee)) return false;
        var sabre = Block.DrawnSabre();
        if (sabre is null || sabre.Pointer != melee.Pointer) return false;
        if (Plugin.LogHits.Value && _contactLogs < 40 && collision.contactCount > 0)
        {
            _contactLogs++;
            var c = collision.GetContact(0);
            float along = (c.point - sabre.transform.position).magnitude;
            var hs = Util.Alive(collision.collider) ? collision.collider.GetComponentInParent<HealthScript>() : null;
            if (Util.Alive(hs) && Util.Alive(Refs.Health) && hs.Pointer == Refs.Health.Pointer) _contactLogs--; // her own body
            else Plugin.L.LogInfo($"Sabre contact: '{(Util.Alive(collision.collider) ? collision.collider.name : "?")}' " +
                             $"{along:F2} m from the hilt, {(Util.Alive(hs) ? "can be hurt" : "can't be hurt")}, " +
                             $"touched {melee.objectsTouched} so far this strike, sharp {Util.Alive(melee.attachedRb) && melee.attachedRb.detectCollisions}.");
        }
        if (GameStab) return false; // the Sabre's stab: every contact is the game's
        if (collision.contactCount <= 0 || Util.Alive(collision.rigidbody)) return false;
        var other = collision.collider;
        if (!Util.Alive(other) || Util.Alive(other.GetComponentInParent<HealthScript>())) return false;
        var normal = collision.GetContact(0).normal;
        if (Math.Abs(normal.y) < 0.6f) return false; // a wall or a slope: counts as before
        if (_floorLogged < 3)
        {
            _floorLogged++;
            Plugin.L.LogInfo($"Sabre touched the floor ('{other.name}'): ignored.");
        }
        return true;
    }

    /// <summary>
    /// PlayerShootScript.FixedUpdate postfix: the game recovers from a strike at a fixed rate (swingTimer -= 3 per
    /// second); AttackSpeed speeds that up or slows it down too.
    /// </summary>
    public static void AfterShooterFixedUpdate(PlayerShootScript s)
    {
        float speed = Plugin.Speed;
        if (Math.Abs(speed - 1f) < 0.001f || !Plugin.Enabled.Value || !Attack.ClickMode) return;
        if (!s.meleeAttack || s.isSwinging || s.swingTimer <= 0f || s.stab) return; // (a stab recovers at the game's rate)
        var sabre = Block.DrawnSabre();
        if (sabre is null) return;
        s.swingTimer -= 3f * Time.fixedDeltaTime * (speed - 1f); // below 0 the game ends the recovery next step
    }

    /// <summary>Picks the hit for a new attack: the next one if the last hit ended recently, else the first.</summary>
    private static void Select(PlayerShootScript s, float now, Key current)
    {
        _stab = s.stab; // right-click stabs (RightClickStab) keep the game's own motion and restart the combo
        // (While attack 1's finish is held or on its way back the combo goes on too.)
        _chained = _step >= 0 && (now - _lastEnd <= Plugin.ComboWindow.Value || RiseFinishing(now) || SabreSettling(now));
        int next = _chained ? NextStep(_step) : FirstStep;
        _drawCut = false;
        if (Block.TwoHandedDrawn && !s.stab && Plunge.InAir) // the jump attack
        {
            next = PlungeStep;
            Plunge.Arm();
        }
        else Plunge.Reset(); // a jump attack that never came down is over
        if (Plugin.KnifeHeavy.Value && Block.KnifeDrawn && Attack.HeavyQueued) next = HeavyStep; // a knife's right click
        // The Katana in its sheath: the draw cut. A new attack ends putting it away (it's still drawn then).
        if (Block.KatanaInHand)
        {
            if (Iai.Sheathed)
            {
                next = DrawStep;
                _drawCut = !s.stab;
            }
            _noto = false;
            Iai.EndSettle();
        }
        if (Plugin.LogHits.Value && _step >= 0 && NextStep(_step) != FirstStep && next == FirstStep)
            Plugin.L.LogInfo($"Combo starts over: the next attack came {now - _lastEnd:F2} s (game time) after the last " +
                             $"hit (ComboWindow {Plugin.ComboWindow.Value:F2} s).");
        _step = _stab ? -1 : next;
        _selected = true;
        _windFor = Attack.QueuedAt;
        _from = current;
    }

    // ------------------------------------------------------------------ her view and the sabre's axes

    // How far the game holds its weapons from their first-person place, in the weapons' frame. CameraPivot.Update puts
    // the slot at weaponSlotFirstPerson in first person, at weaponSlotDefaultPos and 0.2 m back in third person.
    private static Vector3 _viewShift;
    private static bool _loggedShift;

    private static void ViewShift(CameraPivot cp)
    {
        if (cp.isInFirstPerson)
        {
            _viewShift = Vector3.zero;
            return;
        }
        var first = cp.weaponSlotFirstPerson;
        var third = cp.weaponSlotDefaultPos + Vector3.back * 0.2f;
        _viewShift = third - first;
        if (_loggedShift) return;
        _loggedShift = true;
        Plugin.L.LogInfo($"Combo: in third person the game holds weapons {V(_viewShift)} from their first-person place " +
                         $"(slot {V(first)} -> {V(third)}); the Katana held ready moves the same way.");
    }

    /// <summary>In first person, where her eye is in the slot parent's frame (smoothed; kept for third person).</summary>
    private static void WatchEye(CameraPivot cp, Transform parent)
    {
        if (!Util.Alive(parent) || !cp.isInFirstPerson) return;
        var cam = cp.AttachedCam;
        if (!Util.Alive(cam)) return;
        var t = cam.transform;
        var eye = parent.InverseTransformPoint(t.position);
        var rot = Quaternion.Inverse(parent.rotation) * t.rotation;
        float k = _haveEye ? 1f - Mathf.Exp(-Time.unscaledDeltaTime * 20f) : 1f;
        _eye = Vector3.Lerp(_eye, eye, k);
        _eyeRot = Quaternion.Slerp(_eyeRot, rot, k);
        _haveEye = true;
        if (!_loggedEye)
        {
            _loggedEye = true;
            Plugin.L.LogInfo($"Combo: eye in the weapon pivot {V(eye)}, turned {V(rot.eulerAngles)}, pivot scale {V(parent.lossyScale)}.");
        }
    }

    /// <summary>Once per sabre: blade, edge and hand in the slot's own frame.</summary>
    private static void Axes(meleeWeapon melee, Transform slot, in Poses o)
    {
        bool grip = Carry.BladeInSlot(out var blade);
        if (_axesFor == melee.Pointer && _axesFromGrip == grip) return;
        _axesFor = melee.Pointer;
        _axesFromGrip = grip;

        _bladeLocal = grip ? blade.normalized : Vector3.up;
        _gripLocal = Carry.GripInSlot(out var g) ? g : Vector3.zero;

        // The blade's width: the middle axis of the biggest mesh (longest = length, shortest = thickness).
        Vector3 width = Vector3.zero;
        float best = 0f;
        var inv = Quaternion.Inverse(slot.rotation);
        foreach (var mf in melee.GetComponentsInChildren<MeshFilter>())
        {
            if (!Util.Alive(mf)) continue;
            var mesh = mf.sharedMesh;
            if (!Util.Alive(mesh)) continue;
            var e = mesh.bounds.extents;
            float longest = Math.Max(e.x, Math.Max(e.y, e.z));
            if (longest <= best) continue;
            best = longest;
            float shortest = Math.Min(e.x, Math.Min(e.y, e.z));
            var mid = e.x != longest && e.x != shortest ? Vector3.right
                : e.y != longest && e.y != shortest ? Vector3.up : Vector3.forward;
            width = inv * (mf.transform.rotation * mid);
        }
        var edge = Vector3.ProjectOnPlane(width, _bladeLocal);
        if (edge.sqrMagnitude < 0.1f) edge = Vector3.ProjectOnPlane(Vector3.forward, _bladeLocal);
        edge.Normalize();

        // Which side is the edge: the side that leads in the game's own swing.
        var qs = Quaternion.Euler(o.StartEuler);
        var qe = Quaternion.Euler(o.EndEuler);
        var move = Quaternion.Inverse(Quaternion.Slerp(qs, qe, 0.5f)) * (qe * _bladeLocal - qs * _bladeLocal);
        if (Vector3.Dot(move, edge) < 0f) edge = -edge;
        _edgeLocal = edge;

        _cutEdgeLocal = _edgeLocal;
        if (Items.Katana.Is(melee.GetComponent<ItemInfo>()))
        {
            var sharp = Vector3.ProjectOnPlane(inv * (melee.transform.rotation * Vector3.forward), _bladeLocal);
            if (sharp.sqrMagnitude > 0.1f) _cutEdgeLocal = sharp.normalized;
        }

        Plugin.L.LogInfo($"Combo: sabre in its slot: blade {V(_bladeLocal)}, edge {V(_edgeLocal)}, cuts with {V(_cutEdgeLocal)}, hand {V(_gripLocal)} (from grip: {grip}).");
    }

    // ------------------------------------------------------------------ the hits

    private static Vector3 RestSlot() => _haveRest ? _restSlot : Vector3.zero;

    // (1.40.0) The Stalingrad's rest is its stance (Block.StalHoldPlace / Turn), as Block poses it.
    private static Key RestKey(in Poses o) => Block.TwoHandedDrawn
        ? new() { Slot = RestSlot() - Block.StalHoldPlace, Rot = Quaternion.Euler(o.Euler + Block.StalHoldTurn) }
        : new() { Slot = RestSlot(), Rot = Quaternion.Euler(o.Euler) };

    private static Hit Build(int step) => new()
    {
        // The Katana's draw cut winds up to the sword's place in its sheath (her hand on the hilt there); attack 1
        // with the sword already out low at her left hip.
        Wind = step == DrawStep && Block.KatanaInHand ? (Iai.Sheathed ? SheathKey() : RiseWindKey()) : ToKey(step, 0),
        Start = ToKey(step, 1),
        Mid = ToKey(step, 2),
        End = ToKey(step, 3),
    };

    /// <summary>A key of a hit, from her body and view into the slot parent's frame.</summary>
    private static Key ToKey(int step, int i)
    {
        var keys = CurrentHits;
        if (step < 0 || step * 4 + 3 >= keys.Length) step = 0; // a hit of another weapon (the weapon changed mid-attack)
        return ToKey(keys, step * 4, i);
    }

    private static Key ToKey(BodyKey[] keys, int k, int i)
    {
        var key = keys[k + i];
        // The edge leads: it faces the way the blade is sweeping at this point of the hit.
        var lead = LeadKeys(keys);
        var sweep = lead[k + Math.Min(3, i + 1)].Blade - lead[k + Math.Max(0, i - 1)].Blade;
        // (Which of the editor's poses it is, for its fingers.)
        int move = -1, at = i;
        if (ReferenceEquals(keys, KatanaHits))
        {
            int step = k / 4;
            move = step == DrawStep ? (i == 0 ? EditSheathe : 0) : step == 0 ? 1 : step == 1 ? 2 : step == KatanaLastStep ? 3 : -1;
            if (step == DrawStep && i == 0) at = NotoAtSheath; // (the draw cut's wind-up: her body at the sheath)
        }
        else if (ReferenceEquals(keys, DashKeys)) move = EditDash;
        else if (ReferenceEquals(keys, KatanaParryKeys)) move = KatanaParry; // (1.5.8)
        else if (ReferenceEquals(keys, KatanaParry2Keys)) move = KatanaParry2;
        else if (ReferenceEquals(keys, Hits) && Block.SabreInHand && k / 4 <= 1) move = SabreSlash1 + k / 4; // (1.28.0)
        else if (ReferenceEquals(keys, ParryKeys) && Block.SabreInHand) move = SabreParry;
        else if (ReferenceEquals(keys, Parry2Keys) && Block.SabreInHand) move = SabreParry2; // (1.5.8)
        else if (ReferenceEquals(keys, TwoHandedHits) && Block.TwoHandedDrawn && k / 4 <= 2) move = StalSlash1 + k / 4; // (1.29.0)
        else if (ReferenceEquals(keys, HookHits) && Block.HookDrawn && k / 4 <= 1) move = HookSlash1 + k / 4;
        return ToKey(key, sweep, move, at);
    }

    // The pose last put out (Output) and when: its fingers, for Fingers.cs.
    private static Key _curl;
    private static int _curlFrame = -1;

    /// <summary>
    /// This frame's Katana pose's finger offsets (the editor's per-pose fingers), for the right or left hand:
    /// index, middle, ring, little, thumb added to <paramref name="into"/>. False when the combo didn't pose it.
    /// </summary>
    internal static bool AddPoseCurl(bool left, float[] into)
    {
        if (_curlFrame != Time.frameCount || !Block.KatanaInHand) return false;
        var a = left ? _curl.CurlL : _curl.CurlR;
        var b = left ? _curl.CurlL2 : _curl.CurlR2;
        into[0] += a.x;
        into[1] += a.y;
        into[2] += a.z;
        into[3] += b.x;
        into[4] += b.y;
        return true;
    }

    /// <summary>This frame's Katana pose's own hands (the editor's per-pose lines); false when the combo didn't pose it.</summary>
    internal static bool PoseHands(out Vector3 rightTurn, out Vector3 leftPlace, out Vector3 leftTurn)
    {
        bool on = _curlFrame == Time.frameCount && Block.KatanaInHand;
        rightTurn = on ? _curl.RTurn : Vector3.zero;
        leftPlace = on ? _curl.LPlace : Vector3.zero;
        leftTurn = on ? _curl.LTurn : Vector3.zero;
        return on;
    }

    /// <summary>This frame's Katana pose's own arms: elbow swing and forearm roll (degrees, x right, y left).</summary>
    internal static bool PoseArms(out Vector3 elbows, out Vector3 rolls)
    {
        bool on = _curlFrame == Time.frameCount && Block.KatanaInHand;
        elbows = on ? _curl.Elbows : Vector3.zero;
        rolls = on ? _curl.Rolls : Vector3.zero;
        return on;
    }

    /// <summary>
    /// (1.38.0) This frame's Sabre pose's own grip: the sabre moved (metres) and turned (degrees) in her hand, in its own
    /// frame, and her elbow's swing (degrees); false when the combo didn't pose the Sabre.
    /// </summary>
    internal static bool PoseSabreGrip(out Vector3 place, out Vector3 turn, out float elbow)
    {
        bool on = _curlFrame == Time.frameCount && (Block.SabreInHand || Block.HookDrawn || UpBlade > 0f); // (the hook's 1.41.0)
        place = on ? _curl.SGrip : Vector3.zero;
        turn = on ? _curl.SGripTurn : Vector3.zero;
        elbow = on ? _curl.Elbows.x : 0f;
        return on && (place.sqrMagnitude > 0f || turn.sqrMagnitude > 0f || elbow != 0f);
    }

    /// <summary>This frame's Katana pose's own sheath place and turn (from where it rests); false when not posed.</summary>
    internal static bool PoseSheath(out Vector3 place, out Vector3 turn)
    {
        bool on = _curlFrame == Time.frameCount && Block.KatanaInHand;
        place = on ? _curl.SheathPlace : Vector3.zero;
        turn = on ? _curl.SheathTurn : Vector3.zero;
        return on;
    }

    /// <summary>A key with the way its edge faces given (in her view: x right, y up, z forward); move/at = the
    /// Katana editor's pose it is (its fingers), -1 = none.</summary>
    private static Key ToKey(in BodyKey key, Vector3 edgeWay, int move = -1, int at = 0, bool guard = false, bool reach = false)
    {
        var blade = key.Blade;
        var edge = Vector3.ProjectOnPlane(edgeWay, blade);
        if (edge.sqrMagnitude < 1e-6f) edge = Vector3.ProjectOnPlane(Vector3.right, blade);
        // The Katana editor's blade twist for this pose (1.19.0): the blade turned round its own length.
        float bladeTwist = PoseTwist(move, at);
        if (bladeTwist != 0f) edge = Quaternion.AngleAxis(bladeTwist, blade) * edge;

        // (The guard keeps the measured edge: it looks as the user saw it. Cuts turn the sharp side: 1.20.0.)
        var toView = Quaternion.LookRotation(edge.normalized, blade)
                     * Quaternion.Inverse(Quaternion.LookRotation(guard ? _edgeLocal : _cutEdgeLocal, _bladeLocal))
                     * Quaternion.AngleAxis(Plugin.EdgeRoll.Value, _bladeLocal);

        // Her body turned: the hips take HipShare of it (Swing.cs turns her and her weapons about the hips, so the
        // whole of this pose turns with them); here, in the weapons' frame, only the spine's part is left. The
        // shoulder moves round the spine, the arm goes out from it, its frame turned the rest of the way.
        // On top of the hit's own turn her body keeps a fencer's stance through the attack: turned left, sword
        // shoulder forward and the left shoulder back, so the sword arm works out in front of her, not across her.
        // That turns only her body; the arm's frame (and so the sabre's path in her view) is the hit's own.
        float turn = Math.Max(0f, Plugin.BodyTurn.Value);
        // (Counted from her view: whatever turn the game already gave her chest is taken off.)
        float twist = (key.Twist - Plugin.StanceNow - _chestYaw) * turn, lean = key.Lean * turn, hips = twist * HipShare;
        var body = Quaternion.AngleAxis(twist - hips, _upV) * Quaternion.AngleAxis(lean, _rightV);
        var chest = Quaternion.AngleAxis(key.Twist - hips, _upV);
        var shoulder = _spineV + body * (_shoulderV - _spineV);
        var arm = chest * key.Hand + new Vector3(0f, Plugin.SlashHeight.Value, Plugin.SlashReach.Value);
        // (1.43.8) Where her arm can reach (reach: the pose's hand place brought in toward her shoulder if it's too far).
        if (reach && ArmReach > 0.2f && arm.magnitude > ArmReach * 0.97f) arm = arm.normalized * (ArmReach * 0.97f);
        var hand = shoulder + arm;

        var rot = _frame * toView; // (her view, or her body: UseFrame)
        float weight = Math.Max(0f, Plugin.BodyMotion.Value);
        var made = new Key
        {
            Slot = Origin + _frame * hand - rot * GripLocalNow, Rot = rot, Twist = twist, Lean = lean,
            Lunge = key.Lunge * weight, Dip = key.Dip * weight, Side = key.Side * weight, Bladed = 1f,
            ViewTurn = guard ? 0f : key.Twist * turn, // (1.43.2: the guard doesn't turn the view)
        };
        if (move >= 0 && (Block.KatanaInHand || move >= SabreSlash1)) PoseCurlInto(move, at, ref made);
        return made;
    }

    // ------------------------------------------------------------------ motion

    /// <summary>
    /// The strike: from where the sabre is (normally the wind-up) into the start of the cut, through the middle,
    /// to the follow-through. Slow out of the wind-up, fastest through the middle, slowing into the
    /// follow-through; the hand swings round her shoulder between the keys (Blend), the blade turns key to key.
    /// </summary>
    private static Key Strike(Key from, Hit h, float t) => StrikeAt(from, h, CutShare(t));

    private static float CutShare(float t) => t < 0.5f ? 4f * t * t * t : 1f - 4f * (1f - t) * (1f - t) * (1f - t); // ease in and out

    /// <summary>The strike shown in this frame (Bounced: how far it had got).</summary>
    private static Key CutPose(Key from, Hit h, float t)
    {
        _cutShown = CutShare(t);
        _cutFrame = Time.frameCount;
        return StrikeAt(from, h, _cutShown);
    }

    /// <summary>The strike e (0..1) of the way along.</summary>
    private static Key StrikeAt(Key from, Hit h, float e)
    {
        if (e < CutIn) return Blend(from, h.Start, e / CutIn);
        if (e < CutMid) return Blend(h.Start, h.Mid, (e - CutIn) / (CutMid - CutIn));
        return Blend(h.Mid, h.End, (e - CutMid) / (1f - CutMid));
    }

    /// <summary>
    /// Between two poses: the sword hand swings round her shoulder (direction turned, distance changed evenly), so
    /// her arm moves in an arc instead of the hand sliding straight across; the blade turns evenly.
    /// </summary>
    private static Key Blend(Key a, Key b, float t) => Blend(a, b, t, Quaternion.Slerp(a.Rot, b.Rot, t));

    /// <summary>
    /// (1.5.8) From a cut's end (t = 1) back to target: her usual hold, or the next cut's wind-up once that is wanted. With the
    /// Sword of Stalingrad this is about half a turn, and a click on the way moved target past it, so the sword flipped over
    /// (up to 177 degrees in one frame). While she has hardly left the cut's end she takes the short way to where she is
    /// going now, after that she stays on the way she is on.
    /// </summary>
    private static Key BackFrom(Key target, bool next, float t)
    {
        if (Block.TwoHandedDrawn && t > 0.95f)
        {
            _backSide = default;
            Round((next ? Build(NextStep(_step)).Wind : target).Rot, _from.Rot, t, ref _backSide);
        }
        return Blend(target, _from, t, ref _backSide);
    }

    private static Key Blend(Key a, Key b, float t, ref WayRound side) => Blend(a, b, t, Round(a.Rot, b.Rot, t, ref side));

    /// <summary>The way round a turn from one pose to another began to go, and the last frame it did (default: not begun).</summary>
    private struct WayRound
    {
        public Quaternion Turn;
        public int Frame;
    }

    private static WayRound _windSide, _coverSide, _parrySide, _stabSide, _nextSide, _backSide;

    /// <summary>
    /// (1.5.8) From one turn to another, always round the side it began on (the short way then). Near half a turn the short
    /// way changes sides when an end moves a little, and the sabre flipped over. (All but the Katana, that takes the short way.)
    /// </summary>
    private static Quaternion Round(Quaternion a, Quaternion b, float t, ref WayRound side)
    {
        var q = Quaternion.Inverse(a) * b;
        bool begun = side.Frame > 0 && Time.frameCount - side.Frame <= 1 && !Block.KatanaInHand;
        if (begun ? Quaternion.Dot(q, side.Turn) < 0f : q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
        side.Turn = q;
        side.Frame = Time.frameCount;
        var axis = new Vector3(q.x, q.y, q.z);
        float s = axis.magnitude;
        return s < 1e-6f ? a : a * Quaternion.AngleAxis(2f * MathF.Atan2(s, q.w) * Mathf.Rad2Deg * t, axis / s);
    }

    private static Key Blend(Key a, Key b, float t, Quaternion rot)
    {
        var c = Origin + _frame * _shoulderV; // her right shoulder in the weapons' frame
        var hand = c + Vector3.Slerp(a.Slot + a.Rot * _gripLocal - c, b.Slot + b.Rot * _gripLocal - c, t);
        return Mix(a, b, t, hand - rot * _gripLocal, rot);
    }

    private static Key Mix(Key a, Key b, float t, Vector3 slot, Quaternion rot) => new()
    {
        Slot = slot,
        Rot = rot,
        Twist = Mathf.Lerp(a.Twist, b.Twist, t),
        Lean = Mathf.Lerp(a.Lean, b.Lean, t),
        Lunge = Mathf.Lerp(a.Lunge, b.Lunge, t),
        Dip = Mathf.Lerp(a.Dip, b.Dip, t),
        Side = Mathf.Lerp(a.Side, b.Side, t),
        Bladed = Mathf.Lerp(a.Bladed, b.Bladed, t),
        ViewTurn = Mathf.Lerp(a.ViewTurn, b.ViewTurn, t),
        CurlR = Vector3.Lerp(a.CurlR, b.CurlR, t),
        CurlR2 = Vector3.Lerp(a.CurlR2, b.CurlR2, t),
        CurlL = Vector3.Lerp(a.CurlL, b.CurlL, t),
        CurlL2 = Vector3.Lerp(a.CurlL2, b.CurlL2, t),
        RTurn = Vector3.Lerp(a.RTurn, b.RTurn, t),
        LPlace = Vector3.Lerp(a.LPlace, b.LPlace, t),
        LTurn = Vector3.Lerp(a.LTurn, b.LTurn, t),
        Elbows = Vector3.Lerp(a.Elbows, b.Elbows, t),
        Rolls = Vector3.Lerp(a.Rolls, b.Rolls, t),
        SheathPlace = Vector3.Lerp(a.SheathPlace, b.SheathPlace, t),
        SheathTurn = Vector3.Lerp(a.SheathTurn, b.SheathTurn, t),
        Glue = Mathf.Lerp(a.Glue, b.Glue, t),
        SGrip = Vector3.Lerp(a.SGrip, b.SGrip, t),
        SGripTurn = Vector3.Lerp(a.SGripTurn, b.SGripTurn, t),
        FootL = PartOf(a.FootL, a.Stride, b.FootL, b.Stride, t),
        FootR = PartOf(a.FootR, a.Stride, b.FootR, b.Stride, t),
        FeetOut = PartOf(a.FeetOut, a.Stride, b.FeetOut, b.Stride, t),
        HiltTilt = PartOf(a.HiltTilt, a.TwoHands, b.HiltTilt, b.TwoHands, t),
        Stride = Mathf.Lerp(a.Stride, b.Stride, t),
        TwoHands = Mathf.Lerp(a.TwoHands, b.TwoHands, t),
        Straight = Mathf.Lerp(a.Straight, b.Straight, t),
        UpBlade = Mathf.Lerp(a.UpBlade, b.UpBlade, t),
    };

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static string V(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";

    private static bool AttackHeld(PlayerShootScript s)
    {
        if (Attack.ClickMode) return Attack.Queued; // clicked: a waiting click leads into the next hit
        try
        {
            var bind = s.fire1Bind;
            return bind is not null && bind.down();
        }
        catch { return false; }
    }
}
