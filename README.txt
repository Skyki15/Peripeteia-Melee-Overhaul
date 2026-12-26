Melee Overhaul 1.5.8 (Peripeteia)
==================================

Melee Overhaul reworks how the sabre, the Sword of Stalingrad and the SKS
bayonet handle: block and deflect bullets, perfect parries that send them
back, slash combos, a pistol in the off hand, a heavy two-handed sword with
a jump attack, and a bayonet that stabs and shoots. It also adds two new
weapons: the Hook, with a cord that pulls enemies in, and the Katana,
drawn from a sheath at her hip. First and third person.


FEATURES
--------
Sabre
- Block: hold a mouse side button and the sabre rises into a guard. It
  deflects bullets and enemy melee hits coming from the front, with a
  clang, sparks and a little recoil. A blocked bullet ricochets off the
  blade in a random direction (it can hit whoever is that way). Each
  blocked bullet costs a little energy; without energy left, bullets
  go through.
- Perfect parry: press block just before a bullet hits and it flies back
  to wherever your crosshair points, with 5x damage. If it kills an
  enemy, she gets energy back: 5 percent of the full bar, or 10 percent
  for a headshot. With the Sabre, a second one within 1.2 seconds swings
  back the other way, from high on her right to low on her left.
  Against full auto only the first bullet of a burst can be parried:
  press block before the enemy starts to fire. That bullet flies back,
  but she doesn't swing; the swing is for guns that fire single shots.
- Combo: attacks chain into fast slashes, left to right and right to left,
  with a light trail on the blade. You can attack while running.
- Stab (right click), as long as no pistol is in her left hand (then
  right click fires the pistol): hold right click and she stands low with
  both hands on the hilt, the blade pointing ahead. Let go and she lunges
  with both arms stretched out: up to twice the damage after a second.
  The stab carries her forward, in mid-air too: 3 metres for a tap, 8
  metres fully charged (as far as the Katana's dash cut), less when the
  blade hits something. Held for 0.7 seconds or longer it also
  does 5 times the damage from behind, runs enemies through and sticks in
  a wall: you can stand on the sabre, pick it up again and jump on (the
  "sword hop"). To always have the stab, switch PistolInLeftHand off (see
  SETTINGS).
- Carry: the sabre is held one-handed and carried low. When you're not
  blocking or attacking, her sword arm hangs and swings naturally. After
  an attack, a parry or a block it goes straight back down to her side.
- Dual wield: the last pistol you held goes into her left hand.
  - Right click fires it, also while running. It has the gun's full
    recoil: the view kicks up as with the gun in her right hand, and
    the shot throws her arm up (hard with a shotgun, little with a
    submachine gun).
  - R reloads it with both hands. You can't block while it reloads (a
    raised guard drops when the reload starts).
  - It works with every gun small enough to hold in one hand, plus the
    Stetchkin, the Model 3 revolver and two sawn-off shotguns (the
    Communist Party Shotgun and the TOZ-34 Obrez). Left out: the PP-90
    (a compact two-handed SMG) and the Dual PP2000 (already a pair).
  - The Winchester 1887 from the Firearm Expansion mod (0.7.0 or newer)
    goes there too. She spins it round its lever after every shot. R: she
    holds it up by the open lever and pushes a shell in with her sword
    hand (press R again for the next one), then she flips it shut.

Hook (a new weapon)
- Melee Overhaul adds the Hook to the game: a heavy iron hook on a wrapped
  handle (price 100). Vendor Jan and the arena's gun shop computer
  sell it. The Peripeteia Cheat Menu
  lists it too (Items, Weapons).
- Held and carried in one hand like the sabre, with the pistol in the left
  hand, but no guard: no block, no parry. Its two slashes are diagonal:
  top left to bottom right, then top right to bottom left. Each slash
  does 75 damage.
- The block key swings it on its cord: hold it and she whirls the hook
  round beside her, let go and it flies where you aim. The longer she
  whirls it, the farther, faster and harder it flies: 5 m and 50 damage
  when let go at once, 15 m and 150 damage after 1.2 seconds (it spins
  faster and louder as it charges). Most enemies have 100 health, some
  300 or 500.
