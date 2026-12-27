using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    public static partial class LSBuilder
    {
        // arena numbers (meters). The terrain is bigger than the play area so the camera never looks off the edge.
        const float TerrainWidth = 72f, TerrainDepth = 54f, RimWidth = 9f, RimHeight = 2.4f;

        [MenuItem("LittleSoilders/Scenes/Build Experimental (sandbox)", priority = 35)]
        public static void BuildExperimentalScene()
        {
            var scene = OpenScene(ExperimentalScenePath);

            Transform setup = FindOrCreateRoot("--- SETUP ---");
            Transform managers = FindOrCreateChild(setup, "Managers");
            Transform lighting = FindOrCreateChild(setup, "Lighting");
            Transform cameras = FindOrCreateChild(setup, "Cameras");
            Transform environment = FindOrCreateRoot("Environment");
            Transform gameplay = FindOrCreateRoot("Gameplay");
            Transform ui = FindOrCreateRoot("UI");
            Transform dynamic = FindOrCreateRoot("_Dynamic");
            ClearChildren(managers);
            ClearChildren(environment);
            ClearChildren(gameplay);
            ClearChildren(ui);
            ClearChildren(dynamic);

            BuildLighting(lighting);
            GameCamera gameCamera = BuildCamera(cameras);
            DestructibleTerrain terrain = BuildTerrain(environment, new[]
            {
                Mound("Range mound", -8.5f, -12.5f, -5f, -12.5f, 1.3f, 1.9f),
                Mound("West ridge", -6.5f, 6f, -6.5f, 12f, 1.25f, 1.9f),
                Mound("South blob", 4f, -6.5f, 7f, -4.5f, 1.9f, 2f),
                Mound("East ridge", 12.5f, 3f, 12.5f, 9.5f, 1.2f, 1.9f),
                Mound("Far mound", 18.5f, -8f, 21.5f, -10f, 1.5f, 2f),
                Mound("Low bump", -2f, -10f, 1f, -11f, 1.2f, 1.3f),
                Mound("North knob", 1.5f, 13.5f, 3f, 13.5f, 1.4f, 1.8f),
                Mound("Old crater", 6.5f, 9f, 6.5f, 9f, 1.4f, -1.1f),
            });
            GameManager gm = BuildManagers(managers, dynamic);
            BuildWorld(environment, gameplay, terrain, gm, gameCamera);
            BuildHud(ui, gm);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ------------------------------------------------------------------ lighting + camera

        static void BuildLighting(Transform lighting)
        {
            Light sun = lighting.GetComponentInChildren<Light>();
            if (sun == null)
            {
                var go = new GameObject("Directional Light");
                go.transform.SetParent(lighting, false);
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(52f, -38f, 0f);
            sun.intensity = 1.25f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.74f, 0.9f);
            RenderSettings.ambientEquatorColor = new Color(0.56f, 0.57f, 0.6f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.33f, 0.32f);
            RenderSettings.fog = false;
        }

        static GameCamera BuildCamera(Transform cameras)
        {
            return BuildCamera(cameras, TerrainWidth, TerrainDepth);
        }

        /// <summary>For an arena of another size than the standard one: the view stops at its own edges.</summary>
        static GameCamera BuildCamera(Transform cameras, float terrainWidth, float terrainDepth)
        {
            Camera cam = Camera.main;
            if (cam == null) cam = Object.FindFirstObjectByType<Camera>();
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                go.transform.SetParent(cameras, false);
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            // the template's Cinemachine rig is parked: GameCamera owns the camera (shake, kick, zoom)
            foreach (Behaviour b in cam.GetComponents<Behaviour>())
            {
                if (b.GetType().Name == "CinemachineBrain") b.enabled = false;
            }
            Transform cm = cameras.Find("CM_Main");
            if (cm != null) cm.gameObject.SetActive(false);

            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("5E6672");
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 150f;
            cam.fieldOfView = 30f;
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;

            GameCamera gc = cam.GetComponent<GameCamera>();
            if (gc == null) gc = cam.gameObject.AddComponent<GameCamera>();
            gc.pitch = 56f;
            gc.yaw = 0f;
            gc.distance = 22.5f;
            gc.fieldOfView = 30f;
            gc.useBounds = true;
            gc.boundsMin = new Vector2(-terrainWidth * 0.5f + 15f, -terrainDepth * 0.5f + 7f);
            gc.boundsMax = new Vector2(terrainWidth * 0.5f - 15f, terrainDepth * 0.5f - 10f);
            gc.focusOffset = new Vector3(0f, 0f, -1.3f);
            // camera variants for the debug panel (CAMERA tab). The first one is the default.
            gc.presets = new[]
            {
                Preset("BRAWL", 56f, 0f, 22.5f, 30f, -1.3f, true),
                Preset("LOW ANGLE", 40f, 0f, 21f, 32f, 1.2f, false),
                Preset("LOW ANGLE, CLOSER", 34f, 0f, 16.5f, 38f, 2.2f, false),
                Preset("BEHIND, FACING ENEMY BASE", 38f, 90f, 15f, 45f, 3.4f, false),
                Preset("BEHIND, HIGHER", 50f, 90f, 19f, 40f, 1.8f, false),
                Preset("BEHIND, CLOSER", 28f, 90f, 11f, 52f, 4.4f, false),
            };
            return gc;
        }

        static CameraPreset Preset(string name, float pitch, float yaw, float distance, float fov, float forwardOffset, bool bounds)
        {
            var p = new CameraPreset();
            p.name = name;
            p.pitch = pitch;
            p.yaw = yaw;
            p.distance = distance;
            p.fieldOfView = fov;
            p.focusOffset = new Vector3(0f, 0f, forwardOffset);
            p.useBounds = bounds;
            return p;
        }

        // ------------------------------------------------------------------ terrain

        static TerrainStamp Mound(string name, float ax, float az, float bx, float bz, float radius, float height)
        {
            var s = new TerrainStamp();
            s.name = name;
            s.a = new Vector2(ax, az);
            s.b = new Vector2(bx, bz);
            s.radius = radius;
            s.height = height;
            s.edge = height >= 0f ? 1f : 1.6f;
            return s;
        }

        /// <summary>Low round platform of solid rock: it cannot be dug away (team bases).</summary>
        static TerrainStamp Pad(string name, float x, float z, float radius)
        {
            var s = new TerrainStamp();
            s.name = name;
            s.a = new Vector2(x, z);
            s.b = new Vector2(x, z);
            s.radius = radius;
            s.height = 0.14f;
            s.edge = 0.5f;
            s.solid = true;
            return s;
        }

        static DestructibleTerrain BuildTerrain(Transform environment, TerrainStamp[] stamps)
        {
            return BuildTerrain(environment, stamps, TerrainWidth, TerrainDepth);
        }

        static DestructibleTerrain BuildTerrain(Transform environment, TerrainStamp[] stamps, float terrainWidth, float terrainDepth, float cell = 0.34f)
        {
            var go = new GameObject("Terrain");
            go.layer = GameLayers.Ground;
            go.transform.SetParent(environment, false);
            var t = go.AddComponent<DestructibleTerrain>();
            t.width = terrainWidth;
            t.depth = terrainDepth;
            t.cellSize = cell;
            t.chunkCells = 24;
            t.bedrockY = -1.5f;
            t.rimWidth = RimWidth;
            t.rimHeight = RimHeight;
            t.rimEdge = 1.1f;
            t.noiseAmplitude = 0.03f;
            Material mat = Mat("M_Terrain");
            t.material = mat;
            t.liquidMaterial = Mat("M_Liquid");
            if (mat != null)
            {
                t.topColor = mat.GetColor("_TopColor");
                t.dirtColor = mat.GetColor("_DirtColor");
                mat.SetFloat("_BedrockY", t.bedrockY);
                EditorUtility.SetDirty(mat);
            }
            t.stamps = stamps;
            t.Rebuild();

            // safety frame around the terrain so the camera never shows empty space when zoomed out
            Material backdrop = Mat("M_Backdrop");
            float hw = terrainWidth * 0.5f, hd = terrainDepth * 0.5f, far = 80f, top = RimHeight - 0.02f;
            Transform frame = Child("Backdrop", environment, Vector3.zero).transform;
            Shape("West", "Cube", frame, new Vector3(-hw - far * 0.5f, top - 0.5f, 0f), Vector3.zero, new Vector3(far, 1f, hd * 2f + far * 2f), backdrop);
            Shape("East", "Cube", frame, new Vector3(hw + far * 0.5f, top - 0.5f, 0f), Vector3.zero, new Vector3(far, 1f, hd * 2f + far * 2f), backdrop);
            Shape("South", "Cube", frame, new Vector3(0f, top - 0.5f, -hd - far * 0.5f), Vector3.zero, new Vector3(hw * 2f, 1f, far), backdrop);
            Shape("North", "Cube", frame, new Vector3(0f, top - 0.5f, hd + far * 0.5f), Vector3.zero, new Vector3(hw * 2f, 1f, far), backdrop);
            return t;
        }

        // ------------------------------------------------------------------ managers

        static VfxEntry V(VfxId id, GameObject prefab, float scale, float lifetime, float yOffset = 0f)
        {
            var e = new VfxEntry();
            e.id = id;
            e.prefab = prefab;
            e.scale = scale;
            e.lifetime = lifetime;
            e.yOffset = yOffset;
            return e;
        }

        static SfxEntry S(SfxId id, float volume, float pitchMin, float pitchMax, float minInterval, params string[] clips)
        {
            var e = new SfxEntry();
            e.id = id;
            e.volume = volume;
            e.pitchMin = pitchMin;
            e.pitchMax = pitchMax;
            e.minInterval = minInterval;
            e.clips = clips.Select(c => Find<AudioClip>(Etfx + "/Sound", c)).Where(c => c != null).ToArray();
            return e;
        }

        static GameManager BuildManagers(Transform managers, Transform dynamic)
        {
            var go = new GameObject("Game");
            go.transform.SetParent(managers, false);
            var gm = go.AddComponent<GameManager>();
            gm.dynamicRoot = dynamic;
            gm.starterWeapon = Weapon("Rifle");
            // what everyone starts with while the pistol-start rule is on (WeaponRules, WEAPONS tab of the debug panel)
            gm.pistol = Weapon("Pistol");
            gm.botWeapons = new[] { Weapon("Rifle"), Weapon("Rifle"), Weapon("Shotgun"), Weapon("SMG"), Weapon("MachineGun"), Weapon("GrenadeLauncher"), Weapon("Sniper") };
            gm.lootTable = new[] { Weapon("Rifle"), Weapon("Rifle"), Weapon("Shotgun"), Weapon("SMG"), Weapon("MachineGun"), Weapon("Sniper"), Weapon("GrenadeLauncher"), Weapon("RocketLauncher"), Weapon("Minigun") };
            gm.plankMaterial = Mat("M_Plank");
            GameObject pickup = Prefab("WeaponPickup");
            gm.pickupPrefab = pickup != null ? pickup.GetComponent<WeaponPickup>() : null;
            GameObject ammo = Prefab("AmmoPickup");
            gm.ammoPrefab = ammo != null ? ammo.GetComponent<AmmoPickup>() : null;
            gm.classes = AllClasses();
            gm.classBomb = Weapon("Dynamite");
            // one crate in four leaves a hand grenade
            gm.crateItem = Weapon("Grenade");
            gm.crateItemChance = 0.25f;

            var fogGo = new GameObject("FogOfWar");
            fogGo.transform.SetParent(managers, false);
            fogGo.AddComponent<FogOfWar>();

            var feel = go.AddComponent<GameFeel>();
            var lightGo = new GameObject("FlashLight");
            lightGo.transform.SetParent(go.transform, false);
            var flash = lightGo.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.shadows = LightShadows.None;
            flash.range = 10f;
            flash.intensity = 0f;
            flash.enabled = false;
            feel.flashLight = flash;

            var vfxGo = new GameObject("Vfx");
            vfxGo.transform.SetParent(managers, false);
            var vfx = vfxGo.AddComponent<Vfx>();
            vfx.entries = new[]
            {
                V(VfxId.MuzzleRifle, Fx("BulletMuzzleFire"), 0.8f, 1.2f),
                V(VfxId.MuzzleShotgun, Fx("BulletFatMuzzleFire"), 1f, 1.2f),
                V(VfxId.MuzzleRocket, Fx("RocketMuzzleFire"), 1f, 1.6f),
                V(VfxId.MuzzleGrenade, Fx("GrenadeMuzzleFire"), 0.8f, 1.6f),
                V(VfxId.MuzzleTank, Fx("NukeMuzzleFire"), 1f, 2f),
                V(VfxId.ImpactDirt, Fx("HitDustExplosion"), 0.6f, 1.6f),
                V(VfxId.ImpactHard, Fx("SparkExplosion"), 0.7f, 1.6f),
                V(VfxId.ImpactBody, Fx("BulletExplosionFire"), 0.65f, 1.5f),
                V(VfxId.ExplosionSmall, Fx("SmallExplosionFire"), 1.1f, 1.8f, 0.3f),
                V(VfxId.ExplosionMedium, Fx("GrenadeExplosionFire"), 1.35f, 1.9f, 0.3f),
                V(VfxId.ExplosionBig, Fx("ExplosionRoundFire"), 1.7f, 2f, 0.3f),
                V(VfxId.ExplosionHuge, Fx("MegaExplosionYellow"), 1.3f, 5.4f, 0.3f),
                V(VfxId.DustPoof, Fx("DustDirtyPoof"), 0.7f, 3.8f),
                V(VfxId.DustStep, Load<GameObject>(VfxDir + "/VFX_StepDust.prefab"), 1f, 0.8f),
                V(VfxId.SmokeBurst, Fx("SmokeBurstDark"), 1f, 1.7f),
                V(VfxId.GibsDirt, Fx("GibletExplodeDirt"), 1f, 4f),
                V(VfxId.GibsStone, Fx("GibletExplodeStone"), 1f, 4f),
                V(VfxId.GibsWood, Fx("GibletExplodeWood"), 1f, 4f),
                V(VfxId.GibsMetal, Fx("GibletExplodeMetal"), 1f, 4f),
                V(VfxId.DeathPoof, Fx("GenericDeath"), 0.9f, 4.4f),
                V(VfxId.PickupCollect, Fx("PowerupActivateYellow"), 1f, 1.6f),
                V(VfxId.Respawn, Fx("RespawnExplosion"), 1f, 2f),
                V(VfxId.Heal, Fx("HealOnce"), 1f, 2.3f),
                V(VfxId.ScorchDecal, Fx("ExplosionDecalFire"), 1f, 9f),
                V(VfxId.Sparks, Fx("SparkExplosionYellow"), 0.8f, 3f),
                V(VfxId.DirtBurst, Fx("SmokeExplosionWhite"), 1.1f, 2.1f),
                V(VfxId.BrickDust, Fx("SmokeBurstWhiteSoft"), 0.7f, 1.5f),
                V(VfxId.Casing, Load<GameObject>(VfxDir + "/VFX_Casing.prefab"), 1f, 1.2f),
                V(VfxId.ShellCasing, Load<GameObject>(VfxDir + "/VFX_ShellCasing.prefab"), 1f, 1.2f),
                V(VfxId.MuzzleFlash, Load<GameObject>(VfxDir + "/VFX_MuzzleFlash.prefab"), 1f, 0.3f),
                V(VfxId.BackBlast, Fx("SmokeBurstWhiteSoft"), 1.1f, 1.5f),
                V(VfxId.GrassBurst, Fx("GibletExplodeGrass"), 1f, 4f),
                V(VfxId.LavaBurn, Fx("BulletExplosionFire"), 0.8f, 1.5f),
                V(VfxId.Capture, Fx("LevelupNovaYellow"), 1f, 3f),
                V(VfxId.Sparkle, Fx("ItemSparkleBurstYellow"), 1f, 2f),
                // fourth round: a look per gun, the helicopter going down, the revive
                V(VfxId.MuzzleSmall, Fx("StandardMuzzleYellow"), 0.6f, 1.2f),
                V(VfxId.MuzzleHeavy, Fx("GunFireYellow"), 0.9f, 1.5f),
                V(VfxId.ImpactHeavy, Fx("BulletFatExplosionFire"), 0.8f, 1.6f),
                V(VfxId.ShockRing, Fx("SoftRadialPunchMedium"), 0.5f, 1.5f),
                V(VfxId.HitFlash, Fx("RoundHitYellow"), 0.6f, 1.2f),
                V(VfxId.Fireball, Fx("ExplosionFireballSoftFire"), 1.2f, 3f, 0.3f),
                V(VfxId.SmokeBig, Fx("SmokeExplosionDark"), 1.2f, 3f),
                V(VfxId.MetalBurst, Fx("MetalExplosion"), 1f, 3f),
                V(VfxId.MuzzleSmoke, Fx("SmokeBurstWhiteSoft"), 0.35f, 1.2f),
                V(VfxId.ReviveBurst, Fx("HealOnceBurst"), 1f, 2.5f),
                // sixth round: solid toon shapes for bullets that hit, and one effect of the Hovl pack for the sniper
                V(VfxId.HitBullet, Load<GameObject>(VfxDir + "/VFX_HitBullet.prefab"), 1f, 0.6f),
                V(VfxId.HitBlue, Find<GameObject>(Hovl + "/Prefabs/Flash and hits", "Hit 14 blue rapid"), 0.9f, 1.2f),
                V(VfxId.ShotgunBlast, Load<GameObject>(VfxDir + "/VFX_ShotgunBlast.prefab"), 1f, 0.7f),
                V(VfxId.ToonPuff, Load<GameObject>(VfxDir + "/VFX_ToonPuff.prefab"), 1f, 0.7f),
                // seventh round: a kill and a flag have their own burst
                V(VfxId.KillBurst, Load<GameObject>(VfxDir + "/VFX_KillBurst.prefab"), 1f, 0.9f),
                V(VfxId.FlagBurst, Load<GameObject>(VfxDir + "/VFX_FlagBurst.prefab"), 1f, 0.9f),
            }.Concat(FieldVfx()).ToArray();

            var sfxGo = new GameObject("Sfx");
            sfxGo.transform.SetParent(managers, false);
            var sfx = sfxGo.AddComponent<Sfx>();
            sfx.entries = new[]
            {
                S(SfxId.ShotRifle, 0.5f, 0.95f, 1.1f, 0.03f, "etfx_shoot_pistol02", "etfx_shoot_pistol03"),
                S(SfxId.ShotShotgun, 0.85f, 0.6f, 0.68f, 0.05f, "etfx_shoot_pistol03"),
                // each gun has its own voice: the same two clips at very different pitches
                S(SfxId.ShotMachineGun, 0.5f, 0.8f, 0.88f, 0.03f, "etfx_shoot_pistol03"),
                S(SfxId.ShotSmg, 0.38f, 1.45f, 1.6f, 0.025f, "etfx_shoot_pistol02"),
                S(SfxId.ShotPistol, 0.55f, 1.2f, 1.3f, 0.05f, "etfx_shoot_pistol02"),
                S(SfxId.ShotMinigun, 0.4f, 1.08f, 1.16f, 0.02f, "etfx_shoot_pistol02"),
                S(SfxId.ShotSniper, 1f, 0.44f, 0.5f, 0.05f, "etfx_shoot_pistol03"),
                S(SfxId.Throw, 0.8f, 0.9f, 1.05f, 0.05f, "etfx_shoot_snowball"),
                S(SfxId.Revive, 0.9f, 1.1f, 1.2f, 0.1f, "etfx_spawn"),
                S(SfxId.ShotRocket, 0.85f, 0.95f, 1.05f, 0.05f, "etfx_shoot_rocket", "etfx_shoot_rocket02", "etfx_shoot_rocket03"),
                S(SfxId.ShotGrenade, 0.85f, 0.95f, 1.08f, 0.05f, "etfx_shoot_grenade"),
                S(SfxId.ShotTank, 1f, 0.55f, 0.62f, 0.05f, "etfx_shoot_rocket03"),
                S(SfxId.ExplosionSmall, 0.9f, 0.92f, 1.08f, 0.04f, "etfx_explosion_grenade"),
                S(SfxId.ExplosionBig, 1f, 0.88f, 1.05f, 0.04f, "etfx_explosion_rocket", "etfx_explosion_rocket2"),
                S(SfxId.ExplosionHuge, 1.1f, 0.9f, 1f, 0.1f, "etfx_explosion_nuke"),
                S(SfxId.ImpactDirt, 0.22f, 1.4f, 1.75f, 0.05f, "etfx_explosion_poof"),
                S(SfxId.ImpactHard, 0.35f, 0.9f, 1.25f, 0.04f, "etfx_impact_metal01", "etfx_impact_metal02", "etfx_impact_metal03"),
                S(SfxId.HitBody, 0.5f, 0.95f, 1.15f, 0.04f, "etfx_target_hit"),
                S(SfxId.Pickup, 0.8f, 1f, 1.1f, 0.1f, "etfx_spawn"),
                S(SfxId.Death, 0.9f, 0.75f, 0.9f, 0.1f, "etfx_pop_balloon"),
                S(SfxId.BrickBreak, 0.45f, 0.7f, 0.95f, 0.05f, "etfx_explosion_bullet"),
                S(SfxId.CrateBreak, 0.7f, 0.55f, 0.7f, 0.05f, "etfx_explosion_bullet"),
                S(SfxId.EnterVehicle, 0.9f, 0.5f, 0.58f, 0.1f, "etfx_impact_metal01"),
                S(SfxId.ExitVehicle, 0.8f, 0.68f, 0.76f, 0.1f, "etfx_impact_metal02"),
                S(SfxId.Respawn, 0.5f, 1.15f, 1.3f, 0.1f, "etfx_explosion_flash"),
                S(SfxId.Kill, 0.7f, 1f, 1.1f, 0.1f, "etfx_stun01"),
            }.Concat(FieldSfx()).ToArray();
            return gm;
        }

        // ------------------------------------------------------------------ world

        static GameObject Place(string prefabName, Transform parent, DestructibleTerrain terrain, float x, float z, float yaw = 0f, string rename = null)
        {
            GameObject prefab = Prefab(prefabName);
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = new Vector3(x, terrain.SampleHeight(x, z) + 0.02f, z);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (rename != null) go.name = rename;
            Keep(go);
            Keep(go.transform);
            return go;
        }

        /// <summary>Scene edits on prefab instances only survive a save when they are recorded as overrides.</summary>
        static void Keep(Object o)
        {
            if (o == null) return;
            EditorUtility.SetDirty(o);
            if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }

        /// <summary>Wall of blocks starting at (x, z), running along dirX/dirZ. skip(column, row) leaves holes (doors, windows).</summary>
        static void Wall(Transform structure, DestructibleTerrain terrain, float x, float z, float dirX, float dirZ, int length, int height, string prefabA, string prefabB, System.Func<int, int, bool> skip = null)
        {
            GameObject a = Prefab(prefabA), b = Prefab(prefabB);
            if (a == null) return;
            if (b == null) b = a;
            Vector3 dir = new Vector3(dirX, 0f, dirZ).normalized;
            Quaternion rot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            const float stepX = 1f, stepY = 0.62f;
            float baseY = terrain.SampleHeight(x, z);
            for (int row = 0; row < height; row++)
            {
                for (int col = 0; col < length; col++)
                {
                    if (skip != null && skip(col, row)) continue;
                    GameObject prefab = ((col + row) & 1) == 0 ? a : b;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, structure);
                    go.transform.position = new Vector3(x, baseY, z) + dir * ((col + 0.5f) * stepX) + Vector3.up * ((row + 0.5f) * stepY + 0.01f);
                    go.transform.rotation = rot;
                    Keep(go.transform);
                }
            }
        }

        static Transform Structure(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<BrickStructure>();
            return go.transform;
        }

        /// <summary>Stack of cube blocks (crates): nx by nz footprint, ny high.</summary>
        static void Stack(Transform structure, DestructibleTerrain terrain, float x, float z, int nx, int ny, int nz, string prefabA, string prefabB, float step)
        {
            GameObject a = Prefab(prefabA), b = Prefab(prefabB);
            if (a == null) return;
            if (b == null) b = a;
            float baseY = terrain.SampleHeight(x, z);
            for (int iy = 0; iy < ny; iy++)
                for (int iz = 0; iz < nz; iz++)
                    for (int ix = 0; ix < nx; ix++)
                    {
                        // little pyramid: the third layer and up get narrower
                        if (iy >= 2 && ix >= nx - (iy - 1)) continue;
                        GameObject prefab = ((ix + iy + iz) & 1) == 0 ? a : b;
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, structure);
                        go.transform.position = new Vector3(x + (ix + 0.5f) * step, baseY + (iy + 0.5f) * step + 0.01f, z + (iz + 0.5f) * step);
                        Keep(go.transform);
                    }
        }

        static void PickupAt(Transform parent, DestructibleTerrain terrain, string weapon, float x, float z)
        {
            GameObject go = Place("WeaponPickup", parent, terrain, x, z, 0f, "Pickup_" + weapon);
            if (go == null) return;
            WeaponPickup p = go.GetComponent<WeaponPickup>();
            p.weapon = Weapon(weapon);
            Keep(p);
            if (p.label != null && p.weapon != null)
            {
                p.label.text = p.weapon.displayName.ToUpperInvariant();
                Keep(p.label);
            }
        }

        static void BuildWorld(Transform environment, Transform gameplay, DestructibleTerrain terrain, GameManager gm, GameCamera gameCamera)
        {
            Transform structures = Child("Structures", environment, Vector3.zero).transform;
            Transform props = Child("Props", environment, Vector3.zero).transform;
            Transform pickups = Child("Pickups", gameplay, Vector3.zero).transform;
            Transform spawns = Child("SpawnPoints", gameplay, Vector3.zero).transform;
            Transform fighters = Child("Fighters", gameplay, Vector3.zero).transform;

            // ---- spawn points
            Transform playerSpawn = Child("PlayerSpawn", spawns, new Vector3(-21f, 0f, -3f)).transform;
            playerSpawn.rotation = Quaternion.Euler(0f, 90f, 0f);
            float[,] botSpawnPos = { { 22f, 0f }, { 20f, 13f }, { 21f, -13.5f }, { 9f, 14.5f }, { 6f, -14f } };
            var botSpawns = new List<Transform>();
            for (int i = 0; i < botSpawnPos.GetLength(0); i++)
            {
                Transform s = Child("BotSpawn" + (i + 1), spawns, new Vector3(botSpawnPos[i, 0], 0f, botSpawnPos[i, 1])).transform;
                s.rotation = Quaternion.Euler(0f, -90f, 0f);
                botSpawns.Add(s);
            }

            // ---- player, tank, dummies
            GameObject player = Place("Soldier_Player", fighters, terrain, -21f, -3f, 90f, "Player");
            GameObject tank = Place("Tank", gameplay, terrain, -20.5f, 6.5f, 90f);
            Place("Helicopter", gameplay, terrain, -21.5f, 11.5f, 90f);
            Transform range = Child("ShootingRange", gameplay, Vector3.zero).transform;
            Place("TargetDummy", range, terrain, -18f, -11f, 150f, "Dummy A");
            Place("TargetDummy", range, terrain, -14.5f, -13f, 180f, "Dummy B");
            Place("TargetDummy", range, terrain, -11.2f, -11f, 200f, "Dummy C");

            // ---- aim strip, lock ring, reach
            WirePlayerAim(gameplay, player);

            // ---- bots
            var bots = new List<Soldier>();
            float[,] botPos = { { 9f, 3.5f }, { 17f, -11f }, { 20f, 9f } };
            string[] botWeapon = { "Rifle", "Shotgun", "GrenadeLauncher" };
            for (int i = 0; i < botPos.GetLength(0); i++)
            {
                GameObject bot = Place("Soldier_Bot", fighters, terrain, botPos[i, 0], botPos[i, 1], -90f, "Bot " + (i + 1));
                if (bot == null) continue;
                Soldier s = bot.GetComponent<Soldier>();
                s.startWeapon = Weapon(botWeapon[i]);
                s.displayName = "BOT " + (i + 1);
                Keep(s);
                bots.Add(s);
            }
            AssignClasses(bots, "Assault", "Engineer", "Heavy");
            // one teammate who keeps his post next to the spawn: someone to revive, and someone to revive you (REVIVE tab)
            Transform allySpawn = Child("AllySpawn", spawns, new Vector3(-25f, 0f, -1.5f)).transform;
            allySpawn.rotation = Quaternion.Euler(0f, 90f, 0f);
            Soldier ally = PlaceBot("Soldier_Ally", fighters, terrain, allySpawn, "ALLY", BotRole.Hunter, Teams.Player);
            if (ally != null)
            {
                ally.soldierClass = ClassAsset("Medic");
                Keep(ally);
                // he does not stroll over the weapon rack and take the guns
                BotController allyBot = ally.GetComponent<BotController>();
                allyBot.wanderRadius = 0.6f;
                Keep(allyBot);
                bots.Add(ally);
            }

            // ---- weapon rack next to the spawn so everything can be tried right away
            PickupAt(pickups, terrain, "Shotgun", -16.5f, 2.5f);
            PickupAt(pickups, terrain, "MachineGun", -16.5f, -0.5f);
            PickupAt(pickups, terrain, "GrenadeLauncher", -16.5f, -3.5f);
            PickupAt(pickups, terrain, "RocketLauncher", -16.5f, -6.5f);
            PickupAt(pickups, terrain, "SMG", -19.3f, 2.5f);
            PickupAt(pickups, terrain, "Rifle", -19.3f, -0.5f);
            PickupAt(pickups, terrain, "Sniper", -19.3f, -6.5f);
            PickupAt(pickups, terrain, "Minigun", -23.6f, 2.5f);
            AmmoAt(pickups, terrain, -21.5f, -0.6f);
            // hand grenades in a row past the rack: walk over one, throw it
            PickupAt(pickups, terrain, "Grenade", -13.7f, 2.5f);
            PickupAt(pickups, terrain, "Grenade", -13.7f, -0.5f);
            PickupAt(pickups, terrain, "Grenade", -13.7f, -3.5f);
            AmmoAt(pickups, terrain, -8f, 1.5f);
            AmmoAt(pickups, terrain, 10f, 0f);

            // ---- structures
            Transform testWall = Structure("Test Wall", structures);
            Wall(testWall, terrain, -15.5f, -8.6f, 1f, 0f, 6, 3, "Brick_Light", "Brick_Mid");

            Transform bunker = Structure("Bunker", structures);
            Wall(bunker, terrain, -3f, 3f, 1f, 0f, 6, 3, "Brick_Orange", "Brick_Orange2", (c, r) => r == 1 && (c == 2 || c == 3));
            Wall(bunker, terrain, -3f, -3f, 1f, 0f, 6, 3, "Brick_Orange", "Brick_Orange2", (c, r) => r == 1 && (c == 2 || c == 3));
            Wall(bunker, terrain, -3.35f, -3f, 0f, 1f, 6, 3, "Brick_Orange2", "Brick_Orange");
            Wall(bunker, terrain, 3.35f, -3f, 0f, 1f, 6, 3, "Brick_Orange", "Brick_Orange2", (c, r) => c >= 2 && c <= 3 && r < 2);

            Transform blueWall = Structure("Blue Wall", structures);
            Wall(blueWall, terrain, 15.5f, -5f, 0f, 1f, 7, 3, "Brick_Blue", "Brick_Blue2", (c, r) => r == 2 && (c % 2 == 1));

            Transform lWall = Structure("Corner Wall", structures);
            Wall(lWall, terrain, -11f, 8f, 1f, 0f, 4, 2, "Brick_Light", "Brick_Mid");
            Wall(lWall, terrain, -11.35f, 8.35f, 0f, 1f, 3, 2, "Brick_Mid", "Brick_Light");

            Transform tower = Structure("Tower", structures);
            Wall(tower, terrain, 8f, 12f, 1f, 0f, 2, 5, "Brick_Light", "Brick_Mid");
            Wall(tower, terrain, 8f, 12.7f, 1f, 0f, 2, 5, "Brick_Mid", "Brick_Light");

            Transform crates1 = Structure("Crate Stack A", structures);
            Stack(crates1, terrain, -3.5f, 13f, 3, 2, 2, "Brick_Wood", "Brick_Wood2", 0.88f);
            Transform crates2 = Structure("Crate Stack B", structures);
            Stack(crates2, terrain, 20f, 3.5f, 2, 3, 2, "Brick_Wood2", "Brick_Wood", 0.88f);
            Transform crates3 = Structure("Crate Stack C", structures);
            Stack(crates3, terrain, -12.5f, -3f, 2, 2, 1, "Brick_Wood", "Brick_Wood2", 0.88f);

            // ---- the same idea without physics: walls that get bitten like the ground
            Transform carved = Child("Carvable (no physics)", environment, Vector3.zero).transform;
            PlaceWall("CarvableWall", carved, terrain, -12.5f, 4.2f, 0f, 6f, "Carvable Wall");
            GameObject bunkerGo = Place("CarvableWall_Orange", carved, terrain, 0f, 9.2f, 0f, "Carvable Bunker");
            if (bunkerGo != null)
            {
                CarvableBlock b = bunkerGo.GetComponent<CarvableBlock>();
                // U shape, open to the south: x, y = center; z, w = size
                b.boxes = new[] { new Vector4(0f, 1.6f, 5f, 0.9f), new Vector4(-2.05f, 0f, 0.9f, 4.1f), new Vector4(2.05f, 0f, 0.9f, 4.1f) };
                Keep(b);
                b.Rebuild();
            }
            Transform labels = Child("Labels", environment, Vector3.zero).transform;
            WorldLabel(labels, "PHYSICS BRICKS", new Vector3(-12.5f, 3.1f, -8.2f), 5f, new Color(1f, 1f, 1f, 0.95f));
            WorldLabel(labels, "CARVED - NO PHYSICS", new Vector3(-12.5f, 3.1f, 4.6f), 5f, new Color(1f, 0.85f, 0.3f, 0.95f));
            WorldLabel(labels, "TALL GRASS - HIDE HERE", new Vector3(-22.8f, 2.4f, -7.4f), 4f, new Color(0.6f, 1f, 0.5f, 0.95f));

            // ---- tall grass to hide in
            Transform grassRoot = Child("Grass", environment, Vector3.zero).transform;
            PlaceGrass(grassRoot, terrain, -22.8f, -8.6f, 5f, 4.5f, "Grass near spawn");
            PlaceGrass(grassRoot, terrain, 3.8f, -12.4f, 7f, 4.5f, "Grass south");
            PlaceGrass(grassRoot, terrain, 16.5f, 13.4f, 6f, 4f, "Grass north-east");

            // ---- barrels
            float[,] barrels = { { -9.4f, -9.3f }, { -8.5f, -8.7f }, { -12.2f, -9.6f }, { 2.6f, 4.3f }, { 3.5f, 4.7f }, { 13.6f, -6.4f }, { 14.4f, -7.1f }, { -7.5f, -2f }, { 20.5f, 12f }, { 9f, -12f }, { -12.5f, 11.5f }, { 0.5f, 0.6f } };
            for (int i = 0; i < barrels.GetLength(0); i++) Place("Barrel_Explosive", props, terrain, barrels[i, 0], barrels[i, 1], i * 37f);

            // ---- crates
            float[,] crates = { { 5f, 6f }, { 16.5f, 10.5f }, { 10f, -3f }, { -4f, -5.2f }, { 22f, -3f }, { 11f, -9.5f } };
            for (int i = 0; i < crates.GetLength(0); i++) Place("Crate_Wood", props, terrain, crates[i, 0], crates[i, 1], i * 23f);
            float[,] supply = { { -0.6f, -0.8f }, { 19f, 13.5f }, { 10f, -13.5f }, { -10f, 13.5f }, { 23f, 6f } };
            for (int i = 0; i < supply.GetLength(0); i++) Place("Crate_Supply", props, terrain, supply[i, 0], supply[i, 1], i * 31f);

            // ---- wiring
            gm.player = player != null ? player.GetComponent<Soldier>() : null;
            gm.bots = bots.ToArray();
            gm.playerSpawn = playerSpawn;
            gm.botSpawns = botSpawns.ToArray();

            if (player != null)
            {
                gameCamera.target = player.transform;
                Quaternion rot = Quaternion.Euler(gameCamera.pitch, gameCamera.yaw, 0f);
                gameCamera.transform.SetPositionAndRotation(player.transform.position - rot * Vector3.forward * gameCamera.distance, rot);
            }
        }

        // ------------------------------------------------------------------ HUD

        static RectTransform UiRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Put(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            r.anchorMin = anchor;
            r.anchorMax = anchor;
            r.pivot = pivot;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
        }

        static void Stretch(RectTransform r, float pad = 0f)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(pad, pad);
            r.offsetMax = new Vector2(-pad, -pad);
        }

        static Image Img(string name, Transform parent, Sprite sprite, Color color, bool raycast = false, bool sliced = false)
        {
            RectTransform r = UiRect(name, parent);
            Image img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            if (sliced && sprite != null) img.type = Image.Type.Sliced;
            return img;
        }

        static TextMeshProUGUI Txt(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align)
        {
            RectTransform r = UiRect(name, parent);
            TextMeshProUGUI t = r.gameObject.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset font = GameFont();
            if (font != null) t.font = font;
            Material outline = GameFontOutline();
            if (outline != null) t.fontSharedMaterial = outline;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        static void BuildEventSystem(Transform ui)
        {
            var esGo = new GameObject("EventSystem");
            esGo.transform.SetParent(ui, false);
            esGo.AddComponent<EventSystem>();
            var module = esGo.AddComponent<InputSystemUIInputModule>();
            if (module.actionsAsset == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(module.actionsAsset)))
            {
                string actionsPath = Root + "/Settings/InputSystem_Actions.inputactions";
                InputActionAsset asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(actionsPath);
                if (asset != null && asset.FindActionMap("UI") != null)
                {
                    var refs = AssetDatabase.LoadAllAssetsAtPath(actionsPath).OfType<InputActionReference>().ToList();
                    System.Func<string, InputActionReference> get = n => refs.FirstOrDefault(r => r.action != null && r.action.actionMap != null && r.action.actionMap.name == "UI" && r.action.name == n);
                    module.actionsAsset = asset;
                    module.point = get("Point");
                    module.leftClick = get("Click");
                    module.rightClick = get("RightClick");
                    module.middleClick = get("MiddleClick");
                    module.scrollWheel = get("ScrollWheel");
                    module.move = get("Navigate");
                    module.submit = get("Submit");
                    module.cancel = get("Cancel");
                }
                else
                {
                    module.AssignDefaultActions();
                }
            }
        }

        static void BuildHud(Transform ui, GameManager gm)
        {
            Sprite circle = UiSprite("Circle"), ring = UiSprite("Ring"), rounded = UiSprite("Rounded"), soft = UiSprite("Soft"), cross = UiSprite("Crosshair"), vignette = UiSprite("Vignette"), hand = UiSprite("Hand");
            Color dark = new Color(0.07f, 0.08f, 0.11f, 0.8f);
            BuildEventSystem(ui);
            // canvas
            var canvasGo = new GameObject("HUD", typeof(RectTransform));
            canvasGo.layer = 5;
            canvasGo.transform.SetParent(ui, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            Transform root = canvasGo.transform;

            var hud = canvasGo.AddComponent<Hud>();
            var input = canvasGo.AddComponent<GameInput>();
            var bars = canvasGo.AddComponent<WorldBars>();
            var numbers = canvasGo.AddComponent<DamageNumbers>();

            // world-anchored layer (bars and damage numbers)
            RectTransform worldLayer = UiRect("WorldLayer", root);
            Stretch(worldLayer);
            bars.layer = worldLayer;
            bars.barSprite = rounded;
            bars.font = GameFont();
            bars.fontMaterial = GameFontOutline();
            numbers.layer = worldLayer;
            numbers.font = GameFont();
            numbers.fontMaterial = GameFontOutline();

            // hurt vignette
            Image vig = Img("HurtVignette", root, vignette, new Color(1f, 0.1f, 0.05f, 0f));
            Stretch(vig.rectTransform);
            hud.hurtVignette = vig;

            // ---- move stick (left)
            Image moveZone = Img("MoveZone", root, null, new Color(0f, 0f, 0f, 0f), true);
            moveZone.rectTransform.anchorMin = new Vector2(0f, 0f);
            moveZone.rectTransform.anchorMax = new Vector2(0.42f, 0.74f);
            moveZone.rectTransform.offsetMin = Vector2.zero;
            moveZone.rectTransform.offsetMax = Vector2.zero;
            RectTransform moveBase = UiRect("Base", moveZone.transform);
            Put(moveBase, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(270f, 250f), new Vector2(280f, 280f));
            var moveGroup = moveBase.gameObject.AddComponent<CanvasGroup>();
            moveGroup.blocksRaycasts = false;
            Image moveFill = Img("Fill", moveBase, circle, new Color(1f, 1f, 1f, 0.1f));
            Stretch(moveFill.rectTransform);
            Image moveRing = Img("Ring", moveBase, ring, new Color(1f, 1f, 1f, 0.55f));
            Stretch(moveRing.rectTransform);
            Image moveKnob = Img("Knob", moveBase, circle, new Color(1f, 1f, 1f, 0.9f));
            Put(moveKnob.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 120f));
            var moveStick = moveZone.gameObject.AddComponent<VirtualStick>();
            moveStick.baseRect = moveBase;
            moveStick.knob = moveKnob.rectTransform;
            moveStick.radius = 115f;
            moveStick.floating = true;
            // the base comes along when the thumb goes past the edge: turning around never means going all the way back
            moveStick.follow = true;
            moveStick.fadeGroup = moveGroup;
            moveStick.idleAlpha = 0.5f;

            // ---- fire stick (right): the thumb can land anywhere on this side, the stick comes to it
            Image aimZone = Img("AimZone", root, null, new Color(0f, 0f, 0f, 0f), true);
            aimZone.rectTransform.anchorMin = new Vector2(0.56f, 0f);
            aimZone.rectTransform.anchorMax = new Vector2(1f, 0.74f);
            aimZone.rectTransform.offsetMin = Vector2.zero;
            aimZone.rectTransform.offsetMax = Vector2.zero;
            RectTransform aimBase = UiRect("Base", aimZone.transform);
            Put(aimBase, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-270f, 260f), new Vector2(300f, 300f));
            var aimGroup = aimBase.gameObject.AddComponent<CanvasGroup>();
            aimGroup.blocksRaycasts = false;
            Image aimFill = Img("Fill", aimBase, circle, new Color(1f, 0.3f, 0.25f, 0.14f));
            Stretch(aimFill.rectTransform);
            Image aimRingBack = Img("RingBack", aimBase, ring, new Color(0f, 0f, 0f, 0.35f));
            Stretch(aimRingBack.rectTransform, -10f);
            Image aimRing = Img("ReloadRing", aimBase, ring, new Color(1f, 0.62f, 0.2f, 0.95f));
            Stretch(aimRing.rectTransform, -10f);
            aimRing.type = Image.Type.Filled;
            aimRing.fillMethod = Image.FillMethod.Radial360;
            aimRing.fillOrigin = (int)Image.Origin360.Top;
            aimRing.fillClockwise = true;
            Image aimKnob = Img("Knob", aimBase, circle, new Color(1f, 0.36f, 0.3f, 1f));
            Put(aimKnob.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150f, 150f));
            Image aimIcon = Img("Icon", aimKnob.transform, cross, new Color(1f, 1f, 1f, 0.95f));
            Stretch(aimIcon.rectTransform, 26f);
            var aimStick = aimZone.gameObject.AddComponent<VirtualStick>();
            aimStick.baseRect = aimBase;
            aimStick.knob = aimKnob.rectTransform;
            // as far as the thumb travels in Brawl Stars on the same phone
            aimStick.radius = 135f;
            // the base has to jump under the thumb: with a fixed one, every click beside its middle counted as a drag and shot that way
            aimStick.floating = true;
            aimStick.clicks = true;
            aimStick.fadeGroup = aimGroup;
            aimStick.idleAlpha = 0.8f;
            hud.fireKnob = aimKnob;
            hud.fireRing = aimRing;
            hud.fireIcon = aimIcon;
            TextMeshProUGUI countdown = Txt("Countdown", aimKnob.transform, "1.5", 58f, Color.white, TextAlignmentOptions.Center);
            Stretch(countdown.rectTransform);
            countdown.gameObject.SetActive(false);
            hud.fireCountdown = countdown;

            input.moveStick = moveStick;
            input.aimStick = aimStick;

            // ---- action button
            RectTransform action = UiRect("ActionButton", root);
            Put(action, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-520f, 400f), new Vector2(170f, 170f));
            var actionGroup = action.gameObject.AddComponent<CanvasGroup>();
            Image actionBack = Img("Back", action, circle, new Color(1f, 0.8f, 0.2f, 1f), true);
            Stretch(actionBack.rectTransform);
            Image actionRim = Img("Rim", action, ring, new Color(1f, 1f, 1f, 0.9f));
            Stretch(actionRim.rectTransform);
            Image actionIcon = Img("Icon", action, hand, new Color(0.15f, 0.12f, 0.05f, 0.9f));
            Put(actionIcon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(76f, 76f));
            TextMeshProUGUI actionLabel = Txt("Label", action, "DRIVE", 30f, Color.white, TextAlignmentOptions.Top);
            Put(actionLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(360f, 90f));
            var button = action.gameObject.AddComponent<Button>();
            button.targetGraphic = actionBack;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(input.PressAction));
            hud.actionGroup = actionGroup;
            hud.actionRect = action;
            hud.actionLabel = actionLabel;

            // ---- health + weapon (top left)
            RectTransform panel = UiRect("PlayerPanel", root);
            Put(panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -32f), new Vector2(520f, 150f));
            TextMeshProUGUI nameText = Txt("Name", panel, "YOU", 30f, Color.white, TextAlignmentOptions.TopLeft);
            Put(nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, 0f), new Vector2(300f, 40f));
            RectTransform hpBar = UiRect("HealthBar", panel);
            Put(hpBar, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(0f, -62f), new Vector2(430f, 42f));
            Image hpBack = Img("Back", hpBar, rounded, dark, false, true);
            Stretch(hpBack.rectTransform, -4f);
            Image hpGhost = Img("Ghost", hpBar, rounded, new Color(1f, 1f, 1f, 0.9f), false, true);
            Stretch(hpGhost.rectTransform);
            Image hpFill = Img("Fill", hpBar, rounded, new Color(0.35f, 0.9f, 0.4f, 1f), false, true);
            Stretch(hpFill.rectTransform);
            TextMeshProUGUI hpText = Txt("Value", hpBar, "1000 / 1000", 26f, Color.white, TextAlignmentOptions.Center);
            Stretch(hpText.rectTransform);
            hud.hpFill = hpFill.rectTransform;
            hud.hpGhost = hpGhost.rectTransform;
            hud.hpFillImage = hpFill;
            hud.hpText = hpText;
            hud.nameText = nameText;

            // the gun and its ammo used to sit here as a pill; they are the two gun cards at the bottom now
            hud.weaponTier = null;
            hud.weaponName = null;
            hud.ammoPips = new GameObject[0];
            hud.ammoFills = new RectTransform[0];
            BuildKillFeed(panel, hud);

            // ---- everyone's kills (top right); it took the place of the counter for your own
            hud.killsText = null;

            // ---- reset arena (under the leaderboard, next to DEBUG)
            Image resetBack = Img("ResetButton", root, rounded, new Color(0.07f, 0.08f, 0.11f, 0.6f), true, true);
            Put(resetBack.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-162f, -302f), new Vector2(114f, 42f));
            TextMeshProUGUI resetLabel = Txt("Label", resetBack.transform, "RESET", 21f, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.Center);
            Stretch(resetLabel.rectTransform);
            var resetButton = resetBack.gameObject.AddComponent<Button>();
            resetButton.targetGraphic = resetBack;
            if (gm != null) UnityEditor.Events.UnityEventTools.AddPersistentListener(resetButton.onClick, new UnityEngine.Events.UnityAction(gm.ResetArena));

            // ---- toast (top center)
            RectTransform toastRect = UiRect("Toast", root);
            Put(toastRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -190f), new Vector2(1000f, 110f));
            var toastGroup = toastRect.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            toastGroup.alpha = 0f;
            TextMeshProUGUI toast = Txt("Text", toastRect, "", 74f, Color.white, TextAlignmentOptions.Center);
            Stretch(toast.rectTransform);
            // long lines get smaller instead of running into the leaderboard
            toast.enableAutoSizing = true;
            toast.fontSizeMin = 34f;
            toast.fontSizeMax = 74f;
            hud.toast = toast;
            hud.toastGroup = toastGroup;
            BuildKillLine(root, hud);
            BuildGunCards(root, hud);

            // ---- desktop hint (bottom center)
            RectTransform hintRect = UiRect("DesktopHint", root);
            // above the gun cards
            Put(hintRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(1300f, 40f));
            var hintGroup = hintRect.gameObject.AddComponent<CanvasGroup>();
            hintGroup.blocksRaycasts = false;
            hintGroup.alpha = 0f;
            TextMeshProUGUI hint = Txt("Text", hintRect, "WASD move (SHIFT = walk)     SPACE fire button     LEFT MOUSE aim + fire     Q grenade     X other gun     E use     T tell your team     R reset", 22f, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.Center);
            Stretch(hint.rectTransform);
            hud.hintGroup = hintGroup;
            hud.hintText = hint;

            // ---- bomb button (above the fire stick; only in scenes that have the bomb)
            RectTransform bomb = UiRect("BombButton", root);
            // (left of the two gun buttons, which have the right edge since 26 Dec)
            Put(bomb, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-312f, 524f), new Vector2(150f, 150f));
            var bombGroup = bomb.gameObject.AddComponent<CanvasGroup>();
            bombGroup.alpha = 0f;
            bombGroup.blocksRaycasts = false;
            Image bombBack = Img("Back", bomb, circle, new Color(0.3f, 0.32f, 0.38f, 1f), true);
            Stretch(bombBack.rectTransform);
            Image bombRingBack = Img("RingBack", bomb, ring, new Color(0f, 0f, 0f, 0.4f));
            Stretch(bombRingBack.rectTransform, -10f);
            Image bombFill = Img("Charge", bomb, ring, new Color(1f, 0.85f, 0.3f, 1f));
            Stretch(bombFill.rectTransform, -10f);
            bombFill.type = Image.Type.Filled;
            bombFill.fillMethod = Image.FillMethod.Radial360;
            bombFill.fillOrigin = (int)Image.Origin360.Top;
            bombFill.fillClockwise = true;
            // the picture sits on a knob that goes along with the thumb while aiming
            RectTransform bombKnob = UiRect("Knob", bomb);
            Stretch(bombKnob);
            Image bombIcon = Img("Icon", bombKnob, UiSprite("Bomb"), new Color(1f, 1f, 1f, 0.95f));
            Stretch(bombIcon.rectTransform, 26f);
            bombIcon.preserveAspect = true;
            TextMeshProUGUI bombCount = Txt("Seconds", bomb, "", 58f, Color.white, TextAlignmentOptions.Center);
            Stretch(bombCount.rectTransform);
            TextMeshProUGUI bombLabel = Txt("Label", bomb, "GRENADE", 24f, Color.white, TextAlignmentOptions.Top);
            Put(bombLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(300f, 34f));
            var bombButton = bomb.gameObject.AddComponent<BombButton>();
            bombButton.knob = bombKnob;
            input.bombButton = bombButton;
            hud.superIcon = bombIcon;
            hud.superLabel = bombLabel;
            hud.superCount = bombCount;
            hud.bombIcon = UiSprite("Bomb");
            hud.grenadeIcon = UiSprite("IconGrenade");
            hud.superGroup = bombGroup;
            hud.superRect = bomb;
            hud.superFill = bombFill;
            hud.superBack = bombBack;

            // ---- downed (revive option): what is going on, how long is left, and the way out
            RectTransform downed = UiRect("DownedPanel", root);
            Put(downed, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(640f, 214f));
            var downedGroup = downed.gameObject.AddComponent<CanvasGroup>();
            downedGroup.alpha = 0f;
            downedGroup.blocksRaycasts = false;
            downedGroup.interactable = false;
            Image downedBack = Img("Back", downed, rounded, new Color(0.05f, 0.06f, 0.09f, 0.78f), false, true);
            Stretch(downedBack.rectTransform);
            TextMeshProUGUI downedTitle = Txt("Title", downed, "YOU ARE DOWN", 44f, new Color(1f, 0.5f, 0.38f), TextAlignmentOptions.Center);
            Put(downedTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(620f, 54f));
            TextMeshProUGUI downedStatus = Txt("Status", downed, "", 25f, new Color(1f, 1f, 1f, 0.92f), TextAlignmentOptions.Center);
            Put(downedStatus.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -64f), new Vector2(620f, 36f));
            Image downedBarBack = Img("BarBack", downed, rounded, new Color(0f, 0f, 0f, 0.55f), false, true);
            Put(downedBarBack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -106f), new Vector2(560f, 20f));
            Image downedBar = Img("Bar", downedBarBack.transform, null, new Color(1f, 0.42f, 0.3f, 1f));
            Stretch(downedBar.rectTransform, 3f);
            downedBar.sprite = UiSprite("Rounded");
            downedBar.type = Image.Type.Filled;
            downedBar.fillMethod = Image.FillMethod.Horizontal;
            downedBar.fillOrigin = (int)Image.OriginHorizontal.Left;
            Image giveUpBack = Img("GiveUpButton", downed, rounded, new Color(0.62f, 0.2f, 0.16f, 0.95f), true, true);
            Put(giveUpBack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(300f, 60f));
            TextMeshProUGUI giveUpLabel = Txt("Label", giveUpBack.transform, "GIVE UP  (G)", 27f, Color.white, TextAlignmentOptions.Center);
            Stretch(giveUpLabel.rectTransform);
            var giveUpButton = giveUpBack.gameObject.AddComponent<Button>();
            giveUpButton.targetGraphic = giveUpBack;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(giveUpButton.onClick, new UnityEngine.Events.UnityAction(input.PressGiveUp));
            hud.downedGroup = downedGroup;
            hud.downedTitle = downedTitle;
            hud.downedStatus = downedStatus;
            hud.downedBar = downedBar;

            // ---- game mode panel (top center): score or timer, and what to do
            RectTransform mode = UiRect("ModePanel", root);
            Put(mode, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(460f, 78f));
            Image modeBack = Img("Back", mode, rounded, dark, false, true);
            Stretch(modeBack.rectTransform);
            TextMeshProUGUI modeTitle = Txt("Title", mode, "", 50f, Color.white, TextAlignmentOptions.Center);
            Stretch(modeTitle.rectTransform);
            modeTitle.richText = true;
            TextMeshProUGUI modeStatus = Txt("Status", mode, "", 26f, new Color(1f, 1f, 1f, 0.92f), TextAlignmentOptions.Top);
            Put(modeStatus.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(1200f, 36f));
            hud.modePanel = mode.gameObject;
            hud.modeTitle = modeTitle;
            hud.modeStatus = modeStatus;
            mode.gameObject.SetActive(false);

            BuildCtfHud(root, hud);
            BuildMissionMarker(root, hud);
            BuildTeamOrders(root, hud);
            BuildLeaderboard(root, hud);
            BuildZoomSlider(root);
            BuildMatchEnd(root);
            BuildDebugPanel(root, canvasGo, gm);
        }

        // ------------------------------------------------------------------ HUD: capture the flag

        static void BuildMarker(Transform root, string name, Color color, out RectTransform marker, out RectTransform pointer, out TextMeshProUGUI text, out Image badge)
        {
            marker = UiRect(name, root);
            Put(marker, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(78f, 78f));
            var group = marker.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            pointer = UiRect("PointerPivot", marker);
            Put(pointer, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            Image arrow = Img("Arrow", pointer, UiSprite("Pointer"), color);
            Put(arrow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(54f, 0f), new Vector2(34f, 34f));
            Image rim = Img("Rim", marker, UiSprite("Circle"), new Color(0.07f, 0.08f, 0.11f, 0.9f));
            Stretch(rim.rectTransform, -5f);
            badge = Img("Badge", marker, UiSprite("Circle"), color);
            Stretch(badge.rectTransform);
            Image icon = Img("Icon", marker, UiSprite("Flag"), Color.white);
            Stretch(icon.rectTransform, 17f);
            text = Txt("Text", marker, "FLAG", 24f, Color.white, TextAlignmentOptions.Top);
            Put(text.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(360f, 34f));
            marker.gameObject.SetActive(false);
        }

        static void BuildCtfHud(Transform root, Hud hud)
        {
            Color dark = new Color(0.07f, 0.08f, 0.11f, 0.8f);
            Color blue = Hex("45B6FF"), red = Hex("FF4B3E");

            RectTransform panel = UiRect("CtfPanel", root);
            Put(panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(380f, 78f));
            Image back = Img("Back", panel, UiSprite("Rounded"), dark, false, true);
            Stretch(back.rectTransform);
            Image blueIcon = Img("BlueFlag", panel, UiSprite("Flag"), blue);
            Put(blueIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(52f, 52f));
            Image redIcon = Img("RedFlag", panel, UiSprite("Flag"), red);
            Put(redIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(52f, 52f));
            redIcon.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            TextMeshProUGUI blueScore = Txt("BlueScore", panel, "0", 56f, blue, TextAlignmentOptions.Center);
            Put(blueScore.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-62f, 0f), new Vector2(90f, 70f));
            TextMeshProUGUI colon = Txt("Colon", panel, ":", 48f, new Color(1f, 1f, 1f, 0.8f), TextAlignmentOptions.Center);
            Put(colon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(40f, 70f));
            TextMeshProUGUI redScore = Txt("RedScore", panel, "0", 56f, red, TextAlignmentOptions.Center);
            Put(redScore.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(62f, 0f), new Vector2(90f, 70f));
            TextMeshProUGUI status = Txt("Status", panel, "GRAB THE RED FLAG", 26f, new Color(1f, 1f, 1f, 0.92f), TextAlignmentOptions.Top);
            Put(status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(900f, 36f));
            hud.ctfPanel = panel.gameObject;
            hud.ctfBlueScore = blueScore;
            hud.ctfRedScore = redScore;
            hud.ctfStatus = status;
            hud.ctfBlueFlag = blueIcon;
            hud.ctfRedFlag = redIcon;

            RectTransform marker, pointer;
            TextMeshProUGUI text;
            Image badge;
            BuildMarker(root, "GoalMarker", red, out marker, out pointer, out text, out badge);
            hud.goalMarker = marker;
            hud.goalPointer = pointer;
            hud.goalText = text;
            hud.goalImage = badge;
            BuildMarker(root, "OwnFlagMarker", blue, out marker, out pointer, out text, out badge);
            hud.ownMarker = marker;
            hud.ownPointer = pointer;
            hud.ownText = text;
            panel.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ HUD: debug panel

        static Image DebugButton(Transform parent, string label, float x, float y, float w, float h, out Button button)
        {
            Image back = Img("Btn " + label, parent, UiSprite("Rounded"), new Color(0.2f, 0.22f, 0.28f, 0.95f), true, true);
            Put(back.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h));
            TextMeshProUGUI t = Txt("Label", back.transform, label, 23f, Color.white, TextAlignmentOptions.Center);
            Stretch(t.rectTransform);
            button = back.gameObject.AddComponent<Button>();
            button.targetGraphic = back;
            return back;
        }

        static void DebugRowLabel(Transform parent, string label, float y)
        {
            TextMeshProUGUI t = Txt("Row " + label, parent, label, 22f, new Color(1f, 1f, 1f, 0.75f), TextAlignmentOptions.Left);
            Put(t.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -y - 8f), new Vector2(260f, 40f));
        }

        static void BuildDebugPanel(Transform root, GameObject canvasGo, GameManager gm)
        {
            var dbg = canvasGo.AddComponent<DebugPanel>();
            Button button;

            // open / close button under RESET
            Image open = Img("DebugButton", root, UiSprite("Rounded"), new Color(0.07f, 0.08f, 0.11f, 0.6f), true, true);
            Put(open.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -302f), new Vector2(114f, 42f));
            TextMeshProUGUI openLabel = Txt("Label", open.transform, "DEBUG", 21f, new Color(1f, 0.85f, 0.3f, 0.95f), TextAlignmentOptions.Center);
            Stretch(openLabel.rectTransform);
            // which build this is (written by the Android build: "v1 b1")
            TextMeshProUGUI buildLabel = Txt("BuildLabel", root, "", 17f, new Color(1f, 1f, 1f, 0.55f), TextAlignmentOptions.Right);
            Put(buildLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-44f, -350f), new Vector2(300f, 22f));
            buildLabel.raycastTarget = false;
            dbg.buildText = buildLabel;
            var openButton = open.gameObject.AddComponent<Button>();
            openButton.targetGraphic = open;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(openButton.onClick, new UnityEngine.Events.UnityAction(dbg.Toggle));

            // back to the menu
            Image home = Img("MenuButton", root, UiSprite("Rounded"), new Color(0.07f, 0.08f, 0.11f, 0.6f), true, true);
            Put(home.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-284f, -302f), new Vector2(114f, 42f));
            TextMeshProUGUI homeLabel = Txt("Label", home.transform, "MENU", 21f, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.Center);
            Stretch(homeLabel.rectTransform);
            var homeButton = home.gameObject.AddComponent<Button>();
            homeButton.targetGraphic = home;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(homeButton.onClick, new UnityEngine.Events.UnityAction(dbg.OpenMenu));

            const float W = 1300f, H = 392f;
            Image panel = Img("DebugPanel", root, UiSprite("Rounded"), new Color(0.05f, 0.06f, 0.09f, 0.93f), true, true);
            Put(panel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(W, H));
            dbg.panel = panel.gameObject;

            // tabs
            string[] tabs = { "SCENES", "CONTROLS", "HOLES", "FOG", "REVIVE", "CAMERA", "WEAPONS", "CLASS", "CHEATS" };
            float tabStep = Mathf.Floor((W - 190f) / tabs.Length);
            dbg.tabButtons = new Image[tabs.Length];
            dbg.pages = new GameObject[tabs.Length];
            for (int i = 0; i < tabs.Length; i++)
            {
                dbg.tabButtons[i] = DebugButton(panel.transform, tabs[i], 20f + i * tabStep, 16f, tabStep - 8f, 54f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.ShowTab), i);
                // nine tabs: long names shrink to fit
                TextMeshProUGUI tabLabel = dbg.tabButtons[i].GetComponentInChildren<TextMeshProUGUI>();
                tabLabel.enableAutoSizing = true;
                tabLabel.fontSizeMin = 14f;
                tabLabel.fontSizeMax = 23f;
                tabLabel.margin = new Vector4(6f, 0f, 6f, 0f);
                RectTransform page = UiRect("Page " + tabs[i], panel.transform);
                page.anchorMin = Vector2.zero;
                page.anchorMax = Vector2.one;
                page.offsetMin = Vector2.zero;
                page.offsetMax = new Vector2(0f, -78f);
                dbg.pages[i] = page.gameObject;
            }
            DebugButton(panel.transform, "CLOSE", W - 160f, 16f, 140f, 54f, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.Toggle));

            // ---- SCENES: every prepared situation is its own scene (same order as the build list), then the Level Builder levels
            Transform modes = dbg.pages[System.Array.IndexOf(tabs, "SCENES")].transform;
            // row 1: the three capture-the-flag stages (build list 0, 1, 2); then one row for each other mode (3 to 6)
            string[] stageNames = { "1 THREE LANES", "2 FORTRESS", "3 HIDDEN FLAG" };
            string[] modeNames = { "FLOOD ROYALE", "BUNKER BUSTER", "BURIED LOOT", "EXPERIMENTAL" };
            string[] modeNotes =
            {
                "Everyone for themselves. Bombs dig holes, holes flood, then the water rises.",
                "90 seconds to break into the bunker and destroy the core. Then you defend.",
                "Team deathmatch. Good guns are buried under the X marks: use the bomb to dig.",
                "The test yard, no rules: every gun, tank, helicopter, walls, dummies, frozen-able bots.",
            };
            // (27 Dec: battle royale and gun race come after them in the build list; their buttons share a row with the short notes)
            string[] newNames = { "BATTLE ROYALE", "GUN RACE" };
            dbg.modeButtons = new Image[stageNames.Length + modeNames.Length + newNames.Length];
            for (int i = 0; i < newNames.Length; i++)
            {
                int index = stageNames.Length + modeNames.Length + i;
                dbg.modeButtons[index] = DebugButton(modes, newNames[i], W - 264f, 4f + (i + 1) * 51f, 240f, 45f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.LoadMode), index);
            }
            TextMeshProUGUI flagLabel = Txt("Row FLAG", modes, "CAPTURE THE FLAG", 22f, new Color(1f, 0.85f, 0.3f, 0.95f), TextAlignmentOptions.Left);
            Put(flagLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -8f), new Vector2(250f, 40f));
            for (int i = 0; i < stageNames.Length; i++)
            {
                dbg.modeButtons[i] = DebugButton(modes, stageNames[i], 290f + i * 330f, 4f, 320f, 45f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.LoadMode), i);
            }
            for (int i = 0; i < modeNames.Length; i++)
            {
                int index = stageNames.Length + i;
                float y = 4f + (i + 1) * 51f;
                dbg.modeButtons[index] = DebugButton(modes, modeNames[i], 24f, y, 320f, 45f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.LoadMode), index);
                TextMeshProUGUI note = Txt("Note " + i, modes, modeNotes[i], 21f, new Color(1f, 1f, 1f, 0.85f), TextAlignmentOptions.Left);
                Put(note.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(360f, -y - 4f), new Vector2(W - 640f, 40f));
                note.enableAutoSizing = true;
                note.fontSizeMin = 13f;
                note.fontSizeMax = 21f;
            }
            // levels made with the Level Builder: every scene in the build list after the five above gets a button.
            // The buttons are named when the game runs, so a level added later shows up without rebuilding this panel
            float levelY = 4f + (modeNames.Length + 1) * 51f + 4f;
            TextMeshProUGUI levelsLabel = Txt("Row LEVELS", modes, "LEVELS", 22f, new Color(1f, 0.85f, 0.3f, 0.95f), TextAlignmentOptions.Left);
            Put(levelsLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -levelY - 4f), new Vector2(110f, 40f));
            TextMeshProUGUI levelName = Txt("LevelName", modes, "", 21f, new Color(1f, 1f, 1f, 0.7f), TextAlignmentOptions.Left);
            Put(levelName.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(140f, -levelY - 3f), new Vector2(900f, 40f));
            dbg.levelName = levelName;
            const int LevelSlots = 5;
            dbg.levelSlots = new Image[LevelSlots];
            dbg.levelSlotLabels = new TMP_Text[LevelSlots];
            for (int i = 0; i < LevelSlots; i++)
            {
                dbg.levelSlots[i] = DebugButton(modes, "LEVEL " + (i + 1), 140f + i * 212f, levelY, 204f, 45f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.PlayLevelSlot), i);
                TextMeshProUGUI slotLabel = dbg.levelSlots[i].GetComponentInChildren<TextMeshProUGUI>();
                slotLabel.enableAutoSizing = true;
                slotLabel.fontSizeMin = 13f;
                slotLabel.fontSizeMax = 23f;
                slotLabel.margin = new Vector4(8f, 0f, 8f, 0f);
                dbg.levelSlotLabels[i] = slotLabel;
            }
            dbg.levelPrev = DebugButton(modes, "<", 1202f, levelY, 40f, 45f, out button).gameObject;
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.StepLevel), -1);
            dbg.levelNext = DebugButton(modes, ">", 1248f, levelY, 40f, 45f, out button).gameObject;
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.StepLevel), 1);

            // ---- CONTROLS: how the fire stick works
            Transform controls = dbg.pages[System.Array.IndexOf(tabs, "CONTROLS")].transform;
            dbg.controlButtons = new Image[ControlRules.Count];
            for (int i = 0; i < ControlRules.Count; i++)
            {
                dbg.controlButtons[i] = DebugButton(controls, ControlRules.Title((ControlScheme)i), 24f + i * 312f, 12f, 300f, 64f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.SetControls), i);
            }
            TextMeshProUGUI controlNote = Txt("ControlNote", controls, "", 23f, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.TopLeft);
            Put(controlNote.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -90f), new Vector2(W - 56f, 100f));
            controlNote.textWrappingMode = TextWrappingModes.Normal;
            controlNote.lineSpacing = 8f;
            dbg.controlNote = controlNote;
            // the feel of the sticks: remembered on the device
            for (int i = 0; i < StickSettings.All.Length; i++) StickSlider(controls, i, 28f + (i % 2) * 560f, 188f + (i / 2) * 58f, 530f);
            DebugButton(controls, "NORMAL", 1150f, 188f, 126f, 104f, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.ResetSticks));

            // ---- HOLES
            Transform holes = dbg.pages[System.Array.IndexOf(tabs, "HOLES")].transform;
            const float X0 = 290f, BW = 196f, BH = 50f, GAP = 10f, ROW = 60f;
            DebugRowLabel(holes, "A HOLE IS...", 8f);
            string[] holeModes = { "SLOPES", "WATER", "LAVA", "REGROW" };
            dbg.holeModeButtons = new Image[holeModes.Length];
            for (int i = 0; i < holeModes.Length; i++)
            {
                dbg.holeModeButtons[i] = DebugButton(holes, holeModes[i], X0 + i * (BW + GAP), 8f, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.SetHoleMode), i);
            }
            DebugRowLabel(holes, "BLASTS DIG DOWN TO", 8f + ROW);
            dbg.digDepthValues = new[] { 0.7f, 1.1f, 1.5f };
            string[] digNames = { "0.7 m", "1.1 m", "1.5 m" };
            dbg.digDepthButtons = new Image[digNames.Length];
            for (int i = 0; i < digNames.Length; i++)
            {
                dbg.digDepthButtons[i] = DebugButton(holes, digNames[i], X0 + i * (BW + GAP), 8f + ROW, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<float>(dbg.SetDigDepth), dbg.digDepthValues[i]);
            }
            DebugRowLabel(holes, "WATER / LAVA FROM", 8f + ROW * 2f);
            dbg.liquidDepthValues = new[] { 0.35f, 0.6f, 0.9f };
            string[] liquidNames = { "0.35 m deep", "0.6 m deep", "0.9 m deep" };
            dbg.liquidDepthButtons = new Image[liquidNames.Length];
            for (int i = 0; i < liquidNames.Length; i++)
            {
                dbg.liquidDepthButtons[i] = DebugButton(holes, liquidNames[i], X0 + i * (BW + GAP), 8f + ROW * 2f, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<float>(dbg.SetLiquidDepth), dbg.liquidDepthValues[i]);
            }
            DebugRowLabel(holes, "BULLETS DIG", 8f + ROW * 3f);
            dbg.bulletDigButtons = new Image[2];
            dbg.bulletDigButtons[0] = DebugButton(holes, "ON", X0, 8f + ROW * 3f, BW, BH, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetBulletsDig), true);
            dbg.bulletDigButtons[1] = DebugButton(holes, "OFF", X0 + BW + GAP, 8f + ROW * 3f, BW, BH, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetBulletsDig), false);
            TextMeshProUGUI desc = Txt("Description", holes, "", 21f, new Color(1f, 0.9f, 0.6f, 0.95f), TextAlignmentOptions.TopLeft);
            Put(desc.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -(8f + ROW * 4f + 2f)), new Vector2(W - 48f, 60f));
            desc.textWrappingMode = TextWrappingModes.Normal;
            dbg.description = desc;

            // ---- CAMERA
            // ---- FOG: smog over the map (thick, see-through, or only darkness), clear around you and where something blew up
            Transform fog = dbg.pages[System.Array.IndexOf(tabs, "FOG")].transform;
            DebugRowLabel(fog, "FOG OF WAR", 8f);
            // OFF, then the looks in the order of FogLook
            string[] lookNames = { "SMOG", "THIN", "DARK" };
            dbg.fogButtons = new Image[lookNames.Length + 1];
            dbg.fogButtons[0] = DebugButton(fog, "OFF", X0, 8f, BW, BH, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetFog), false);
            for (int i = 0; i < lookNames.Length; i++)
            {
                dbg.fogButtons[i + 1] = DebugButton(fog, lookNames[i], X0 + (i + 1) * (BW + GAP), 8f, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.SetFogLook), i);
            }
            DebugRowLabel(fog, "YOU SEE THIS FAR", 8f + ROW);
            dbg.fogViewValues = new[] { 6f, 8f, 9f, 10f, 12f };
            string[] viewNames = { "6 m", "8 m", "9 m", "10 m", "12 m" };
            dbg.fogViewButtons = new Image[viewNames.Length];
            // five choices in the room of four
            float viewW = (4f * BW + 3f * GAP - 4f * GAP) / 5f;
            for (int i = 0; i < viewNames.Length; i++)
            {
                dbg.fogViewButtons[i] = DebugButton(fog, viewNames[i], X0 + i * (viewW + GAP), 8f + ROW, viewW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<float>(dbg.SetFogView), dbg.fogViewValues[i]);
            }
            DebugRowLabel(fog, "A BLAST CLEARS FOR", 8f + ROW * 2f);
            dbg.fogBlastValues = new[] { 3f, 6f, 12f };
            string[] blastNames = { "3 s", "6 s", "12 s" };
            dbg.fogBlastButtons = new Image[blastNames.Length];
            for (int i = 0; i < blastNames.Length; i++)
            {
                dbg.fogBlastButtons[i] = DebugButton(fog, blastNames[i], X0 + i * (BW + GAP), 8f + ROW * 2f, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<float>(dbg.SetFogBlast), dbg.fogBlastValues[i]);
            }
            DebugRowLabel(fog, "BULLETS CUT A PATH", 8f + ROW * 3f);
            dbg.fogBulletButtons = new Image[2];
            dbg.fogBulletButtons[0] = DebugButton(fog, "ON", X0, 8f + ROW * 3f, BW, BH, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetFogBullets), true);
            dbg.fogBulletButtons[1] = DebugButton(fog, "OFF", X0 + BW + GAP, 8f + ROW * 3f, BW, BH, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetFogBullets), false);
            TextMeshProUGUI fogNote = Txt("Note", fog, "You see enemies only in your team's circles. SMOG covers the rest of the map, THIN and DARK show the map but no enemies. Blasts and bullets open the fog for a moment. Bots see no farther than you do.", 21f, new Color(1f, 0.9f, 0.6f, 0.95f), TextAlignmentOptions.TopLeft);
            Put(fogNote.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -(8f + ROW * 4f + 2f)), new Vector2(W - 48f, 62f));
            fogNote.textWrappingMode = TextWrappingModes.Normal;

            // ---- REVIVE: at zero health you go down instead of dying, and a teammate can get you back up
            Transform revive = dbg.pages[System.Array.IndexOf(tabs, "REVIVE")].transform;
            DebugRowLabel(revive, "DOWNED + REVIVE", 8f);
            dbg.reviveButtons = new Image[2];
            dbg.reviveButtons[0] = DebugButton(revive, "OFF", X0, 8f, BW, BH, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetRevive), false);
            dbg.reviveButtons[1] = DebugButton(revive, "ON", X0 + BW + GAP, 8f, BW, BH, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetRevive), true);
            DebugRowLabel(revive, "A REVIVE TAKES", 8f + ROW);
            dbg.reviveTimeValues = new[] { 1.5f, 3f, 5f };
            string[] reviveNames = { "1.5 s", "3 s", "5 s" };
            dbg.reviveTimeButtons = new Image[reviveNames.Length];
            for (int i = 0; i < reviveNames.Length; i++)
            {
                dbg.reviveTimeButtons[i] = DebugButton(revive, reviveNames[i], X0 + i * (BW + GAP), 8f + ROW, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<float>(dbg.SetReviveTime), dbg.reviveTimeValues[i]);
            }
            DebugRowLabel(revive, "BLEED OUT AFTER", 8f + ROW * 2f);
            dbg.bleedValues = new[] { 8f, 15f, 30f };
            string[] bleedNames = { "8 s", "15 s", "30 s" };
            dbg.bleedButtons = new Image[bleedNames.Length];
            for (int i = 0; i < bleedNames.Length; i++)
            {
                dbg.bleedButtons[i] = DebugButton(revive, bleedNames[i], X0 + i * (BW + GAP), 8f + ROW * 2f, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<float>(dbg.SetBleedOut), dbg.bleedValues[i]);
            }
            DebugRowLabel(revive, "TRY IT NOW", 8f + ROW * 3f);
            DebugButton(revive, "KNOCK ME DOWN", X0, 8f + ROW * 3f, BW * 1.5f, BH, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.KnockPlayerDown));
            DebugButton(revive, "KNOCK AN ALLY DOWN", X0 + BW * 1.5f + GAP, 8f + ROW * 3f, BW * 1.5f, BH, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.KnockAllyDown));
            TextMeshProUGUI reviveNote = Txt("Note", revive, "With this on, a fighter with a teammate still standing goes down instead of dying. He can only crawl (move stick). A teammate inside his circle gets him up (a medic twice as fast); otherwise he bleeds out. GIVE UP (G) ends it at once. Needs teammates: capture the flag, bunker buster, buried loot, sandbox.", 21f, new Color(1f, 0.9f, 0.6f, 0.95f), TextAlignmentOptions.TopLeft);
            Put(reviveNote.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -(8f + ROW * 4f + 2f)), new Vector2(W - 48f, 62f));
            reviveNote.textWrappingMode = TextWrappingModes.Normal;

            Transform cameraPage = dbg.pages[System.Array.IndexOf(tabs, "CAMERA")].transform;
            GameCamera gameCam = Object.FindFirstObjectByType<GameCamera>();
            int presetCount = gameCam != null ? gameCam.presets.Length : 0;
            dbg.cameraButtons = new Image[presetCount];
            DebugRowLabel(cameraPage, "CAMERA VARIANT", 8f);
            for (int i = 0; i < presetCount; i++)
            {
                dbg.cameraButtons[i] = DebugButton(cameraPage, gameCam.presets[i].name, 24f + (i % 3) * 372f, 60f + (i / 3) * 76f, 360f, 64f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.SetCamera), i);
            }
            TextMeshProUGUI camNote = Txt("Note", cameraPage, "The sticks always work relative to the view: up on the stick = away from the camera.", 21f, new Color(1f, 0.9f, 0.6f, 0.95f), TextAlignmentOptions.TopLeft);
            Put(camNote.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -222f), new Vector2(W - 48f, 40f));

            // ---- WEAPONS
            Transform weapons = dbg.pages[System.Array.IndexOf(tabs, "WEAPONS")].transform;
            string[] weaponFiles = { "Pistol", "Rifle", "Shotgun", "SMG", "MachineGun", "Sniper", "GrenadeLauncher", "RocketLauncher", "Minigun", "ClusterLauncher", "Grenade" };
            dbg.weapons = new WeaponDefinition[weaponFiles.Length];
            DebugRowLabel(weapons, "PUT IN MY HANDS", 2f);
            for (int i = 0; i < weaponFiles.Length; i++)
            {
                WeaponDefinition def = Weapon(weaponFiles[i]);
                dbg.weapons[i] = def;
                DebugButton(weapons, def != null ? def.displayName.ToUpperInvariant() : weaponFiles[i], 24f + (i % 6) * 209f, 46f + (i / 6) * 60f, 201f, 52f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.GiveWeapon), i);
            }
            DebugButton(weapons, "CHARGE BOMB", 24f, 46f + 2f * 60f, 201f, 52f, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.ChargeBomb));
            // rule: what everyone starts with
            const float RuleY = 46f + 3f * 60f + 8f;
            TextMeshProUGUI startLabel = Txt("Row START WITH", weapons, "EVERYONE STARTS WITH", 21f, new Color(1f, 0.85f, 0.3f, 0.95f), TextAlignmentOptions.Left);
            Put(startLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -RuleY - 6f), new Vector2(270f, 40f));
            dbg.startGunButtons = new Image[2];
            dbg.startGunButtons[0] = DebugButton(weapons, "PISTOL", 300f, RuleY, 150f, 52f, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetPistolStart), true);
            dbg.startGunButtons[1] = DebugButton(weapons, "CLASS GUN", 458f, RuleY, 170f, 52f, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetPistolStart), false);
            // rule: can a found gun run dry?
            TextMeshProUGUI ammoLabel = Txt("Row AMMO", weapons, "AMMO", 21f, new Color(1f, 0.85f, 0.3f, 0.95f), TextAlignmentOptions.Left);
            Put(ammoLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(690f, -RuleY - 6f), new Vector2(90f, 40f));
            dbg.ammoButtons = new Image[2];
            dbg.ammoButtons[0] = DebugButton(weapons, "ENDLESS", 784f, RuleY, 160f, 52f, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetLimitedAmmo), false);
            dbg.ammoButtons[1] = DebugButton(weapons, "LIMITED", 952f, RuleY, 160f, 52f, out button);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<bool>(dbg.SetLimitedAmmo), true);
            // ---- CLASS: who you are, and the either / or choices of that class's upgrade tree
            Transform classPage = dbg.pages[System.Array.IndexOf(tabs, "CLASS")].transform;
            SoldierClass[] classes = gm != null ? gm.classes : new SoldierClass[0]; // the menu has no soldiers
            dbg.classButtons = new Image[classes.Length];
            for (int i = 0; i < classes.Length; i++)
            {
                dbg.classButtons[i] = DebugButton(classPage, classes[i].displayName.ToUpperInvariant(), 24f + i * 222f, 6f, 212f, 50f, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.SetClass), i);
            }
            TextMeshProUGUI trait = Txt("Trait", classPage, "", 21f, new Color(1f, 0.9f, 0.6f, 0.95f), TextAlignmentOptions.TopLeft);
            Put(trait.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -62f), new Vector2(W - 48f, 52f));
            trait.textWrappingMode = TextWrappingModes.Normal;
            dbg.classTrait = trait;
            const int Steps = 3;
            dbg.upgradeButtons = new Image[Steps * 2];
            dbg.upgradeLabels = new TMP_Text[Steps * 2];
            for (int t = 0; t < Steps; t++)
            {
                float y = 118f + t * 62f;
                TextMeshProUGUI stepLabel = Txt("Step " + (t + 1), classPage, "UPGRADE " + (t + 1), 21f, new Color(1f, 1f, 1f, 0.75f), TextAlignmentOptions.Left);
                Put(stepLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -y - 8f), new Vector2(150f, 40f));
                for (int o = 0; o < 2; o++)
                {
                    int code = t * 2 + o;
                    dbg.upgradeButtons[code] = DebugButton(classPage, "-", 172f + o * 488f, y, 478f, 54f, out button);
                    UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.PickUpgrade), code);
                    TextMeshProUGUI label = dbg.upgradeButtons[code].GetComponentInChildren<TextMeshProUGUI>();
                    label.richText = true;
                    label.fontSize = 21f;
                    dbg.upgradeLabels[code] = label;
                }
            }

            // ---- CHEATS
            Transform cheats = dbg.pages[System.Array.IndexOf(tabs, "CHEATS")].transform;
            dbg.godButton = DebugButton(cheats, "GOD MODE", 24f, 20f, 262f, 64f, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.ToggleGod));
            dbg.freezeButton = DebugButton(cheats, "FREEZE BOTS", 24f + 274f, 20f, 262f, 64f, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.ToggleFreezeBots));
            dbg.slowButton = DebugButton(cheats, "SLOW MOTION", 24f + 274f * 2f, 20f, 262f, 64f, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.ToggleSlowMotion));
            DebugButton(cheats, "RESET ARENA", 24f + 274f * 3f, 20f, 262f, 64f, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(dbg.ResetArena));

            // how good the bots are
            DebugRowLabel(cheats, "BOTS ARE", 104f);
            string[] botNames = { "EASY", "NORMAL", "HARD" };
            dbg.botButtons = new Image[botNames.Length];
            for (int i = 0; i < botNames.Length; i++)
            {
                dbg.botButtons[i] = DebugButton(cheats, botNames[i], X0 + i * (BW + GAP), 104f, BW, BH, out button);
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(dbg.SetBotLevel), i);
            }
            TextMeshProUGUI botNote = Txt("BotNote", cheats, "Easy: slow to react, poor aim, weak bullets. Normal: keeps shooting, swings after you, backs off to heal. Hard: quick, accurate, aims ahead of you, hits as hard as you do.", 21f, new Color(1f, 0.9f, 0.6f, 0.95f), TextAlignmentOptions.TopLeft);
            Put(botNote.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -168f), new Vector2(W - 48f, 60f));
            botNote.textWrappingMode = TextWrappingModes.Normal;

            panel.gameObject.SetActive(false);
        }
    }
}
