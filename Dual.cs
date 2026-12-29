using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// Dual wield: sabre in the right hand, the last pistol you held in the left, raised and aimed at the crosshair.
///
/// The game has an akimbo system (PlayerShootScript.AkimboGun, WeaponPickup.akimboSlot, Shoot.akimboGrab, fire(true) on
/// right click), but WeaponPickup.pickUpWeapon refuses akimbo when the weapon in hand is a melee weapon (it unattaches
/// it). So this builds the left hand from the same pieces itself:
///  - while you hold a pistol-sized gun (inventory grid size, pistols are 4x3) it's remembered;
///  - with the sabre drawn, that pistol is taken from where the inventory keeps it onto our own holder: a root object in
///    the pistol's own scene, so it lives exactly as long as the pistol would there, and nothing scales it;
///  - the left hand closes around the pistol's grip: the grip is the lower back part of the pistol's model (raked back
///    15 degrees), and a bar held in a fist runs along the knuckles (index to little finger) on the palm side of them;
///    the hand's pose comes from the wrist and the finger bases (HandShape), which doesn't depend on how the rig's
///    bones are oriented. (The game's own right-hand grip point, Shoot.RightGrab, only puts that hand beside the
///    pistol, which the first-person view of a normally held gun hides; it's still the IK goal's starting turn,
///    mirrored);
///  - the left hand's IK goal comes from us (IK hook, after the game's): out from her left shoulder along the aim,
///    turned so the pistol in it points at what the crosshair is on;
///  - after the animation (CameraPivot.LateUpdate) the pistol is fitted into the fist where the hand actually is, so
///    it's always in her hand, in both views, even where the arm can't reach the goal; wherever that leaves it pointing
///    off the aim, the hand's goal is turned a little further, frame by frame;
///  - it keeps its normal materials in both views: the game's first-person gun materials draw the gun through their
///    own narrow field of view (FirstPersonView shader), which only lines up with arms drawn the same way, and with
///    the sabre drawn her arms are drawn normally;
///  - every frame its gunUpdate() runs (fire-rate timer, recoil, reload), right click fires it through
///    PlayerShootScript.fire(true) (AkimboGun is set only for that call), R reloads it (Shoot.Reload(false), or straight
///    from the inventory when that doesn't load it); right click is hidden from the game meanwhile, so it doesn't stab
///    or throw the sabre;
///  - its recoil kicks the view as that of a gun in the right hand does (KickView), and her arm with it (StepKick);
///  - its own Animator is on while it's in the left hand (the game turns it off for a put-away gun), so it shows its
///    firing and its reload (magazine, slide, sounds); while reloading, her hand brings it in front of her chest,
///    muzzle up and tilted;
///  - a one-handed gun of the Firearm Expansion mod (the Winchester 1887) comes with its own hold and its own moves for
///    both hands (OneHand): she spins it round her fingers to work its lever;
///  - when the sabre goes away, the inventory opens, before saves and loads, or when the game takes the pistol itself,
///    everything is put back exactly as it was.
/// </summary>
internal static class Dual
{
    public static bool Active => _pistol is not null;

    /// <summary>True while our own code reads the right mouse button (it's hidden from the game otherwise).</summary>
    public static bool Reading;

    // The last pistol held.
    private static Shoot _last;
    private static string _lastName;
    private static IntPtr _judged;       // the last gun in hand that was checked (logged once per gun)
    private static bool _judgedPistol, _judgedMade;

    // While dual wielding.
    private static Shoot _pistol;
    private static Transform _anchor;
    private static Transform _origParent;
    private static Vector3 _origLocalPos, _origLocalScale;
    private static Quaternion _origLocalRot;
    private static bool _origActive, _origFpTex;
    private static readonly List<(Transform t, int layer)> OrigLayers = new();
    private static bool _fireHeld;
    private static float _nextRetry;

    // How the left hand holds it, in the pistol's own frame (metres): where the wrist goes and the hand's IK rotation.
    private static Vector3 _gripPos;
    private static Quaternion _gripRot = Quaternion.identity;
    private static string _gripFrom = "";
    private static Vector3 _boxMin, _boxMax;
    private static bool _hasBox;

    // Aim and arm, updated every frame.
    private static Vector3 _aimPoint;      // what the crosshair is on
    private static Ray _aimRay;            // the game's crosshair ray
    private static bool _hasAim;
    private static Vector3 _shoulderLocal; // left shoulder in the player's own frame, from the last finished pose
    private static float _armLength;
    private static bool _hasArm;
    private static float _kick, _kickSpeed; // how far her hand is thrown up by a shot (1: as far as one shot does), and how fast it moves
    private static float _power;           // how hard this gun kicks: 0 hardly, 1 a sawn-off shotgun
    private static float _reloadW;         // reload pose, 0 = aiming, 1 = pistol in front of her chest
    private static Animator _gunAnim;      // the pistol's own Animator (firing / reloading)
    private static bool _gunAnimWasOn;
    private static Transform _origOwner;   // Shoot.owner before (none for a put-away gun)
    private static int _matView = -1;      // the view last seen: 1 = first person, 0 = third person, -1 = none yet

    // The pistol's grip in its own frame: where its middle is, and the grip's turn as (forward = the hand's forward
    // across the grip, up = up along the grip); the fist closes around it.
    private const float GripRake = 15f;                      // degrees the grip leans back from straight down
    private static bool _hasGripLine;
    private static Vector3 _gripCentre;
    private static Quaternion _gripTurn = Quaternion.identity;
    private static float _gripHalf;                          // half the grip's thickness (metres)
    private static Quaternion _aimFix = Quaternion.identity; // turns the hand's goal so the pistol in it points at the aim
    private static float _aimError;                          // degrees between where it points and the aim

    // Diagnostics.
    private static Vector3 _goalPos;
    private static Quaternion _goalRot = Quaternion.identity;
    private static int _goalFrame = -1;
    private static float _gameLeftWeight;
    private static float _begunAt;
    private static Quaternion _handOffset0 = Quaternion.identity;
    private static bool _hasHandOffset;
    private static float _handDrift;                         // how much the hand's turn strays from the goal's turn
    private static float _dumpAt = -1f;
    private static string _dumpWhy;

    // ------------------------------------------------------------------ every frame

    public static void Tick()
    {
        var shooter = Refs.Shooter;
        var cp = Refs.Cam;
        if (!Refs.InLevel || !Util.Alive(shooter) || !Util.Alive(cp))
        {
            if (Active) End("left the level");
            return;
        }

        Remember(shooter);

        // Ownership is checked when taking the pistol; while it's in our hand it's ours. With the inventory open the
        // pistol goes back, so the inventory can show and move it.
        var inv = Refs.Inventory;
        bool invOpen = Util.Alive(inv) && inv.invOn;
        bool want = Plugin.Enabled.Value && Plugin.DualEnabled.Value && !Refs.Busy() && !Refs.Health.dead && !invOpen
                    && Block.ReadySabre() is not null && !Block.BothHandsDrawn && (Active || Owned(_last)); // (not with a sword held in both hands)
        if (Active)
        {
            if (!Util.Alive(_pistol) || !Util.IsUnder(_pistol.transform, _anchor))
            {
                // Something in the game moved it (equipped, dropped, inventory, holster): leave it there for a bit.
                string where = Util.Alive(_pistol) ? PathOf(_pistol.transform) : "gone";
                End($"the game took the pistol, it's now at '{where}'");
                _nextRetry = Time.unscaledTime + 3f;
                return;
            }
            if (!want)
            {
                End(invOpen ? "inventory opened" : Plugin.DualEnabled.Value ? "sabre put away" : "switched off in the settings");
                _nextRetry = Time.unscaledTime + 0.5f;
                return;
            }
            Hold(shooter, cp);
            if (_dumpAt > 0f && Time.unscaledTime >= _dumpAt)
            {
                _dumpAt = -1f;
                Dump(_dumpWhy);
            }
        }
        else if (want && Time.unscaledTime >= _nextRetry)
        {
            Begin(shooter, cp);
        }
    }

    /// <summary>Before saves and loads: put the pistol back where the inventory keeps it.</summary>
    public static void Suspend()
    {
        if (Active) End("saving or loading");
    }

    /// <summary>Hides the right mouse button from the game while the left hand has the pistol.</summary>
    public static bool HideBind(Keybind bind)
    {
        if (!Active || Reading || bind is null) return false;
        var shooter = Refs.Shooter;
        if (!Util.Alive(shooter)) return false;
        var rmb = shooter.rmbBind;
        if (rmb is null || rmb.Pointer != bind.Pointer) return false;
        var inv = Refs.Inventory;
        return !(Util.Alive(inv) && inv.invOn); // the inventory keeps its right click
    }

    // ------------------------------------------------------------------ remembering the pistol

    private static void Remember(PlayerShootScript shooter)
    {
        var gun = shooter.AttachedGun;
        if (!Util.Alive(gun) || Util.Alive(gun.melee) || !gun.gameObject.activeInHierarchy) return;
        if (Active && gun.Pointer == _pistol.Pointer) return;

        // Pistols are told apart by their size in the inventory grid (the game holds them two-handed, so
        // Shoot.oneHanded doesn't say). A rifle in hand doesn't replace the remembered pistol.
        // (A gun for one hand is one from the moment its own mod has set it up; after a load that may be a little later.)
        bool made = OneHand.Made(gun);
        if (gun.Pointer != _judged || (made && !_judgedMade))
        {
            _judged = gun.Pointer;
            _judgedMade = made;
            _judgedPistol = PistolSized(gun, out string size);
            Plugin.L.LogInfo(_judgedPistol
                ? $"Dual wield: remembered '{ItemName(gun)}' ({size}) for the left hand."
                : $"Dual wield: '{ItemName(gun)}' ({size}) is too big for the left hand.");
        }
        if (!_judgedPistol) return;
        if (_last is null || _last.Pointer != gun.Pointer)
        {
            _last = gun;
            _lastName = ItemName(gun);
        }
    }