- If the hit kills, the body is yanked through the air to your feet (a
  body it catches is pulled in too). Someone still alive just takes the
  damage. Machines are never pulled. On a wall or the floor it clashes (dust,
  sparks or a splash, as for a slash, and a clang) and bounces off.
  Crates and other breakables take a slash's damage from it. Then it
  flies back into her hand.
- Press the block key again while a body is pulled in (or already while
  the hook flies) and the cord pulls her toward it too. Close to the body
  she lets go and flies on with the speed: a movement boost. That flight
  never gives her fall damage.
- Its model is built into Melee Overhaul: no other mod is needed.
  (Modders: a Hook folder in Model Replacer's Models folder gives it
  another model.)
- Hook model by MAN_ticore (Creative Commons), used with credit. The
  hook's design comes from Madness Combat.

Katana (a new weapon)
- Melee Overhaul adds a Katana to the game: a curved, single-edged sword
  with a wrapped handle (price 150). Vendor Jan and the arena's gun shop
  computer sell it, and it's in the Peripeteia Cheat Menu (Items,
  Weapons).
- Sheath: while the Katana is on her quickslot bar (1-0), a black
  lacquered sheath hangs at her left hip, edge up. Equipped, the Katana
  stays in the sheath and her hands are free.
- Four attacks:
  1. Rising cut from her bottom left diagonally up to her top right,
     her right hand alone on the hilt. She holds the blade up there a
     moment before she brings it back. With the Katana in its sheath
     this is the draw cut, straight out of the sheath.
  2. Diagonal cut from top right to bottom left, both hands on the hilt.
  3. Flat cut from left to right.
  4. Flat cut from right to left.
  Hold the attack button (or keep clicking) and she keeps cutting: 1, 2,
  3, 4, then 1 again. Every cut does 50 damage, a little slower than the
  sabre's. Let go, and she holds it ready for 2 seconds after the last
  cut, then puts it back in its sheath: the blade's tip finds the
  sheath's mouth and slides in along it.
- Dash cut (right click): she drops low into an iai stance, hand on
  the hilt, then dashes about 8 metres ahead, where she looks, cutting
  from left to right as she goes, straight out of the sheath if the
  Katana is in it. Everyone near her path takes 100 damage, and she
  passes through them. She ends low, bent forward, her sword arm swept
  up to the right, and holds it a moment. Only on the ground; a wall
  stops the dash.
- The block key draws it at once into a hanging guard: both hands up by
  the right side of her head, the blade slanting down across in front of
  her to the left. It deflects bullets with ricochets like the sabre, and
  its perfect parry window is 0.25 s, the same as the sabre's; a kill
  with it gives energy back too. Parry again within 1.2 seconds and she
  swings back the other way. Let go of the block key and she lowers it,
  holds it ready for 2 seconds, then puts it away. Attack from the guard
  and she cuts straight from it.
- No pistol in the left hand: both hands are for the sword.
- Sounds of its own: drawing it, its cuts and putting it back in the
  sheath. (WAV files named draw.wav, slash1.wav, slash2.wav ... and
  sheath.wav in a Katana folder in BepInEx\plugins\MeleeOverhaul replace
  them.)
- Its model is built into Melee Overhaul: no other mod is needed.
  (Modders: a Katana folder in Model Replacer's Models folder gives it
  another model.)
- Katana model by Colorado Stark (OpenGameArt.org), released into the
  public domain (CC0). The sheath was made for Melee Overhaul.

Sword of Stalingrad
- Vendor Jan and the arena's gun shop computer sell it.
- Held with both hands on the hilt, with its own slow and heavy slashes:
  right to left, then left to right. Each slash does 75 damage.
- Jump attack: attack in mid-air and she raises the sword over her head.
  It comes crashing down the moment she lands, with a ground slam effect,
  for 150 damage.
- Spin cut (right click): she turns once all the way round with the
  sword held out, carried about 3 metres forward as she turns. Each
  turn hits everyone the blade reaches (about 2 metres around her)
  once, 50 damage. Hold right click (or keep pressing it) and she
  keeps spinning, about 3 metres further each turn, toward where you
  look. Only on the ground.
- Every enemy she kills with it gives her 3 percent of her full energy
  bar back: slashes, spin cut and jump attack.
