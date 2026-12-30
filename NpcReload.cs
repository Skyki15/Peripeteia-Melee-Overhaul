using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeleeOverhaul;

/// <summary>
/// Iskander reloads his shotgun (1.5.11, the user's wish, 2026-12-29).
/// With the sword in his right hand he has only the left one: he jerks the barrels open, the empty shells fall out, he pushes the
/// barrels under his right forearm, takes two new shells out of his coat, pushes them in, takes hold of the grip again, jerks the
/// barrels shut on the way out and puts the gun back at his hip, or up to his shoulder's height if he waits for her with it (NpcWait).
///
/// Two shells are in it. Once they're fired it goes back to his hip empty, and he reloads it when she has been out of his sight for a
/// while, to heal or to reload herself (the user's wish: not right after the shot): in cover, if Enhanced Combat AI takes him to some (Api.EnemyLoads),
/// else where he stands. Never before her eyes, not even while she heals or reloads (the user's wish, 2026-12-29).
/// It takes a good two seconds, and he's as open as when he shoots. If she comes out, comes close, hits him or shoots
/// at him, he breaks it off, and what isn't in the barrels by then he has to do all over. (With the new shells in his hand already he
/// pushes them in though she's there: only her blows and shots stop that. Else she was always half a second too early for him.)
///
/// The barrels and the shells are parts of their own in the game's model (Receiver/Barrel, in it Ammo.001 and Ammo.002); the game
/// never moves them on his gun and doesn't show the shells.
/// </summary>
internal static partial class NpcMelee
{
    // Seconds from the beginning: the barrels open in front of him, and he shakes the empties out; the gun is under his arm; his hand at
    // the shells in his coat; they're before the barrels; they're in; his hand is back on the grip; the barrels shut; the gun at his hip.
    private const float OpenAt = 0.3f, OpenTill = 0.44f, TuckAt = 0.74f, PocketAt = 1.06f, PocketTill = 1.14f, NearAt = 1.46f, InAt = 1.62f,
                        GripAt = 1.84f, ShutAt = 2.06f, HomeAt = 2.42f;
    private const float Snap = 0.1f;             // the barrels fall open, and shut, in that
    private const float FallAt = 0.42f;          // the empties are out
    private const float Breaks = 44f;            // degrees that they open
    private const float ShellOut = 0.075f;       // metres that a shell is long
    private const float ShellNear = 0.095f;      // ... that the new ones are before the barrels first
    private const float LoadFrom = 5.5f, LoadMost = 45f; // metres to the one he fights (nearer he'd rather strike)
    private const float LoadClose = 3.5f;        // nearer than that he breaks it off
    private const float LoadAgain = 0.6f, LoadRetry = 2.5f; // seconds from putting it away empty until he thinks of reloading it; and after he had to break it off
    private const float HidFor = 1f;             // seconds that she must have been out of his sight
    private const float OutFor = 0.25f;          // ... and then in it again, for him to break it off
    private const float CutFade = 0.18f;         // he breaks it off: his hand goes to the grip

    // Where his left hand passes his belly (from his left shoulder), on the way to the shells and with them.
    private static readonly Vector3 ByBelly = new(0.06f, -0.32f, 0.26f), ByChest = new(0.02f, -0.27f, 0.25f);
    private static readonly Vector3 LoadElbow = new(-0.75f, -0.6f, 0.3f);

    internal sealed class Breech
    {
        public Transform Barrels;
        public Quaternion Rest;
        public readonly Shell[] Shells = { new(), new() };
        public float Open;                       // degrees, now
        public bool Moved;                       // not as the game has it
    }

    internal sealed class Shell
    {
        public Transform T;
        public Vector3 Pos;
        public Quaternion Rot;
        public MeshRenderer Look;
        public bool Shown;                       // as the game has it
    }

    /// <summary>Its barrels and shells (null: it isn't built as it should be, then he shoots without ever reloading).</summary>
    private static Breech BreechOf(Transform gun)
    {
        var barrels = gun.Find("Receiver/Barrel");
        if (!Util.Alive(barrels)) return null;
        var b = new Breech { Barrels = barrels, Rest = barrels.localRotation };
        for (int i = 0; i < 2; i++)
        {
            var s = b.Shells[i];
            s.T = barrels.Find(i == 0 ? "Ammo.001" : "Ammo.002");
            if (!Util.Alive(s.T)) return null;
            s.Look = s.T.GetComponent<MeshRenderer>();
            if (!Util.Alive(s.Look)) return null;
            (s.Pos, s.Rot, s.Shown) = (s.T.localPosition, s.T.localRotation, s.Look.enabled);
        }
        return b;
    }

