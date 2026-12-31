Melee Overhaul 1.5.14 (Peripeteia)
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
  deflects bullets coming from the front, with a clang, sparks and a
  little recoil. A blocked bullet ricochets off the blade in a random
  direction (it can hit whoever is that way). Each blocked bullet costs
  a little energy; without energy left, bullets go through.
- Blades against blades: her guard also stops swords and bayonets, like
  Iskander's Sword of Stalingrad. Blocking takes half the damage off.
  Press block just before the blade hits (a perfect block) and it does
  no damage at all. The Katana can do it too. The Sword of Stalingrad
  can't, but its block takes 65 percent off. Blocking blades costs no
  energy. Swords clash with sounds of their own.
- Iskander fights with the Sword of Stalingrad the way she does: her two
  slashes, one to three in a row. Each slash does 30 damage once (the
  game's own swing killed her at a touch), with the same light trail on
  the blade as hers. A perfect block doesn't stop him: the next slash of
  the row still comes.
- As an enemy he has 1000 health, in the boss fight of the story as well as
  out of the Cheat Menu. When he is a friend his health stays as it was.
- A bullet to the head doesn't kill him at once, as it does everyone in the
  base game. It does double damage. His arms and legs can't be shot or cut
  off while he lives. (With Enhanced Combat AI 1.64.0 bullets don't kill
  anyone else like that either.)
- When she is 26 to 40 metres away, Iskander leaps at her: 5 to 6 metres
  up (less under a ceiling), over to her, and down on the ground in front of
  her with her own jump attack, for 150 damage. It can't be parried: a
  perfect block takes off no more than any other block, so get out of the way
  or dodge. While she isn't looking at him he does it from 10 metres on. It
  hurts whoever stands within 2 metres of where the sword comes down. He
  aims for where she is running to, until shortly before he lands, so
  running on doesn't help: dodge at the last moment, or block it. He only
  leaps when he can see her and the way is free, and he needs 3 to 5
  seconds before the next one. If you use Enhanced Combat AI too, get its
  version 1.63.1 or newer: the older ones don't know when he leaps now.
- When she is about 3.5 to 6.5 metres away, Iskander can stab: he stops,
  draws the sword back with both hands for half a second, its point at her,
  and lunges at her, up to 7 metres. The lunge is quick: it hits after 0.1
  seconds. It does 50 damage. He turns after her until he lunges, so don't
  dodge too early: do it as he comes. Her guard and a perfect block work
  too. While he lunges and for 0.4 seconds after it he can't block anything:
  no cut, no bullet, and no special attack either. That's the moment to hit
  him. He doesn't stab while she shoots at him, and he needs 5 to 9 seconds
  before the next one.
- Every Iskander carries his sawn-off shotgun at his left hip, the one
  from the Cheat Menu too. When she is 3 to 16 metres away and can't
  shoot back (her gun is empty, she reloads, has no gun in her hands or
  looks away), he draws it with his left hand and aims at her, and walks
  about with it. He doesn't draw it while her guard is up. The sword stays
  in his right hand. Each barrel fires 9 pellets, and each of them does 10
  damage to her, like the shell of every 12 gauge. His aim goes along with
  her when she runs or jumps, so running past him doesn't help: dodge, block
  or get behind a wall.
- About one time in three he fires at once. Otherwise he keeps aiming for
  up to 2 seconds and watches what she does:
  - She blocks and holds it, even while he is still drawing: after about
    half a second he puts the gun away and comes with the sword. If she
    drops her guard before that, he fires.
  - She side steps or rolls: he fires right after it, in the short moment
    when she can't dodge again.
  - She runs for cover or away from him: he fires while he can see her.
  - She comes at him: he fires before she reaches him. He doesn't put the
    gun away because she is near.
  - She heals, out of her hand or out of the inventory: he fires at once,
    or stabs her if that is quicker.
  - Nothing of all that: he fires, or he puts the gun away again and only
    wanted to scare her.
- He can't strike or block with the shotgun in his hand, but he puts it
  away when she stuns him or can shoot back. After his last shot it always
  goes back to his hip, and fast: he can block again after about 0.2
  seconds. He needs 9 to 14 seconds before the next time, and he leaves the
  shotgun behind when he dies.
- Two shells are in the shotgun. He reloads it when she has been out of his
  sight for a second, for example to heal behind something, never in front
  of her. He breaks the barrels open, shakes the empty shells out, holds the
  gun under his right arm, takes two new shells out of his coat and pushes
  them in. That takes about 2.5 seconds and he can't block meanwhile. If
  she gets to him before he has the new shells in his hand, or shoots at him
  before they are in, he has to start again later. With Enhanced Combat AI
  1.63.0 or newer he runs behind cover for it, as soon as she backs off to
  reload or heals. If she comes for him he keeps the loaded gun aimed at the
  corner she'll come round, and shoots as soon as she does; else he puts it
  away and comes out.
- With the mod Dodge, all of that misses her while she side
  steps, rolls or dives. (Bayonets too, with Dodge 1.1.1 or newer.)
- With Enhanced Combat AI 1.61.3 or newer he also throws a grenade when
  she is 10 to 25 metres away and her gun is empty or she reloads, and
  leaps at her when she turns and runs. He throws with his left hand; the
  sword stays in the other. He can't strike or block meanwhile.
- Iskander blocks too. The first cut he blocks about every other time, and
  more often with each one that follows it: 7 in 10, then 9 in 10. The
  fourth in a row he throws back at her (see below). He doesn't strike
  into her row of cuts, but as soon as it is over. A pause of 1.5 seconds
  or a perfect block of hers starts the count again. Usually a block takes
  half the damage off, sometimes all of it (a brighter clang). There are
  sparks then, but no blood. He can't block during his own swing, from
  the side or from behind, or before he has noticed her.
- Normal melee hits don't stun him, he just fights on. (In the base game
  he flinches for up to 1.5 seconds, and the next cuts all hit.) Special
  attacks that get through do stun him: the Hook's throw for 1.5 seconds,
  the dash cut and the jump attack for one second, the Sabre's stab for
  0.5 and the Bayonet's stab for 0.2 seconds. His own swing breaks off
  then, and he can't attack or block. An attack that she begins while he
  is stunned hurts him, but doesn't stun him again. The Sword of
  Stalingrad's spin cut doesn't stun him.