- Its own swing sounds.
- It can block like the sabre (blocked bullets ricochet too), but has no
  perfect parry.
- She moves a little slower while carrying it.

On her body
- While they're on her quickslot bar (1-0) but not in her hands, the
  Sabre and the Hook hang at her left hip through her belt, and the
  Sword of Stalingrad on her back, hilt over her right shoulder (not
  shown in first person). The Katana's sheath is described above.
- The Sword of Stalingrad sits in its red scabbard, the game's own one
  that Iskander Dzhugashvili wears. While the sword is in her hands the
  empty scabbard stays on her back.
- Switch WeaponsOnBody off (see SETTINGS) to show none of them.
- Leaning with a sword keeps her hands on it.

Melee Editor
- Switch on Debug > MeleeEditor (off by default), then press End with
  a Katana, Sabre, Sword of Stalingrad or Hook in her hands to change
  its poses with the mouse (see MeleeEditor under SETTINGS). The mod's
  own poses are the defaults; your saved ones replace them.

SKS bayonet
- In the bayonet fire mode: left click stabs, right click shoots (no
  zoom), R reloads.
- The bayonet's hitbox is larger, so it is easier to hit enemies with.


REQUIREMENTS
------------
- Peripeteia (Steam, PC).
- BepInEx 6 bleeding edge, build 793, Unity IL2CPP x64 (the version the
  mod was tested with). The file is
      BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip
  from https://builds.bepinex.dev/projects/bepinex_be
  BepInEx 5 and the "Unity.Mono" versions do NOT work: the game is IL2CPP.
- Recommended: Flexible Finger Bones 1.0.0 or newer, a mod of its own. It
  closes her fingers round the weapons. Without it everything else works,
  but her hands stay open, as the game made them.


INSTALLATION
------------
1. Open the game folder: in Steam, right-click Peripeteia > Manage >
   Browse local files (the folder with Peripeteia.exe in it).
2. Extract the BepInEx zip into that folder. Next to Peripeteia.exe there
   is now a BepInEx folder, a dotnet folder, winhttp.dll and
   doorstop_config.ini.
3. Start the game once, wait for the main menu, then quit. The first start
   takes a few minutes and needs an internet connection: BepInEx downloads
   Unity's engine libraries once and builds the files mods need from them.
   After that it works offline. A black console window with BepInEx's log
   opens together with the game; that is normal.
4. Extract this mod's zip into the game folder too, so the mod ends up at
       Peripeteia\BepInEx\plugins\MeleeOverhaul\MeleeOverhaul.dll
   (the sounds and the Hook's and Katana's models are built into the DLL).
5. Start the game. The console (and BepInEx\LogOutput.log) now shows
       Melee Overhaul 1.5.8 loaded

Steam Deck / Linux (Proton): BepInEx only loads with this in the game's
launch options (Steam > right-click Peripeteia > Properties > General >
Launch options):
    WINEDLLOVERRIDES="winhttp=n,b" %command%

To hide the console window: in BepInEx\config\BepInEx.cfg, under
[Logging.Console], set Enabled = false.

You can install or remove the mod in the middle of a playthrough. Its new
items, the Hook and the Katana, are left out of a save loaded without the
mod.


SETTINGS
--------
Everything is tuned in the mod. The file
BepInEx\config\community.peripeteia.meleeoverhaul.cfg is created on the
first start (edit it while the game is closed). With the Peripeteia Mod
Configurator installed, these are in its menu (the "Mod Configurator"
button on the main menu and in the Esc menu) and can be changed in-game.

[General]
- Enabled       On/off. Default on.
- BlockKey      Key held to block. Default Mouse3 (a mouse side button).
- BlockKeyAlt   A second block key. Default Mouse4 (the other side
                button). None = no second key.
- DingVolume    Volume of the block clang, up to 4x. Default 1.
- WeaponsOnBody Show the Sabre, the Hook and the Katana's sheath at her
                hip and the Sword of Stalingrad on her back while they
                are not in her hands. Off: only the game's own holstered
                weapons are left. The Katana's sheath still shows while
                the Katana is equipped. Default on.
