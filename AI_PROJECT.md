# AI_PROJECT

Read this first when working on this project through MCP.

## Project
- Name (productName / MCP instance): LittleSoilders (MCP instance `LittleSoilders@88860ded`)
- Path: C:\Users\gal\OneDrive\Desktop\AiProjects\LittleSoilders
- Unity: 6000.3.18f1, URP 17, Input System (new only, no legacy `Input`)
- Company: DawnOfPlay
- Bundle ID: com.dawnofplay.littlesoilders (set for Android, iOS, Standalone; never change after store release)
- Platform target: mobile, landscape (editor build target is still Standalone)
- Idea in one sentence: top-down cartoon-army brawler (Brawl Stars controls, found guns, no ammo to manage) where bullets and explosives carve the ground and the walls like Worms, with a tank and a helicopter to claim. Since 27 Dec 2026 it starts in a menu with four cards: battle royale, gun race, capture the flag (three stages), practice (CombatTest, Experimental). Flood royale, bunker buster and buried loot are only under DEBUG > SCENES (the DEBUG panel is in the menu scene too, built with no GameManager). Five soldier classes with upgrade trees, a sandbox, fog of war (on by default) and downed / revive (off) on the debug panel.
- State of these notes: 27 Dec 2026, build v1 b4. Design decisions and measurements are in the claude.ai Project "Little Army".

## Packages already in
MCP for Unity, Cinemachine 3, Recorder, Timeline, Input System, AI Navigation, TextMesh Pro essentials