    /// <summary>Barrels shut, shells in them, as the game has it.</summary>
    private static void ShutBreech(Shotgun s)
    {
        s.Load = -1f;
        s.Fade = 1f;
        if (s.Breech is not { Moved: true } b) return;
        b.Moved = false;
        b.Open = 0f;
        if (Util.Alive(b.Barrels)) b.Barrels.localRotation = b.Rest;
        foreach (var shell in b.Shells)
        {
            if (!Util.Alive(shell.T)) continue;
            shell.T.localPosition = shell.Pos;
            shell.T.localRotation = shell.Rot;
            if (Util.Alive(shell.Look)) shell.Look.enabled = shell.Shown;
        }
    }

    // ------------------------------------------------------------------ when

    private static bool Empty(Shotgun s) => s.Breech is not null && s.Loaded <= 0;

    /// <summary>With the empty gun at his hip: she's out of his sight, and he has a moment for it.</summary>
    private static bool WantsLoad(Man m, Shotgun s)
    {
        float now = Time.time, far = FarFrom(m);
        if (!CanDraw(m, s, true) || far > LoadMost) return false;
        bool her = ForHer(m);
        float hidden = her ? Hidden(m, s) : 0f; // (he goes on looking, so that he knows how long)
        if (now < s.NextLoad || far < LoadFrom) return false;
        if (!her) return true;
        if (Refs.Health.dead || EnemyGuard.HoldsBack(m) || now < m.ShotAt + 1f) return false;
        return now < s.LedTill ? s.Here && hidden > 0f : hidden >= HidFor;
    }

    /// <summary>For how many seconds something has been between her eyes and him (0: nothing is).</summary>
    private static float Hidden(Man m, Shotgun s)
    {
        float now = Time.time;
        if (now - s.LookedAt > 0.5f) s.HidAt = s.OutAt = -1f; // (he hasn't looked for a while)
        if (now - s.LookedAt >= 0.08f)
        {
            s.LookedAt = now;
            if (Her(out _, out var eyes, out _) && Skeleton(m) && Blocked(m, eyes, m.Bones.Back[^1].position))
            {
                if (s.HidAt < 0f) s.HidAt = now;
                s.OutAt = -1f;
            }
            else
            {
                if (s.OutAt < 0f) s.OutAt = now;
                s.HidAt = -1f;
            }
        }
        return s.HidAt < 0f ? 0f : Math.Max(0.001f, now - s.HidAt);
    }

    /// <summary>For other mods (Api.EnemyLoads, which says what the numbers mean).</summary>
    public static int Loads(IntPtr enemy, bool here)
    {
        if (!Plugin.Enabled.Value || !Men.TryGetValue(enemy, out var m) || m.Shot is not { Worn: true, Breech: not null } s) return 0;
        s.LedTill = Time.time + 0.5f;
        s.Here = here;
        return s.Load >= 0f ? 2 : Empty(s) ? 1 : 0;
    }