- ParryKillEnergyBody
                (This and the next five: only in the settings file, not
                in the menu.) What she gets back for killing an enemy
                with a perfect parry: 1 to 10 percent of her full energy
                bar.
                Default 5.
- ParryKillEnergyHead
                The same for a headshot. Default 10.
- StalingradKillEnergy
                What she gets back for each enemy she kills with the
                Sword of Stalingrad: 1 to 10 percent of her full energy
                bar. Default 3.
- BlockUsesEnergy
                Blocking bullets costs energy. Without enough energy
                left, bullets go through her guard.
                Default on.
- BlockEnergySabreKatana
                What each bullet blocked with the Sabre or the Katana
                costs: 0.1 to 5 percent of her full energy bar.
                Default 1.
- BlockEnergyStalingrad
                The same for the Sword of Stalingrad. Default 0.5.

[DualWield]
- PistolInLeftHand
                The last pistol she held goes into her left hand when
                she draws the sabre or the Hook. Off: her left hand
                stays empty, and right click is always the sabre's
                stab. Default on.

[Hook]
- ChargeCircle  While the Hook charges, the reload circle in the middle
                of the screen fills up; a full ring = fully charged.
                Default on.

[Debug]
- ShowHitbox    Show the blade's and the bayonet's hitbox. Default off.
- SheathEditor  (Only in the settings file, not in the menu.) Switch
                on to move the Katana's sheath yourself: press End in game
                while the sheath shows. Drag with the mouse to move and turn
                it, Ctrl+S saves it (to
                community.peripeteia.meleeoverhaul.sheath.txt in the config
                folder). Default off.
- KatanaHoldEditor
                (Only in the settings file, not in the menu.) Press
                End in game with the Katana in her hands to move and turn
                how she holds it ready (between cuts, before she puts it
                away). She keeps it out while the editor is open.
                Drag with the mouse, Ctrl+S saves it (to
                community.peripeteia.meleeoverhaul.katana-hold.txt in the
                config folder). Default off.
- MeleeEditor    The Melee Editor, for every melee weapon of the mod.
                Press End in game with the Katana in her hands to change
                its poses with the mouse: the four attacks, putting it
                back in the sheath, the dash cut (right click), the
                guard (block key; G picks it), the two swings after a
                perfect parry (H and J pick them), how she holds it ready,
                where both hands grip the hilt (with the
                elbows and each finger), and where her hands go while it
                is sheathed (the same), and where the sheath sits on her
                hip (in Sheathed idle; every pose and the ready hold can
                move it from there). Shift+1-9 picks the move, 1-5 (or
                Tab) its pose. Not equipped (Shift+0) places the sheath
                for when the Katana isn't in her hands; End opens right
                on it then. P plays a move slowly. V
                switches to a free camera around her (middle drag turns,
                wheel zooms, W A S D / Q E fly, Shift+V resets it).
                Ctrl+S saves it (to
                community.peripeteia.meleeoverhaul.katana-attacks.txt in
                the config folder). Default off: switch it on in the
                settings file or the Mod Configurator's menu.
                With the Sabre in her hands, End opens it on the Sabre
                instead: its two slashes, the swing after a perfect
                parry, the guard, how it hangs in her hand and at her
                hip, the stab, and the follow-up parry (Shift+1-8 picks
                which), with both hands' fingers. The stab (only while
                no pistol is in her left hand) has two poses, its stance
                and its lunge. The follow-up parry has a fifth pose, Way
                back: she swings round past it into her guard.
                Saved to
                community.peripeteia.meleeoverhaul.sabre-poses.txt.
                The same with the Sword of Stalingrad (its two slashes,
                the jump attack, the spin cut, the guard; saved to
                ...stalingrad-poses.txt) and with the hook (its two
                slashes and its fingers at rest; ...hook-poses.txt).
- Profile       Write timing measurements to the log. Default off.

Her fingers: they are a mod of their own now, Flexible Finger Bones (see
REQUIREMENTS), with its own settings file. The [Fingers] settings that may
still be in this mod's file do nothing any more.

The mod also writes community.peripeteia.meleeoverhaul.grips.txt to the
config folder: how the sabre sits in her hand, measured the first time you
draw it. Delete it to have it measured again.