## Structure
- Assets/_Project/ - all our own content
  - Scripts/Runtime/Core - GameTypes (layers, teams, damage), Health, Targetable + AutoAim, Pool, GameFeel (hit stop, flash), GameCamera, Sfx, Vfx, HitFlash, FogOfWar (+ FogRules) and FogOfWarFeature (URP renderer feature), MobileSetup (phone only: 60 fps, render resolution by screen size)
  - Scripts/Runtime/Destruction - DestructibleTerrain (+ HoleRules: slopes / water / lava / regrow), CarvableBlock (wall with no physics, can be armored), SolidWall (steel, indestructible), DestructibleTree, CrateSpawner (loot crates that come back), GrassPatch (tall grass, hiding), BuriedCache (gun under an X), Explosion, Brick, BrickStructure, DebrisManager, DestructibleProp
  - Scripts/Runtime/Combat - WeaponDefinition, WeaponHolder (ammo bars or magazine), WeaponRules (pistol start, endless / limited ammo), Projectile (piercing, crits, bouncing grenade with a fuse), RangeRing (the dashed range circle), WeaponPickup, AmmoPickup (limited ammo only), AimIndicator
  - Scripts/Runtime/Actors - CharacterMotor (wading, rails), Soldier, SoldierVisual, Ragdoll, PlayerController, BotController (roles: Free / Attacker / Defender / Hunter), BotRules (difficulty), TeamOrders (orders for the teammates), NavGrid (A* for bots), GameManager (also the kill count), TargetDummy, ReviveRules (the downed / revive switches)
    - Classes: SoldierClass (ScriptableObject: gun, look, base stats, upgrade tree) + ClassStats, ClassLoadout (the player's class and upgrade choices, saved in PlayerPrefs)
    - Vehicles: Vehicle (base: seat, driver, interact), TankController, HelicopterController, VehicleMission (drops one of them, circle to claim)
    - Game modes: GameMode (base), CtfMatch + Flag, FloodRoyaleMatch, BunkerBusterMatch + BunkerCore, DeathmatchMatch, RoyaleMatch + StormWall, GunRaceMatch
  - Scripts/Runtime/Level - TerrainShape (a piece of ground shape as an object: plateau, hill, rock, pit), Ladder, Lift, Watchtower, ZoneRing (claim circle), LevelInfo (settings of a Level Builder level), SpawnPoint, LevelPiece (marks what the Level Builder placed)
  - Scripts/Runtime/UI - GameInput, VirtualStick, StickSettings, Hud (mode panel, flag score, objective markers, gun buttons, reload countdown), BombButton (grenade / dynamite), Minimap, Leaderboard, TeamOrderBox (TELL YOUR TEAM), WorldBars (bars, names, speech bubbles), DamageNumbers, ControlRules (control scheme), CombatLab (test scene), DebugPanel (DEBUG button: tabs SCENES / CONTROLS / HOLES / FOG / REVIVE / CAMERA / WEAPONS / CLASS / CHEATS)
  - Scripts/Editor - LSBuilder (partial: LSBuilder.cs, .Assets, .Scene, .Game, .Ctf = the three flag stages, .Field = towers, trees, steel walls, mission, orders, leaderboard, .Modes, .Classes, .Combat = bullet guns, .CombatLab = test scene, .Polish, .Levels, .Build = APK): builds settings, generated assets, prefabs and all scenes from code. LevelBuilderWindow: the Level Builder. LSPlaytest: scripted play tests (see the end)
  - Art/Shaders - LS_Terrain, LS_Liquid (water / lava sheet), LS_Carvable, LS_Grass, LS_Overlay (rings, aim indicator), LS_Tracer (toon bullets), LS_Fog (fog of war, full-screen), LS_ReviveRing, soldier outline and see-through shaders
  - Art/Meshes - helicopter body / main rotor / tail rotor, split by the builder from the pack's single helicopter mesh
  - ScriptableObjects/Weapons - Rifle, Shotgun, SMG, MachineGun, Sniper, GrenadeLauncher, RocketLauncher, Minigun, ClusterLauncher, Grenade (one-time hand grenade), TankCannon, HeliGun, Dynamite (the bomb). Tune feel here.
  - ScriptableObjects/Classes - Assault, Medic, Engineer, Sniper, Heavy (tune traits and upgrade trees here)
  - Prefabs - Soldier_Player, Soldier_Bot, Soldier_Ally, Tank, Helicopter, TargetDummy, bricks, barrel, crates, projectiles (one tracer prefab per gun: P_Bullet, P_SmgBullet, P_MgBullet, P_MiniBullet, P_Pellet, P_SniperBullet), WeaponPickup, AmmoPickup, CarvableWall (+ _Blue / _Red / _Orange), GrassPatch, Flag_Blue, Flag_Red, BunkerCore, BuriedCache, Ladder, Lift
- Assets/ThirdParty/Epic Toon FX - only the effects and sounds in use, copied from the HitMaster project (materials converted to URP particles)
- Assets/ThirdParty/GUI Pro-CasualGame - the menu and result pictures, copied from HitMaster (`Gui(name)` in the builder finds them)
- Assets/CartoonArmyUniverse, Assets/ToonyTinyPeople - asset packs (tank, helicopter and props / soldiers and animations)
- Scenes in Assets/_Project/Scenes, all in Build Settings in this order (the order is also the order of the SCENES buttons on the debug panel):
  First in the list: Menu.unity (LSBuilder.Menu.cs). After Experimental: BattleRoyale.unity and GunRace.unity (LSBuilder.Royale.cs). `LSBuilder.AllScenes` is the order.
  0. Game.unity - capture the flag, stage 1 THREE LANES
  1. GameFortress.unity - stage 2 FORTRESS: flags in keeps, everyone has dynamite, no vehicles
  2. GameRiver.unity - stage 3 HIDDEN FLAG: a river to wade, two fords and a bridge, each flag at one of three spots (the user's favourite)
  3. FloodRoyale.unity - free-for-all, 8 fighters, no respawns. Holes flood, bombs fall, then the water rises; standing in water hurts.
  4. BunkerBuster.unity - two rounds of 90 s: attack a walled bunker and destroy the core, then defend it. Bomb enabled.
  5. BuriedLoot.unity - team deathmatch to 8. Everyone starts with the rifle; better guns are buried under X marks. Bomb enabled.
  7+. Assets/_Project/Scenes/Levels/*.unity - levels made with the Level Builder (HighGround.unity is the example), then CombatTest.unity (guns against bots, nothing else). Each gets a button on the SCENES tab, row LEVELS.
  6. Experimental.unity - the sandbox: every gun on a rack, tank, helicopter, dummies, physics brick walls next to carvable walls, grass, bots and one allied medic (for trying the revive).

## Rebuilding (menu LittleSoilders)
- `Build Everything` = `1. Setup Project` + `2. Build Assets` + `Scenes/Build All Scenes`. Safe to run again; it overwrites what it generated. Single scenes: `LittleSoilders/Scenes/Build ...`.
- A scene build wipes and regenerates everything under Managers, Environment, Gameplay, UI and _Dynamic of that scene. Layouts: flag stages in `LSBuilder.Ctf.cs` (`LanesGround`, `FortressGround`, `RiverGround`, `ComeBackAt` = respawn points), sandbox in `LSBuilder.Scene.cs`, the other modes in `LSBuilder.Modes.cs`, test scene in `LSBuilder.CombatLab.cs`. Edit layouts there, or stop using the builder for a scene once you start hand-editing it.
- Level Builder levels are never wiped by a build: `Build All Scenes` only redoes their managers, camera and HUD (`RefreshLevels` -> `BuildLevelFrame`) from the `LevelInfo` on their `Level` object. The example level is only created when it is missing (`LittleSoilders/Levels/Rebuild Example Level` makes it again from scratch).
- Weapon assets keep their numbers on rebuild: a new default in code does nothing until `Reset Weapon Stats To Defaults` (all) or `LSBuilder.ResetGuns("HeliGun")` (single guns, from code). Class assets work the same way (`Reset Classes To Defaults`).
- `Build Assets` also adds the `FogOfWarFeature` to the URP renderer assets in Assets/_Project/Settings (PC_Renderer, Mobile_Renderer). Removing it there switches the fog off for good.
- The animator controller is built once (delete Art/Animations/Soldier.controller to regenerate it).
- A MonoBehaviour must live in a file with the same name as the class, or prefabs lose it silently when saved.

## Scene layout (all scenes)
- --- SETUP --- / Managers (Game: GameManager + GameFeel, Vfx, Sfx; mode scenes also NavGrid and the match component), Lighting, Cameras (Main Camera + GameCamera)
- Environment (Terrain, Backdrop, walls, Grass, Props), Gameplay (Fighters, vehicles, Pickups, SpawnPoints, AimIndicator, LockRing, mode objects), UI (EventSystem, HUD), _Dynamic (runtime pickups)
- The template's CinemachineBrain and CM_Main are disabled on purpose: GameCamera drives the camera (follow, look-ahead, shake, kick, zoom).

## Controls
- `ControlRules.Scheme` (CONTROLS tab, PlayerPrefs `ls_controls_v3`): CLICK + RUN (default), CLICK, STOP AND SHOOT, RUN AND GUN. `GameInput` only reports what the thumb does, `PlayerController` decides. Rule from the user: nothing fires while the thumb is on the fire stick; a tap fires when it is let go, a drag aims and fires when it is let go, back to the middle cancels.
- Moving with CLICK + RUN widens the gun's spread, standing still tightens it. Explosives: drag and let go, a tap = nearest enemy. Helicopter: any thumb on the fire stick shoots the closest target. Tank: tap = auto-aim, drag = aimed.
- Also on screen: action button (drive / fly / exit / take weapon), grenade or dynamite button, two gun buttons (tap = switch), TELL YOUR TEAM under the map.
- Desktop: WASD move (Shift = walk), Space = fire button, left mouse = aim and fire, Q = grenade, X or wheel = other gun, E = action, T = team orders (1 to 6), G = give up while downed, R = reset.
- DEBUG button: SCENES, CONTROLS (scheme, stick sliders), HOLES, FOG (OFF / SMOG / THIN / DARK, view distance), REVIVE, CAMERA, WEAPONS (any gun, start gun, AMMO ENDLESS / LIMITED), CLASS, CHEATS (god mode, freeze bots, slow motion, bot difficulty). Under the button: build label, frames per second and the lowest value.
- Camera variants live in `GameCamera.presets`. Sticks are read relative to the camera yaw (`GameCamera.StickToWorld`), so every variant controls the same way. With a gun that reaches over 9 m the camera goes up to 15% farther back (`PlayerController.FarSight`).

## How the destruction works
- Ground: `DestructibleTerrain` is a chunked height field. `Carve()` subtracts a bowl and continues it outwards as a cone with the bowl's rim slope, so floor never gets a cliff: a second hit in the same spot widens the hole instead of drilling a shaft. Ground that started higher than `floorCap` (mounds) counts as wall and keeps crisp bitten faces. Bullets only scuff (max 0.45 m). Vertex color carries dig depth, scorch, solid flag and a signed "bite" field; UV0.x carries a slope band.
- Hole rules: static `HoleRules` (mode, digDepth, liquidDepth, bulletsDig, lava / water damage), changed live by the debug panel or by a game mode; each scene has a default (`GameManager.defaultHoleMode`). Water = a sheet at the liquid line that can be waded: `CharacterMotor.WadeSpeed(depth)` slows, the deeper the more, and NavGrid uses the same numbers as cost. It hurts when `waterDamagePerSecond` > 0 (Flood Royale). Lava = same sheet, burns; regrow = ground rises back. A negative `liquidDepth` puts the liquid line above the flat ground (the flood).
- Walls without physics: `CarvableBlock` keeps a 2D density grid of its footprint, hits take round bites out of it, and the mesh (marching squares, flat top + vertical sides) and MeshCollider are rebuilt. Small cut-off crumbs pop. Footprint = `size`, or several `boxes`.
- Walls with physics (sandbox only): `Brick` children under a `BrickStructure`. Shot or blasted bricks turn into rigid bodies; anything no longer connected to a grounded brick falls. Barrels and crates use `DestructibleProp` (wood crates can drop an ammo box).
- Everything explosive goes through `Explosion.Detonate` (carve, damage, push, effects) and raises `Explosion.Detonated`, which carvable walls and grass listen to (grass burns away).

## High ground, ladder, lift
- High ground is ordinary destructible terrain that starts high: a `TerrainStamp` with `box` (rectangle) or a capsule, a positive height and a narrow `edge` (cliff). It keeps crisp bitten faces when blasted, like every mound. Walking off the edge is a fall with a landing (`CharacterMotor.Landed`); there is no fall damage.
- Shapes can be typed into `DestructibleTerrain.stamps` (the built-in scenes) or be `TerrainShape` objects under the Terrain (the Level Builder): the terrain reads both when it builds. In the editor a moved or resized shape rebuilds the ground (`RebuildSoon`).
- `Ladder`: stands at the foot of a cliff facing it, measures the cliff itself (`Probe`) and stretches its model to the top. Walking into it climbs (`CharacterMotor.BeginRail`: three points, no collisions, no input until the top). Up only; down is jumping off. If the cliff under its top is blown away the ladder collapses.
- `Lift` ("dvigalo"): a platform against the cliff. Stand on it for a moment and it goes up, stand on it at the top and it goes down, empty at the top it returns by itself, and it never comes down on someone under it. It carries riders with `CharacterMotor.Carry`.
- Bots: `NavGrid` shows high ground as an island (the cells along a cliff are blocked). Ladders and lifts add `NavLink`s (`NavGrid.Links`): up by ladder or lift, down by walking off the edge at the same place. The grid works on its own copy of that list (`known`) and skips links with `usable` false, because a ladder can fall between two refreshes. `FindPath` returns, per waypoint, the link that leads to it; `BotController.TakeLink` walks it.
- Shooting between levels: auto-aim and bots always aim in 3D. A manual shot with nobody in the cone aims at the ground where the stick points, so from high ground it tips down and from below it tips up over the edge; on level ground nothing changes.

## Level Builder (menu LittleSoilders > Level Builder)
- A level is a scene in Assets/_Project/Scenes/Levels with a `Level` object (`LevelInfo`: mode, score to win, bomb, rifle start, hole rule). Modes so far: sandbox, team deathmatch, capture the flag, flood royale. Bunker Buster and Buried Loot levels are not supported yet.
- The window: create a level (a copy of the sandbox scene's light and camera setup, emptied), change its settings, pick a piece from the palette and click on the arena in the Scene view. Options per piece: team, class, size, height, turn (R), mirror left / right (places the other team's twin), grid snap, erase. Ladders and lifts find the nearest cliff and face it squarely by themselves (`LSBuilder.SnapToCliff`: nearest rise, then the slope of the cliff face gives the direction). Erase removes only the piece under the mouse, not its mirror twin.
- Everything it places is a normal object with a `LevelPiece` marker; ground shapes are `TerrainShape` objects under the Terrain. Move, turn, resize and delete them as usual; `Sit on ground` puts pieces back on the ground after it changed (also done automatically when a shape moves while the window is open).
- `Check level` / `Save` / `Save + Play` run `LSBuilder.WireLevel()`: finds the player and the bots, makes a spawn point where every fighter stands, names the bots and gives them their job for the mode, connects flags and bases, and lists what is missing (no player, a flag missing, a ladder that is not at a cliff).
- The window only calls public methods of `LSBuilder` (`NewLevel`, `PlacePiece`, `WireLevel`, `BuildLevelFrame`, `SeatPieces`): `BuildDemoLevel` builds the example level with exactly those calls and is the reference for scripting a level.

## Fog of war (on by default, FOG tab)
- `FogRules` (static, PlayerPrefs `ls_fog_on`, `ls_fog_view2`, `ls_fog_look`): on, view 8 m, look, blastClearTime, bulletsClear. Every teammate clears his own circle. From 2 m above the floor the view is half as big again.
- Looks (`FogLook`): Smog = thick clouds; Thin = the same clouds at 42%; Dark = no clouds, the unseen part 66% darker. With Thin and Dark (`FogRules.SeeThrough`) everything secret must not be drawn at all: hidden enemies, enemy-driven vehicles, a flag nobody has found and its foot.
- Picture: `FogOfWar` keeps a small R8 map of what is clear, computed about 30 times a second; `FogOfWarFeature` draws one full-screen pass after the transparents. Smog and Thin find the map position from the depth texture (the feature asks URP for it) and read a noise picture; Dark needs neither, so it is the cheapest look for phones. The pass is skipped while the fog is off.
- Rules: `Targetable.HiddenFrom` uses `FogOfWar.Hides`, so auto-aim and bots see no farther than the person playing.

## Downed and revive (off by default, REVIVE tab)
- `ReviveRules` (static: on, reviveTime, bleedOut; constants for circle radius, crawl speed, health while down and after the revive).
- `Health.BeforeDeath` lets the owner refuse a killing hit. `Soldier.TryGoDown` uses it: with the rule on, a fighter who still has a teammate on his feet goes down instead of dying (`Soldier.Downed`, 35 % health, lying pose, `CanAct` false so the flag drops and pickups, vehicles and guns are out of reach). The last one standing of a team dies normally. Flood Royale has no teams, so nothing changes there.
- Down: crawls at 22 % speed (move stick; bots crawl toward a teammate), bleeds out after `bleedOut` seconds, can still be finished off by damage. A teammate inside the circle (2.4 m) pauses the bleed-out and fills the revive (`reviveTime` seconds, a medic counts double); then he is up at 45 % health with a moment of protection. Dying while down gives the kill to whoever put him down.
- `Soldier.GiveUp()` ends it at once: GIVE UP button on the HUD panel that shows while down, or G.
- Bots: a bot with a downed teammate within 16 m goes and stands next to him before doing anything else; bots do not shoot at downed fighters (`Targetable.priority` 1), the player's auto-aim prefers anyone still standing.
- Picture: `SoldierVisual.SetDowned / SetRevive`, ring material `M_Ring_Revive` with the `LittleSoilders/ReviveRing` shader (`_Fill` per soldier through a property block); `WorldBars` shows DOWN + seconds or REVIVING over the head.

## Soldier classes and upgrade trees
- `SoldierClass` asset = id, name, color, trait text, class gun, outfit index, base `StatMod`s and a tree of `UpgradeTier`s; every tier is a decision between option A and option B. `SoldierClass.Build(picks)` turns that into `ClassStats`, the numbers a `Soldier` plays with (`Soldier.Stats`).
- What a stat can change (`ClassStat`): health, move speed, bullet damage, explosion damage, reload speed, ammo bars, heal aura and its radius, self regen, digging power, bomb charge, carrying the bomb in every mode, fog view, vehicle repair, how long shooting reveals in grass, pierce, knockback, no slowdown from heavy guns. To add a new kind of upgrade: add an enum value, a field in `ClassStats` and the line that reads it.
- The five classes: Assault (rifle, faster reload), Medic (SMG, heals teammates inside a green ring), Engineer (shotgun, dynamite in every mode, digs more, repairs the vehicle he drives), Sniper (piercing rifle, sees farther in fog, hard to spot in grass, low health), Heavy (machine gun, more health, slower, not slowed by big guns).
- The class gun never runs dry and is what the soldier falls back to when a found gun is empty. `GameManager.classGuns = false` (Buried Loot) makes everyone start with the scene's starter gun and keeps only the traits.
- Looks: the asset pack's soldier variants are different heads / bodies / backpacks on one rig. The builder keeps the outfit of every class in the soldier prefabs (`SoldierVisual.looks`), so changing class is a mesh switch, not another prefab.
- The player's choice lives in `ClassLoadout` (PlayerPrefs: class index and one pick per tier). `GameManager.Awake` hands it to the player soldier; `GameManager.ApplyPlayerClass()` re-applies it live. The CLASS debug tab is the only screen for it so far: a real meta screen would call the same methods and add unlock levels and costs.
- Bots get their class per scene in the builder (`AssignClasses`) and show the class name over their head; they have no upgrades.

## Other systems worth knowing
- Guns: every gun mesh in the soldier's hand has a `Muzzle` child at the barrel end (move it in the prefab to adjust). `Soldier.Fire / FireAt` snap the body to the shot and force the firing pose before the projectile is created, and each shot of a burst is re-aimed from the muzzle.
- Stream fire (`WeaponDefinition.automatic`: SMG, machine gun, minigun, helicopter gun): `WeaponHolder` runs a burst on its own clock (`StepBurst`, no coroutine, so the stream is as dense at 30 fps as at 120; a round that is due mid-frame starts that far down its path). Every round is aimed when it leaves: at the point the owner keeps moving (`SteerAt`, manual aim held), at the target the burst follows (`Follow` / `TryFireAt(..., track)`, auto-aim), else where the burst started. While `SteerAt` / `Follow` keep being called an automatic gun runs from one ammo bar straight into the next. `aimTurnSpeed` limits how fast a running stream swings (machine gun 320, minigun 170 degrees a second, SMG at once); `followTurnLimit` on the holder can cap it further (meant for bots, not used yet). The HUD bar an automatic gun is working through drains while it fires (`WeaponHolder.BarLeft`).
- Hitting moving targets: `Targetable.Velocity` (smoothed from its movement) lets the player's auto-aim shoot ahead (`WeaponHolder.leadTargets`, `AimAt`); `WeaponDefinition.homing` bends auto-aimed bullets a little toward their target (pistol 50, rifle 40, SMG 45, machine gun 35 degrees a second; never manual shots, never once they are past). Bots of Normal and Hard follow too, limited by `BotRules.FollowTurn`.
- Start gun: `WeaponRules.pistolStart` (static, on by default, WEAPONS tab). On = every fighter starts with `GameManager.pistol`; better guns come from crates and dead bots. Off = class guns. A starter gun is never dropped.
- Two guns: the player has his own gun and one found gun (`WeaponHolder.OtherWeapon`, tap on the HUD button); bots carry one.
- Range: `WeaponDefinition.range` is short on purpose (pistol 6 m, rifle 8.5, sniper 15) because the fog shows 8 m. High ground adds up to 20% (`WeaponRules.HighGroundRange`). `RangeRing` draws it.
- Crits: `critChance`, `critMul` per gun; not for explosives and vehicle guns.
- Bot bullets do `BotRules.BulletDamage` of the damage (0.45 / 0.7 / 1); from a vehicle `VehicleDamage`. `BotRules.Health` multiplies their health. A bot burst follows its target at `FollowTurn` degrees a second.
- Every gun has its own role, bullet shape and sound. The numbers table is in the Project doc "weapons and combat rules"; defaults in code are in `LSBuilder.Combat.cs` (bullet guns), `.Assets.cs`, `.Modes.cs` (explosives, tank, helicopter, dynamite) and `.Field.cs`. Range falloff = `falloffStart` / `falloffEnd`. Extra effects = `muzzleExtraVfx`, `impactScale`, `impactExtraVfx`, `hitStop`, `hitShake`.
- Pistol in the hand: `w_colt1911` from the soldier pack (scaled up), animation set 2 = the pack's pistol clips (`Loco2`, `Fire2`; the builder adds them to the existing Soldier.controller in place).
- Grenade: `WeaponDefinition.fuseTime` and `bounce` make a lobbed projectile bounce and explode a set time after its first touch. In flag stages 1 and 3 it is everyone's special (`GiveGrenades` in `LSBuilder.Ctf.cs`: 26 s, ready at the start) on the button that throws dynamite elsewhere (`GameManager.superWeapon`). Bots run from a grenade they notice (`BotRules.GrenadeSense`).
- Ragdolls: `Ragdoll` takes over the soldier's bones on death and throws them with the killing hit (clamped, lands 3 to 4 m away). The camera stays with the player's body.
- Ammo: `ammoMax` bars reload one by one (`reloadTime`). `WeaponRules.limitedAmmo` is false: guns never run dry, ammo boxes and counts are hidden, crates give no ammo. True = the old rule with `reserveShots` and `AmmoPickup`.
- The special button: `GameManager.superWeapon` (Dynamite or Grenade) with `superChargeTime`. `Soldier.UseSuper(point)`. Bots throw it at enemies, at walls in their way, and at buried guns.
- Vehicle mission: `VehicleMission` (stages 1 and 3) drops a tank or a helicopter at one of its `spots` after 40 to 55 s: 4 s warning, 5 m circle, 11 s to claim, contested = nothing moves, 25 s owned, gone after 45 s unused, next one 45 s later. `Assign` picks the bots that go for it. `DropNow()` for tests.
- Team orders: `TeamOrders.Give(order)`; `BotController.Role` and `TeamOrders.Place` read it, `VehicleMission.Assign` for the vehicle order. One order for all teammates until the next one.
- Watchtower: room for one, rail up, no fence, walk off on any side, falls when shot down, stands again after 45 s. Steel walls (`SolidWall`) and rock cannot be destroyed.
- Respawns in the flag stages: `CtfMatch.PickSpawn` takes the point of `blueSpawns` / `redSpawns` that is far from enemies, 14 m or more from the flags, and not beside an open vehicle.
- Vehicles: `Vehicle` base handles the seat; the hidden driver rides along. `HelicopterController` hovers, lands when empty and fires its nose gun at the closest target in range for as long as the fire stick is touched. Leaving it in the air is a jump. Shot down it crashes with a big blast and smaller ones. The tank flattens crates, barrels and trees and drives through water. A fighter carrying a flag cannot enter a vehicle. Bots do drive both. Helicopter gun since b3: 26 damage, 8.5 m, 1.0 s a bar (34 / 11 m / 0.8 s was too strong; 22 / 1.2 s was weaker than a rifle).
- Vests and helmets: `GearRules` (numbers), `GearPickup`, `Soldier.Wear`, `WearArmor` (hooked into `Health.Armor`; `DamageInfo.pure` = storm, water, lava go past it). Every piece hangs on the soldier prefab switched off (`SoldierVisual.SetGear`). The builtin Sphere and Cylinder meshes in this project have radius 1, not 0.5.
- Battle royale: `RoyaleMatch` (starts, storm stages, `SightOf` = bots look around first, `BotAgainstBot`). Bot looting is `BotController.Loot`, on when `GameMode.LootRange` > 0. Crates roll with `GameManager.RollLoot`.
- Gun race: `GunRaceMatch.guns` is the list, `StartGun` gives a fighter his gun, `GunRaceBar` shows it.
- Loot crates open in `DestructibleProp.Open` (coroutine). Tipped props: `Targetable.body` = aim at the middle of the collider, `DestructibleProp.Below` = a level shot that passes just over a lying one hits it.
- Zoom slider: `GameCamera.OwnZoom`, one PlayerPrefs key per camera variant (`ls_cam_zoom_<name>`).
- Launcher: `fuseTime` + `directDamage` (goes off at once on somebody it comes down on). The cluster launcher is only on the WEAPONS debug tab.
- Stealth: `GrassPatch.Covers(pos)`; `Soldier.Concealed / VisibleTo`; `Targetable.HiddenFrom` keeps hidden fighters out of auto-aim and bot targeting. Shooting, being hit, carrying a flag or an enemy within 2.6 m reveals.
- Game modes: one `GameMode` component per scene (`GameMode.I`). It decides respawns, gets every death (`OnSoldierDied`), hands bots their job (`GetObjective`) and writes the HUD mode panel (`Show`). No `GameMode` in the scene = sandbox. Team 0 = blue = player side, team 1 = red; Flood Royale gives every bot its own team.

## Android / performance
- Phone build: menu LittleSoilders > Build Android APK. Writes `Builds/apk_LittleSolders_v{version}b{bundle code}.apk` with every scene of the build list; the number counts up after each build that worked. The menu item switches the project to Android first and builds after the reload, and ends in a dialog: from MCP switch the target yourself, wait, then call `LSBuilder.BuildAndroidApk()`. Never build while the active platform is Windows (URP then ships only the PC shaders and the phone shows a grey screen). Check: the log must say `Mobile_RPAsset` under "URP assets included in build".
- Build settings as found: IL2CPP, ARM64, Vulkan then GLES3, min API 25. Android uses the `Mobile` quality level = `Mobile_RPAsset` + `Mobile_Renderer` (forward, no SSAO, 1 shadow cascade, HDR + bloom). The editor and desktop use `PC`.
- `MobileSetup` runs once at startup on phones and tablets only: 60 fps instead of Unity's mobile default of 30, screen stays on, and the URP render scale is set from the screen (about 1000 lines on the short side at most, never under 70 %). Change the three constants there to trade sharpness for speed.
- To compare speed on a phone: the line under DEBUG shows frames per second and the lowest value. Fog cost from cheap to dear: OFF, DARK, then SMOG and THIN (the same). Not measured on a phone.
- Measured in the editor only (capture the flag, six fighters, fog on): about 250 batches and 90 k triangles with the Mobile pipeline, about 400 batches and 150 k triangles with the PC one. Nothing was measured on a device.
- First things to profile on a phone if it stutters: terrain MeshCollider rebuilds after big blasts, NavGrid refresh, many explosion effects at once (helicopter crash), bloom.

## Rules
- Namespace: DawnOfPlay.LittleSoilders (editor code: DawnOfPlay.LittleSoilders.EditorTools)
- Layers 6-11: Ground, Structure, Character, Vehicle, Debris, Pickup (see `GameLayers`)
- Assets come from AssetVault - check its ASSET_CATALOG first

## Current status / next steps
- Playable: menu, battle royale, gun race, three flag stages, three other modes, sandbox, combat test scene, one example level. The user plays every build on a phone and answers with a list; the flag stages are where the work goes.
- Open questions: which fog look stays, whether endless ammo stays, whether the storm in the royale stays, whether the new launcher and the stronger bots are right, stage 2's keep opens with one dynamite.
- Not done yet: meta screens around the classes, class icons, final gun sounds, a crawl and a climbing animation, bots finishing off downed enemies, Bunker Buster and Buried Loot in the Level Builder, any measurement on a phone.
- Testing through MCP: `LSPlaytest` (editor). `FlagMatch(seconds, fog)` = bots only, `Alone(seconds, fog)` = a whole royale or gun race with bots only, `Fight(gun, bot guns, rounds)` = a simple player against one bot in CombatTest (fresh play mode), `MapShot(name, half depth)` = the map from above, `Guns(guns, distances, still / strafe / run, rounds)` = seconds to kill in CombatTest; advance with `Pump(milliseconds up to 55000)`, read `Report`. `Step(n)`, `Shot(name)` (writes Temp/name.png), `At(x, z)` = a spot on the ground. `GameInput.scripted*` drives the player. Before a test, check that the user is not playing in the editor. `EditorApplication.delayCall` does not run while the editor is in the background.