    /// <summary>
    /// The left pistol is being reloaded (from R until the pistol is back up aiming): her sword hand works the
    /// magazine, so the sabre can't guard meanwhile.
    /// </summary>
    public static bool Reloading =>
        Active && Util.Alive(_pistol) && (_pistol.reloading || _reloadRetryUntil > 0f || _reloadAt > 0f || _reloadW > 0.05f);

    /// <summary>The pistol in the left hand: 0 = there's none, 1 = she can shoot with it, 2 = it's empty or being reloaded.</summary>
    public static int Left => !Active || !Util.Alive(_pistol) ? 0 : Reloading || _pistol.CurrentAmmoCount <= 0 ? 2 : 1;

    /// <summary>True for the pistol in the left hand.</summary>
    public static bool Holds(Shoot gun) => Active && gun is not null && gun.Pointer == _pistol.Pointer;

    /// <summary>Small enough for the left hand: its inventory grid size is at most MaxPistolSize cells each way.</summary>
    internal static bool PistolSized(Shoot gun, out string size)
    {
        var info = gun.GetComponent<ItemInfo>();
        if (!Util.Alive(info))
        {
            size = "no item info";
            return false;
        }
        var g = info.gridSize;
        size = $"{g.x}x{g.y} cells";
        if (Named(info, Plugin.DualNeverPistols.Value))
        {
            size += ", not a one-handed gun";
            return false;
        }
        if (Named(info, Plugin.DualAlwaysPistols.Value))
        {
            size += ", named in AlsoPistols";
            return true;
        }
        if (OneHand.Made(gun))
        {
            size += ", made for one hand by Firearm Expansion";
            return true;
        }
        if (g.x <= 0 || g.y <= 0) return true; // size unknown: let it through
        int limit = Math.Max(1, Plugin.DualMaxSize.Value);
        return g.x <= limit && g.y <= limit;
    }

    // Pistols that sit better a little off the usual place in the left hand, by a part of their item name:
    //  - move: the hand (and the pistol in it) moves by this much, in metres along the aim (right, up, forward);
    //  - intoPalm: the pistol sits this much closer to her palm (metres). The fist leaves room for half the grip's
    //    thickness, taken from the model's width, and some models are wider than their grip.
    private static readonly (string name, Vector3 move, float intoPalm)[] GunNudges =
    {
        ("fk covert", new Vector3(0f, 0f, -0.06f), 0f), // tiny (2x2): came out too far in front of her
        ("mp5k", Vector3.zero, 0.012f),                  // 5 cm wide with its cocking handle, the grip is about 3
        ("tec 9", Vector3.zero, 0.014f),                 // 6 cm wide, the grip is about 3
    };
    private static Vector3 _gunNudge;
    private static float _intoPalm;

    private static void NudgeFor(Shoot gun, out Vector3 move, out float intoPalm)
    {
        move = Vector3.zero;
        intoPalm = 0f;
        var info = gun.GetComponent<ItemInfo>();
        if (!Util.Alive(info)) return;
        foreach (var n in GunNudges)
        {
            if (!Named(info, n.name)) continue;
            move = n.move;
            intoPalm = n.intoPalm;
            return;
        }
    }

    /// <summary>Named in <paramref name="list"/> (a part of its item name, ; separated).</summary>
    private static bool Named(ItemInfo info, string list)
    {
        if (string.IsNullOrWhiteSpace(list)) return false;
        string name = (string.IsNullOrWhiteSpace(info.ItemName) ? info.gameObject.name : info.ItemName).ToLowerInvariant();
        foreach (var part in list.Split(';'))
        {
            var p = part.Trim().ToLowerInvariant();
            if (p.Length > 0 && name.Contains(p)) return true;
        }
        return false;
    }

    private static IntPtr _missingReported;

    /// <summary>Still carried (in her inventory, holster or hands), not lying in the world.</summary>
    private static bool Owned(Shoot gun)
    {
        if (!Util.Alive(gun)) return false;
        var info = gun.GetComponent<ItemInfo>();
        var inv = Refs.Inventory;
        try
        {
            // The game's own list of what's in the inventory.
            if (Util.Alive(info) && Util.Alive(inv) && inv.itemsInInventory is { } items && items.Contains(info)) return true;
        }
        catch { }
        var t = gun.transform;
        if (Util.Alive(Refs.Movement) && Util.IsUnder(t, Refs.Movement.transform)) return true;
        if (Util.Alive(inv) && Util.IsUnder(t, inv.transform)) return true;
        if (Util.Alive(info) && Util.Alive(info.currentContainer)) return true;

        if (gun.Pointer != _missingReported)
        {
            _missingReported = gun.Pointer;
            Plugin.L.LogInfo($"Dual wield: '{_lastName}' isn't with you any more (it's at '{PathOf(t)}').");
        }
        return false;
    }

    // ------------------------------------------------------------------ taking it into the left hand