- He never falls for the Katana's dash cut, the Sabre's stab or the
  Bayonet's stab while she is in front of him and he can get his guard up:
  standing, walking, running, or just beginning to raise his sword he
  always blocks them perfectly (a thrown Bayonet he knocks out of the
  air), and he parries the Sword of Stalingrad's spin cut too. They
  hit him when she starts them behind his back, or while he is busy: from
  the moment his sword is raised until his slash or stab is over, for 0.4
  seconds after a slash that missed her, for 0.4 seconds after his stab,
  during his whole leap and just after it, while he throws a grenade or
  has his shotgun in his hand, and while he is stunned. So get out of the
  way of his blow first, then punish it.
- He watches her guard. While she holds it up he doesn't strike into it:
  he waits, then comes with a late slash. He raises his sword, stops for
  0.4 seconds and only then cuts, so a perfect block at the usual moment
  comes too early. Wait until he stops, then press block. After a perfect
  block of hers he may do that as well.
- When she swings at him and misses he strikes at once.
- He learns the trick "Sabre stab, side step, roll" (with the mod Dodge).
  The first time she gets away with it. When she does it again right after
  that he expects it: he runs after her, draws his sword back while she
  rolls and lunges as she gets up, before she can dodge again. If she is too
  far away for that he fires his shotgun then. Raise the guard as she gets
  up: it helps against both, and after a lunge he stands open as always. If
  she keeps running after the roll and his lunge wouldn't reach her, he
  holds it back and throws a grenade at once instead (with Enhanced Combat
  AI 1.65.1). If he can't throw one just then, he can block again at once.
  When she hasn't done it for 8 seconds, or stays near him after a stab, he
  has forgotten it.