Sounds: the block ricochet, the sound of pressing block with the Katana,
the sabre or the Sword of Stalingrad, and the Sword of Stalingrad's swing
sounds are
built into the DLL. To use your own, put a ricochet.wav, a block.wav,
or a folder
named TwoHandedSwing with WAV files in it (one is picked at random for
each swing), next to MeleeOverhaul.dll.


UNINSTALL
---------
Delete the folder BepInEx\plugins\MeleeOverhaul (and, if you like, the
files BepInEx\config\community.peripeteia.meleeoverhaul.cfg and
community.peripeteia.meleeoverhaul.grips.txt). A Hook or Katana in a
save is left out when that save is loaded without the mod.


CHANGELOG
---------
1.5.8  Her fingers need the mod Flexible Finger Bones now. It was built
       in before; other mods use it too, so it is a mod of its own again.
       Without it everything else works, but her hands stay open.
       The Sabre's stab from the original game is back: hold and let go
       of right click while no pistol is in her left hand. Charged up it
       sticks in walls again. New: a two-handed stance while you hold
       it, a long lunge when you let go, and a dash with the stab, up
       to 8 metres, in mid-air too. The Melee Editor can change its
       poses and its timing (Shift+7).
       Also new: killing an enemy with a perfect parry (Sabre or Katana)
       gives energy back, 5 percent, or 10 percent for a headshot. Every
       kill with the Sword of Stalingrad gives 3 percent.
       The Sabre's and the Katana's perfect parry have a follow-up:
       parry again within 1.2 seconds and she swings back from right to
       left. The Melee Editor can change it (Sabre: Shift+8), and now
       both of the Katana's parries too (H and J).
       The Sabre's first perfect parry is half again as fast and turns
       her further to the right, and the blade no longer turns over at
       the end of the swing.
       Against full auto only the first bullet of a burst can be a
       perfect parry, and it flies back without the parry's swing.
       After a cut, a stab, a parry or a block she lowers the Sabre
       straight to her side now. She used to hold it up in front of her
       first. The same with the Hook after its slashes.
       Fixed: the Sabre flipped over in her hand when she raised or
       lowered her guard. It also jumped when she blocked in the middle
       of an attack, when she parried or attacked right after pressing
       or letting go of block, and at the end of a perfect parry.
       Fixed: attacking during a perfect parry's swing did hit, but the
       cut wasn't shown (Sabre and Katana). The Katana also jumped when
       block was let go at the end of that swing.
       Fixed: at the end of a cut her forearm snapped over in a single
       frame, easy to see in first person (every melee weapon).
       Fixed: the Sword of Stalingrad flipped over in her hands between
       two slashes when the second click came while she was still
       bringing the sword back.
       Fixed: the Sword of Stalingrad jumped around, even out of her
       hand, when she blocked in the middle of a slash. It goes over into
       her guard smoothly now, and a slash clicked as the guard comes
       down starts from there.
1.5.7  New setting WeaponsOnBody: switch it off and the mod no longer
       shows the melee weapons at her hip and on her back while they are
       put away.