    private static void Begin(PlayerShootScript shooter, CameraPivot cp)
    {
        var gun = _last;
        var sabre = Block.ReadySabre();
        if (!Util.Alive(gun) || sabre is null || Block.BothHandsDrawn) return;
        try
        {
            var t = gun.transform;
            _origParent = t.parent;
            _origLocalPos = t.localPosition;
            _origLocalRot = t.localRotation;
            _origLocalScale = t.localScale;
            _origActive = gun.gameObject.activeSelf;
            var info = Info(gun);
            _origFpTex = Util.Alive(info) && info.isFirstPersonTex;
            var size = t.lossyScale;
            string from = PathOf(t);

            // Our holder: a root object in the pistol's own scene (parenting it to the pistol moves it into that
            // scene), so the pistol lives exactly as long as it would have, and no parent scales or shears it.
            if (!Util.Alive(_anchor)) _anchor = new GameObject("MeleeOverhaul.LeftHand").transform;
            if (!Util.IsUnder(t, _anchor)) _anchor.SetParent(t, false);
            _anchor.SetParent(null, false);
            _anchor.localScale = Vector3.one;
            _anchor.SetPositionAndRotation(t.position, t.rotation);

            _pistol = gun; // from here on End puts everything back
            t.SetParent(_anchor, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = size; // same size as before
            SetLayers(t, sabre.gameObject.layer); // the layer held weapons are on (all parts; restored at the end)
            gun.gameObject.SetActive(true);

            // The game turns a gun's own Animator off when it's put away (WeaponPickup.unattach) and on when it's
            // taken in hand (pickUpWeapon). On, so it shows firing and reloading, and clears "Fire" after a shot
            // (Shoot.Reload won't start while "Fire" is set; one left over from before it was put away is cleared).
            var wfa = gun.snakeWeaponAnim;
            _gunAnim = Util.Alive(gun.attachedAnimator) ? gun.attachedAnimator
                : Util.Alive(wfa) && Util.Alive(wfa.animator1) ? wfa.animator1 : null;
            if (_gunAnim is not null)
            {
                _gunAnimWasOn = _gunAnim.enabled;
                _gunAnim.enabled = true;
            }
            try { if (Util.Alive(wfa) && !gun.reloading) wfa.EndFire(); }
            catch (Exception e) { Util.Warn("dual-anim", e); }

            // Held by the player, as pickUpWeapon sets it (GameObjects.playerTransform): Shoot.gunUpdate only runs a
            // gun's own update (counting a reload down and finishing it, ...) when it has an owner, and shots are
            // credited to the owner. A put-away gun has none.
            _origOwner = gun.owner;
            var hub = GameObjects.Instance;
            gun.owner = Util.Alive(hub) && Util.Alive(hub.playerTransform) ? hub.playerTransform : Refs.Movement.transform;

            MeasureGrip(gun);
            MeasureGripLine();
            NudgeFor(gun, out _gunNudge, out _intoPalm);
            _settled = true;
            if (OneHand.Take(gun, out var middle, out var turn))
            {
                // It comes with its own hold.
                _gripCentre = middle;
                _gripTurn = turn;
                _gripHalf = OneHand.Half;
                _gripLineNote = "; hold from Firearm Expansion";
                _intoPalm = 0f;
                _hasGripLine = true;
                _settled = false;
            }
            _matView = -1;
            ApplyMaterials(cp);

            _fireHeld = false;
            _kick = _kickSpeed = 0f;
            // The most recoil one shot of it gives (Shoot.Fire adds up to RecoilGain for every pellet): 3 for a submachine
            // gun, 15 to 18 for most pistols, 30 and more for the shotguns.
            _power = Mathf.Clamp01(gun.RecoilGain * Math.Max(1, gun.ShotNumber) / 30f);
            // (Recoil left over from her right hand stood still while the gun was put away: it isn't this hand's.)
            gun.recoilAmount = Math.Min(gun.recoilAmount, gun.MinRecoil + gun.recoilMod);
            _reloadW = 0f;
            _reloadRetryUntil = -1f;
            _boxSeen = IntPtr.Zero;
            _hasArm = false;
            _hasAim = false;
            _goalFrame = -1;
            _aimFix = Quaternion.identity;
            _aimError = 0f;
            _begunAt = Time.unscaledTime;
            _hasHandOffset = false;
            _handDrift = 0f;
            _lastAmmo = gun.CurrentAmmoCount;
            _reloadAt = _reloadCheck = -1f;
            UpdateAim(shooter);
            Plugin.L.LogInfo($"Dual wield: '{_lastName}' in the left hand (from '{from}', {gun.CurrentAmmoCount}/{gun.AmmoCount} rounds, " +
                             $"hand: {(_hasGripLine ? "a fist around the grip" : $"{_gripFrom} (no model found for the grip)")}).");
            _dumpAt = Time.unscaledTime + 1.5f;
            _dumpWhy = "taken";
        }
        catch (Exception e)
        {
            Util.Warn("dual-begin", e);
            _pistol = gun; // so End can put it back
            End("couldn't take the pistol");
            _nextRetry = Time.unscaledTime + 5f;
        }
    }

    /// <summary>
    /// Where the left wrist goes on the pistol, and the hand's IK rotation, in the pistol's own frame. The game's
    /// right-hand grip point mirrored across the middle of the pistol's model; else the game's own left-hand grip
    /// (Shoot.generateAkimbo); else an estimate from the model.
    /// </summary>
    private static void MeasureGrip(Shoot gun)
    {
        var t = gun.transform;
        _hasBox = ModelBox(t, out _boxMin, out _boxMax);
        var mid = _hasBox ? (_boxMin + _boxMax) * 0.5f : Vector3.zero;
        float near = _hasBox ? Math.Max(0.3f, (_boxMax - _boxMin).magnitude) : 0.4f; // a wrist can't be further out

        try { gun.generateAkimbo(); } // the game's left-hand grip (for comparison in the log, and as the second choice)
        catch (Exception e) { Util.Warn("dual-akimbo", e); }

        if (GripPose(t, gun.RightGrab, gun.defaultRGrab, out var p, out var q) && (p - mid).magnitude <= near)
        {
            _gripPos = new Vector3(2f * mid.x - p.x, p.y, p.z);
            _gripRot = new Quaternion(q.x, -q.y, -q.z, q.w); // mirrored across the pistol's side-to-side axis
            _gripFrom = "the right-hand grip, mirrored";
            return;
        }
        if (GripPose(t, gun.akimboGrab, null, out p, out q) && (p - mid).magnitude <= near)
        {
            _gripPos = p;
            _gripRot = q;
            _gripFrom = "the game's akimbo grip";
            return;
        }
        var s = _hasBox ? _boxMax - _boxMin : new Vector3(0.03f, 0.12f, 0.18f);
        _gripPos = new Vector3(mid.x, mid.y - 0.25f * s.y, mid.z - 0.45f * s.z);
        _gripRot = Quaternion.identity;
        _gripFrom = "estimated from the model";
    }

    /// <summary>
    /// The pistol's grip from its model's box (barrel along +z, up +y): the lower back part, its middle a third of
    /// the way up and an eighth of the way forward, leaning back by GripRake; its thickness is the model's width.
    /// </summary>
    private static void MeasureGripLine()
    {
        _hasGripLine = false;
        if (!_hasBox) return;
        var size = _boxMax - _boxMin;
        if (size.y < 0.05f || size.z < 0.05f || size.x < 0.005f) return;
        _gripCentre = new Vector3((_boxMin.x + _boxMax.x) * 0.5f, _boxMin.y + 0.35f * size.y, _boxMin.z + 0.13f * size.z);
        float r = GripRake * Mathf.Deg2Rad;
        var down = new Vector3(0f, -MathF.Cos(r), -MathF.Sin(r));                  // down along the grip
        var forward = Vector3.forward - down * Vector3.Dot(Vector3.forward, down); // the barrel's way, across the grip
        _gripTurn = Quaternion.LookRotation(forward.normalized, -down);
        _gripHalf = Math.Clamp(size.x * 0.5f, 0.008f, 0.035f);
        _hasGripLine = true;
        _gripLineNote = "";
        // Safety net: the grip found from the model's box must sit near the game's own grip point (on the pistols
        // measured so far, 2 to 6.5 cm from the wrist point). If not, the box takes in more than the pistol (the RAK's
        // folding stock reaches 40 cm behind its grip): the fist then closes around the spot the game's point gives,
        // where it sits on those pistols on average (2.7 cm below and 2.5 cm in front of the wrist point).
        float off = (_gripCentre - _gripPos).magnitude;
        if (_gripFrom != "estimated from the model" && off > 0.09f)
        {
            _gripCentre = new Vector3(_gripCentre.x, _gripPos.y - 0.027f, _gripPos.z + 0.025f);
            _gripLineNote = $"; the grip from the model's box was {off * 100f:0} cm from {_gripFrom}, so the fist closes there instead";
        }
    }
    private static string _gripLineNote = "";

    /// <summary>A grip point's pose in the gun's frame (its resting spot, when <paramref name="rest"/> is that).</summary>
    private static bool GripPose(Transform gun, Transform grab, Transform rest, out Vector3 pos, out Quaternion rot)
    {
        pos = default;
        rot = Quaternion.identity;
        if (!Util.Alive(grab) || !Util.IsUnder(grab, gun)) return false;
        var wp = grab.position;
        var wr = grab.rotation;
        // gunUpdate moves the grip points between their resting and reload spots; defaultRGrab is the resting one
        // (same parent).
        if (Util.Alive(rest) && Util.Alive(rest.parent) && Util.Alive(grab.parent) && rest.parent.Pointer == grab.parent.Pointer)
        {
            wp = rest.position;
            wr = rest.rotation;
        }
        var inv = Quaternion.Inverse(gun.rotation);
        pos = inv * (wp - gun.position);
        rot = inv * wr;
        return true;
    }

    /// <summary>The box around the pistol's drawn meshes, in the pistol's own frame (metres).</summary>
    private static bool ModelBox(Transform gun, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        max = -min;
        bool any = false;
        var inv = Quaternion.Inverse(gun.rotation);
        var origin = gun.position;

        foreach (var mf in gun.GetComponentsInChildren<MeshFilter>())
        {
            if (!Util.Alive(mf) || !Util.Alive(mf.GetComponent<MeshRenderer>())) continue;
            var mesh = mf.sharedMesh;
            if (!Util.Alive(mesh)) continue;
            var b = mesh.bounds;
            var mt = mf.transform;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var p = inv * (mt.TransformPoint(corner) - origin);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                any = true;
            }
        }
        foreach (var sr in gun.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!Util.Alive(sr)) continue;
            // The mesh's own box (its rest pose, in the renderer's space), like a plain mesh above. The renderer's
            // world box (sr.bounds) is an axis-aligned box around the tilted gun: brought back into the pistol's frame
            // it grows with the tilt (the Matever 6's came out 26 x 57 x 57 cm and missed her palm by 13 cm).
            var mesh = sr.sharedMesh;
            bool own = Util.Alive(mesh);
            var b = own ? mesh.bounds : sr.bounds;
            var st = sr.transform;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var p = inv * ((own ? st.TransformPoint(corner) : corner) - origin);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                any = true;
            }
        }
        return any;
    }

    /// <summary>
    /// The pistol keeps its normal (third-person) materials in both views. The game's first-person gun materials use
    /// the FirstPersonView shader (FPV3), which draws the gun through its own narrow field of view (_FPV_FieldOfView,
    /// set by FPV_Camera_SRP_WorldView) and so far from where it really is; that only lines up with arms drawn the
    /// same way, and with the sabre drawn her arms are drawn normally. (Checked every frame: the game switches the
    /// materials of guns it considers held on view switches.)
    /// </summary>
    private static void ApplyMaterials(CameraPivot cp)
    {
        var info = Info(_pistol);
        int view = cp.isInFirstPerson ? 1 : 0;
        if (Util.Alive(info) && info.isFirstPersonTex)
        {
            try { info.setThirdPersonMaterials(true, cp.camoValue > 0f, false); }
            catch (Exception e) { Util.Warn("dual-materials", e); }
        }
        if (view == _matView) return;
        bool first = _matView < 0;
        _matView = view;
        if (!first && _dumpAt < 0f)
        {
            _dumpAt = Time.unscaledTime + 1f;
            _dumpWhy = view == 1 ? "first person" : "third person";
        }
    }

    // ------------------------------------------------------------------ aiming

    /// <summary>
    /// What the crosshair is on, along the game's own crosshair ray (PlayerShootScript.attachedCam through
    /// ScreenPosition, as PlayerShootScript.Update aims the gun in the right hand), so the pistol visibly points where
    /// its shots go.
    /// </summary>
    private static void UpdateAim(PlayerShootScript shooter)
    {
        if (!Pistols.CrosshairRay(shooter, out var ray)) return;
        _aimRay = ray;
        _aimPoint = Pistols.CrosshairPoint(shooter, ray, 500f, out _);
        _hasAim = true;
    }

    /// <summary>
    /// The pistol's rotation with its barrel from <paramref name="at"/> toward the aim point, plus recoil; while
    /// reloading it turns toward the reload pose (muzzle up and in, rolled to the left, so the magazine comes out
    /// to the right, where her right hand works it).
    /// </summary>
    private static Quaternion GunRotation(Vector3 at, Transform view)
    {
        var dir = _aimPoint - at;
        if (dir.sqrMagnitude < 0.04f) dir = view.forward;
        var rot = Quaternion.LookRotation(dir, view.up);
        if (_kick > 0.001f)
            rot = Quaternion.AngleAxis(-Mathf.Lerp(Plugin.DualKickLight.Value, Plugin.DualKickStrong.Value, _power) * _kick, rot * Vector3.right) * rot; // muzzle up
        if (OneHand.On) rot *= OneHand.Tilt; // its own kick, and how her hand swings as she spins it
        if (_reloadW > 0.001f)
            rot = Quaternion.Slerp(rot, Yaw(view) * (OneHand.On ? OneHand.LoadTurn : Quaternion.Euler(-35f, 20f, 50f)), Mathf.SmoothStep(0f, 1f, _reloadW));
        return rot;
    }

    /// <summary>Where she faces: the camera's heading, level.</summary>
    private static Quaternion Yaw(Transform view)
    {
        var f = new Vector3(view.forward.x, 0f, view.forward.z);
        if (f.sqrMagnitude < 1e-4f) f = new Vector3(view.up.x, 0f, view.up.z) * (view.forward.y > 0f ? -1f : 1f);
        return f.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(f, Vector3.up);
    }

    /// <summary>
    /// The left hand's goal: out from her left shoulder along the aim (the arm nearly straight, never beyond its
    /// reach), turned so the pistol held in it points at the aim point. While the game poses her at the level's origin
    /// (see FarArms) the place is counted from there; shift: where she really is from it.
    /// </summary>
    private static bool Goal(out Vector3 pos, out Quaternion rot, Vector3 shift = default)
    {
        pos = default;
        rot = Quaternion.identity;
        var cam = Camera.main;
        if (!Util.Alive(cam) || !_hasAim) return false;

        Vector3 shoulder;
        float arm;
        var body = Util.Alive(Refs.Movement) ? Refs.Movement.transform : null;
        if (_hasArm && body is not null)
        {
            shoulder = body.TransformPoint(_shoulderLocal); // she may have moved since the last finished pose
            arm = _armLength;
        }
        else if (Carry.LeftArmBones(out var upper, out var lower, out var hand))
        {
            shoulder = upper.position;
            arm = (lower.position - upper.position).magnitude + (hand.position - lower.position).magnitude;
            if (arm < 0.1f || arm > 3f) return false;
        }
        else return false;

        var view = cam.transform;
        var aim = Quaternion.LookRotation(view.forward, Vector3.up);
        pos = shoulder + aim * (new Vector3(Plugin.DualReachIn.Value, -Plugin.DualReachDown.Value, Plugin.DualReach.Value) * arm);
        pos += aim * _gunNudge; // this pistol's own place, if it has one (right, up, forward, metres)
        if (OneHand.On)
        {
            OneHand.Pose(_pistol);
            _reloadW = OneHand.Raised;
            pos += aim * OneHand.Move;
        }
        if (_reloadW > 0.001f) // reloading: the pistol comes in and down, in front of her chest
            pos = Vector3.Lerp(pos, shoulder + Yaw(view) * ((OneHand.On ? OneHand.LoadPlace : new Vector3(0.28f, -0.32f, 0.42f)) * arm), Mathf.SmoothStep(0f, 1f, _reloadW));
        var gun = GunRotation(pos + shift, view);
        // A shot throws her arm up and back. The pistol's own recoil (Shoot.gunUpdate moves it back and turns it up in its
        // holder) is carried by the hand too: the pistol stays put in her fist (Late) and her hand kicks with it. (Both
        // along her aim: along the raised barrel the way back would lead down again.)
        Recoil(out var recoilMove, out var recoilTurn);
        pos += aim * (new Vector3(0f, Mathf.Lerp(0.01f, 0.05f, _power), -Mathf.Lerp(0.045f, 0.075f, _power)) * _kick + recoilMove);
        rot = gun * recoilTurn * _aimFix * _gripRot;
        return true;
    }

    /// <summary>
    /// The pistol's recoil as Shoot.gunUpdate has it this frame: its pose in our holder (where it rests at the
    /// holder's origin), as how far its grip moved and how much it turned, in the pistol's own frame.
    /// </summary>
    private static void Recoil(out Vector3 move, out Quaternion turn)
    {
        move = Vector3.zero;
        turn = Quaternion.identity;
        if (!Active || !Util.Alive(_pistol)) return;
        var t = _pistol.transform;
        turn = t.localRotation;
        var grip = _hasGripLine ? _gripCentre : _gripPos;
        move = t.localPosition + turn * grip - grip;
    }

    /// <summary>IK hook (after the game's IK): the left hand goes to the pistol's grip, aimed.</summary>
    public static void ApplyIK(IKControl ik, Animator anim)
    {
        if (!Active || ik.leftGrab || ik.Shimmy) return; // grabbing or climbing: that hand is the game's
        if (!Goal(out var pos, out var rot, ik.shiftOffset)) return;
        _gameLeftWeight = anim.GetIKPositionWeight(AvatarIKGoal.LeftHand);
        anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, 1f);
        anim.SetIKRotationWeight(AvatarIKGoal.LeftHand, 1f);
        anim.SetIKPosition(AvatarIKGoal.LeftHand, pos);
        anim.SetIKRotation(AvatarIKGoal.LeftHand, rot);
        _goalPos = pos + ik.shiftOffset;
        _goalRot = rot;
        _goalFrame = Time.frameCount;
    }

    /// <summary>
    /// CameraPivot.LateUpdate postfix: the animation and IK have run, so the pistol goes into the hand where the hand
    /// actually is: its grip in the fist, turned with the hand, and the hand's goal is corrected bit by bit until the
    /// pistol points at the aim. (Without a model to find the grip on: its grip point on the wrist, barrel at the aim.)
    /// </summary>
    public static void Late(CameraPivot cp)
    {
        if (!Active || !Util.Alive(_pistol) || !Util.Alive(_anchor) || !Refs.InLevel || Refs.Cam.Pointer != cp.Pointer) return;
        var cam = Camera.main;
        if (!Util.Alive(cam)) return;
        var view = cam.transform;
        if (!_hasAim)
        {
            _aimPoint = view.position + view.forward * 60f;
            _hasAim = true;
        }

        Vector3 wrist;
        Transform handBone = null;
        if (Carry.LeftArmBones(out var upper, out var lower, out var hand))
        {
            var body = Refs.Movement.transform;
            _shoulderLocal = body.InverseTransformPoint(upper.position);
            _armLength = (lower.position - upper.position).magnitude + (hand.position - lower.position).magnitude;
            _hasArm = _armLength > 0.1f && _armLength < 3f;
            wrist = hand.position;
            handBone = hand;
        }
        else if (Goal(out var goal, out _)) wrist = goal;
        else return;

        // Where it should point, including the recoil turn the hand carries (see Goal).
        var t = _pistol.transform;
        var want = GunRotation(wrist, view) * t.localRotation;
        Quaternion held;
        Vector3 pos;
        if (_hasGripLine && handBone is not null && HandShape.Points(handBone, out var w, out var i, out var l))
        {
            // The grip into the fist: palm against its side, knuckles (index to little) along it.
            HandShape.LeftFist(w, i, l, Math.Max(0.004f, 0.012f + _gripHalf - _intoPalm), out var centre, out var fist);
            held = fist * Quaternion.Inverse(_gripTurn);
            pos = centre - held * _gripCentre;

            // Where it points vs where it should: turn the hand's goal a little further each frame.
            _aimError = Quaternion.Angle(held, want);
            if (!_settled && _goalFrame == Time.frameCount)
            {
                // With a hold of its own, the turn the hand started from can be far off it: all of it at once, for good.
                // (The gun is right already in this first frame, the hand from the next one on.)
                _settled = true;
                _gripRot = (Quaternion.Inverse(held) * want * _aimFix * _gripRot).normalized;
                _aimFix = Quaternion.identity;
                held = want;
                pos = centre - held * _gripCentre;
            }
            var fix = Quaternion.Slerp(_aimFix, Quaternion.Inverse(held) * want * _aimFix, 0.2f);
            float angle = Quaternion.Angle(Quaternion.identity, fix);
            if (angle > 90f) fix = Quaternion.Slerp(Quaternion.identity, fix, 90f / angle);
            _aimFix = fix;
        }
        else
        {
            held = want;
            pos = wrist - want * _gripPos;
            _aimError = 0f;
        }
        // The pistol rigid in the hand: its recoil pose in the holder is taken back out here (the hand carries it).
        var holderRot = held * Quaternion.Inverse(t.localRotation);
        _anchor.SetPositionAndRotation(pos - holderRot * t.localPosition, holderRot);

        // Diagnostics: does the hand turn the way its goal does? (The goal and the bone differ by a fixed turn.)
        if (handBone is not null && _goalFrame == Time.frameCount && Time.unscaledTime - _begunAt > 0.5f)
        {
            var offset = Quaternion.Inverse(_goalRot) * handBone.rotation;
            if (!_hasHandOffset)
            {
                _handOffset0 = offset;
                _hasHandOffset = true;
            }
            _handDrift = Quaternion.Angle(_handOffset0, offset);
        }

        try
        {
            if (OneHand.On) BringShell();
            else AssistReload(view);
        }
        catch (Exception e) { Util.Warn("dual-reload-hand", e); }
    }

    private static bool _settled = true; // false: the first frames with a gun that comes with its own hold (OneHand)

    // ------------------------------------------------------------------ the right hand helps with the reload

    private static Transform _slotMoved;
    private static Vector3 _slotPos;
    private static Quaternion _slotRot;

    /// <summary>
    /// Two hands for the reload ([DualWield] TwoHandedReload). While the pistol is in the reload pose her right hand,
    /// the sabre still in it, comes over to the pistol's magazine: the point the game's own reload animation moves the
    /// support hand along (Shoot.animatedLGrab, carried by the pistol's reload animation with the magazine; else the
    /// magazine itself, Shoot.magPosition). Her right arm is bent to reach it (two-bone IK from the shoulder, after the
    /// animation), the wrist turned so the sabre points forward and down, out of the way, and the sabre goes into that
    /// hand as it holds it (its measured grip). The sabre's slot is put back before the game's next update.
    /// </summary>
    private static void AssistReload(Transform view)
    {
        float w = Mathf.SmoothStep(0f, 1f, _reloadW);
        if (w <= 0.001f || !Plugin.DualTwoHandedReload.Value || !Util.Alive(_pistol)) return;
        if (Combo.Driving || Block.Blocking || HookCord.HandRaised) return; // the sabre (or the hook's cord) is busy
        var ik = Carry.PlayerIK;
        var anim = Util.Alive(ik) ? ik.animator : null;
        if (!Util.Alive(anim) || !anim.isHuman) return;
        var upper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        var lower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var slot = Refs.Cam?.WeaponSlot;
        if (!Util.Alive(upper) || !Util.Alive(lower) || !Util.Alive(hand) || !Util.Alive(slot)) return;
        if (!Carry.Grip(out var gripPos, out var gripRot) || !Carry.BladeInSlot(out var bladeInSlot)) return;

        // Where the hand goes: the support-hand point of the pistol's reload, else its magazine.
        var gun = _pistol;
        Transform point = Util.Alive(gun.animatedLGrab) ? gun.animatedLGrab : Util.Alive(gun.magPosition) ? gun.magPosition : null;
        if (point is null) return;
        var yaw = Yaw(view);
        var target = point.position + Vector3.down * 0.03f;

        // The wrist turned (from the animated pose, the shortest way) so the blade points forward, down and out.
        var bladeWant = yaw * new Vector3(0.45f, -0.6f, 0.65f).normalized;
        var bladeInHand = gripRot * bladeInSlot;
        var animatedRot = hand.rotation;
        var wantRot = Quaternion.FromToRotation(animatedRot * bladeInHand, bladeWant) * animatedRot;

        var goal = Vector3.Lerp(hand.position, target, w);
        var right = yaw * Vector3.right;
        Reach(upper, lower, hand, goal, -Vector3.up + right * 0.6f);
        hand.rotation = Quaternion.Slerp(animatedRot, wantRot, w);

        SabreInto(hand, slot, gripPos, gripRot);
    }

    /// <summary>The sabre in her right hand, as it holds it; the game's slot pose comes back before its next update.</summary>
    private static void SabreInto(Transform hand, Transform slot, Vector3 gripPos, Quaternion gripRot)
    {
        if (_slotMoved is null)
        {
            _slotMoved = slot;
            _slotPos = slot.localPosition;
            _slotRot = slot.localRotation;
        }
        var r = hand.rotation;
        slot.SetPositionAndRotation(hand.position + r * gripPos, r * gripRot);
    }

    /// <summary>
    /// The same for a gun that comes with its own moves (OneHand): her right hand, the blade still in it, brings a shell
    /// between its fingers to the open gun.
    /// </summary>
    private static void BringShell()
    {
        if (!Plugin.DualTwoHandedReload.Value) return;
        if (Combo.Driving || Block.Blocking || HookCord.HandRaised) // (her sword hand is busy)
        {
            _help = 0f;
            return;
        }
        var ik = Carry.PlayerIK;
        var anim = Util.Alive(ik) ? ik.animator : null;
        if (!Util.Alive(anim) || !anim.isHuman) return;
        var upper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        var lower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var slot = Refs.Cam?.WeaponSlot;
        if (!Util.Alive(upper) || !Util.Alive(lower) || !Util.Alive(hand) || !Util.Alive(slot)) return;
        if (!Carry.Grip(out var gripPos, out var gripRot)) return;
        var place = hand.position;
        var turn = hand.rotation;
        if (!OneHand.Other(_pistol, ref place, ref turn))
        {
            _help = 1f; // (it starts from where the hand is, so there's nothing to ease in)
            return;
        }
        _help = Mathf.MoveTowards(_help, 1f, Time.deltaTime / 0.2f); // back from a slash in the middle of it
        float w = Mathf.SmoothStep(0f, 1f, _help);
        place = Vector3.Lerp(hand.position, place, w);
        turn = Quaternion.Slerp(hand.rotation, turn, w);
        // (At her side the elbow stays as the game has it, so it doesn't jump as the hand sets off.)
        float off = Mathf.SmoothStep(0f, 1f, (place - hand.position).magnitude / 0.2f);
        Reach(upper, lower, hand, place, -Vector3.up + Yaw(Camera.main.transform) * Vector3.right * 0.6f, 0.5f * off);
        hand.rotation = turn;
        SabreInto(hand, slot, gripPos, gripRot);
    }

    private static float _help = 1f; // how far her right hand is back with the shell after it was busy (0..1)

    /// <summary>
    /// Her left fingers on such a gun (index, middle, ring, little, thumb; 0 open to 1 a fist): through the lever's loop,
    /// the index at the trigger; looser while it spins. False: any other gun.
    /// </summary>
    public static bool LeftFingers(float[] curl)
    {
        if (!Active || !OneHand.On) return false;
        float loose = OneHand.Loose;
        curl[0] = 0.3f - 0.2f * loose;
        curl[1] = curl[2] = curl[3] = 0.55f - 0.1f * loose;
        curl[4] = 0.5f - 0.35f * loose;
        return true;
    }

    /// <summary>CameraPivot.Update prefix (before the carry's): the sabre's slot back where the game had it.</summary>
    public static void RestoreSlot()
    {
        if (_slotMoved is null) return;
        if (Util.Alive(_slotMoved))
        {
            _slotMoved.localPosition = _slotPos;
            _slotMoved.localRotation = _slotRot;
        }
        _slotMoved = null;
    }

    /// <summary>Two-bone IK: the elbow bends (toward <paramref name="hint"/>) so the wrist lands on the target.</summary>
    private static void Reach(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint, float toHint = 0.5f)
    {
        var a = upper.position;
        float la = (lower.position - a).magnitude, lb = (end.position - lower.position).magnitude;
        var to = target - a;
        float dist = to.magnitude;
        if (la < 1e-3f || lb < 1e-3f || dist < 1e-4f) return;
        var dir = to / dist;
        dist = Mathf.Clamp(dist, Math.Abs(la - lb) + 1e-3f, la + lb - 1e-3f);
        var pole = Vector3.ProjectOnPlane(lower.position - a, dir);
        if (pole.sqrMagnitude > 1e-8f) pole.Normalize();
        var lean = Vector3.ProjectOnPlane(hint, dir);
        if (lean.sqrMagnitude > 1e-8f) pole += lean.normalized * toHint;
        if (pole.sqrMagnitude < 1e-8f) return;
        pole.Normalize();
        float x = (la * la - lb * lb + dist * dist) / (2f * dist);
        var mid = a + dir * x + pole * MathF.Sqrt(Math.Max(0f, la * la - x * x));
        var endRot = end.rotation;
        upper.rotation = Quaternion.FromToRotation(lower.position - a, mid - a) * upper.rotation;
        var e = lower.position;
        lower.rotation = Quaternion.FromToRotation(end.position - e, a + dir * dist - e) * lower.rotation;
        end.rotation = endRot;
    }

    // ------------------------------------------------------------------ holding, firing, reloading

    private static int _lastAmmo;
    private static float _reloadAt = -1f, _reloadCheck = -1f;
    private static int _ammoAtReload;

    private static void Hold(PlayerShootScript shooter, CameraPivot cp)
    {
        var gun = _pistol;
        ApplyMaterials(cp);

        OneHand.Update(gun, _fireWanted);
        gun.StrAug = shooter.strengthAug; // the strength implant halves its recoil, as the game has it for both hands' guns
        try { gun.gunUpdate(); }
        catch (Exception e) { Util.Warn("dual-gunUpdate", e); }

        var inv = Refs.Inventory;
        bool menu = Util.Alive(inv) && inv.invOn;
        float now = Time.unscaledTime;

        // Shoot.Fire sends each shot from the barrel toward Shoot.shootDirection (a point, not a direction), plus a cone
        // of spread that includes Shoot.playerConeRadius; PlayerShootScript.Update keeps both up to date only for the gun
        // in the right hand. Ours: straight at what the crosshair is on, with the same movement spread.
        UpdateAim(shooter);
        gun.shootDirection = _aimPoint;
        gun.playerConeRadius = shooter.CrosshairModifier;

        // Right click fires the pistol (the game's own fire path for the left gun).
        bool held = false;
        Reading = true;
        try { held = !menu && shooter.rmbBind is { } rmb && rmb.down(); }
        finally { Reading = false; }
        _fireWanted = held;

        bool reloadPending = gun.reloading || _reloadAt > 0f || _reloadRetryUntil > 0f;
        // Not while the sabre attacks: winding up, striking or recovering.
        bool attacking = shooter.isSwinging || shooter.meleeAttack || Combo.Winding || Combo.Cutting;
        if (held && !attacking && CanFire(shooter, cp, now) && !reloadPending && OneHand.MayShoot)
        {
            shooter.AkimboGun = gun;
            try { shooter.fire(true); }
            finally { shooter.AkimboGun = null; }
            _fireHeld = true;
            if (Block.Blocking && !_guardFireLogged)
            {
                _guardFireLogged = true;
                Plugin.L.LogInfo($"Dual wield: '{_lastName}' fires while she blocks.");
            }
        }
        else if (_fireHeld && (!held || attacking))
        {
            _fireHeld = false;
            shooter.dryFiredAkimbo = false;
            try { gun.releaseTrigger(); }
            catch (Exception e) { Util.Warn("dual-release", e); }
        }
        bool shot = gun.CurrentAmmoCount < _lastAmmo;
        _lastAmmo = gun.CurrentAmmoCount;
        StepKick(shot);
        NoteKick(shooter, gun, shot);

        // R reloads it with the game's own reload (Shoot.Reload: finds the ammo, plays the pistol's reload animation and
        // sounds; Shoot.gunUpdate loads the rounds when it's done). Right after a shot it waits for the pistol's firing
        // animation to finish (Shoot.Reload refuses while "Fire" is set), up to a moment; if it still won't start,
        // the rounds come straight from the inventory after the reload time.
        // Not while the Hook is out on its cord: the reload needs her sword hand on the magazine.
        bool pressed = !menu && shooter.reloadBind is { } reload && reload.justNowDown();
        if (OneHand.On)
        {
            // One shell at a time: R while she's loading one is for the next.
            if (pressed && gun.reloading) _nextShell = true;
            else if (_nextShell && !gun.reloading) { _nextShell = false; pressed = !menu; }
        }
        if (pressed && !reloadPending && !HookCord.HandRaised
            && gun.CurrentAmmoCount < gun.AmmoCount && HasSpareAmmo(gun)) // nothing to load: no reload, no reload move
        {
            _ammoAtReload = gun.CurrentAmmoCount;
            _reloadRetryUntil = now + (OneHand.On ? 2f : 0.6f); // (a spin after a shot goes first)
        }
        if (_reloadRetryUntil > 0f && OneHand.MayLoad)
        {
            try { gun.Reload(false); }
            catch (Exception e) { Util.Warn("dual-reload", e); }
            float time = Math.Clamp(gun.ReloadTime, 0.4f, 4f);
            if (gun.reloading)
            {
                _reloadRetryUntil = -1f;
                _reloadCheck = 1f;
                Plugin.L.LogInfo($"Dual wield: reloading '{_lastName}' ({gun.CurrentAmmoCount}/{gun.AmmoCount}), the game's reload ({gun.reloadTimer:F1} s).");
            }
            else if (now >= _reloadRetryUntil)
            {
                _reloadRetryUntil = -1f;
                _reloadAt = now + time;
                Plugin.L.LogInfo($"Dual wield: reloading '{_lastName}' ({gun.CurrentAmmoCount}/{gun.AmmoCount}), the game's reload didn't start" +
                                 $" (firing animation {(Util.Alive(_gunAnim) && SafeBool(_gunAnim, "Fire") ? "still on" : "off")}), loading it from the inventory.");
            }
        }
        // Before the rounds go in (and again when the game goes on with the next box by itself).
        if (!gun.reloading) _boxSeen = IntPtr.Zero;
        else if (gun.magToload is { } next && next.Pointer != _boxSeen)
        {
            _boxSeen = next.Pointer;
            KnowBoxes(gun);
        }
        // Safety net: a reload whose countdown doesn't move (Shoot.gunUpdate skipping the gun) is finished the way
        // gunUpdate would: the rounds it found go in, and the reload ends.
        if (gun.reloading)
        {
            float left = gun.reloadTimer;
            _reloadStall = Math.Abs(left - _lastReloadTimer) < 1e-6f ? _reloadStall + Time.deltaTime : 0f; // game time: paused doesn't count
            _lastReloadTimer = left;
            if (_reloadStall > 1f)
            {
                _reloadStall = 0f;
                Plugin.L.LogWarning($"Dual wield: the reload of '{_lastName}' stopped counting down ({left:F1} s left), finishing it.");
                try
                {
                    var mag = gun.magToload;
                    if (Util.Alive(mag) && gun.CurrentAmmoCount < gun.AmmoCount) gun.insertMag(mag);
                }
                catch (Exception e) { Util.Warn("dual-finish", e); }
                gun.magToload = null;
                gun.reloading = false;
                try { if (Util.Alive(gun.snakeWeaponAnim)) gun.snakeWeaponAnim.EndReload(); } catch { }
            }
        }
        else _reloadStall = 0f;

        if (_reloadCheck > 0f && !gun.reloading)
        {
            // The game's reload has finished (Shoot.gunUpdate counts it down and loads the rounds).
            _reloadCheck = -1f;
            if (gun.CurrentAmmoCount <= _ammoAtReload)
            {
                Plugin.L.LogInfo("Dual wield: the game's reload didn't load the left pistol, loading it from the inventory.");
                _reloadAt = now;
            }
            else Plugin.L.LogInfo($"Dual wield: '{_lastName}' reloaded ({_ammoAtReload} -> {gun.CurrentAmmoCount}/{gun.AmmoCount}).");
        }
        if (_reloadAt > 0f && now >= _reloadAt)
        {
            _reloadAt = -1f;
            LoadFromInventory(gun);
        }

        // The reload pose: in quickly, out over the last moment of the reload.
        float pose = 0f;
        if (gun.reloading) pose = Mathf.Clamp01(gun.reloadTimer / 0.3f);
        else if (_reloadAt > 0f) pose = Mathf.Clamp01((_reloadAt - now) / 0.3f);
        if (!OneHand.On) _reloadW = Mathf.MoveTowards(_reloadW, pose, Time.unscaledDeltaTime / 0.2f); // (with its own moves: Goal)
    }

    /// <summary>
    /// A shot throws her hand up, and her arm brings it back like a spring that never swings past. The harder the gun
    /// kicks, the farther (GunRotation, Goal) and the slower.
    /// </summary>
    private static void StepKick(bool shot)
    {
        float quick = 1f / Mathf.Lerp(0.024f, 0.077f, _power); // (highest this many seconds after the shot)
        float dt = Time.deltaTime, fade = Mathf.Exp(-quick * dt), way = (_kickSpeed + quick * _kick) * dt;
        _kick = (_kick + way) * fade;
        _kickSpeed = (_kickSpeed - quick * way) * fade;
        if (shot) _kickSpeed = Math.Max(_kickSpeed, quick * (float)Math.E * (1f - 0.5f * _kick)); // (less on top of one that isn't over)
    }

    private static float _viewKick; // the view's tilt as KickView left it

    /// <summary>
    /// PlayerShootScript.Update postfix: the view kicks up with the left gun's recoil. The game does that there for the gun
    /// in the right hand together with AkimboGun: up by their recoil (twice that without the strength implant, never past
    /// straight up), eased in and out in cameraAngleModifier. Ours is AkimboGun only while it fires, so its share was
    /// missing; it goes on top of what the game has just worked out, in the same way. Once the gun is gone, the game eases
    /// the rest out by itself.
    /// </summary>
    public static void KickView(PlayerShootScript shooter)
    {
        var mine = Refs.Shooter;
        if (!Active || !Util.Alive(_pistol) || !Util.Alive(mine) || mine.Pointer != shooter.Pointer) return;
        var tilt = shooter.cameraAngleModifier;
        if (_viewKick < -0.001f && tilt.x == _viewKick) return; // the game didn't ease it this time (paused): nothing to add to
        var cam = shooter.attachedCam;
        var cp = shooter.cameraScript;
        if (!Util.Alive(cam) || !Util.Alive(cp)) return;
        float up = Math.Min(_pistol.recoilAmount * (shooter.strengthAug ? 1f : 2f), 89.9f - cp.pitch);
        up = Math.Max(0f, up) * Mathf.Clamp01(Time.deltaTime * 10f);
        tilt.x -= up;
        _viewKick = tilt.x;
        if (up <= 0f) return;
        shooter.cameraAngleModifier = tilt;
        var turn = cam.transform.localEulerAngles;
        turn.x -= up;
        cam.transform.localEulerAngles = turn;
    }

    private static readonly HashSet<string> KickNoted = new();
    private static float _noteAt = -1f, _noteRecoil, _noteView, _noteKick;

    /// <summary>The log gets each gun's first kick: its recoil, and how far up the view and her hand went.</summary>
    private static void NoteKick(PlayerShootScript shooter, Shoot gun, bool shot)
    {
        if (shot && _noteAt < 0f && KickNoted.Add(_lastName))
        {
            _noteAt = Time.time + 0.4f;
            _noteRecoil = _noteView = _noteKick = 0f;
        }
        if (_noteAt < 0f) return;
        _noteRecoil = Math.Max(_noteRecoil, gun.recoilAmount);
        _noteView = Math.Max(_noteView, -shooter.cameraAngleModifier.x);
        _noteKick = Math.Max(_noteKick, _kick);
        if (Time.time < _noteAt) return;
        _noteAt = -1f;
        Plugin.L.LogInfo($"Dual wield: '{_lastName}' kicks: recoil {_noteRecoil:F1} (strength implant {(gun.StrAug ? "on" : "off")}), the view {_noteView:F1} degrees up, " +
                         $"her hand {_noteKick * Mathf.Lerp(Plugin.DualKickLight.Value, Plugin.DualKickStrong.Value, _power):F0} degrees (power {_power:F2}).");
    }

    private static bool _fireWanted, _nextShell; // the trigger held last frame; R pressed while she was loading a shell (OneHand)
    private static float _reloadRetryUntil = -1f;
    private static float _reloadStall, _lastReloadTimer = -1f;
    private static float _ranAt = -10f, _oursAt = -10f; // last time she ran; last time only our own entry blocked shooting
    private static bool _guardFireLogged;

    /// <summary>
    /// Whether the pistol may fire. The game stops all shooting while the weapon is lowered for sprinting
    /// (PlayerShootScript.Update sets canShoot false while CameraPivot.sprintLower is up, and a coroutine turns it back
    /// on a moment after). The left hand never lowers the pistol, so with [DualWield] FireWhileRunning it fires while
    /// running too (and for that moment after), as long as nothing else blocks shooting (PlayerShootScript.shootBlockers).
    /// </summary>
    private static bool CanFire(PlayerShootScript shooter, CameraPivot cp, float now)
    {
        if (Stunned.Now) return false; // (her sword has just bounced off somebody's guard)
        if (shooter.canShoot) return true;
        var move = Refs.Movement;
        bool lowered = (Util.Alive(move) && move.IsSprinting) || cp.sprintLower > 0.01f;
        if (lowered) _ranAt = now;
        var blockers = shooter.shootBlockers;
        // While she blocks or the hook is out on its cord, our own entry in the shoot-block list (Block) is there to hold
        // the blade's attacks; it doesn't stop the left pistol: she guards (the user's wish, 2026-12-26) or whirls with
        // one hand and shoots with the other. Nor does the moment after it, until the game's coroutine is through.
        bool ours = HookCord.HandRaised || Block.Blocking;
        bool clear = blockers is null || blockers.Count == 0 || (ours && OnlyOurs(blockers));
        if (!clear) return false;
        if (ours) _oursAt = now;
        if (!lowered && now - _ranAt > 0.6f && now - _oursAt <= 0.6f) return true;
        return Plugin.DualRunFire.Value && now - _ranAt <= 0.6f;
    }

    private static bool OnlyOurs(Il2CppSystem.Collections.Generic.List<GameObject> blockers)
    {
        var root = Plugin.Root;
        for (int i = 0; i < blockers.Count; i++)
        {
            var b = blockers[i];
            if (b is null || !Util.Alive(root) || b.Pointer != root.Pointer) return false;
        }
        return true;
    }

    private static bool SafeBool(Animator anim, string name)
    {
        try { return anim.GetBool(name); }
        catch { return false; }
    }

    /// <summary>Ammo for this pistol in the inventory: a box or magazine of one of its ammo types, not empty.</summary>
    private static bool HasSpareAmmo(Shoot gun)
    {
        try
        {
            var inv = Refs.Inventory;
            var types = gun.MagazineTypes;
            if (!Util.Alive(inv) || types == null) return true; // can't tell: let the game decide
            var wanted = new HashSet<int>();
            foreach (var t in types)
                if (Util.Alive(t)) wanted.Add(t.ammoNumber);
            foreach (var info in inv.itemsInInventory)
            {
                var box = Util.Alive(info) ? info.ammoScript : null;
                if (Util.Alive(box) && box.currentAmmoCount > 0 && wanted.Contains(box.ammoNumber)) return true;
            }
            if (!_noAmmoLogged)
            {
                _noAmmoLogged = true;
                Plugin.L.LogInfo($"Dual wield: R pressed, but there's no ammo for '{_lastName}' in the inventory.");
            }
            return false;
        }
        catch { return true; }
    }

    private static bool _noAmmoLogged;

    private static IntPtr _boxSeen; // the box or magazine of the reload going on that KnowBoxes has looked at
    private static bool _boxLogged;

    /// <summary>
    /// The game's loose .45 rounds are the only ones whose box doesn't know its own prefab (ammobox.ammotype.boxPrefab).
    /// Shoot.insertMag reads the size of the empties from it once the rounds are in, and stopped there with an error: the
    /// rest of the reload (the new count on the gun's icon in the inventory, magToload back to none, the magazine's click)
    /// was left out. It only happens when a gun loads loose .45 rounds: with the mod No Magazines, or in LoadFromInventory.
    /// So the boxes she carries for this gun are told their prefab first, as the game's other boxes know theirs.
    /// </summary>
    private static void KnowBoxes(Shoot gun)
    {
        try
        {
            var inv = Refs.Inventory;
            var types = gun.MagazineTypes;
            if (!Util.Alive(inv) || types == null) return;
            foreach (var info in inv.itemsInInventory)
            {
                var box = Util.Alive(info) ? info.ammoScript : null;
                if (!Util.Alive(box) || box.isMagazine || box.ammotype is not { } type || Util.Alive(type.boxPrefab)) continue;
                foreach (var t in types)
                {
                    if (!Util.Alive(t) || t.ammoNumber != box.ammoNumber) continue;
                    // The gun's magazines know the box of their rounds; with No Magazines the list has that box itself.
                    var prefab = t.isMagazine ? t.ammotype?.boxPrefab : t.gameObject;
                    type.boxPrefab = Util.Alive(prefab) ? prefab : box.gameObject;
                    box.ammotype = type; // (a struct in the game: what we changed is a copy)
                    if (!_boxLogged)
                    {
                        _boxLogged = true;
                        Plugin.L.LogInfo($"Dual wield: the box of loose '{type.name}' rounds for '{_lastName}' didn't know its prefab, " +
                                         $"told it ('{type.boxPrefab.name}', kept: {Util.Alive(box.ammotype.boxPrefab)}).");
                    }
                    break;
                }
            }
        }
        catch (Exception e) { Util.Warn("dual-box", e); }
    }

    /// <summary>Loads the pistol straight from matching loose ammo in the inventory (Shoot.insertMag does the counting).</summary>
    private static void LoadFromInventory(Shoot gun)
    {
        try
        {
            var inv = Refs.Inventory;
            var types = gun.MagazineTypes;
            if (!Util.Alive(inv) || types == null) return;
            var wanted = new HashSet<int>();
            foreach (var t in types)
                if (Util.Alive(t)) wanted.Add(t.ammoNumber);

            var boxes = new List<ammobox>();
            foreach (var info in inv.itemsInInventory)
            {
                var box = Util.Alive(info) ? info.ammoScript : null;
                if (Util.Alive(box) && !box.isMagazine && box.currentAmmoCount > 0 && wanted.Contains(box.ammoNumber)) boxes.Add(box);
            }

            KnowBoxes(gun);
            int before = gun.CurrentAmmoCount;
            foreach (var box in boxes)
            {
                if (gun.CurrentAmmoCount >= gun.AmmoCount) break;
                if (Util.Alive(box) && box.currentAmmoCount > 0) gun.insertMag(box);
            }
            gun.reloading = false;
            if (gun.CurrentAmmoCount > before && Util.Alive(gun.ReloadSound) && Util.Alive(Camera.main))
                AudioSource.PlayClipAtPoint(gun.ReloadSound, Camera.main.transform.position);
            Plugin.L.LogInfo(gun.CurrentAmmoCount > before
                ? $"Dual wield: loaded '{_lastName}' from the inventory ({before} -> {gun.CurrentAmmoCount}/{gun.AmmoCount})."
                : $"Dual wield: no loose ammo for '{_lastName}' in the inventory ({boxes.Count} matching boxes).");
        }
        catch (Exception e) { Util.Warn("dual-load", e); }
    }

    // ------------------------------------------------------------------ putting it back

    private static void End(string why)
    {
        var gun = _pistol;
        _pistol = null;
        _fireHeld = false;
        _dumpAt = -1f;
        _goalFrame = -1;
        try
        {
            var shooter = Refs.Shooter;
            if (Util.Alive(shooter) && Util.Alive(shooter.AkimboGun) && Util.Alive(gun) && shooter.AkimboGun.Pointer == gun.Pointer)
                shooter.AkimboGun = null;

            // Only if it's still ours: if the game has taken it (equipped, dropped) it's in the right place already;
            // then only the layers we changed and the game didn't go back (it sets just the pistol's own layer).
            bool ours = Util.Alive(gun) && Util.Alive(_anchor) && Util.IsUnder(gun.transform, _anchor);
            if (!ours && Util.Alive(gun))
            {
                foreach (var (part, layer) in OrigLayers)
                    if (Util.Alive(part) && part.Pointer != gun.transform.Pointer && part.gameObject.layer == _setLayer)
                        part.gameObject.layer = layer;
            }
            if (ours)
            {
                try { gun.releaseTrigger(); } catch { }
                // Its own Animator and its owner back as they were (off and none for a put-away gun). A reload still
                // running carries on where it is: Shoot.gunUpdate finishes it the next time the pistol is in a hand.
                if (Util.Alive(_gunAnim)) _gunAnim.enabled = _gunAnimWasOn;
                gun.owner = Util.Alive(_origOwner) ? _origOwner : null;
                var info = Info(gun);
                if (Util.Alive(info) && info.isFirstPersonTex != _origFpTex)
                {
                    try
                    {
                        if (_origFpTex) info.setFirstPersonMaterials(true);
                        else info.setThirdPersonMaterials(true, false, false);
                    }
                    catch (Exception e) { Util.Warn("dual-materials", e); }
                }
                var t = gun.transform;
                t.SetParent(Util.Alive(_origParent) ? _origParent : null, false); // a root stays in the holder's (its own) scene
                t.localPosition = _origLocalPos;
                t.localRotation = _origLocalRot;
                t.localScale = _origLocalScale;
                foreach (var (part, layer) in OrigLayers)
                    if (Util.Alive(part)) part.gameObject.layer = layer;
                gun.gameObject.SetActive(_origActive);
            }
            OrigLayers.Clear();
            Plugin.L.LogInfo($"Dual wield ended ({why}).");
        }
        catch (Exception e) { Util.Warn("dual-end", e); }
        finally
        {
            _origParent = null;
            _origOwner = null;
            _gunAnim = null;
            _reloadW = 0f;
            _reloadAt = _reloadCheck = _reloadRetryUntil = -1f;
            _fireWanted = _nextShell = false;
            OneHand.Drop();
        }
    }

    // ------------------------------------------------------------------ HUD

    private static GUIStyle _style, _shadow;

    /// <summary>The pistol's ammo, above the game's weapon panel (drawn from OnGUI, repaint only).</summary>
    public static void DrawHud()
    {
        if (!Active || !Plugin.DualHud.Value || Event.current.type != EventType.Repaint) return;
        var gun = _pistol;
        if (!Util.Alive(gun)) return;
        if (_style is null)
        {
            _style = new GUIStyle { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
            _style.normal.textColor = new Color(0.82f, 1f, 0.82f, 1f);
            _shadow = new GUIStyle(_style);
            _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
        }
        int reserve = 0;
        try { if (Util.Alive(Refs.Inventory)) reserve = Refs.Inventory.countMags(gun); } catch { }
        string text = $"{_lastName}   {gun.CurrentAmmoCount} / {reserve}{(gun.reloading ? "   reloading" : "")}";
        var r = new Rect(Screen.width - 520, Screen.height - 230, 480, 30);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, _shadow);
        GUI.Label(r, text, _style);
    }

    // ------------------------------------------------------------------ diagnostics

    /// <summary>
    /// Writes where everything is to the log (1.5 s after taking the pistol, 1 s after each view switch, and on the
    /// debug key). Positions are in the camera's frame: x right, y up, z forward, in metres.
    /// </summary>
    public static void Dump(string why)
    {
        try
        {
            var sb = new StringBuilder($"Dual wield [{why}]: ");
            if (!Active || !Util.Alive(_pistol))
            {
                sb.Append($"not holding a pistol (remembered: {_lastName ?? "none"}).");
                Plugin.L.LogInfo(sb.ToString());
                return;
            }
            var gun = _pistol;
            var t = gun.transform;
            var cp = Refs.Cam;
            var cam = Camera.main;
            var view = Util.Alive(cam) ? cam.transform : null;
            string C(Vector3 p) => V(view is null ? p : view.InverseTransformPoint(p));
            string D(Vector3 d) => V(view is null ? d : view.InverseTransformDirection(d));

            var info = Info(gun);
            sb.Append($"'{_lastName}' firstPerson={Util.Alive(cp) && cp.isInFirstPerson}");
            sb.Append($" materials={(Util.Alive(info) ? (info.isFirstPersonTex ? "first-person" : "third-person") : "?")}");
            if (Util.Alive(info)) sb.Append($" switchable={info.fpsSwitchable}");
            if (Util.Alive(cam)) sb.Append($" fov={cam.fieldOfView:F0}");

            sb.Append($"\n  grip: {_gripFrom}, wrist at {V(_gripPos)} in the pistol's frame");
            if (_hasBox) sb.Append($"; model box {V(_boxMin)} .. {V(_boxMax)}");
            sb.Append(_gripLineNote);

            sb.Append($"\n  camera frame: pistol {C(t.position)}");
            Renderer first = null;
            int on = 0, all = 0;
            foreach (var r in gun.GetComponentsInChildren<Renderer>())
            {
                if (!Util.Alive(r)) continue;
                all++;
                if (r.enabled) on++;
                if (first is null && r.enabled) first = r;
            }
            if (first is not null) sb.Append($" drawn at {C(first.bounds.center)}");
            if (Carry.LeftArmBones(out var upper, out var lower, out var hand))
            {
                sb.Append($", shoulder {C(upper.position)} elbow {C(lower.position)} wrist {C(hand.position)}");
                if (_goalFrame >= 0)
                    sb.Append($", goal {C(_goalPos)} ({Time.frameCount - _goalFrame} frames ago, wrist {(hand.position - _goalPos).magnitude * 100f:F0} cm from it)");
                else sb.Append(", no IK goal set yet");
            }
            sb.Append($", aim point {C(_aimPoint)}");
            var shot = gun.direction;
            if (shot.direction.sqrMagnitude > 0.5f)
            {
                float off = Vector3.Angle(shot.direction, _aimPoint - shot.origin);
                sb.Append($"\n  last shot: from {C(shot.origin)} going {D(shot.direction)}, {off:F1} deg from the crosshair point" +
                          $" (crosshair ray {D(_aimRay.direction)}, spread {gun.recoilAmount + gun.moddedConeRadius + gun.playerConeRadius:F1} deg);" +
                          "");
            }
            sb.Append($"\n  pistol barrel {D(t.forward)} up {D(t.up)}; scale {V(t.lossyScale)}");
            Recoil(out var recoilMove, out var recoilTurn);
            sb.Append($"; recoil carried by the hand: grip moved {V(recoilMove)}, turned {Quaternion.Angle(Quaternion.identity, recoilTurn):F1} deg" +
                      $" (recoil amount {gun.recoilAmount:F2}, kick {_kick:F2})");
            sb.Append(_hasGripLine
                ? $"\n  hold: fist around the grip (grip middle {V(_gripCentre)}, half thickness {_gripHalf:F3}" +
                  (_intoPalm > 0f ? $", {_intoPalm * 100f:0.#} cm closer to the palm" : "") + ")"
                : "\n  hold: no grip found on the model (grip point on the wrist, barrel at the aim)");
            sb.Append($"; points {_aimError:F1} deg off the aim, hand goal turned {Quaternion.Angle(Quaternion.identity, _aimFix):F1} deg to fix it," +
                      $" hand strays {_handDrift:F1} deg from its goal's turn");
            if (Carry.LeftArmBones(out _, out _, out var leftHand))
            {
                var invGun = Quaternion.Inverse(t.rotation);
                if (HandShape.Points(leftHand, out var lw, out var li, out var ll))
                    sb.Append($"\n  left hand in the pistol's frame: wrist {V(invGun * (lw - t.position))} index {V(invGun * (li - t.position))} little {V(invGun * (ll - t.position))}");
                sb.Append($"\n  {HandShape.DescribeFingers(leftHand)}");
            }

            var ik = Carry.PlayerIK;
            if (Util.Alive(ik))
                sb.Append($"\n  IK: active={ik.ikActive} oneHanded={ik.oneHanded} leftGrab={ik.leftGrab} shimmy={ik.Shimmy} noHands={ik.noHands}" +
                          $" game's left-hand weight {_gameLeftWeight:F2}");

            if (Util.Alive(_gunAnim))
                sb.Append($"\n  pistol animator: on={_gunAnim.enabled} (was {_gunAnimWasOn}), Fire={SafeBool(_gunAnim, "Fire")} Reload={SafeBool(_gunAnim, "Reload")}," +
                          $" reloading={gun.reloading} ({gun.reloadTimer:F1} s left), reload pose {_reloadW:F2}");
            else sb.Append("\n  pistol animator: none");
            sb.Append($"\n  model: renderers {on}/{all} drawn, layer {t.gameObject.layer}");
            if (first is not null)
            {
                var mat = first.sharedMaterial;
                sb.Append($", '{first.name}' layer {first.gameObject.layer}");
                if (Util.Alive(mat)) sb.Append($" material '{mat.name}' shader '{(Util.Alive(mat.shader) ? mat.shader.name : "?")}'");
            }

            sb.Append($"\n  points on the pistol (its frame): RightGrab {GripText(t, gun.RightGrab)}, LeftGrab {GripText(t, gun.LeftGrab)}, " +
                      $"magPosition {GripText(t, gun.magPosition)}, muzzle {GripText(t, gun.muzzle)}");
            if (Util.Alive(gun.magPosition))
            {
                var invGun = Quaternion.Inverse(t.rotation);
                sb.Append($" (magazine up {V(invGun * gun.magPosition.up)}, forward {V(invGun * gun.magPosition.forward)})");
            }

            var body = Util.Alive(Refs.Movement) ? Refs.Movement.transform : null;
            sb.Append($"\n  holder '{PathOf(_anchor)}' in scene '{_anchor.gameObject.scene.name}'");
            if (body is not null) sb.Append($"; player '{PathOf(body)}' scale {V(body.lossyScale)}");
            Plugin.L.LogInfo(sb.ToString());
        }
        catch (Exception e) { Util.Warn("dual-dump", e); }
    }

    private static string GripText(Transform gun, Transform g)
    {
        if (!Util.Alive(g)) return "none";
        var p = Quaternion.Inverse(gun.rotation) * (g.position - gun.position);
        return $"'{PathOf(g)}'{(Util.IsUnder(g, gun) ? "" : " (not on the pistol)")} at {V(p)}";
    }

    // ------------------------------------------------------------------ helpers

    private static ItemInfo Info(Shoot gun)
    {
        if (!Util.Alive(gun)) return null;
        var info = gun.itemInfo;
        return Util.Alive(info) ? info : gun.GetComponent<ItemInfo>();
    }

    private static int _setLayer = -1;

    /// <summary>Puts every part of the gun on one layer, remembering each part's own layer.</summary>
    private static void SetLayers(Transform root, int layer)
    {
        OrigLayers.Clear();
        _setLayer = layer;
        var stack = new Stack<Transform>();
        stack.Push(root);
        while (stack.Count > 0 && OrigLayers.Count < 512)
        {
            var t = stack.Pop();
            OrigLayers.Add((t, t.gameObject.layer));
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) stack.Push(t.GetChild(i));
        }
    }

    private static string ItemName(Shoot gun)
    {
        var info = gun.GetComponent<ItemInfo>();
        var name = Util.Alive(info) && !string.IsNullOrWhiteSpace(info.ItemName) ? info.ItemName : gun.gameObject.name;
        return name.Replace("(Clone)", "").Trim();
    }

    private static string PathOf(Transform t)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 6 && t is not null; i++, t = t.parent)
            sb.Insert(0, i == 0 ? t.name : t.name + "/");
        if (t is not null) sb.Insert(0, ".../");
        return sb.ToString();
    }

    internal static string V(Vector3 v) =>
        string.Create(CultureInfo.InvariantCulture, $"({v.x:F2}, {v.y:F2}, {v.z:F2})");
}