    private static void BeginLoad(Man m, Shotgun s)
    {
        s.Load = 0f;
        s.LoadAt = Time.time;
        s.Fade = 1f;
        s.Fell = s.Keeps = s.Lurks = false;
        if (s.Breech is { } b) b.Moved = true;
        if (_shotLogs++ < ShotLogs)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name} reloads his shotgun, {FarFrom(m):F1} m away{(!ForHer(m) ? "" : $", out of her sight for {Hidden(m, s):F1} s{(Time.time < s.LedTill ? ", in cover" : "")}")}.");
    }

    /// <summary>He breaks it off: his hand to the grip, the barrels shut, and away with it.</summary>
    private static void CutLoad(Shotgun s)
    {
        if (s.Load < 0f || s.Load >= GripAt) return;
        if (s.Off < 1f) // (his hand isn't even there yet)
        {
            ShutBreech(s);
            return;
        }
        if (s.Load >= PocketAt && s.Load < InAt) DropShells(s, true);
        (s.FromAt, s.FromTurn, s.FromPole, s.FromBody, s.FromElbows, s.FromOpen) = (s.LastAt, s.LastTurn, s.LastPole, s.LastBody, s.LastElbows, s.Breech.Open);
        s.Fade = 0f;
        s.Keeps = false;
        if (!s.Tucked && s.Breech.Open > 5f) Click(s, s.Anim?.magout);
        s.Load = s.Tucked ? GripAt : ShutAt;
        s.Fell = true;
    }

    /// <summary>Goes on with it. False: it's done, the gun is at his hip, or aimed.</summary>
    private static bool MoveLoad(Man m, Shotgun s, float dt)
    {
        if (s.Fade < 1f)
        {
            s.Fade = Math.Min(1f, s.Fade + dt / CutFade);
            return true;
        }
        float was = s.Load;
        s.Load += dt;
        if (was < InAt && s.Load >= InAt)
        {
            s.Loaded = 2;
            Click(s, s.Anim?.magin);
        }
        if (was < OpenAt - Snap && s.Load >= OpenAt - Snap) Click(s, s.Anim?.boltback);
        if (was < ShutAt - Snap && s.Load >= ShutAt - Snap) Click(s, s.Anim?.magout); // (the game's sound of shutting it)
        if (was < GripAt && s.Load >= GripAt) s.Keeps = s.Going && s.Loaded > 0 && Asked(m, s); // (his hand rests there: the way on can still be another)
        if (s.Load < HomeAt) return true;
        s.Load = -1f;
        s.Out = s.Keeps ? 1f : 0f;
        ShutBreech(s);
        if (s.Keeps && s.Going) BeginWait(m, s);
        else s.Going = false;
        s.Keeps = false;
        return false;
    }

    private static void Click(Shotgun s, AudioClip clip)
    {
        if (!Util.Alive(clip) || !Util.Alive(s.Gun.audioSource)) return;
        s.Gun.audioSource.PlayOneShot(clip);
    }

    /// <summary>Who has the gun during a reload: his left hand, or his right arm.</summary>
    private static bool UnderArm(Shotgun s) => s.Load >= 0f && (s.Fade < 1f ? s.Tucked : s.Load >= TuckAt && s.Load < GripAt);

    // ------------------------------------------------------------------ his hand

    private const int Keys = 13;
    private static readonly float[] _t = { 0f, OpenAt, OpenTill, TuckAt, 0.92f, PocketAt, PocketTill, 1.3f, NearAt, InAt, GripAt, ShutAt, HomeAt };
    private static readonly bool[] _rest = { true, false, false, true, false, false, true, false, false, true, true, false, true };
    private static readonly int[] _pose = { -1, 0, 0, 1, 2, 2, 2, 3, 3, 3, 1, 4, -2 }; // of the move (-1: where he begins, -2: at his hip, or aimed)
    private static readonly Vector3[] _at = new Vector3[Keys], _pole = new Vector3[Keys], _body = new Vector3[Keys], _elbows = new Vector3[Keys];
    private static readonly Quaternion[] _turn = new Quaternion[Keys];

    /// <summary>
    /// Where his left hand is, how it's turned and where its elbow goes (all seen from his left shoulder, along the way he faces).
    /// In: where it was when he began. <paramref name="hipAt"/>: where it holds the gun at the end, at his hip (or aimed).
    /// </summary>
    private static void LoadHand(Man m, Shotgun s, Quaternion face, float k, float size, ref Vector3 at, ref Quaternion turn, ref Vector3 pole,
                                 Vector3 hipAt, Quaternion hipTurn, Vector3 hipPole)
    {
        var keys = m.Who.Moves[NpcMoves.Reload];
        for (int i = 0; i < Keys; i++)
        {
            int p = _pose[i];
            if (p < 0)
            {
                (_at[i], _turn[i], _pole[i]) = p == -1 ? (at, turn, pole) : (hipAt, hipTurn, hipPole);
                continue;
            }
            _at[i] = keys[p].Hand * k;
            _turn[i] = GunTurn(keys[p]) * OnGrip;
            _pole[i] = LoadElbow;
        }
        _at[4] = ByBelly * k;
        _at[7] = ByChest * k;
        // The shells go straight into the barrels: a way back along these.
        var gun = GunTurn(keys[1]);
        var away = gun * Quaternion.AngleAxis(Breaks, Vector3.right) * Vector3.back * size;
        _at[8] = _at[9] + away * ShellNear;
        // The empties get a jerk back.
        _at[2] += GunTurn(keys[0]) * new Vector3(0f, -0.01f, -0.05f) * size;
        (s.InAt, s.InTurn) = (_at[9], _turn[9]);
        float t = Mathf.Clamp(s.Load, 0f, HomeAt);
        at = Along(_at, t);
        turn = Along(_turn, t);
        pole = Along(_pole, t);
        if (s.Fade < 1f)
        {
            float f = Ease(s.Fade);
            at = Vector3.Lerp(s.FromAt, at, f);
            turn = Quaternion.Slerp(s.FromTurn, turn, f);
            pole = Vector3.Lerp(s.FromPole, pole, f);
        }
        (s.LastAt, s.LastTurn, s.LastPole) = (at, turn, pole);
    }

    /// <summary>His chest (turn, lean) and elbows on top of his stance. In: as he began.</summary>
    private static void LoadBody(Man m, Shotgun s, ref Vector3 body, ref Vector3 elbows)
    {
        var keys = m.Who.Moves[NpcMoves.Reload];
        var hip = m.Who.Moves[NpcMoves.Shotgun][s.Keeps ? 2 : 0];
        for (int i = 0; i < Keys; i++)
        {
            int p = _pose[i];
            _body[i] = p == -1 ? body : p == -2 ? new Vector3(hip.Twist, hip.Lean, 0f) : new Vector3(keys[p].Twist, keys[p].Lean, 0f);
            _elbows[i] = p == -1 ? elbows : p == -2 ? hip.Elbows : keys[p].Elbows;
        }
        float t = Mathf.Clamp(s.Load, 0f, HomeAt);
        body = Along(_body, t);
        elbows = Along(_elbows, t);
        if (s.Fade < 1f)
        {
            float f = Ease(s.Fade);
            body = Vector3.Lerp(s.FromBody, body, f);
            elbows = Vector3.Lerp(s.FromElbows, elbows, f);
        }
        (s.LastBody, s.LastElbows) = (body, elbows);
    }

    /// <summary>The part of the way (h) at t, and how much of the speeds at both ends goes in.</summary>
    private static int Part(float t, out float a, out float b, out float va, out float vb)
    {
        int i = 0;
        while (i < Keys - 2 && t >= _t[i + 1]) i++;
        float h = _t[i + 1] - _t[i], u = Mathf.Clamp01((t - _t[i]) / h), u2 = u * u, u3 = u2 * u;
        b = 3f * u2 - 2f * u3;
        a = 1f - b;
        va = _rest[i] ? 0f : (u3 - 2f * u2 + u) * h / (_t[i + 1] - _t[i - 1]);
        vb = _rest[i + 1] ? 0f : (u3 - u2) * h / (_t[i + 2] - _t[i]);
        return i;
    }

    private static Vector3 Along(Vector3[] p, float t)
    {
        int i = Part(t, out float a, out float b, out float va, out float vb);
        var v = p[i] * a + p[i + 1] * b;
        if (va != 0f) v += (p[i + 1] - p[i - 1]) * va;
        if (vb != 0f) v += (p[i + 2] - p[i]) * vb;
        return v;
    }

    private static Quaternion Along(Quaternion[] q, float t)
    {
        for (int i = 1; i < Keys; i++)
            if (Quaternion.Dot(q[i - 1], q[i]) < 0f) q[i] = new Quaternion(-q[i].x, -q[i].y, -q[i].z, -q[i].w); // (the short way round)
        int n = Part(t, out float a, out float b, out float va, out float vb);
        float One(Func<Quaternion, float> of) =>
            of(q[n]) * a + of(q[n + 1]) * b + (va != 0f ? (of(q[n + 1]) - of(q[n - 1])) * va : 0f) + (vb != 0f ? (of(q[n + 2]) - of(q[n])) * vb : 0f);
        float x = One(v => v.x), y = One(v => v.y), z = One(v => v.z), w = One(v => v.w), len = Mathf.Sqrt(x * x + y * y + z * z + w * w);
        return len < 1e-4f ? q[n] : new Quaternion(x / len, y / len, z / len, w / len);
    }

    // ------------------------------------------------------------------ the gun

    private static float OpenNow(Shotgun s)
    {
        float t = s.Load;
        float open = t < OpenAt - Snap ? 0f : t < OpenAt ? Square((t - OpenAt + Snap) / Snap) : t < ShutAt - Snap ? 1f : t < ShutAt ? 1f - Square((t - ShutAt + Snap) / Snap) : 0f;
        open *= Breaks;
        return s.Fade < 1f ? Mathf.Lerp(s.FromOpen, open, Ease(s.Fade)) : open;
    }

    private static float Square(float x) => x * x;

    /// <summary>Once he's posed: the gun under his arm, its barrels, and the shells.</summary>
    private static void PoseBreech(Man m, Shotgun s)
    {
        if (s.Load < 0f || s.Breech is not { } b || !Util.Alive(b.Barrels) || !Skeleton(m)) return;
        var face = Face(m);
        var shoulder = m.Bones.LUpper.position;
        float k = ArmLength(m.Bones) / PoseArm, size = m.Root.lossyScale.x;
        if (s.Tucked)
        {
            var p = m.Who.Moves[NpcMoves.Reload][1];
            var turn = face * GunTurn(p);
            s.Root.rotation = turn;
            s.Root.position = shoulder + face * p.Hand * k - turn * Grip * size;
        }
        b.Moved = true;
        b.Open = OpenNow(s);
        b.Barrels.localRotation = b.Rest * Quaternion.AngleAxis(b.Open, Vector3.right);
        bool old = s.Load < FallAt, inHand = s.Load >= PocketAt && s.Load < InAt && s.Fade >= 1f, open = b.Open > 0.5f;
        if (!old && !s.Fell)
        {
            s.Fell = true;
            DropShells(s, false);
        }
        for (int i = 0; i < 2; i++)
        {
            var shell = b.Shells[i];
            if (!Util.Alive(shell.T) || !Util.Alive(shell.Look)) continue;
            shell.Look.enabled = open && (old || inHand || (s.Load >= InAt && s.Loaded > 0));
            float slide = old ? ShellOut * Square(Mathf.Clamp01((s.Load - OpenAt + 0.03f) / (FallAt - OpenAt + 0.03f))) : 0f;
            shell.T.localRotation = shell.Rot;
            shell.T.localPosition = shell.Pos - Vector3.forward * slide;
            if (!inHand) continue;
            // In his hand as it will hold them when they're in the barrels.
            Vector3 seat = shell.T.position, inAt = shoulder + face * s.InAt;
            Quaternion seatTurn = shell.T.rotation, inTurn = face * s.InTurn, hand = m.Bones.LHand.rotation;
            var back = Quaternion.Inverse(inTurn);
            shell.T.rotation = hand * back * seatTurn;
            shell.T.position = m.Bones.LHand.position + hand * back * (seat - inAt);
        }
    }

    private static int _shellLogs;

    /// <summary>The two shells fall to the ground: the empty ones out of the barrels, or the new ones out of his hand.</summary>
    private static void DropShells(Shotgun s, bool fresh)
    {
        if (s.Key >= 0 || s.Breech is not { } b) return;
        for (int i = 0; i < 2; i++)
        {
            var shell = b.Shells[i];
            if (!Util.Alive(shell.T) || !Util.Alive(shell.Look)) continue;
            try
            {
                var mesh = shell.T.GetComponent<MeshFilter>()?.sharedMesh;
                if (!Util.Alive(mesh)) continue;
                var go = new GameObject("MeleeOverhaul.Shell") { layer = 2 }; // (the layer of the game's own empties: they hit the level and nobody)
                go.transform.position = shell.T.position;
                go.transform.rotation = shell.T.rotation;
                go.transform.localScale = shell.T.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = shell.Look.sharedMaterials;
                var box = go.AddComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
                var body = go.AddComponent<Rigidbody>();
                body.mass = 0.05f;
                var side = b.Barrels.right * (i == 0 ? -0.25f : 0.2f);
                body.velocity = fresh ? side + Vector3.down * 0.3f : b.Barrels.forward * -0.9f + side + Vector3.up * 0.3f;
                body.angularVelocity = b.Barrels.right * (i == 0 ? -9f : -6f) + b.Barrels.up * (i == 0 ? 2f : -3f);
                Object.Destroy(go, 30f);
                shell.Look.enabled = false;
            }
            catch (Exception e)
            {
                if (_shellLogs++ < 3) Util.Warn("npc-shells", e);
            }
        }
    }
}