- He feints. He begins a slash, his stab or the draw of his shotgun just as
  if he meant it, and takes it back. About one attack in four is one, more
  while she has a loaded gun out, and never more than two in a row.
  - His guard is ready the whole time: her shot into a feint ends on his
    sword and is wasted, and he blocks the dash cut and the stabs.
  - If she puts her guard up or dodges, he comes right after it, for real.
  - If she begins to reload, he goes through with it.
  - While he waits for her gun to be empty he only feints, to make her
    shoot.
  He never feints his leap or a grenade.
- With a blade in her right hand and a loaded gun in her left it's a
  guessing game. He doesn't wait for her to reload: he raises his sword
  (or grabs his shotgun), and she has to guess whether he means it.
  - He means it and she shoots: he's hit, his attack breaks off, and for
    half a second he can't stop bullets (150 damage end that sooner).
  - He means it and she waits: he hits her unless she blocks or dodges.
    Once he cuts it's too late to shoot, his blade stops the bullets. If
    he misses her he's open again for a moment.
  - He feints and she shoots, dodges or presses block too early: he
    strikes back at once, and bullets don't stop him. One slash, or two
    if she has her guard up.
  - He feints and she waits: nothing happens.
  He learns. If she falls for his feints he feints more often, if she
  waits he attacks more often. She can use that to trick him.
- When he takes all of it (a perfect block), her sword bounces off. For
  a second she can't attack, block or shoot the pistol in her left hand,
  but she can still walk and dodge. He strikes back at once, in one of two
  ways:
  - A fast slash that hits after about 0.6 seconds. A side step right away
    gets her out of its reach.
  - His stab: he draws the sword back, turns after her and lunges up to 7
    metres. It hits after about 0.8 seconds, so a side step right away is
    over too soon. Wait for the lunge and side step then: he stands open
    for 0.4 seconds after it.
  He begins with one as often as the other, and he learns: if she always
  gets away at once he stabs more often, if she stays near he slashes more
  often.
- He blocks bullets too, at any distance and even while he runs. When she
  shoots at him he raises his sword, and while it's up it stops everything
  that comes from in front of him. About 1 time in 10 he doesn't raise it
  at first, and her shots get through for a moment. Once it's up, luck
  has no part in it any more. He can't stop bullets during his own
  swing or leap, from the side or from behind, or before he has noticed
  her.
- While she shoots at him with a gun alone (no blade in the other hand)
  he doesn't strike or leap. He waits behind his guard and strikes as
  soon as her magazine is empty or she reloads. He also strikes when she
  hasn't shot at him for 4 seconds, turns her back on him or swings at
  him and misses. (He still leaps at her through her fire after a
  grenade.)
- He does the same against anyone else he fights: his guard stops other
  people's bullets, swords and bayonets, and his slashes do 30 damage to
  them as well.
- Perfect parry: press block just before a bullet hits and it flies back
  to wherever your crosshair points, with 5x damage. If it kills an
  enemy, she gets energy back: 5 percent of the full bar, or 10 percent
  for a headshot. With the Sabre, a second one within 1.2 seconds swings
  back the other way, from high on her right to low on her left.
  Against full auto only the first bullet of a burst can be parried:
  press block before the enemy starts to fire. That bullet flies back,
  but she doesn't swing; the swing is for guns that fire single shots.
- Combo: attacks chain into fast slashes, left to right and right to left,
  with a light trail on the blade. You can attack while running. Each
  slash does 30 damage.