1.5.6  Blocking bullets costs energy by default now: 1 percent a bullet
       with the Sabre and the Katana, 0.5 percent with the Sword of
       Stalingrad. It can be changed or switched off in the settings
       file (no longer in the Mod Configurator's menu).
1.5.5  New settings: BlockCostsEnergy (blocking bullets costs energy, off
       by default) with BlockEnergyCost (1 to 5 percent a bullet), and
       PistolInLeftHand (switch it off and no pistol goes into her left
       hand). The finger settings are only in the settings file now.
       The block clang is quieter by default (DingVolume 1, was 3).
1.5.4  Works with the Metanoia game update of December 2026: the Melee
       Editor opens again, and the knife, the sword on her back and the
       flying hook are placed right before drawing again. Her arms also
       follow the mod's moves far out in the biggest levels. Needs that
       game version or newer.
1.5.3  Dual wield: the gun in her left hand has real recoil. Every shot
       kicks the view up as it does with that gun in her right hand
       (it didn't before), and throws her arm and the gun up harder.
1.5.2  Dual wield: the Winchester 1887 (Firearm Expansion 0.7.0) goes
       into her left hand too, with the Sabre or the Hook in the right
       one. She spins it round its lever after every shot, loads it
       shell by shell with her sword hand and flips it shut.
1.5.1  The Sword of Stalingrad goes on her back in its red scabbard (the
       game's own, as Iskander Dzhugashvili wears it). While it's in her
       hands the empty scabbard stays on her back. The arena's gun shop
       computer (the Vendor Computer where the other weapons are sold)
       sells the Hook, the Katana and the Sword of Stalingrad too.
1.5.0  Vendor Jan sells the Hook, the Katana and the Sword of
       Stalingrad. The Hook is no longer put in the basement stash.
       New weapon: the Katana, in a sheath at her left hip.
       Four cuts that chain, a draw cut, a hanging guard with perfect
       parry, and a dash cut (right click). She puts it back in the
       sheath after 2 seconds.
       Sword of Stalingrad: spin cut (right click), stronger slashes.
       The Sabre, the Hook and the Sword of Stalingrad hang on her body
       while they're on the quickslot bar.
       Flexible Finger Bones is built in: her fingers close round what
       she holds.
       A block sound for the Katana, the Sabre and the Sword of
       Stalingrad. Leaning keeps her hands on the sword.
       Melee Editor (Debug > MeleeEditor, off by default): press End to
       change every melee weapon's poses.
       Fixed: equipped swords showed for a split second as the game
       holds them.
1.0.10 The Hook's textures are half the size (1024): a shorter hitch
       the first time it shows up.
       The reload circle shows the Hook's charge (Hook > ChargeCircle).
1.0.9  Longer Hook throws: 5 m let go at once, 10 m at half charge,
       15 m fully charged (was 4 to 12 m).
1.0.8  Hook boost: press the block key again while a body is pulled in
       and the cord pulls her toward it too. She lets go close to the
       body and flies on with the speed.
1.0.7  With the Hook and the left-hand pistol, the pistol fires while the
       Hook whirls or is out on its cord. It doesn't reload then.
1.0.6  A bullet stopped by an ordinary block ricochets off the blade in a
       random direction, with its normal damage: it can hit whoever is
       that way. A perfect parry still sends it where you aim.
       Ricochets and perfect parries leave an orange tracer line. A
       blocked bullet or melee attack no longer draws blood on Marie: it
       hit the sabre, not her.
1.0.5  The Hook's throw always leaves her hand. Let go at the bottom of
       its swing, it could catch on a puddle or the floor beside her and
       come straight back. Someone against a wall or lying on the floor
       is now caught before the wall or the floor. The thrown Hook clashes
       on walls and the floor (the game's impact for the surface and a
       clang) and bounces off; it stops on them with its head, not with
       the end of its handle. It breaks crates like a slash does. The
       longer it whirls before the throw, the farther, faster and harder
       it flies (4 m and 50 damage let go at once, 12 m and 150 damage
       after 1.2 seconds). Its hit no longer kills outright: only a hit
       that kills pulls the body in. Hook slashes do 75 damage. The
       Hook is now found in Marie's basement stash, once per
       playthrough. Its hitbox now fits the hook (it was the sabre's,
       1.5 m long). The Hook shows its model without Model Replacer
       (the model is built into the mod now).
1.0.4  New weapon: the Hook. Held in one hand like the sabre, with the
       left-hand pistol, no guard, two diagonal slashes, and a cord on the
       block key that kills whoever it hooks and pulls the body in.
1.0.3  Dual wield: the PP-90 and the Dual PP2000 no longer go into the
       left hand (a two-handed SMG and a pair, just small enough to pass
       as pistols). The Communist Party Shotgun and the TOZ-34 Obrez
       (sawn-off shotguns) can be dual wielded. The FK Covert sits a
       little closer to her in the left hand. The Matever 6 sits in her
       palm (its size was misread, so her fist closed below and behind
       the grip), and so does the RAK (its folding stock made the hand
       reach for the wrong spot). The MP5K and the TEC 9 sit closer in
       her palm. No blocking while the left pistol reloads.
1.0.2  The sparks of a block also fly off the blade in first person (they
       appeared above it).
1.0.1  In third person the sparks of a block now fly off the sabre's blade
       (they appeared in front of the camera, far from her).
1.0.0  First release.
