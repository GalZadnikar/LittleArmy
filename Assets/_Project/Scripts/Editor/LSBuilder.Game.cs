using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Second-round content: water / lava, the carvable (no physics) wall, tall grass, flags, gun effects,
    /// and the capture-the-flag Game scene.
    /// </summary>
    public static partial class LSBuilder
    {
        // ------------------------------------------------------------------ textures

        static void BuildExtraTextures()
        {
            // four-point star for the muzzle flash
            MakeTexture(TexDir + "/Star.png", 128, (u, v) =>
            {
                // a solid, fat star (pinched square) with a round middle: it has to read on light ground at a glance
                float r = Mathf.Sqrt(u * u + v * v);
                float pinch = Mathf.Pow(Mathf.Abs(u), 0.62f) + Mathf.Pow(Mathf.Abs(v), 0.62f);
                float star = Mathf.Clamp01((1f - pinch) * 6f);
                float core = Mathf.Clamp01((0.4f - r) * 7f);
                return new Color(1f, 1f, 1f, Mathf.Max(star, core));
            }, false, Vector4.zero);
            // long soft streak for the flash that shoots out of the barrel
            MakeTexture(TexDir + "/Streak.png", 128, (u, v) =>
            {
                float along = Mathf.Clamp01(1f - Mathf.Abs(u));
                float across = Mathf.Clamp01(1f - Mathf.Abs(v) / Mathf.Lerp(0.12f, 0.55f, along));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(along * across * across * 1.4f));
            }, false, Vector4.zero);

            // HUD: flag icon and a pointer triangle (points right)
            MakeTexture(UiDir + "/Flag.png", 128, (u, v) =>
            {
                float pole = Mathf.Min(AA(0.09f - Mathf.Abs(u + 0.55f), 128), Mathf.Min(AA(v + 0.9f, 128), AA(0.9f - v, 128)));
                float wave = Mathf.Sin((u + 0.5f) * 5f) * 0.07f;
                float cloth = Mathf.Min(Mathf.Min(AA(u + 0.5f, 128), AA(0.78f - u, 128)), Mathf.Min(AA(0.85f - (v - wave), 128), AA((v - wave) - 0.05f, 128)));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(pole, cloth)));
            }, true, Vector4.zero);
            MakeTexture(UiDir + "/Pointer.png", 64, (u, v) =>
            {
                float a = Mathf.Min(AA(u + 0.2f, 64), AA((0.9f - u) * 0.62f - Mathf.Abs(v), 64));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            }, true, Vector4.zero);
        }

        // ------------------------------------------------------------------ materials

        static Material CarvableMat(string name, Color top, Color brick, Color brick2, Color mortar, Color cut, Color cut2)
        {
            var m = new Material(Shader.Find("LittleSoilders/Carvable"));
            m.name = name;
            m.SetColor("_TopColor", top);
            m.SetColor("_SideColor", brick);
            m.SetColor("_SideColor2", brick2);
            m.SetColor("_MortarColor", mortar);
            m.SetColor("_CutColor", cut);
            m.SetColor("_CutColor2", cut2);
            return CreateOrReplace(m, MatDir + "/" + name + ".mat");
        }

        static void BuildExtraMaterials()
        {
            var liquid = new Material(Shader.Find("LittleSoilders/Liquid"));
            liquid.name = "M_Liquid";
            CreateOrReplace(liquid, MatDir + "/M_Liquid.mat");

            var grass = new Material(Shader.Find("LittleSoilders/Grass"));
            grass.name = "M_Grass";
            CreateOrReplace(grass, MatDir + "/M_Grass.mat");

            CarvableMat("M_Carvable_Light", Hex("DDE0E4"), Hex("C3C7CE"), Hex("B2B7BF"), Hex("8A8F98"), Hex("77767C"), Hex("5F5E65"));
            CarvableMat("M_Carvable_Blue", Hex("6FA8EA"), Hex("4C8DDB"), Hex("3F7CC6"), Hex("2E5E9C"), Hex("3A4F6E"), Hex("2D3F5A"));
            CarvableMat("M_Carvable_Red", Hex("F08A7A"), Hex("E0604E"), Hex("CC5242"), Hex("9C3A30"), Hex("6E3B38"), Hex("5A2E2C"));
            CarvableMat("M_Carvable_Orange", Hex("F6A860"), Hex("F08A3C"), Hex("E07428"), Hex("A8551C"), Hex("7A4A2A"), Hex("633A20"));
            // the vault: dark steel plates
            CarvableMat("M_Carvable_Steel", Hex("8E97A6"), Hex("5E6878"), Hex("525B6A"), Hex("343A46"), Hex("2E323B"), Hex("23262E"));

            Lit("M_Flag_Blue", Hex("2F8FFF"), 0.2f, true);
            Lit("M_Flag_Red", Hex("FF3B30"), 0.2f, true);
            Lit("M_Pole", Hex("E8E8EC"), 0.4f, false);
            Lit("M_Casing", Hex("E3B341"), 0.6f, false);
            Lit("M_ShellCasing", Hex("D8402F"), 0.3f, false);

            // alpha blended on purpose: additive flashes vanish on the light prototype ground
            // (about 4 is a full-bright channel after the Neutral tonemapper)
            OverlayMat("M_MuzzleStar", new Color(4f, 0.42f, 0.02f, 1f), Tex("Star"), false, false);
            OverlayMat("M_MuzzleCore", new Color(4f, 2.3f, 0.4f, 1f), Tex("Star"), false, false);
            OverlayMat("M_MuzzleStreak", new Color(4f, 1.1f, 0.06f, 1f), Tex("Streak"), false, false);
            // light plate under the lock ring, so the ring reads on any ground
            OverlayMat("M_LockDisc", new Color(1f, 1f, 1f, 0.34f), Tex("DiscSoft"), false, false).renderQueue = 2990;
            OverlayMat("M_Zone_Blue", Hex("45B6FF", 0.9f), Tex("RingSoft"), false, false);
            OverlayMat("M_Zone_Red", Hex("FF4B3E", 0.9f), Tex("RingSoft"), false, false);
            OverlayMat("M_Zone_Gold", Hex("FFD24A", 0.95f), Tex("RingSoft"), false, false);
        }

        // ------------------------------------------------------------------ generated effects

        static void BuildCasing(string name, Material mat, Vector3 size, float speed)
        {
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.8f, speed * 1.25f);
            main.startSize3D = true;
            main.startSizeX = size.x;
            main.startSizeY = size.y;
            main.startSizeZ = size.z;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 2.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 6;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 16f;
            sh.radius = 0.01f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-14f, 14f);
            rot.y = new ParticleSystem.MinMaxCurve(-14f, 14f);
            rot.z = new ParticleSystem.MinMaxCurve(-14f, 14f);
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.collidesWith = GameLayers.GroundMask | GameLayers.StructureMask;
            col.bounce = 0.38f;
            col.dampen = 0.35f;
            col.lifetimeLoss = 0.05f;
            col.radiusScale = 0.6f;
            col.quality = ParticleSystemCollisionQuality.Medium;
            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Builtin("Cube");
            r.sharedMaterial = mat;
            r.enableGPUInstancing = false;
            r.alignment = ParticleSystemRenderSpace.World;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            PrefabUtility.SaveAsPrefabAsset(go, VfxDir + "/" + name + ".prefab");
            Object.DestroyImmediate(go);
        }

        static ParticleSystem FlashSystem(GameObject go, Material mat, float lifetime, float sizeMin, float sizeMax, bool stretch)
        {
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.8f, lifetime * 1.2f);
            main.startSpeed = stretch ? 0.6f : 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = stretch ? new ParticleSystem.MinMaxCurve(0f) : new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 4;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 0f;
            sh.radius = 0.001f;
            var colorOver = ps.colorOverLifetime;
            colorOver.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.7f, 0.35f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.35f), new GradientAlphaKey(0f, 1f) });
            colorOver.color = g;
            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.7f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (stretch)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0f;
                r.lengthScale = 2.8f;
                r.pivot = new Vector3(0f, 0.9f, 0f);
            }
            return ps;
        }

        static void BuildExtraVfx()
        {
            BuildCasing("VFX_Casing", Mat("M_Casing"), new Vector3(0.07f, 0.07f, 0.17f), 3.2f);
            BuildCasing("VFX_ShellCasing", Mat("M_ShellCasing"), new Vector3(0.1f, 0.1f, 0.22f), 2.8f);

            // muzzle flash: a star that pops at the barrel plus a streak that shoots forward
            var root = new GameObject("VFX_MuzzleFlash");
            FlashSystem(root, Mat("M_MuzzleStar"), 0.085f, 1.35f, 1.75f, false);
            var core = new GameObject("Core");
            core.transform.SetParent(root.transform, false);
            FlashSystem(core, Mat("M_MuzzleCore"), 0.07f, 0.75f, 0.95f, false).GetComponent<ParticleSystemRenderer>().sortingFudge = -1f;
            var streak = new GameObject("Streak");
            streak.transform.SetParent(root.transform, false);
            FlashSystem(streak, Mat("M_MuzzleStreak"), 0.075f, 0.7f, 0.9f, true);
            PrefabUtility.SaveAsPrefabAsset(root, VfxDir + "/VFX_MuzzleFlash.prefab");
            Object.DestroyImmediate(root);
        }

        // ------------------------------------------------------------------ prefabs

        static void BuildCarvableWall(string name, Material mat, Vector2 size, float height)
        {
            var go = new GameObject(name);
            go.layer = GameLayers.Structure;
            var block = go.AddComponent<CarvableBlock>();
            block.size = size;
            block.height = height;
            block.material = mat;
            SavePrefab(go, name);
        }

        static void BuildCtfAssets()
        {
            BuildCarvableWall("CarvableWall", Mat("M_Carvable_Light"), new Vector2(6f, 1.2f), 1.86f);
            BuildCarvableWall("CarvableWall_Blue", Mat("M_Carvable_Blue"), new Vector2(7f, 1.2f), 1.86f);
            BuildCarvableWall("CarvableWall_Red", Mat("M_Carvable_Red"), new Vector2(7f, 1.2f), 1.86f);
            BuildCarvableWall("CarvableWall_Orange", Mat("M_Carvable_Orange"), new Vector2(5f, 1.2f), 1.86f);
            BuildCarvableWall("CarvableWall_Steel", Mat("M_Carvable_Steel"), new Vector2(6f, 1.5f), 2.3f);

            var grass = new GameObject("GrassPatch");
            grass.AddComponent<GrassPatch>().material = Mat("M_Grass");
            SavePrefab(grass, "GrassPatch");

            // (BuildFlag and the capture-the-flag map itself are in LSBuilder.Polish.cs)
            BuildFlag("Flag_Blue", Teams.Player, Mat("M_Flag_Blue"), Mat("M_Zone_Blue"), Mat("M_Beam_Blue"), Hex("45B6FF"));
            BuildFlag("Flag_Red", Teams.Enemy, Mat("M_Flag_Red"), Mat("M_Zone_Red"), Mat("M_Beam_Red"), Hex("FF4B3E"));

            BuildSoldier("Soldier_Ally", LookPrefabs("TTS_Camo_Jungle", "TTS_Camo_Jungle_"), false, Teams.Player, "ALLY", 700f, Mat("M_Ring_Player"));
        }

        // ------------------------------------------------------------------ world helpers shared by both scenes

        static CarvableBlock PlaceWall(string prefabName, Transform parent, DestructibleTerrain terrain, float x, float z, float yaw, float length, string rename = null)
        {
            GameObject go = Place(prefabName, parent, terrain, x, z, yaw, rename);
            if (go == null) return null;
            CarvableBlock b = go.GetComponent<CarvableBlock>();
            if (length > 0f) b.size = new Vector2(length, b.size.y);
            Keep(b);
            b.Rebuild();
            return b;
        }

        static GrassPatch PlaceGrass(Transform parent, DestructibleTerrain terrain, float x, float z, float sizeX, float sizeZ, string rename = null)
        {
            GameObject go = Place("GrassPatch", parent, terrain, x, z, 0f, rename);
            if (go == null) return null;
            go.transform.position = new Vector3(x, 0f, z);
            Keep(go.transform);
            GrassPatch g = go.GetComponent<GrassPatch>();
            g.size = new Vector2(sizeX, sizeZ);
            Keep(g);
            g.Rebuild();
            return g;
        }

        /// <summary>Floating world label (used in the sandbox to name what you are looking at).</summary>
        static void WorldLabel(Transform parent, string text, Vector3 position, float size, Color color)
        {
            var go = new GameObject("Label_" + text);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(56f, 0f, 0f);
            var t = go.AddComponent<TextMeshPro>();
            TMP_FontAsset font = GameFont();
            if (font != null) t.font = font;
            Material outline = GameFontOutline();
            if (outline != null) t.fontSharedMaterial = outline;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(12f, 2f);
            go.AddComponent<Billboard>();
        }

        static Scene OpenScene(string path)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != path)
            {
                if (scene.isDirty && !string.IsNullOrEmpty(scene.path)) EditorSceneManager.SaveScene(scene);
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            }
            return scene;
        }

        // (the capture-the-flag scenes are built in LSBuilder.Ctf.cs)

        static Soldier PlaceBot(string prefab, Transform parent, DestructibleTerrain terrain, Transform spawn, string displayName, BotRole role, int team)
        {
            GameObject go = Place(prefab, parent, terrain, spawn.position.x, spawn.position.z, spawn.eulerAngles.y, displayName);
            if (go == null) return null;
            Soldier s = go.GetComponent<Soldier>();
            s.displayName = displayName;
            s.team = team;
            s.homeSpawn = spawn;
            Keep(s);
            Health h = go.GetComponent<Health>();
            h.team = team;
            Keep(h);
            BotController bot = go.GetComponent<BotController>();
            bot.role = role;
            Keep(bot);
            return s;
        }

        /// <summary>What the player's aiming draws on the ground: the aim strip, the ring under the locked enemy and the circle of the gun's reach.</summary>
        static void WirePlayerAim(Transform gameplay, GameObject player)
        {
            AimIndicator aim = GroundMesh<AimIndicator>(gameplay, "AimIndicator");
            RangeRing range = GroundMesh<RangeRing>(gameplay, "RangeRing");
            GameObject lockRing = Shape("LockRing", "Quad", gameplay, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 2.4f, Mat("M_LockRing"), false);
            Shape("Disc", "Quad", lockRing.transform, new Vector3(0f, 0f, 0.01f), Vector3.zero, Vector3.one * 0.95f, Mat("M_LockDisc"), false);
            lockRing.SetActive(false);
            if (player == null) return;
            PlayerController pc = player.GetComponent<PlayerController>();
            pc.aimIndicator = aim;
            pc.lockRing = lockRing.transform;
            pc.rangeRing = range;
            Keep(pc);
        }

        /// <summary>An object whose script draws its own mesh on the ground.</summary>
        static T GroundMesh<T>(Transform parent, string name) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Mat("M_AimIndicator");
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.AddComponent<T>();
        }

        static void FocusCamera(GameCamera gameCamera, GameObject player)
        {
            if (player == null) return;
            gameCamera.target = player.transform;
            Quaternion rot = Quaternion.Euler(gameCamera.pitch, gameCamera.yaw, 0f);
            gameCamera.transform.SetPositionAndRotation(player.transform.position - rot * Vector3.forward * gameCamera.distance, rot);
        }
    }
}