- Stab (right click), as long as no pistol is in her left hand (then right
  click fires the pistol): hold right click and she stands low with both
  hands on the hilt, the blade pointing ahead. Let go and she lunges with
  both arms stretched out: 50 damage for a quick tap, up to 100 when held
  for a second. The stab carries her forward, in mid-air too: 3 metres for
  a tap, 8 metres fully charged (as far as the Katana's dash cut), less
  when the blade hits something. Held for 0.7 seconds or longer it also
  runs enemies through and sticks in a wall: you can stand on the sabre,
  pick it up again and jump on (the "sword hop"). To always have the stab,
  switch PistolInLeftHand off (see SETTINGS).
- Carry: the sabre is held one-handed and carried low. When you're not
  blocking or attacking, her sword arm hangs and swings naturally. After
  an attack, a parry or a block it goes straight back down to her side.
- Dual wield: the last pistol you held goes into her left hand.
  - Right click fires it, also while running and while she blocks with
    the sabre. It has the gun's full recoil: the view kicks up as with
    the gun in her right hand, and the shot throws her arm up (hard with
    a shotgun, little with a submachine gun).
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
  stops the dash. Iskander blocks it unless she starts it behind him.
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
  perfect parry and no perfect block. Its block takes 65 percent of a
  blade's damage off instead of half.
- She moves a little slower while carrying it.

Damage of melee weapons
- A melee weapon always does its own damage, wherever it hits: head, body,
  arms or legs. In the base game a hit to the head or a cut-off arm or leg
  kills at once. Not here: an enemy dies when his health is used up.
- It does twice the damage only when both are true: the enemy hasn't
  detected her, and she hits him from behind. That goes for every melee
  weapon and every attack, special attacks too. (The base game has a bonus
  from behind even in the middle of a fight: 5 times, the Bayonet 30.)
- The Bayonet's stab (right click) does 50 damage, tapped or held, in her
  hand or thrown. In the base game it does 10 to 20 and lives off that
  bonus. Its cuts (left click) keep their own damage.
- An enemy who only heard something, is looking around or fights someone
  else hasn't detected her. The first hit tells him about her, so only
  that one gets the bonus. Once he has lost her completely it takes 5 more
  seconds.

Stunning enemies
- Only special attacks stun enemies, and for the same time whoever it is:
  the Hook's throw 1.5 seconds, the Katana's dash cut and the Sword of
  Stalingrad's jump attack one second, the Sabre's stab 0.5 seconds, the
  Bayonet's stab (right click) 0.2 seconds.
- Normal hits don't stun, except the Sword of Stalingrad's slashes: 0.1
  seconds, Iskander too. Its spin cut stuns nobody. (In the base game every
  hit stuns for up to 1.5 seconds.) Enemies fight on while she cuts them, so
  block, dodge, or stun them first.
- An attack that she begins while an enemy is stunned hurts him, but
  doesn't stun him again.
- The Electric Prod's shock works as in the base game, and so do blades
  that enemies use on each other.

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
- Look at Iskander and press End to change his moves instead (stand
  within 12 metres): Shift+1 and Shift+2 pick his slashes, Shift+3 his
  guard, Shift+4 how he stands ready, Shift+5 his jump attack, Shift+6
  his stab, Shift+7 his shotgun, Shift+8 its reload. Time stands still
  while you do, so he can't hit her.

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
       Melee Overhaul 1.5.14 loaded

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
                Iskander's moves (End while you look at him) are in
                ...iskander-poses.txt.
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
the sabre or the Sword of Stalingrad, the Sword of Stalingrad's swing
sounds and the clash of two swords are built into the DLL. To use your
own, put a ricochet.wav, a block.wav, a folder named TwoHandedSwing with
WAV files in it (one is picked at random for each swing), or a folder
named Clash with clash1.wav, clash2.wav and clash3.wav next to
MeleeOverhaul.dll.


UNINSTALL
---------
Delete the folder BepInEx\plugins\MeleeOverhaul (and, if you like, the
files BepInEx\config\community.peripeteia.meleeoverhaul.cfg and
community.peripeteia.meleeoverhaul.grips.txt). A Hook or Katana in a
save is left out when that save is loaded without the mod.


CHANGELOG
---------
1.0.0 - First release.
1.0.1 - In third person the sparks of a block now fly off the sabre's blade
(they appeared in front of the camera, far from her).
1.0.2 - The sparks of a block also fly off the blade in first person (they
appeared above it).
1.0.3 - Dual wield: the PP-90 and the Dual PP2000 no longer go into the left
hand (a two-handed SMG and a pair, just small enough to pass as pistols). The
Communist Party Shotgun and the TOZ-34 Obrez (sawn-off shotguns) can be dual
wielded. The FK Covert sits a little closer to her in the left hand. The
Matever 6 sits in her palm (its size was misread, so her fist closed below
and behind the grip), and so does the RAK (its folding stock made the hand
reach for the wrong spot). The MP5K and the TEC 9 sit closer in her palm. No
blocking while the left pistol reloads.
1.0.4 - New weapon: the Hook. Held in one hand like the sabre, with the
left-hand pistol, no guard, two diagonal slashes, and a cord on the block key
that kills whoever it hooks and pulls the body in.
1.0.5 - The Hook's throw always leaves her hand. Let go at the bottom of its
swing, it could catch on a puddle or the floor beside her and come straight
back. Someone against a wall or lying on the floor is now caught before the
wall or the floor. The thrown Hook clashes on walls and the floor (the game's
impact for the surface and a clang) and bounces off; it stops on them with
its head, not with the end of its handle. It breaks crates like a slash does.
The longer it whirls before the throw, the farther, faster and harder it
flies (4 m and 50 damage let go at once, 12 m and 150 damage after 1.2
seconds). Its hit no longer kills outright: only a hit that kills pulls the
body in. Hook slashes do 75 damage. The Hook is now found in Marie's basement
stash, once per playthrough. Its hitbox now fits the hook (it was the
sabre's, 1.5 m long). The Hook shows its model without Model Replacer (the
model is built into the mod now).
1.0.6 - A bullet stopped by an ordinary block ricochets off the blade in a
random direction, with its normal damage: it can hit whoever is that way. A
perfect parry still sends it where you aim.
- Ricochets and perfect parries leave an orange tracer line. A blocked bullet
or melee attack no longer draws blood on Marie: it hit the sabre, not her.
1.0.7 - With the Hook and the left-hand pistol, the pistol fires while the
Hook whirls or is out on its cord. It doesn't reload then.
1.0.8 - Hook boost: press the block key again while a body is pulled in and
the cord pulls her toward it too. She lets go close to the body and flies on
with the speed.
1.0.9 - Longer Hook throws: 5 m let go at once, 10 m at half charge, 15 m
fully charged (was 4 to 12 m).
1.0.10 - The Hook's textures are half the size (1024): a shorter hitch the
first time it shows up.
- The reload circle shows the Hook's charge (Hook > ChargeCircle).
1.5.0 - Vendor Jan sells the Hook, the Katana and the Sword of Stalingrad.
The Hook is no longer put in the basement stash.
- New weapon: the Katana, in a sheath at her left hip.
- Four cuts that chain, a draw cut, a hanging guard with perfect parry, and a
dash cut (right click). She puts it back in the sheath after 2 seconds.
- Sword of Stalingrad: spin cut (right click), stronger slashes. The Sabre,
the Hook and the Sword of Stalingrad hang on her body while they're on the
quickslot bar.
- Flexible Finger Bones is built in: her fingers close round what she holds.
- A block sound for the Katana, the Sabre and the Sword of Stalingrad.
Leaning keeps her hands on the sword.
- Melee Editor (Debug > MeleeEditor, off by default): press End to change
every melee weapon's poses.
- Fixed: equipped swords showed for a split second as the game holds them.
1.5.1 - The Sword of Stalingrad goes on her back in its red scabbard (the
game's own, as Iskander Dzhugashvili wears it). While it's in her hands the
empty scabbard stays on her back. The arena's gun shop computer (the Vendor
Computer where the other weapons are sold) sells the Hook, the Katana and the
Sword of Stalingrad too.
1.5.2 - Dual wield: the Winchester 1887 (Firearm Expansion 0.7.0) goes into
her left hand too, with the Sabre or the Hook in the right one. She spins it
round its lever after every shot, loads it shell by shell with her sword hand
and flips it shut.
1.5.3 - Dual wield: the gun in her left hand has real recoil. Every shot
kicks the view up as it does with that gun in her right hand (it didn't
before), and throws her arm and the gun up harder.
1.5.4 - Works with the Metanoia game update of December 2026: the Melee
Editor opens again, and the knife, the sword on her back and the flying hook
are placed right before drawing again. Her arms also follow the mod's moves
far out in the biggest levels. Needs that game version or newer.
1.5.5 - New settings: BlockCostsEnergy (blocking bullets costs energy, off by
default) with BlockEnergyCost (1 to 5 percent a bullet), and PistolInLeftHand
(switch it off and no pistol goes into her left hand). The finger settings
are only in the settings file now.
- The block clang is quieter by default (DingVolume 1, was 3).
1.5.6 - Blocking bullets costs energy by default now: 1 percent a bullet with
the Sabre and the Katana, 0.5 percent with the Sword of Stalingrad. It can be
changed or switched off in the settings file (no longer in the Mod
Configurator's menu).
1.5.7 - New setting WeaponsOnBody: switch it off and the mod no longer shows
the melee weapons at her hip and on her back while they are put away.
1.5.8 - Her fingers need the mod Flexible Finger Bones now. It was built in
before; other mods use it too, so it is a mod of its own again. Without it
everything else works, but her hands stay open.
- The Sabre's stab from the original game is back: hold and let go of right
click while no pistol is in her left hand. Charged up it sticks in walls
again. New: a two-handed stance while you hold it, a long lunge when you let
go, and a dash with the stab, up to 8 metres, in mid-air too. The Melee
Editor can change its poses and its timing (Shift+7).
- Also new: killing an enemy with a perfect parry (Sabre or Katana) gives
energy back, 5 percent, or 10 percent for a headshot. Every kill with the
Sword of Stalingrad gives 3 percent.
- The Sabre's and the Katana's perfect parry have a follow-up: parry again
within 1.2 seconds and she swings back from right to left. The Melee Editor
can change it (Sabre: Shift+8), and now both of the Katana's parries too (H
and J).
- The Sabre's first perfect parry is half again as fast and turns her further
to the right, and the blade no longer turns over at the end of the swing.
- Against full auto only the first bullet of a burst can be a perfect parry,
and it flies back without the parry's swing.
- After a cut, a stab, a parry or a block she lowers the Sabre straight to
her side now. She used to hold it up in front of her first. The same with the
Hook after its slashes.
- Fixed: the Sabre flipped over in her hand when she raised or lowered her
guard. It also jumped when she blocked in the middle of an attack, when she
parried or attacked right after pressing or letting go of block, and at the
end of a perfect parry.
- Fixed: attacking during a perfect parry's swing did hit, but the cut wasn't
shown (Sabre and Katana). The Katana also jumped when block was let go at the
end of that swing.
- Fixed: at the end of a cut her forearm snapped over in a single frame, easy
to see in first person (every melee weapon).
- Fixed: the Sword of Stalingrad flipped over in her hands between two
slashes when the second click came while she was still bringing the sword
back.
- Fixed: the Sword of Stalingrad jumped around, even out of her hand, when
she blocked in the middle of a slash. It goes over into her guard smoothly
now, and a slash clicked as the guard comes down starts from there.
1.5.9 - Her guard stops enemy swords and bayonets now (Iskander's sword went
straight through it): half the damage, or none when block is pressed just
before the blade hits.
- Iskander fights a duel now, with her two Stalingrad slashes, 50 damage
each, instead of the game's swing that killed her at a touch. He blocks her
attacks and bullets with his sword, waits when she holds her guard up and
then strikes late, strikes at once when she misses, and blocks more the
longer she cuts on and on; the fourth cut in a row he throws back. His
perfect block stuns her for a second. The Katana's dash cut, the Sabre's stab
and the spin cut don't work on him from in front.
- Normal hits don't stun him any more, only special attacks do (dash cut,
stab, spin cut and the like).
- From more than 20 metres away he leaps at her (from 10 while she isn't
looking at him), higher than she can jump, and comes down with her own jump
attack.
- He throws grenades too (needs Enhanced Combat AI 1.57.1). He guards against
other NPCs the same way. The mod Dodge makes his sword miss.
- Enemy blades leave light trails like hers, and swords that meet clash with
sounds of their own.
- The Melee Editor can change Iskander's moves (look at him and press End).
- The pistol in her left hand can fire while she blocks with the Sabre.
1.5.10 - Fixed: a .45 gun in her left hand (the Ingram 10, the M1911) didn't
finish its reload when it loads loose rounds, as with the mod No Magazines.
The rounds went in, but the gun's icon in the inventory kept the old number,
the click of the magazine could be missing, and the log showed errors.
1.5.11 - New: Iskander stabs. From about 3.5 to 6.5 metres away he draws the
sword back with both hands and lunges at her, 60 damage. The Melee Editor can
change it (look at him, End, then Shift+6).
- Iskander can't block anything any more while he is busy, not even the dash
cut, her stab or the spin cut: in his slashes, his stab and his leap, for a
moment after them, with a grenade or the shotgun in his hand, and stunned.
- The spin cut doesn't stun Iskander any more, the dash cut and the jump
attack only for one second, the Sabre's stab for half a second (before: 1.5).
- Iskander's slashes do 30 damage (before: 50).
- Iskander has 900 health as an enemy (before: 750 out of the Cheat Menu, 825
in the boss fight).
- Iskander's leap does 150 damage (before: 75) and can't be parried any more:
a perfect block only takes half of it off, like any block. He leaps from 26 to
40 metres away (before: 20 to 60). Behind her back still from 10.
- New: Iskander carries his sawn-off shotgun at his left hip and shoots with
it, the sword in his other hand, from 5 to 16 metres while she can't shoot
back or looks away. Before, only the one in the story had it. The Melee
Editor can change it (Shift+7).
- He often waits with it to see what she does: he fires right after a dodge
or when she heals in front of him. If she holds her guard up, he puts it
back to his hip. He walks about while he has it in his hand. His aim follows
her when she runs.
- With both barrels empty Iskander has to reload his shotgun. He does it when
she is out of his sight, and may wait behind his cover with it until she
comes out (with Enhanced Combat AI 1.63.0). (Melee Editor: Shift+8)
1.5.12 - After a perfect block Iskander always strikes back with a fast slash,
never with the delayed one.
1.5.13 - The Sabre's slashes do 30 damage (before: 25).
- The Sabre's stab does 50 damage for a quick tap and 100 fully charged
(before: 25 to 50).
- Melee weapons do the same damage wherever they hit. A hit to the head or a
cut-off arm or leg no longer kills at once.
- They do twice the damage only from behind on an enemy who hasn't detected
her (before: 5 times from behind, the Bayonet 30, even in a fight).
- The Bayonet's stab does 50 damage (before: 10 to 20).
- Fixed: the Bayonet's stab (right click) didn't stun Iskander. Now it does,
for 0.2 seconds. He can block it now, like the Sabre's stab.
- Normal enemies are stunned like Iskander now: only by special attacks, for
0.2 to 1.5 seconds. Normal hits don't stun them any more, except the slashes
of the Sword of Stalingrad (0.1 seconds, Iskander too).
- A bullet to Iskander's head does double damage instead of killing him at
once. His arms and legs can't be shot off while he lives.
- While Iskander's sword is up, no bullet from the front gets through.
- When she swings at Iskander and misses he strikes at once, even if her gun
is still loaded.
- New: Iskander feints his slashes, his stab and the draw of his shotgun.
Shots into a feint end on his sword; block or dodge it and he comes for real.
- New: against a blade and a loaded gun at once Iskander attacks without
waiting for her to reload. Guess right and her shot breaks his attack off,
guess wrong and he strikes back.
- New: after a perfect block Iskander strikes back with a fast slash or with
his stab, which catches a side step made too early. He learns which one works.
- Iskander's stab does 50 damage (before: 60), and he stands open for 0.4
seconds after it (before: 0.6).
- Iskander has 1000 health as an enemy (before: 900).
- Fixed: when an attack stunned him, the Iskander of the Cheat Menu was thrown
to the middle of the map.
- The Sword of Stalingrad has no perfect block against blades any more, but
its block always takes 65 percent of the damage off (before: 50).
1.5.14 - Iskander learns the trick "Sabre stab, side step, roll". From the
second time in a row he is there when she gets up, with his stab or with his
shotgun. Raise the guard then. If she runs on and he can't reach her, he
holds the stab back and throws a grenade at once (the grenade needs Enhanced
Combat AI 1.65.1).
- Iskander's shotgun does 9 x 10 damage per shell, like every 12 gauge
(before: 70 in all).
- Iskander draws his shotgun from 3 to 16 metres (before: 5 to 16). He
doesn't put it away any more when she runs up to him.
- After his shots he puts the shotgun away faster and can block again sooner.
- Fixed: a Sabre stab charged above 70 percent could hurt the same enemy
several times. Now it hits everyone in its way only once.
