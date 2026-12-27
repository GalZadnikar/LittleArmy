using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    public static partial class LSBuilder
    {
        static bool resetWeapons;
        /// <summary>Only these weapon files go back to their defaults (null = none, unless resetWeapons is on).</summary>
        static HashSet<string> resetOnly;

        [MenuItem("LittleSoilders/2. Build Assets", priority = 21)]
        public static void BuildAssets()
        {
            FixThirdPartyMaterials();
            BuildTextures();
            BuildExtraTextures();
            BuildModeTextures();
            BuildCombatTextures();
            BuildPolishTextures();
            BuildFieldTextures();
            BuildFont();
            BuildMaterials();
            BuildExtraMaterials();
            BuildModeMaterials();
            BuildCombatMaterials();
            BuildLevelMaterials();
            BuildPolishMaterials();
            BuildFieldMaterials();
            BuildGearMaterials();
            BuildAnimator();
            BuildStepDust();
            BuildExtraVfx();
            BuildToonVfx();
            BuildFieldVfx();
            BuildProjectiles();
            BuildExtraProjectiles();
            BuildBullets();
            BuildGrenadeMarker();
            BuildGrenade();
            BuildWeapons();
            BuildExtraWeapons();
            BuildGrenadeWeapon();
            BuildPistolWeapon();
            BuildWeaponIcons();
            BuildClasses();
            BuildSoldiers();
            BuildTank();
            BuildHelicopter();
            BuildDummy();
            BuildProps();
            BuildPickup();
            BuildGearPickup();
            BuildAmmoPickup();
            BuildModeProps();
            BuildCtfAssets();
            BuildLadderAndLift();
            BuildFieldPrefabs();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("LittleSoilders/Reset Weapon Stats To Defaults", priority = 60)]
        public static void ResetWeaponStats()
        {
            resetWeapons = true;
            BuildWeapons();
            BuildExtraWeapons();
            BuildGrenadeWeapon();
            BuildPistolWeapon();
            resetWeapons = false;
            AssetDatabase.SaveAssets();
        }

        /// <summary>Put the named guns back on the numbers written in this file (the others keep what they have).</summary>
        public static void ResetGuns(params string[] names)
        {
            resetOnly = new HashSet<string>(names);
            BuildWeapons();
            BuildExtraWeapons();
            BuildGrenadeWeapon();
            BuildPistolWeapon();
            resetOnly = null;
            AssetDatabase.SaveAssets();
        }

        /// <summary>Every gun that fires bullets. Bazooka, grenades and the vehicles keep the numbers they have.</summary>
        [MenuItem("LittleSoilders/Reset Bullet Guns To Defaults", priority = 61)]
        public static void ResetBulletGuns()
        {
            resetOnly = new HashSet<string> { "Pistol", "Rifle", "Shotgun", "SMG", "MachineGun", "Sniper", "Minigun" };
            BuildWeapons();
            BuildExtraWeapons();
            BuildPistolWeapon();
            resetOnly = null;
            AssetDatabase.SaveAssets();
        }

        static Material Mat(string name) { return Load<Material>(MatDir + "/" + name + ".mat"); }
        static GameObject Prefab(string name) { return Load<GameObject>(PrefabDir + "/" + name + ".prefab"); }
        static WeaponDefinition Weapon(string name) { return Load<WeaponDefinition>(WeaponDir + "/" + name + ".asset"); }
        static Sprite UiSprite(string name) { return Load<Sprite>(UiDir + "/" + name + ".png"); }
        static Texture2D Tex(string name) { return Load<Texture2D>(TexDir + "/" + name + ".png"); }
        static TMP_FontAsset GameFont() { return Load<TMP_FontAsset>(FontDir + "/Rubik-Bold SDF.asset"); }
        static Material GameFontOutline() { return Load<Material>(FontDir + "/Rubik-Bold Outline.mat"); }
        static GameObject Fx(string name) { return Find<GameObject>(Etfx + "/Prefabs", name); }
        const string Hovl = "Assets/Hovl Studio/AAA Projectiles Vol 1";

        // ------------------------------------------------------------------ third party fixes

        /// <summary>The imported packs ship built-in pipeline particle and diffuse shaders; move them to URP once.</summary>
        public static void FixThirdPartyMaterials()
        {
            Shader particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Etfx, Army + "/Materials/Vfx", Toony }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || m.shader == null) continue;
                string sn = m.shader.name;
                if (sn == "Legacy Shaders/Diffuse")
                {
                    Texture tex = m.GetTexture("_MainTex");
                    m.shader = lit;
                    m.SetTexture("_BaseMap", tex);
                    m.SetColor("_BaseColor", Color.white);
                    m.SetFloat("_Smoothness", 0.05f);
                    EnableEmission(m);
                    continue;
                }
                bool legacyParticle = sn.StartsWith("Particles/") || sn.StartsWith("Legacy Shaders/Particles/") || sn.StartsWith("Mobile/Particles/");
                if (legacyParticle)
                {
                    bool additive = sn.Contains("Additive") || (m.HasProperty("_Mode") && Mathf.Approximately(m.GetFloat("_Mode"), 4f));
                    Texture tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                    Color col = m.HasProperty("_TintColor") ? m.GetColor("_TintColor") : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
                    m.shader = particles;
                    m.shaderKeywords = new string[0];
                    m.SetTexture("_BaseMap", tex);
                    m.SetColor("_BaseColor", col);
                    m.SetFloat("_Surface", 1f);
                    m.SetFloat("_Blend", additive ? 2f : 0f);
                    m.SetFloat("_SrcBlend", 5f);
                    m.SetFloat("_DstBlend", additive ? 1f : 10f);
                    m.SetFloat("_ZWrite", 0f);
                    m.SetFloat("_AlphaClip", 0f);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
                if (m.shader.name.StartsWith("Universal Render Pipeline/Particles/") && m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f)
                {
                    m.renderQueue = 3000;
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetShaderPassEnabled("ShadowCaster", false);
                    if (m.HasProperty("_SoftParticlesEnabled")) m.SetFloat("_SoftParticlesEnabled", 0f);
                    m.DisableKeyword("_SOFTPARTICLES_ON");
                    EditorUtility.SetDirty(m);
                }
            }
            // prop materials need the emission keyword for the hit flash
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Army + "/Materials/Army" }))
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && m.HasProperty("_EmissionColor") && !m.IsKeywordEnabled("_EMISSION")) EnableEmission(m);
            }
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ textures

        static float AA(float d, int size)
        {
            return Mathf.Clamp01(d * size * 0.5f + 0.5f);
        }

        static void MakeTexture(string path, int size, System.Func<float, float, Color> pixel, bool sprite, Vector4 border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = pixel((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
            tex.SetPixels(px);
            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = !sprite;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            if (sprite)
            {
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spriteBorder = border;
                imp.spritePixelsPerUnit = 100f;
            }
            imp.SaveAndReimport();
        }

        static void BuildTextures()
        {
            Color W(float a) { return new Color(1f, 1f, 1f, Mathf.Clamp01(a)); }

            // ---- UI sprites
            MakeTexture(UiDir + "/Circle.png", 256, (u, v) => W(AA(0.97f - Mathf.Sqrt(u * u + v * v), 256)), true, Vector4.zero);
            MakeTexture(UiDir + "/Ring.png", 256, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                return W(Mathf.Min(AA(0.97f - r, 256), AA(r - 0.84f, 256)));
            }, true, Vector4.zero);
            MakeTexture(UiDir + "/Rounded.png", 64, (u, v) =>
            {
                const float rad = 0.5f, half = 0.97f;
                float qx = Mathf.Max(Mathf.Abs(u) - (half - rad), 0f), qy = Mathf.Max(Mathf.Abs(v) - (half - rad), 0f);
                return W(AA(rad - Mathf.Sqrt(qx * qx + qy * qy), 64));
            }, true, new Vector4(20, 20, 20, 20));
            MakeTexture(UiDir + "/Soft.png", 128, (u, v) =>
            {
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                return W(a * a);
            }, true, Vector4.zero);
            MakeTexture(UiDir + "/Crosshair.png", 256, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float ring = Mathf.Min(AA(0.62f - r, 256), AA(r - 0.50f, 256));
                float tickH = Mathf.Min(AA(0.07f - Mathf.Abs(v), 256), Mathf.Min(AA(Mathf.Abs(u) - 0.38f, 256), AA(0.92f - Mathf.Abs(u), 256)));
                float tickV = Mathf.Min(AA(0.07f - Mathf.Abs(u), 256), Mathf.Min(AA(Mathf.Abs(v) - 0.38f, 256), AA(0.92f - Mathf.Abs(v), 256)));
                float dot = AA(0.12f - r, 256);
                return W(Mathf.Max(Mathf.Max(ring, dot), Mathf.Max(tickH, tickV)));
            }, true, Vector4.zero);
            MakeTexture(UiDir + "/Vignette.png", 128, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u * 0.9f + v * v * 1.1f);
                return W(Mathf.SmoothStep(0f, 1f, (r - 0.62f) / 0.75f));
            }, true, Vector4.zero);
            MakeTexture(UiDir + "/Hand.png", 128, (u, v) =>
            {
                // simple "use" arrow pointing up
                float body = Mathf.Min(AA(0.16f - Mathf.Abs(u), 128), Mathf.Min(AA(v + 0.7f, 128), AA(0.15f - v, 128)));
                float head = Mathf.Min(AA(0.75f - v, 128), Mathf.Min(AA(v - 0.05f, 128), AA((0.75f - v) * 0.75f - Mathf.Abs(u), 128)));
                return W(Mathf.Max(body, head));
            }, true, Vector4.zero);

            // ---- world textures (used with the Overlay shader)
            MakeTexture(TexDir + "/RingSoft.png", 256, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float ring = Mathf.Min(AA(0.95f - r, 256), AA(r - 0.74f, 256));
                float fill = AA(0.74f - r, 256) * Mathf.Lerp(0.06f, 0.3f, Mathf.Clamp01(r / 0.74f));
                return W(Mathf.Max(ring, fill));
            }, false, Vector4.zero);
            MakeTexture(TexDir + "/DiscSoft.png", 128, (u, v) =>
            {
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                return W(a * a * (3f - 2f * a));
            }, false, Vector4.zero);
            MakeTexture(TexDir + "/LockRing.png", 256, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float ring = Mathf.Min(AA(0.95f - r, 256), AA(r - 0.8f, 256));
                float ang = Mathf.Atan2(v, u) / (Mathf.PI * 2f) + 0.5f;
                float arcs = Mathf.Repeat(ang * 4f + 0.19f, 1f) < 0.62f ? 1f : 0f;
                return W(ring * arcs);
            }, false, Vector4.zero);
            MakeTexture(TexDir + "/Marker.png", 256, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float ring = Mathf.Min(AA(0.97f - r, 256), AA(r - 0.88f, 256));
                float fill = AA(0.88f - r, 256) * 0.16f;
                float ang = Mathf.Atan2(v, u) / (Mathf.PI * 2f) + 0.5f;
                float dashes = Mathf.Min(AA(0.70f - r, 256), AA(r - 0.62f, 256)) * (Mathf.Repeat(ang * 12f, 1f) < 0.5f ? 1f : 0f);
                float dot = AA(0.08f - r, 256);
                return W(Mathf.Max(Mathf.Max(ring, fill), Mathf.Max(dashes * 0.8f, dot)));
            }, false, Vector4.zero);
        }

        // ------------------------------------------------------------------ font

        static void BuildFont()
        {
            string fontPath = FontDir + "/Rubik-Bold.ttf";
            string assetPath = FontDir + "/Rubik-Bold SDF.asset";
            string outlinePath = FontDir + "/Rubik-Bold Outline.mat";
            TMP_FontAsset fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (fa == null)
            {
                Font font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
                if (font == null)
                {
                    Debug.LogWarning("[LittleSoilders] " + fontPath + " not found; the HUD will use the default TMP font.");
                    return;
                }
                fa = TMP_FontAsset.CreateFontAsset(font, 90, 10, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                fa.name = "Rubik-Bold SDF";
                AssetDatabase.CreateAsset(fa, assetPath);
                fa.material.name = "Rubik-Bold SDF Material";
                fa.atlasTexture.name = "Rubik-Bold SDF Atlas";
                AssetDatabase.AddObjectToAsset(fa.material, fa);
                AssetDatabase.AddObjectToAsset(fa.atlasTexture, fa);
                fa.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 !?:/+-.,%'()[]#&*<>=");
                if (TMP_Settings.defaultFontAsset != null)
                    fa.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
                EditorUtility.SetDirty(fa);
                AssetDatabase.SaveAssets();
            }

            FixKerning(fa);

            Material outline = AssetDatabase.LoadAssetAtPath<Material>(outlinePath);
            if (outline == null)
            {
                outline = new Material(fa.material);
                outline.name = "Rubik-Bold Outline";
                AssetDatabase.CreateAsset(outline, outlinePath);
            }
            outline.shader = fa.material.shader;
            outline.SetTexture("_MainTex", fa.atlasTexture);
            outline.EnableKeyword("OUTLINE_ON");
            outline.SetFloat("_OutlineWidth", 0.24f);
            outline.SetColor("_OutlineColor", new Color(0.07f, 0.08f, 0.11f, 1f));
            outline.SetFloat("_FaceDilate", 0.14f);
            EditorUtility.SetDirty(outline);
        }

        /// <summary>
        /// This Unity version writes the kerning of a letter pair into the font asset twice: scaled, as it should be, and once more in raw
        /// font units as an offset of the first letter. That offset pushed letters over each other ("ST OP", "ASSALU T"). Take it out,
        /// and do not let new letters bring it back.
        /// </summary>
        static void FixKerning(TMP_FontAsset fa)
        {
            var pairs = fa.fontFeatureTable.glyphPairAdjustmentRecords;
            for (int i = 0; i < pairs.Count; i++)
            {
                var pair = pairs[i];
                var first = pair.firstAdjustmentRecord;
                var v = first.glyphValueRecord;
                if (v.xPlacement == 0f) continue;
                v.xPlacement = 0f;
                first.glyphValueRecord = v;
                pair.firstAdjustmentRecord = first;
                pairs[i] = pair;
            }
            var so = new SerializedObject(fa);
            SerializedProperty auto = so.FindProperty("m_GetFontFeatures");
            if (auto != null)
            {
                auto.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(fa);
        }

        // ------------------------------------------------------------------ materials

        static Material Lit(string name, Color color, float smoothness, bool emission, Texture tex = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = name;
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.enableInstancing = true;
            m = CreateOrReplace(m, MatDir + "/" + name + ".mat");
            if (emission) EnableEmission(m);
            return m;
        }

        /// <summary>The model turns white for a moment when it is hit.</summary>
        static HitFlash AddFlash(GameObject go)
        {
            var flash = go.AddComponent<HitFlash>();
            flash.flashMaterial = Mat("M_Flash");
            return flash;
        }

        static Material OverlayMat(string name, Color color, Texture tex, bool alwaysOnTop, bool additive)
        {
            var m = new Material(Shader.Find("LittleSoilders/Overlay"));
            m.name = name;
            m.SetColor("_BaseColor", color);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_ZTest", alwaysOnTop ? 8f : 4f);
            m.SetFloat("_DstBlend", additive ? 1f : 10f);
            return CreateOrReplace(m, MatDir + "/" + name + ".mat");
        }

        static void BuildMaterials()
        {
            // ground
            var terrain = new Material(Shader.Find("LittleSoilders/Terrain"));
            terrain.name = "M_Terrain";
            CreateOrReplace(terrain, MatDir + "/M_Terrain.mat");

            // what a model wears for the moment it is hit
            var flash = new Material(Shader.Find("LittleSoilders/Flash"));
            flash.name = "M_Flash";
            CreateOrReplace(flash, MatDir + "/M_Flash.mat");

            // prototype blocks
            Lit("M_Brick_Light", Hex("D9DCE0"), 0.12f, false);
            Lit("M_Brick_Light_Damaged", Hex("8F9399"), 0.05f, false);
            Lit("M_Brick_Mid", Hex("B9BEC6"), 0.12f, false);
            Lit("M_Brick_Orange", Hex("F08A3C"), 0.12f, false);
            Lit("M_Brick_Orange2", Hex("E07428"), 0.12f, false);
            Lit("M_Brick_Orange_Damaged", Hex("8A4A20"), 0.05f, false);
            Lit("M_Brick_Blue", Hex("4C8DDB"), 0.12f, false);
            Lit("M_Brick_Blue2", Hex("3D78C2"), 0.12f, false);
            Lit("M_Brick_Blue_Damaged", Hex("2B4A75"), 0.05f, false);
            Lit("M_Wood", Hex("C99A5B"), 0.08f, true);
            Lit("M_Wood2", Hex("B5854A"), 0.08f, true);
            Lit("M_Wood_Damaged", Hex("6E5230"), 0.05f, false);
            Lit("M_Barrel_Red", Hex("E0452F"), 0.25f, true);
            Lit("M_Barrel_Band", Hex("2E2F33"), 0.3f, true);
            Lit("M_Barrel_Cap", Hex("F4C542"), 0.25f, true);
            Lit("M_Dummy_Body", Hex("F6C63A"), 0.2f, true);
            Lit("M_Dummy_Red", Hex("E24B3A"), 0.2f, true);
            Lit("M_Dummy_White", Hex("F3F1EA"), 0.2f, true);
            Lit("M_Dummy_Dark", Hex("3B3E45"), 0.2f, true);
            Lit("M_Metal_Dark", Hex("3A3D43"), 0.35f, true);
            Lit("M_Track", Hex("26272B"), 0.1f, true);
            Lit("M_Rocket", Hex("56663A"), 0.3f, false);
            Lit("M_Rocket_Tip", Hex("D8402F"), 0.3f, false);
            Lit("M_Grenade", Hex("3D4A2E"), 0.3f, false);
            Lit("M_Backdrop", Hex("6B737F"), 0.05f, false);

            // overlays
            OverlayMat("M_AimIndicator", Color.white, null, false, false);
            OverlayMat("M_Ring_Player", Hex("45B6FF", 0.95f), Tex("RingSoft"), false, false);
            OverlayMat("M_Ring_Enemy", Hex("FF4B3E", 0.95f), Tex("RingSoft"), false, false);
            OverlayMat("M_Ring_Neutral", Hex("FFC83D", 0.9f), Tex("RingSoft"), false, false);
            OverlayMat("M_Ring_Heal", Hex("58E07A", 0.34f), Tex("RingSoft"), false, false);
            OverlayMat("M_Pickup_Ring", Color.white, Tex("RingSoft"), false, false);
            OverlayMat("M_Pickup_Glow", new Color(1f, 1f, 1f, 0.35f), Tex("DiscSoft"), false, true);
            OverlayMat("M_Marker", Hex("FF4B3E", 0.9f), Tex("Marker"), true, false);
            OverlayMat("M_LockRing", Hex("FF5A3C", 0.95f), Tex("LockRing"), false, false);
            OverlayMat("M_Tracer", new Color(2.2f, 1.8f, 0.9f, 1f), null, false, true);
            OverlayMat("M_Glow", new Color(2.5f, 1.4f, 0.5f, 0.9f), Tex("DiscSoft"), false, true);
        }

        // ------------------------------------------------------------------ animator

        static AnimationClip Clip(string relativeFbx)
        {
            string path = Toony + "/animation/" + relativeFbx;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                AnimationClip c = o as AnimationClip;
                if (c != null && !c.name.StartsWith("__preview")) return c;
            }
            Debug.LogWarning("[LittleSoilders] Animation clip not found: " + path);
            return null;
        }

        static void BuildAnimator()
        {
            string ctrlPath = AnimDir + "/Soldier.controller";
            string maskPath = AnimDir + "/UpperBody.mask";
            // Built once. Deleting and recreating it under prefabs that are already loaded leaves stale
            // references until the next domain reload, so to regenerate it, delete the asset by hand first.
            AnimatorController existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
            if (existing != null)
            {
                // newer states are added to the controller that is there
                AddPistolStates(existing);
                return;
            }

            var mask = new AvatarMask();
            mask.name = "UpperBody";
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                bool upper = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head
                    || part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                    || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers
                    || part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK;
                mask.SetHumanoidBodyPartActive(part, upper);
            }
            mask = CreateOrReplace(mask, maskPath);

            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);

            BlendTree rifleTree;
            AnimatorState loco0 = ctrl.CreateBlendTreeInController("Loco0", out rifleTree, 0);
            rifleTree.blendParameter = "Speed";
            rifleTree.AddChild(Clip("weapon/m_weapon_idle_A.FBX"), 0f);
            rifleTree.AddChild(Clip("weapon/m_weapon_run.FBX"), 1f);
            loco0.speed = 1.15f;

            BlendTree launcherTree;
            AnimatorState loco1 = ctrl.CreateBlendTreeInController("Loco1", out launcherTree, 0);
            launcherTree.blendParameter = "Speed";
            launcherTree.AddChild(Clip("rocketlauncher/m_launcher_idle_A.FBX"), 0f);
            launcherTree.AddChild(Clip("rocketlauncher/m_launcher_run.FBX"), 1f);
            loco1.speed = 1.15f;

            AnimatorStateMachine baseSm = ctrl.layers[0].stateMachine;
            AnimatorState death = baseSm.AddState("Death");
            death.motion = Clip("weapon/m_weapon_death_A.FBX");
            death.speed = 1.6f;
            baseSm.defaultState = loco0;

            var upperSm = new AnimatorStateMachine();
            upperSm.name = "Upper";
            upperSm.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(upperSm, ctrl);
            var upperLayer = new AnimatorControllerLayer();
            upperLayer.name = "Upper";
            upperLayer.stateMachine = upperSm;
            upperLayer.avatarMask = mask;
            upperLayer.defaultWeight = 0f;
            upperLayer.blendingMode = AnimatorLayerBlendingMode.Override;
            ctrl.AddLayer(upperLayer);

            AnimatorState empty = upperSm.AddState("Empty");
            AnimatorState fire0 = upperSm.AddState("Fire0");
            fire0.motion = Clip("weapon/m_weapon_shoot_loop.FBX");
            fire0.speed = 1.4f;
            AnimatorState fire1 = upperSm.AddState("Fire1");
            fire1.motion = Clip("rocketlauncher/m_launcher_shoot.FBX");
            fire1.speed = 1.5f;
            upperSm.defaultState = empty;

            AddPistolStates(ctrl);
            EditorUtility.SetDirty(ctrl);
        }

        /// <summary>Anim set 2: the pack's one-handed pistol stance (Loco2) and its single shot (Fire2). Does nothing when they are there.</summary>
        static void AddPistolStates(AnimatorController ctrl)
        {
            if (ctrl == null || ctrl.layers.Length < 2) return;
            AnimatorStateMachine baseSm = ctrl.layers[0].stateMachine;
            bool hasLoco = false;
            foreach (ChildAnimatorState st in baseSm.states) if (st.state != null && st.state.name == "Loco2") hasLoco = true;
            if (!hasLoco)
            {
                AnimationClip idle = Clip("weapon/m_pistol_idle_A.FBX"), run = Clip("weapon/m_pistol_run.FBX");
                if (idle != null && run != null)
                {
                    BlendTree pistolTree;
                    AnimatorState loco2 = ctrl.CreateBlendTreeInController("Loco2", out pistolTree, 0);
                    pistolTree.blendParameter = "Speed";
                    pistolTree.AddChild(idle, 0f);
                    pistolTree.AddChild(run, 1f);
                    loco2.speed = 1.15f;
                }
            }
            AnimatorStateMachine upperSm = ctrl.layers[1].stateMachine;
            bool hasFire = false;
            foreach (ChildAnimatorState st in upperSm.states) if (st.state != null && st.state.name == "Fire2") hasFire = true;
            if (!hasFire)
            {
                AnimationClip shoot = Clip("weapon/m_pistol_shoot.FBX");
                if (shoot != null)
                {
                    AnimatorState fire2 = upperSm.AddState("Fire2");
                    fire2.motion = shoot;
                    fire2.speed = 1.5f;
                }
            }
            EditorUtility.SetDirty(ctrl);
        }

        // ------------------------------------------------------------------ small generated effects

        static void BuildStepDust()
        {
            Material cloud = Find<Material>(Etfx + "/Materials", "cloud_2x2_soft_AB");
            var go = new GameObject("VFX_StepDust");
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.86f, 0.82f, 0.76f, 0.5f);
            main.gravityModifier = -0.03f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 12;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 3) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Hemisphere;
            sh.radius = 0.15f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.4f));
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.numTilesX = 2;
            tsa.numTilesY = 2;
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.99f);
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = cloud;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            string path = VfxDir + "/VFX_StepDust.prefab";
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }

        // ------------------------------------------------------------------ projectiles

        static TrailRenderer AddTrail(GameObject go, float time, float width, Material mat)
        {
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = time;
            trail.minVertexDistance = 0.08f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, 0f));
            trail.sharedMaterial = mat;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.numCapVertices = 2;
            trail.autodestruct = false;
            return trail;
        }

        static void BuildProjectiles()
        {
            Material tracer = Mat("M_Tracer");

            // landing marker for lobbed shots
            var marker = new GameObject("LandingMarker");
            Shape("Quad", "Quad", marker.transform, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one, Mat("M_Marker"), false);
            GameObject markerPrefab = SavePrefab(marker, "LandingMarker");

            // the tracers of the guns are made in BuildBullets (LSBuilder.Combat.cs)
            // rocket
            BuildRocket("P_Rocket", 1f);
            BuildRocket("P_Shell", 1.45f);
            // grenade
            {
                var go = new GameObject("P_Grenade");
                var p = go.AddComponent<Projectile>();
                var model = new GameObject("Model");
                model.transform.SetParent(go.transform, false);
                Shape("Body", "Sphere", model.transform, Vector3.zero, Vector3.zero, new Vector3(0.32f, 0.38f, 0.32f), Mat("M_Grenade"));
                Shape("Cap", "Cylinder", model.transform, new Vector3(0f, 0.2f, 0f), Vector3.zero, new Vector3(0.12f, 0.05f, 0.12f), Mat("M_Metal_Dark"));
                GameObject glow = Shape("Glow", "Quad", model.transform, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 0.9f, Mat("M_Glow"), false);
                p.model = model;
                p.tintRenderers = new Renderer[] { glow.GetComponent<Renderer>() };
                p.glow = 1.3f;
                p.trail = AddTrail(go, 0.25f, 0.16f, tracer);
                p.spin = 620f;
                p.landingMarkerPrefab = markerPrefab;
                p.lingerAfterHit = 0.3f;
                SavePrefab(go, "P_Grenade");
            }
        }

        static void BuildRocket(string name, float scale)
        {
            var go = new GameObject(name);
            var p = go.AddComponent<Projectile>();
            var model = new GameObject("Model");
            model.transform.SetParent(go.transform, false);
            model.transform.localScale = Vector3.one * scale;
            Shape("Body", "Capsule", model.transform, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.2f, 0.34f, 0.2f), Mat("M_Rocket"));
            Shape("Tip", "Sphere", model.transform, new Vector3(0f, 0f, 0.3f), Vector3.zero, new Vector3(0.21f, 0.21f, 0.3f), Mat("M_Rocket_Tip"));
            Shape("FinA", "Cube", model.transform, new Vector3(0f, 0f, -0.28f), Vector3.zero, new Vector3(0.42f, 0.03f, 0.16f), Mat("M_Metal_Dark"));
            Shape("FinB", "Cube", model.transform, new Vector3(0f, 0f, -0.28f), Vector3.zero, new Vector3(0.03f, 0.42f, 0.16f), Mat("M_Metal_Dark"));
            GameObject flame = Shape("Flame", "Sphere", model.transform, new Vector3(0f, 0f, -0.45f), Vector3.zero, new Vector3(0.22f, 0.22f, 0.5f), Mat("M_Tracer"), false);
            p.model = model;
            p.tintRenderers = new Renderer[] { flame.GetComponent<Renderer>() };
            p.trail = AddTrail(go, 0.22f, 0.22f * scale, Mat("M_Tracer"));
            p.lingerAfterHit = 0.9f;

            GameObject smokeSrc = Fx("SmokeWhiteSoftTrail");
            if (smokeSrc != null)
            {
                var smoke = (GameObject)Object.Instantiate(smokeSrc, go.transform);
                smoke.name = "Smoke";
                smoke.transform.localPosition = new Vector3(0f, 0f, -0.4f);
                smoke.transform.localRotation = Quaternion.identity;
                smoke.transform.localScale = Vector3.one * (0.55f * scale);
                var systems = smoke.GetComponentsInChildren<ParticleSystem>(true);
                foreach (var ps in systems)
                {
                    var main = ps.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.playOnAwake = true;
                    main.loop = true;
                }
                foreach (var a in smoke.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(a);
                ParticleSystem rootSystem = smoke.GetComponent<ParticleSystem>();
                if (rootSystem == null && systems.Length > 0) rootSystem = systems[0];
                p.loopSystems = new[] { rootSystem };
            }
            SavePrefab(go, name);
        }

        // ------------------------------------------------------------------ weapons

        static GameObject BuildPickupModel(string handModel)
        {
            GameObject src = Load<GameObject>(Toony + "/prefabs/TTS_Camo_Jungle/TTS_Camo_Jungle_Soldier.prefab");
            if (src == null) return null;
            Transform found = null;
            foreach (Transform t in src.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == handModel) { found = t; break; }
            }
            if (found == null) return null;
            MeshFilter mf = found.GetComponent<MeshFilter>();
            MeshRenderer mr = found.GetComponent<MeshRenderer>();
            if (mf == null || mf.sharedMesh == null) return null;

            var root = new GameObject("PickupModel_" + handModel);
            var mesh = new GameObject("Mesh");
            mesh.transform.SetParent(root.transform, false);
            mesh.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            mesh.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;

            // lay the longest axis of the gun along X and center it
            Bounds b = mf.sharedMesh.bounds;
            Vector3 s = b.size;
            Quaternion rot = Quaternion.identity;
            if (s.y >= s.x && s.y >= s.z) rot = Quaternion.Euler(0f, 0f, 90f);
            else if (s.z >= s.x && s.z >= s.y) rot = Quaternion.Euler(0f, 90f, 0f);
            float longest = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            float k = longest > 0.001f ? 1.25f / longest : 1f;
            mesh.transform.localRotation = rot;
            mesh.transform.localScale = Vector3.one * k;
            mesh.transform.localPosition = -(rot * b.center) * k;
            root.transform.localRotation = Quaternion.Euler(0f, 0f, 18f);
            return SavePrefab(root, "PickupModel_" + handModel);
        }

        static WeaponDefinition MakeWeapon(string file, System.Action<WeaponDefinition> defaults, System.Action<WeaponDefinition> references)
        {
            string path = WeaponDir + "/" + file + ".asset";
            WeaponDefinition w = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
            bool isNew = w == null;
            if (isNew)
            {
                w = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(w, path);
            }
            if (isNew || resetWeapons || (resetOnly != null && resetOnly.Contains(file))) defaults(w);
            references(w);
            EditorUtility.SetDirty(w);
            return w;
        }

        public static void BuildWeapons()
        {
            GameObject bullet = Prefab("P_Bullet"), pellet = Prefab("P_Pellet"), rocket = Prefab("P_Rocket"), shell = Prefab("P_Shell"), grenade = Prefab("P_LauncherGrenade");

            MakeWeapon("Rifle", w =>
            {
                w.displayName = "Rifle"; w.tier = 1; w.tierColor = Hex("D5DCE6"); w.kind = FireKind.Bullet; w.handModel = "w_ak47"; w.animSet = 0;
                // 26 Dec, evening: "the AK and its burst seem quite strong". It was 4 x 62, 11.5 m, a bar every 1.1 s: three bursts killed
                // a plain bot from outside his own reach. Now it takes a fourth one, from closer
                w.damage = 56f; w.pellets = 1; w.burstCount = 4; w.burstInterval = 0.07f; w.spreadDeg = 4.5f; w.evenSpread = false;
                w.projectileSpeed = 28f; w.speedJitter = 0f; w.projectileRadius = 0.14f; w.range = 8.5f; w.cooldown = 0.24f;
                Crit(w, 0.08f, 1.8f);
                // found on the map it has 26 bursts; as a class gun (assault) it never runs dry
                w.ammoMax = 3; w.reloadTime = 1.25f; w.reserveShots = 26; w.heavy = false; w.pierce = 0; w.pierceDamageMul = 1f; w.hitVfx = VfxId.HitBullet;
                Magazine(w, 24, 0.1f, 1.5f, 26f);
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 60f;
                w.knockback = 0.6f; w.chipRadius = 0.5f; w.chipDepth = 0.13f; w.structureDamageMul = 1f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleRifle; w.muzzleScale = 0.9f; w.fireSfx = SfxId.ShotRifle; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0.1f; w.cameraShake = 0.045f; w.recoil = 0.3f; w.moveSpeedMul = 1f; w.aimWidth = 0.55f;
                // the all-rounder: same damage at any range
                Feel(w, 1f, 1f, VfxId.None, 1f, 0.8f, VfxId.None, 1f, 0f, 0.035f);
            }, w => { w.projectilePrefab = bullet; w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.Casing; w.backBlastVfx = VfxId.None; w.muzzleLight = 2.2f; });

            MakeWeapon("Shotgun", w =>
            {
                w.displayName = "Shotgun"; w.tier = 2; w.tierColor = Hex("5BE36B"); w.kind = FireKind.Bullet; w.handModel = "w_shotgun"; w.animSet = 0;
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 0f;
                w.damage = 50f; w.pellets = 9; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 18f; w.evenSpread = true;
                w.projectileSpeed = 25f; w.speedJitter = 0.12f; w.projectileRadius = 0.16f; w.range = 5f; w.cooldown = 0.42f;
                Crit(w, 0.1f, 1.5f);
                // the slugs go through three fighters and lose a quarter of their bite each time
                w.ammoMax = 3; w.reloadTime = 1.35f; w.reserveShots = 12; w.heavy = false; w.pierce = 3; w.pierceDamageMul = 0.75f; w.hitVfx = VfxId.HitBullet;
                Magazine(w, 5, 0.6f, 1.7f, 14f);
                // every pellet pushes: a full blast at arm's length throws a man back
                w.knockback = 0.95f; w.chipRadius = 0.45f; w.chipDepth = 0.12f; w.structureDamageMul = 1.3f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleShotgun; w.muzzleScale = 1.35f; w.fireSfx = SfxId.ShotShotgun; w.firePitch = 1f; w.fireVolume = 1f;
                // and it kicks the shooter too
                w.cameraKick = 0.42f; w.cameraShake = 0.19f; w.recoil = 2.1f; w.moveSpeedMul = 1f; w.aimWidth = 0.6f;
                // brutal up close (450 a blast), about half of that at the end of its short range; the biggest flash of the small guns
                Feel(w, 0.4f, 0.55f, VfxId.ShotgunBlast, 1f, 0.75f, VfxId.None, 1f, 0.035f, 0.05f);
            }, w => { w.projectilePrefab = pellet; w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.ShellCasing; w.backBlastVfx = VfxId.None; w.muzzleLight = 3.2f; });

            MakeWeapon("MachineGun", w =>
            {
                w.displayName = "Machine Gun"; w.tier = 2; w.tierColor = Hex("4DB5FF"); w.kind = FireKind.Bullet; w.handModel = "w_m249"; w.animSet = 0;
                w.damage = 44f; w.pellets = 1; w.burstCount = 9; w.burstInterval = 0.07f; w.spreadDeg = 6f; w.evenSpread = false;
                w.projectileSpeed = 30f; w.speedJitter = 0f; w.projectileRadius = 0.15f; w.range = 9.5f; w.cooldown = 0.25f;
                Crit(w, 0.06f, 1.8f);
                w.ammoMax = 3; w.reloadTime = 1.7f; w.reserveShots = 14; w.heavy = false; w.pierce = 0; w.pierceDamageMul = 1f; w.hitVfx = VfxId.HitBullet;
                Magazine(w, 30, 0.085f, 2.2f, 26f);
                // a stream: hold the button and one bar runs into the next, 27 rounds before the first wait. It swings with some weight
                w.automatic = true; w.aimTurnSpeed = 320f; w.homing = 45f;
                w.knockback = 1.1f; w.chipRadius = 0.55f; w.chipDepth = 0.15f; w.structureDamageMul = 1.5f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleRifle; w.muzzleScale = 0.95f; w.fireSfx = SfxId.ShotMachineGun; w.firePitch = 1f; w.fireVolume = 1f;
                // recoil is per round: a stream of them must not walk the shooter backwards
                w.cameraKick = 0.07f; w.cameraShake = 0.05f; w.recoil = 0.14f; w.moveSpeedMul = 0.86f; w.aimWidth = 0.75f;
                // long steady stream of heavy rounds: holds a lane and chews through cover, a little weaker at the far end
                Feel(w, 0.7f, 0.8f, VfxId.None, 1f, 0.75f, VfxId.None, 1f, 0f, 0.03f);
            }, w => { w.projectilePrefab = Prefab("P_MgBullet"); w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.Casing; w.backBlastVfx = VfxId.None; w.muzzleLight = 2.4f; });

            MakeWeapon("GrenadeLauncher", w =>
            {
                w.displayName = "Launcher"; w.tier = 3; w.tierColor = Hex("B36BFF"); w.kind = FireKind.Lob; w.handModel = "w_m16_gl"; w.animSet = 0;
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 0f;
                w.damage = 0f; w.pellets = 1; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 0f; w.evenSpread = false;
                w.projectileSpeed = 13f; w.projectileRadius = 0.2f; w.range = 9f; w.cooldown = 1.1f;
                // 27 Dec, the user: "no counter play to it". One grenade that lands, rolls and ticks before it goes off, with its circle on
                // the ground the whole time: whoever sees it can walk out. It hurts more for that, if you do not
                w.fuseTime = 0.85f; w.bounce = 0.34f;
                // right on the head: at once, and half as much again
                w.directDamage = 150f;
                Crit(w, 0f, 1f);
                // 26 Dec: it outclassed every other gun (it was 300 damage in 2.8 m, 2 s a bar, 8 attacks)
                w.ammoMax = 2; w.reloadTime = 3.4f; w.reserveShots = 6; w.heavy = true; w.pierce = 0;
                w.knockback = 0f; w.chipRadius = 0f; w.chipDepth = 0f; w.structureDamageMul = 1f; w.explosive = true;
                // 26 Dec, evening: half the area it had (it was 200 in 2.4 m, 40% of it at the edge): a near miss is a miss now
                w.explosion = new ExplosionSpec { radius = 1.8f, damage = 300f, edgeDamage = 0.3f, force = 7.5f, carveRadius = 1.5f, carveDepth = 0.7f, vfx = VfxId.ExplosionMedium, vfxScale = 0.72f, sfx = SfxId.ExplosionSmall, shake = 0.42f, hitStop = 0.025f, flash = 7f };
                w.lobHeight = 4.2f; w.lobMinTime = 0.45f; w.lobMaxTime = 0.95f;
                w.muzzleVfx = VfxId.MuzzleGrenade; w.muzzleScale = 0.9f; w.fireSfx = SfxId.ShotGrenade; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0.2f; w.cameraShake = 0.08f; w.recoil = 1.2f; w.moveSpeedMul = 0.8f; w.aimWidth = 0.5f;
                Feel(w, 1f, 1f, VfxId.MuzzleSmoke, 1f, 1f, VfxId.None, 1f, 0f, 0f);
            }, w => { w.projectilePrefab = grenade; w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.None; w.backBlastVfx = VfxId.None; w.muzzleLight = 2.6f; });

            MakeWeapon("RocketLauncher", w =>
            {
                w.displayName = "Bazooka"; w.tier = 4; w.tierColor = Hex("FFC83D"); w.kind = FireKind.Rocket; w.handModel = "w_rpg"; w.animSet = 1;
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 0f;
                w.damage = 0f; w.pellets = 1; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 0f; w.evenSpread = false;
                w.projectileSpeed = 21f; w.projectileRadius = 0.22f; w.range = 11f; w.cooldown = 0.6f;
                w.ammoMax = 1; w.reloadTime = 3f; w.reserveShots = 5; w.heavy = true; w.pierce = 0;
                w.knockback = 0f; w.chipRadius = 0f; w.chipDepth = 0f; w.structureDamageMul = 1f; w.explosive = true;
                w.explosion = new ExplosionSpec { radius = 3.3f, damage = 430f, edgeDamage = 0.35f, force = 11f, carveRadius = 2.9f, carveDepth = 1.25f, vfx = VfxId.ExplosionBig, vfxScale = 1f, sfx = SfxId.ExplosionBig, shake = 0.65f, hitStop = 0.04f, flash = 10f };
                w.muzzleVfx = VfxId.MuzzleRocket; w.muzzleScale = 1f; w.fireSfx = SfxId.ShotRocket; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0.45f; w.cameraShake = 0.2f; w.recoil = 3f; w.moveSpeedMul = 0.72f; w.aimWidth = 0.7f;
                Feel(w, 1f, 1f, VfxId.ShockRing, 0.6f, 1f, VfxId.None, 1f, 0f, 0f);
            }, w => { w.projectilePrefab = rocket; w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.None; w.backBlastVfx = VfxId.BackBlast; w.muzzleLight = 4f; });

            MakeWeapon("TankCannon", w =>
            {
                w.displayName = "Cannon"; w.tier = 4; w.tierColor = Hex("FF7A3D"); w.kind = FireKind.Rocket; w.handModel = ""; w.animSet = 0;
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 0f;
                w.damage = 0f; w.pellets = 1; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 0f; w.evenSpread = false;
                w.projectileSpeed = 30f; w.projectileRadius = 0.3f; w.range = 12f; w.cooldown = 0.55f;
                // 26 Dec: one shell, then a long reload (it was three shells and 1.9 s a shell: too strong)
                w.ammoMax = 1; w.reloadTime = 3.6f; w.reserveShots = 0; w.heavy = false; w.pierce = 0;
                w.knockback = 0f; w.chipRadius = 0f; w.chipDepth = 0f; w.structureDamageMul = 1f; w.explosive = true;
                w.explosion = new ExplosionSpec { radius = 3.8f, damage = 520f, edgeDamage = 0.35f, force = 13f, carveRadius = 3.3f, carveDepth = 1.4f, vfx = VfxId.ExplosionBig, vfxScale = 1.25f, sfx = SfxId.ExplosionBig, shake = 0.8f, hitStop = 0.05f, flash = 12f };
                w.muzzleVfx = VfxId.MuzzleTank; w.muzzleScale = 1.2f; w.fireSfx = SfxId.ShotTank; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0.7f; w.cameraShake = 0.35f; w.recoil = 0f; w.moveSpeedMul = 1f; w.aimWidth = 0.9f;
                Feel(w, 1f, 1f, VfxId.None, 1f, 1f, VfxId.None, 1f, 0f, 0f);
            }, w => { w.projectilePrefab = shell; w.pickupModel = null; w.casingVfx = VfxId.None; w.backBlastVfx = VfxId.None; w.muzzleLight = 5f; });
        }

        // ------------------------------------------------------------------ soldiers

        const float SoldierScale = 1.22f;
        // guns are scaled up a little in the hand: chunky toy guns read better from the top-down camera
        const float GunScale = 1.22f;

        /// <summary>Barrel end of a gun mesh: the middle of its far +Z end (all guns in the pack point along +Z).</summary>
        static Vector3 BarrelTip(Mesh mesh)
        {
            Vector3[] vs = mesh.vertices;
            if (vs == null || vs.Length == 0) return mesh.bounds.center + new Vector3(0f, 0f, mesh.bounds.extents.z);
            float maxZ = float.MinValue;
            foreach (Vector3 v in vs) maxZ = Mathf.Max(maxZ, v.z);
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (Vector3 v in vs)
            {
                if (v.z < maxZ - 0.03f) continue;
                sum += v;
                n++;
            }
            return sum / Mathf.Max(1, n);
        }
        static readonly string[] KeptWeapons = { "w_ak47", "w_shotgun", "w_m249", "w_m16_gl", "w_rpg", "w_rpg_parts", "w_p90", "w_barret", "w_pkm", "w_smaw", "w_colt1911" };

        /// <summary>Paths (from the prefab root) of the meshes a pack soldier variant actually shows: head, body, backpack.</summary>
        static List<string> VisibleOutfit(GameObject prefab)
        {
            var list = new List<string>();
            if (prefab == null) return list;
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                bool on = true, inHand = false;
                string path = "";
                for (Transform t = r.transform; t != null && t != prefab.transform; t = t.parent)
                {
                    if (!t.gameObject.activeSelf) on = false;
                    if (t.name == "R_hand_container" || t.name == "L_hand_container") inHand = true;
                    path = path.Length == 0 ? t.name : t.name + "/" + path;
                }
                if (on && !inHand) list.Add(path);
            }
            return list;
        }

        /// <summary>
        /// <paramref name="lookPrefabs"/>: one pack variant per soldier class (same camo set); the first is the base.
        /// The model keeps the outfit of every one of them, switched off, so a soldier can change class without changing prefab.
        /// </summary>
        static GameObject BuildSoldierModel(string[] lookPrefabs, Transform parent, out Transform hand, out GameObject[][] looks)
        {
            hand = null;
            looks = new GameObject[0][];
            GameObject src = Load<GameObject>(lookPrefabs[0]);
            if (src == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "Model";
            inst.transform.SetParent(parent, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one * SoldierScale;

            foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "R_hand_container") { hand = t; break; }
            }

            // outfits: the meshes each class wears, and the groups they sit in
            var outfit = new HashSet<Transform>();
            var groups = new HashSet<Transform>();
            var lookLists = new List<GameObject>[lookPrefabs.Length];
            for (int i = 0; i < lookPrefabs.Length; i++)
            {
                lookLists[i] = new List<GameObject>();
                foreach (string path in VisibleOutfit(Load<GameObject>(lookPrefabs[i])))
                {
                    Transform part = inst.transform.Find(path);
                    if (part == null) continue;
                    lookLists[i].Add(part.gameObject);
                    outfit.Add(part);
                    for (Transform g = part.parent; g != null && g != inst.transform; g = g.parent) groups.Add(g);
                }
            }

            // the pack prefab carries every outfit and 60 guns switched off; keep only what this soldier uses
            var doomed = new List<GameObject>();
            foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (t == inst.transform) continue;
                bool isWeapon = hand != null && t.parent == hand;
                if (isWeapon)
                {
                    if (System.Array.IndexOf(KeptWeapons, t.name) < 0) doomed.Add(t.gameObject);
                    else t.gameObject.SetActive(false);
                }
                else if (outfit.Contains(t) || groups.Contains(t))
                {
                    continue;
                }
                else if (!t.gameObject.activeSelf)
                {
                    doomed.Add(t.gameObject);
                }
                else if (groups.Contains(t.parent) && t.GetComponent<Renderer>() != null)
                {
                    // a mesh of some other outfit in a group we keep: it would show up when the group is switched on
                    doomed.Add(t.gameObject);
                }
            }
            foreach (GameObject g in doomed)
            {
                if (g != null) Object.DestroyImmediate(g);
            }
            // groups on, and of the parts only the base outfit
            foreach (Transform g in groups) if (g != null) g.gameObject.SetActive(true);
            foreach (Transform o in outfit) if (o != null) o.gameObject.SetActive(false);
            foreach (GameObject o in lookLists[0]) if (o != null) o.SetActive(true);
            looks = new GameObject[lookLists.Length][];
            for (int i = 0; i < lookLists.Length; i++)
            {
                // a variant whose meshes were not found in this model wears the base outfit, never nothing
                List<GameObject> list = lookLists[i].Count > 0 ? lookLists[i] : lookLists[0];
                looks[i] = list.Where(x => x != null).ToArray();
            }
            // gun parts (the rocket in the launcher) stay visible inside their parent
            if (hand != null)
            {
                Transform parts = hand.Find("w_rpg_parts");
                if (parts != null)
                {
                    foreach (Transform c in parts) c.gameObject.SetActive(true);
                }

                // every gun gets a "Muzzle" child at the end of its barrel: shots, flash and casings start there.
                // Move it in the prefab if a shot should leave from somewhere else.
                foreach (Transform gun in hand)
                {
                    // the launcher is already huge
                    bool launcher = gun.name.StartsWith("w_rpg") || gun.name == "w_smaw" || gun.name == "w_barret";
                    // the pistol is tiny from the top-down camera: it gets a toy-sized boost
                    bool pistol = gun.name == "w_colt1911";
                    gun.localScale = Vector3.one * (launcher ? 1.05f : pistol ? GunScale * 1.3f : GunScale);
                    if (gun.name.EndsWith("_parts")) continue;
                    MeshFilter mf = gun.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var socket = new GameObject("Muzzle");
                    socket.transform.SetParent(gun, false);
                    socket.transform.localPosition = BarrelTip(mf.sharedMesh) + new Vector3(0f, 0f, 0.05f);
                    socket.transform.localRotation = Quaternion.identity;
                }
                AddHandGrenade(hand);
            }

            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            // body and head wear our own soldier material (team glow, see-through in grass); the guns keep the pack's
            Material uniform = Mat("M_Soldier");
            if (uniform != null)
            {
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    if (hand != null && r.transform.IsChildOf(hand)) continue;
                    Material[] mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null || mats[i].name != "TT_Soldiers_material_A") continue;
                        mats[i] = uniform;
                        changed = true;
                    }
                    if (changed) r.sharedMaterials = mats;
                }
            }

            Animator anim = inst.GetComponent<Animator>();
            anim.runtimeAnimatorController = Load<RuntimeAnimatorController>(AnimDir + "/Soldier.controller");
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = false;
            return inst;
        }

        static void BuildSoldier(string prefabName, string[] lookPrefabs, bool isPlayer, int team, string displayName, float hp, Material ring)
        {
            var root = new GameObject(prefabName);
            root.layer = GameLayers.Character;
            var cc = root.AddComponent<CharacterController>();
            cc.radius = 0.46f;
            cc.height = 1.8f;
            cc.center = new Vector3(0f, 0.92f, 0f);
            cc.slopeLimit = 50f;
            cc.stepOffset = 0.4f;
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;

            GameObject pivot = Child("Pivot", root.transform, Vector3.zero);
            Transform hand;
            GameObject[][] looks;
            GameObject model = BuildSoldierModel(lookPrefabs, pivot.transform, out hand, out looks);
            GameObject muzzle = Child("Muzzle", root.transform, new Vector3(0.12f, 1.12f, 1.05f));
            // a filled disc with a thick rim: friend or foe has to read at a glance, also under a fight's worth of effects
            GameObject ringGo = Shape("TeamRing", "Quad", root.transform, new Vector3(0f, 0.07f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 2.25f, ring, false);
            // medic: the heal aura, sized by the game
            GameObject auraGo = Shape("AuraRing", "Quad", root.transform, new Vector3(0f, 0.05f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 9f, Mat("M_Ring_Heal"), false);
            auraGo.SetActive(false);
            // downed: the circle a teammate has to stand in; it fills up while he does
            GameObject reviveRing = Shape("ReviveRing", "Quad", root.transform, new Vector3(0f, 0.09f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * ReviveRules.Radius * 2f, Mat("M_Ring_Revive"), false);
            reviveRing.SetActive(false);
            SetLayerRecursive(root, GameLayers.Character);

            var health = root.AddComponent<Health>();
            health.maxHealth = hp;
            health.team = team;
            // everybody heals by himself: 4 seconds without being hit, then a tenth of the health a second
            health.regenDelay = 4f;
            health.regenPerSecond = hp * 0.1f;
            var targetable = root.AddComponent<Targetable>();
            targetable.team = team;
            targetable.priority = 0;
            targetable.aimHeight = 1f;
            targetable.radius = 0.5f;
            targetable.health = health;

            var motor = root.AddComponent<CharacterMotor>();
            // 26 Dec: slowed twice at the user's word, 15% and then another 25% (it started at 6.4 / 5.2): the map was crossed too fast
            motor.speed = isPlayer ? 4.1f : 3.45f;

            var holder = root.AddComponent<WeaponHolder>();
            holder.muzzle = muzzle.transform;
            holder.ownerRoot = root.transform;
            holder.team = team;

            var flash = AddFlash(root);
            var flashList = new List<Renderer>();
            if (model != null)
            {
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                    if (r is MeshRenderer || r is SkinnedMeshRenderer) flashList.Add(r);
            }
            flash.renderers = flashList.ToArray();

            var visual = root.AddComponent<SoldierVisual>();
            visual.animator = model != null ? model.GetComponent<Animator>() : null;
            visual.pivot = pivot.transform;
            visual.weaponRoot = hand;
            visual.flash = flash;
            visual.teamRing = ringGo.GetComponent<Renderer>();
            visual.auraRing = auraGo.GetComponent<Renderer>();
            visual.reviveRing = reviveRing.GetComponent<Renderer>();
            visual.looks = new SoldierVisual.Look[looks.Length];
            for (int i = 0; i < looks.Length; i++) visual.looks[i] = new SoldierVisual.Look { parts = looks[i] };
            visual.ghostMaterial = Mat("M_Soldier_Ghost");
            AddGear(model, visual);
            if (model != null)
            {
                foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name != "Bip001 Head") continue;
                    visual.head = t;
                    break;
                }
            }

            var soldier = root.AddComponent<Soldier>();
            soldier.team = team;
            soldier.isPlayer = isPlayer;
            soldier.displayName = displayName;
            soldier.startWeapon = Weapon("Rifle");
            soldier.health = health;
            soldier.motor = motor;
            soldier.holder = holder;
            soldier.visual = visual;
            soldier.targetable = targetable;

            if (isPlayer) root.AddComponent<PlayerController>();
            else root.AddComponent<BotController>();

            SavePrefab(root, prefabName);
        }

        static void BuildSoldiers()
        {
            BuildSoldier("Soldier_Player", LookPrefabs("TTS_Camo_Jungle", "TTS_Camo_Jungle_"), true, Teams.Player, "YOU", 1000f, Mat("M_Ring_Player"));
            BuildSoldier("Soldier_Bot", LookPrefabs("TTS_Camo_Digital_Desert", "TTS_Camo_DigiDesert_"), false, Teams.Enemy, "BOT", 700f, Mat("M_Ring_Enemy"));
        }

        // ------------------------------------------------------------------ tank

        static GameObject CopyMeshPart(Transform source, string name, Transform parent, float scale, Material[] fallbackForNull)
        {
            MeshFilter mf = source.GetComponent<MeshFilter>();
            MeshRenderer mr = source.GetComponent<MeshRenderer>();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f); // the pack's vehicles face +X
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            Material[] mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) mats[i] = fallbackForNull[Mathf.Min(i, fallbackForNull.Length - 1)];
                else EnableEmission(mats[i]);
            }
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go;
        }

        static void BuildTank()
        {
            const float S = 3.2f;
            GameObject src = Load<GameObject>(Army + "/Prefabs/Vehicles/Tank/Tank1_Green.prefab");
            if (src == null) return;
            Transform bottom = src.transform.Find("Tank_Bottom_01");
            Transform top = src.transform.Find("Tank_Top_01");
            Transform can = src.transform.Find("Jerrycan");
            Material track = Mat("M_Track"), metal = Mat("M_Metal_Dark");

            var root = new GameObject("Tank");
            root.layer = GameLayers.Vehicle;
            var cc = root.AddComponent<CharacterController>();
            cc.radius = 1.2f;
            cc.height = 2.4f;
            cc.center = new Vector3(0f, 1.22f, 0f);
            cc.slopeLimit = 48f;
            cc.stepOffset = 0.5f;
            cc.skinWidth = 0.05f;
            cc.minMoveDistance = 0f;

            GameObject tilt = Child("Tilt", root.transform, Vector3.zero);
            GameObject hull = Child("Hull", tilt.transform, Vector3.zero);
            CopyMeshPart(bottom, "Bottom", hull.transform, S, new[] { track, metal, metal });
            if (can != null)
            {
                GameObject c = CopyMeshPart(can, "Jerrycan", hull.transform, S * can.localScale.x, new[] { metal });
                c.transform.localPosition = Quaternion.Euler(0f, -90f, 0f) * can.localPosition * S;
            }
            GameObject turret = Child("Turret", tilt.transform, new Vector3(0f, top.localPosition.y * S, 0f));
            CopyMeshPart(top, "Top", turret.transform, S, new[] { metal, metal });
            // barrel tip: the turret mesh reaches about 0.58 forward and its barrel sits ~0.11 above the turret pivot (source units)
            GameObject muzzle = Child("Muzzle", turret.transform, new Vector3(0f, 0.11f * S, 0.6f * S));

            SetLayerRecursive(root, GameLayers.Vehicle);

            var health = root.AddComponent<Health>();
            health.maxHealth = 2500f;
            health.team = Teams.Neutral;
            health.bulletDamageMul = 0.35f;
            health.explosiveDamageMul = 1f;
            var targetable = root.AddComponent<Targetable>();
            targetable.priority = 0;
            targetable.aimHeight = 1.2f;
            targetable.radius = 1.3f;
            targetable.health = health;
            var holder = root.AddComponent<WeaponHolder>();
            holder.muzzle = muzzle.transform;
            holder.ownerRoot = root.transform;
            var flash = AddFlash(root);
            flash.renderers = tilt.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray();
            flash.duration = 0.1f;

            var tank = root.AddComponent<TankController>();
            tank.health = health;
            tank.holder = holder;
            tank.targetable = targetable;
            tank.flash = flash;
            tank.tilt = tilt.transform;
            tank.turret = turret.transform;
            tank.cannon = Weapon("TankCannon");
            tank.displayName = "TANK";
            tank.enterPrompt = "DRIVE";
            tank.barHeight = 3.4f;
            tank.cameraZoom = 1.16f;
            tank.deathExplosion = new ExplosionSpec { radius = 5f, damage = 450f, edgeDamage = 0.3f, force = 14f, carveRadius = 3.6f, carveDepth = 1.5f, vfx = VfxId.ExplosionHuge, vfxScale = 1.1f, sfx = SfxId.ExplosionHuge, shake = 1f, hitStop = 0.08f, flash = 14f };
            SavePrefab(root, "Tank");
        }

        // ------------------------------------------------------------------ dummy, props, bricks, pickup

        static void BuildDummy()
        {
            var root = new GameObject("TargetDummy");
            root.layer = GameLayers.Character;
            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.05f, 0f);
            col.radius = 0.5f;
            col.height = 2.1f;

            Material body = Mat("M_Dummy_Body"), red = Mat("M_Dummy_Red"), white = Mat("M_Dummy_White"), dark = Mat("M_Dummy_Dark");
            Shape("Base", "Cylinder", root.transform, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(1.15f, 0.05f, 1.15f), dark);
            GameObject pivot = Child("Pivot", root.transform, Vector3.zero);
            Shape("Post", "Cylinder", pivot.transform, new Vector3(0f, 0.4f, 0f), Vector3.zero, new Vector3(0.16f, 0.4f, 0.16f), dark);
            Shape("Body", "Capsule", pivot.transform, new Vector3(0f, 1.2f, 0f), Vector3.zero, new Vector3(0.85f, 0.62f, 0.62f), body);
            Shape("Arms", "Capsule", pivot.transform, new Vector3(0f, 1.42f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.2f, 0.72f, 0.2f), body);
            Shape("Head", "Sphere", pivot.transform, new Vector3(0f, 2.05f, 0f), Vector3.zero, new Vector3(0.6f, 0.56f, 0.6f), body);
            Shape("TargetOuter", "Cylinder", pivot.transform, new Vector3(0f, 1.2f, 0.3f), new Vector3(90f, 0f, 0f), new Vector3(0.52f, 0.02f, 0.52f), red);
            Shape("TargetMid", "Cylinder", pivot.transform, new Vector3(0f, 1.2f, 0.315f), new Vector3(90f, 0f, 0f), new Vector3(0.34f, 0.02f, 0.34f), white);
            Shape("TargetCenter", "Cylinder", pivot.transform, new Vector3(0f, 1.2f, 0.33f), new Vector3(90f, 0f, 0f), new Vector3(0.16f, 0.02f, 0.16f), red);
            Shape("Band", "Cylinder", pivot.transform, new Vector3(0f, 2.2f, 0f), Vector3.zero, new Vector3(0.63f, 0.04f, 0.63f), red);

            var labelGo = Child("DpsLabel", root.transform, new Vector3(0f, 3.9f, 0f));
            var label = labelGo.AddComponent<TextMeshPro>();
            label.font = GameFont();
            if (GameFontOutline() != null) label.fontSharedMaterial = GameFontOutline();
            label.fontSize = 4.2f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Hex("FFE27A");
            label.text = "";
            label.rectTransform.sizeDelta = new Vector2(8f, 1.2f);
            SetLayerRecursive(root, GameLayers.Character);

            var health = root.AddComponent<Health>();
            health.maxHealth = 3000f;
            health.team = Teams.Enemy;
            var targetable = root.AddComponent<Targetable>();
            targetable.team = Teams.Enemy;
            targetable.priority = 1;
            targetable.aimHeight = 1.1f;
            targetable.radius = 0.5f;
            targetable.health = health;
            var flash = AddFlash(root);
            flash.renderers = pivot.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray();
            var dummy = root.AddComponent<TargetDummy>();
            dummy.flash = flash;
            dummy.pivot = pivot.transform;
            dummy.targetable = targetable;
            dummy.dpsLabel = label;
            SavePrefab(root, "TargetDummy");
        }

        static GameObject BrickPrefab(string name, Vector3 size, Material mat, Material damaged, BrickKind kind, float hp, float mass)
        {
            var go = new GameObject(name);
            go.layer = GameLayers.Structure;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = Builtin("Cube");
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<BoxCollider>();
            var b = go.AddComponent<Brick>();
            b.maxHp = hp;
            b.mass = mass;
            b.kind = kind;
            b.damagedMaterial = damaged;
            return SavePrefab(go, name);
        }

        static GameObject PropFromPack(string prefabName, string sourcePath, float scale, float hp, float mass, System.Action<DestructibleProp> setup, Material groundRing = null)
        {
            GameObject src = Load<GameObject>(sourcePath);
            if (src == null) return null;
            MeshFilter mf = src.GetComponentInChildren<MeshFilter>();
            MeshRenderer mr = src.GetComponentInChildren<MeshRenderer>();

            var root = new GameObject(prefabName);
            root.layer = GameLayers.Structure;
            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = Vector3.one * scale;
            visual.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = visual.AddComponent<MeshRenderer>();
            r.sharedMaterials = mr.sharedMaterials;
            foreach (Material m in r.sharedMaterials) EnableEmission(m);
            // sit the mesh on the ground whatever its pivot is
            Bounds b = mf.sharedMesh.bounds;
            visual.transform.localPosition = new Vector3(-b.center.x * scale, -b.min.y * scale, -b.center.z * scale);

            var box = root.AddComponent<BoxCollider>();
            box.size = b.size * scale * 0.96f;
            box.center = new Vector3(0f, b.size.y * scale * 0.5f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.4f;
            rb.angularDamping = 1.2f;
            var health = root.AddComponent<Health>();
            health.maxHealth = hp;
            var targetable = root.AddComponent<Targetable>();
            targetable.priority = 2;
            targetable.aimHeight = b.size.y * scale * 0.5f;
            targetable.radius = Mathf.Max(b.size.x, b.size.z) * scale * 0.5f;
            targetable.health = health;
            var flash = AddFlash(root);
            flash.renderers = new Renderer[] { r };
            var prop = root.AddComponent<DestructibleProp>();
            prop.flash = flash;
            setup(prop);
            if (groundRing != null)
            {
                float size = Mathf.Max(b.size.x, b.size.z) * scale * 1.9f;
                Shape("Ring", "Quad", root.transform, new Vector3(0f, 0.07f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * size, groundRing, false);
            }
            SetLayerRecursive(root, GameLayers.Structure);
            return SavePrefab(root, prefabName);
        }

        static void BuildProps()
        {
            // blocks for walls and bunkers
            Vector3 wall = new Vector3(0.96f, 0.6f, 0.66f);
            BrickPrefab("Brick_Light", wall, Mat("M_Brick_Light"), Mat("M_Brick_Light_Damaged"), BrickKind.Concrete, 130f, 12f);
            BrickPrefab("Brick_Mid", wall, Mat("M_Brick_Mid"), Mat("M_Brick_Light_Damaged"), BrickKind.Concrete, 130f, 12f);
            BrickPrefab("Brick_Orange", wall, Mat("M_Brick_Orange"), Mat("M_Brick_Orange_Damaged"), BrickKind.Concrete, 130f, 12f);
            BrickPrefab("Brick_Orange2", wall, Mat("M_Brick_Orange2"), Mat("M_Brick_Orange_Damaged"), BrickKind.Concrete, 130f, 12f);
            BrickPrefab("Brick_Blue", wall, Mat("M_Brick_Blue"), Mat("M_Brick_Blue_Damaged"), BrickKind.Concrete, 130f, 12f);
            BrickPrefab("Brick_Blue2", wall, Mat("M_Brick_Blue2"), Mat("M_Brick_Blue_Damaged"), BrickKind.Concrete, 130f, 12f);
            Vector3 plank = new Vector3(0.86f, 0.86f, 0.86f);
            BrickPrefab("Brick_Wood", plank, Mat("M_Wood"), Mat("M_Wood_Damaged"), BrickKind.Wood, 70f, 6f);
            BrickPrefab("Brick_Wood2", plank, Mat("M_Wood2"), Mat("M_Wood_Damaged"), BrickKind.Wood, 70f, 6f);

            // explosive barrel
            {
                var root = new GameObject("Barrel_Explosive");
                root.layer = GameLayers.Structure;
                var visual = Child("Visual", root.transform, Vector3.zero);
                Shape("Body", "Cylinder", visual.transform, new Vector3(0f, 0.6f, 0f), Vector3.zero, new Vector3(0.82f, 0.6f, 0.82f), Mat("M_Barrel_Red"));
                Shape("BandLow", "Cylinder", visual.transform, new Vector3(0f, 0.33f, 0f), Vector3.zero, new Vector3(0.87f, 0.05f, 0.87f), Mat("M_Barrel_Band"));
                Shape("BandHigh", "Cylinder", visual.transform, new Vector3(0f, 0.87f, 0f), Vector3.zero, new Vector3(0.87f, 0.05f, 0.87f), Mat("M_Barrel_Band"));
                Shape("Cap", "Cylinder", visual.transform, new Vector3(0f, 1.2f, 0f), Vector3.zero, new Vector3(0.5f, 0.02f, 0.5f), Mat("M_Barrel_Cap"));
                var box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(0.78f, 1.2f, 0.78f);
                box.center = new Vector3(0f, 0.6f, 0f);
                var rb = root.AddComponent<Rigidbody>();
                rb.mass = 30f;
                rb.linearDamping = 0.4f;
                rb.angularDamping = 1.5f;
                var health = root.AddComponent<Health>();
                health.maxHealth = 150f;
                var targetable = root.AddComponent<Targetable>();
                targetable.priority = 2;
                targetable.aimHeight = 0.6f;
                targetable.radius = 0.45f;
                targetable.health = health;
                var flash = AddFlash(root);
                flash.renderers = visual.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray();
                var prop = root.AddComponent<DestructibleProp>();
                prop.flash = flash;
                prop.breakVfx = VfxId.GibsMetal;
                prop.breakSfx = SfxId.CrateBreak;
                prop.explodes = true;
                prop.fuseHealth = 0.65f;
                prop.fuseTime = 1.2f;
                prop.explosion = new ExplosionSpec { radius = 3.4f, damage = 380f, edgeDamage = 0.35f, force = 11f, carveRadius = 2.7f, carveDepth = 1.15f, vfx = VfxId.ExplosionBig, vfxScale = 1f, sfx = SfxId.ExplosionBig, shake = 0.6f, hitStop = 0.03f, flash = 10f };
                SetLayerRecursive(root, GameLayers.Structure);
                SavePrefab(root, "Barrel_Explosive");
            }

            PropFromPack("Crate_Wood", Army + "/Prefabs/Buildings/box.prefab", 2f, 140f, 14f, p =>
            {
                p.breakVfx = VfxId.GibsWood;
                p.breakSfx = SfxId.CrateBreak;
                p.dropsAmmo = true;
            });
            // loot crate: break it for a random weapon (yellow ring on the ground marks it)
            PropFromPack("Crate_Supply", Army + "/Prefabs/Buildings/ammo_crate.prefab", 2.1f, 260f, 22f, p =>
            {
                p.breakVfx = VfxId.GibsWood;
                p.breakSfx = SfxId.CrateBreak;
                p.breakVfxScale = 1.3f;
                p.dropsLoot = true;
            }, Mat("M_Ring_Neutral"));
        }

        static void BuildPickup()
        {
            var root = new GameObject("WeaponPickup");
            root.layer = GameLayers.Pickup;
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 1.05f;
            trigger.center = new Vector3(0f, 0.7f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            GameObject modelRoot = Child("ModelRoot", root.transform, new Vector3(0f, 0.75f, 0f));
            GameObject ring = Shape("Ring", "Quad", root.transform, new Vector3(0f, 0.08f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 1.9f, Mat("M_Pickup_Ring"), false);
            GameObject glow = Shape("Glow", "Quad", root.transform, new Vector3(0f, 0.1f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 2.6f, Mat("M_Pickup_Glow"), false);

            var labelGo = Child("Label", root.transform, new Vector3(0f, 1.85f, 0f));
            var label = labelGo.AddComponent<TextMeshPro>();
            label.font = GameFont();
            if (GameFontOutline() != null) label.fontSharedMaterial = GameFontOutline();
            label.fontSize = 3.6f;
            label.alignment = TextAlignmentOptions.Center;
            label.text = "WEAPON";
            label.rectTransform.sizeDelta = new Vector2(8f, 1f);

            var pickup = root.AddComponent<WeaponPickup>();
            // how many attacks are in the gun, right over its name
            AddAmmoTag(pickup, labelGo.transform);
            SetLayerRecursive(root, GameLayers.Pickup);
            pickup.modelRoot = modelRoot.transform;
            pickup.ring = ring.GetComponent<Renderer>();
            pickup.glow = glow.GetComponent<Renderer>();
            pickup.label = label;
            pickup.beam = AddBeam(root);
            SetLayerRecursive(root, GameLayers.Pickup);
            SavePrefab(root, "WeaponPickup");
        }
    }
}
