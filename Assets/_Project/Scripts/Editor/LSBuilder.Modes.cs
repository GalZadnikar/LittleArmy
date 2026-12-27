using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Third-round content: the helicopter, ammo boxes, the bomb, more guns, and the three extra game-mode scenes
    /// (flood royale, bunker buster, buried loot).
    /// </summary>
    public static partial class LSBuilder
    {
        public const string MeshDir = Root + "/Art/Meshes";

        // ------------------------------------------------------------------ textures + materials

        static void BuildModeTextures()
        {
            // X that marks buried loot
            MakeTexture(TexDir + "/XMark.png", 128, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Min(Mathf.Abs(u - v), Mathf.Abs(u + v)) * 0.7071f;
                float bar = Mathf.Min(AA(0.16f - a, 128), AA(0.9f - r, 128));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(bar));
            }, false, Vector4.zero);
            // HUD: bomb icon
            MakeTexture(UiDir + "/Bomb.png", 128, (u, v) =>
            {
                float body = AA(0.62f - Mathf.Sqrt(u * u + (v + 0.2f) * (v + 0.2f)), 128);
                float neck = Mathf.Min(AA(0.17f - Mathf.Abs(u), 128), Mathf.Min(AA(v - 0.3f, 128), AA(0.62f - v, 128)));
                float fx = u - 0.22f, fy = v - 0.72f;
                float spark = AA(0.13f - Mathf.Sqrt(fx * fx + fy * fy), 128);
                float fuse = Mathf.Min(AA(0.045f - Mathf.Abs((u - 0.1f) - (v - 0.6f)) * 0.7071f, 128), Mathf.Min(AA(u, 128), AA(0.24f - u, 128)));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(Mathf.Max(body, neck), Mathf.Max(spark, fuse))));
            }, true, Vector4.zero);
        }

        static void BuildModeMaterials()
        {
            OverlayMat("M_XMark", Hex("FFD24A", 0.95f), Tex("XMark"), false, false);
            OverlayMat("M_Ring_Ammo", Hex("FF9A2E", 0.95f), Tex("RingSoft"), false, false);
            OverlayMat("M_Heli_Shade", new Color(0f, 0f, 0f, 0.3f), Tex("DiscSoft"), false, false);

            var fog = new Material(Shader.Find("LittleSoilders/FogOfWar"));
            fog.name = "M_FogOfWar";
            CreateOrReplace(fog, MatDir + "/M_FogOfWar.mat");
            EnsureFogFeature(Mat("M_FogOfWar"));
            Lit("M_Ammo_Box", Hex("5E7A3A"), 0.25f, false);
            Lit("M_Ammo_Stripe", Hex("FFC83D"), 0.25f, true);
            Lit("M_Core_Body", Hex("4A4F59"), 0.4f, true);
            Lit("M_Core_Orb", Hex("FFFFFF"), 0.6f, true);
            Lit("M_Dynamite", Hex("D8402F"), 0.3f, false);
        }

        /// <summary>
        /// The fog of war is one full-screen pass. URP only runs such a pass when it is listed on the renderer asset,
        /// so add our FogOfWarFeature to every renderer the project's quality levels use (once; later builds only refresh the material).
        /// </summary>
        static void EnsureFogFeature(Material material)
        {
            var pipelines = new List<UnityEngine.Rendering.RenderPipelineAsset>();
            if (UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline != null) pipelines.Add(UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline);
            for (int q = 0; q < QualitySettings.count; q++)
            {
                UnityEngine.Rendering.RenderPipelineAsset a = QualitySettings.GetRenderPipelineAssetAt(q);
                if (a != null && !pipelines.Contains(a)) pipelines.Add(a);
            }
            foreach (UnityEngine.Rendering.RenderPipelineAsset pipeline in pipelines)
            {
                SerializedProperty list = new SerializedObject(pipeline).FindProperty("m_RendererDataList");
                if (list == null) continue;
                for (int i = 0; i < list.arraySize; i++)
                {
                    var data = list.GetArrayElementAtIndex(i).objectReferenceValue as UnityEngine.Rendering.Universal.ScriptableRendererData;
                    if (data == null) continue;
                    FogOfWarFeature feature = data.rendererFeatures.OfType<FogOfWarFeature>().FirstOrDefault();
                    if (feature == null)
                    {
                        feature = ScriptableObject.CreateInstance<FogOfWarFeature>();
                        feature.name = "FogOfWar";
                        AssetDatabase.AddObjectToAsset(feature, data);
                        string guid;
                        long localId;
                        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out guid, out localId);
                        var so = new SerializedObject(data);
                        SerializedProperty features = so.FindProperty("m_RendererFeatures");
                        SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
                        features.arraySize++;
                        features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
                        map.arraySize++;
                        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                    feature.material = material;
                    EditorUtility.SetDirty(feature);
                    EditorUtility.SetDirty(data);
                }
            }
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ projectiles

        static void BuildExtraProjectiles()
        {
            Material tracer = Mat("M_Tracer");
            // (the sniper round is made with the other tracers in BuildBullets)
            // the bomb: a stick of dynamite
            {
                GameObject marker = Prefab("LandingMarker");
                var go = new GameObject("P_Dynamite");
                var p = go.AddComponent<Projectile>();
                var model = new GameObject("Model");
                model.transform.SetParent(go.transform, false);
                Shape("Stick", "Cylinder", model.transform, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.2f, 0.34f, 0.2f), Mat("M_Dynamite"));
                Shape("Cap", "Cylinder", model.transform, new Vector3(0f, 0f, 0.36f), new Vector3(90f, 0f, 0f), new Vector3(0.08f, 0.05f, 0.08f), Mat("M_Metal_Dark"));
                GameObject glow = Shape("Glow", "Quad", model.transform, new Vector3(0f, 0f, 0.45f), new Vector3(90f, 0f, 0f), Vector3.one * 0.8f, Mat("M_Glow"), false);
                p.model = model;
                p.tintRenderers = new Renderer[] { glow.GetComponent<Renderer>() };
                p.glow = 1.4f;
                p.trail = AddTrail(go, 0.3f, 0.18f, tracer);
                p.spin = 540f;
                p.landingMarkerPrefab = marker;
                p.lingerAfterHit = 0.3f;
                SavePrefab(go, "P_Dynamite");
            }
        }

        // ------------------------------------------------------------------ weapons

        static void BuildExtraWeapons()
        {
            GameObject sniper = Prefab("P_SniperBullet"), grenade = Prefab("P_Grenade"), dynamite = Prefab("P_Dynamite");

            MakeWeapon("SMG", w =>
            {
                w.displayName = "SMG"; w.tier = 2; w.tierColor = Hex("3DDBC4"); w.kind = FireKind.Bullet; w.handModel = "w_p90"; w.animSet = 0; w.heavy = false;
                w.damage = 38f; w.pellets = 1; w.burstCount = 8; w.burstInterval = 0.05f; w.spreadDeg = 8f; w.evenSpread = false;
                w.projectileSpeed = 27f; w.speedJitter = 0f; w.projectileRadius = 0.12f; w.range = 6.5f; w.cooldown = 0.12f;
                Crit(w, 0.07f, 1.7f);
                w.ammoMax = 4; w.reloadTime = 0.8f; w.reserveShots = 20; w.pierce = 0; w.pierceDamageMul = 1f; w.hitVfx = VfxId.HitBullet;
                Magazine(w, 21, 0.075f, 1.1f, 24f);
                // a stream that follows the target at once: 32 rounds in a second and a half, then the quickest reload
                w.automatic = true; w.aimTurnSpeed = 0f; w.homing = 55f;
                w.knockback = 0.4f; w.chipRadius = 0.35f; w.chipDepth = 0.08f; w.structureDamageMul = 0.7f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleSmall; w.muzzleScale = 0.65f; w.fireSfx = SfxId.ShotSmg; w.firePitch = 1f; w.fireVolume = 0.9f;
                w.cameraKick = 0.035f; w.cameraShake = 0.03f; w.recoil = 0.08f; w.moveSpeedMul = 1.08f; w.aimWidth = 0.85f;
                // run and spray: four quick bursts and the fastest reload, but past half its range the rounds lose bite
                Feel(w, 0.5f, 0.6f, VfxId.None, 1f, 0.65f, VfxId.None, 1f, 0f, 0.02f);
            }, w => { w.projectilePrefab = Prefab("P_SmgBullet"); w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.Casing; w.backBlastVfx = VfxId.None; w.muzzleLight = 1.8f; });

            MakeWeapon("Sniper", w =>
            {
                w.displayName = "Sniper"; w.tier = 3; w.tierColor = Hex("9B7BFF"); w.kind = FireKind.Bullet; w.handModel = "w_barret"; w.animSet = 0; w.heavy = false;
                w.damage = 460f; w.pellets = 1; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 0f; w.evenSpread = false;
                w.projectileSpeed = 50f; w.speedJitter = 0f; w.projectileRadius = 0.18f; w.range = 15f; w.cooldown = 0.8f;
                Crit(w, 0.15f, 1.5f);
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 25f;
                w.ammoMax = 2; w.reloadTime = 2.1f; w.reserveShots = 8; w.pierce = 3; w.pierceDamageMul = 0.85f; w.hitVfx = VfxId.HitBlue;
                Magazine(w, 4, 0.85f, 2.2f, 20f);
                // the gun you feel: whoever is hit is thrown back a good step, and the shot shoves the shooter back too
                w.knockback = 9f; w.chipRadius = 0.65f; w.chipDepth = 0.18f; w.structureDamageMul = 2.4f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleHeavy; w.muzzleScale = 1.35f; w.fireSfx = SfxId.ShotSniper; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0.8f; w.cameraShake = 0.24f; w.recoil = 4.4f; w.moveSpeedMul = 0.9f; w.aimWidth = 0.26f;
                // the only gun that gets stronger with distance: up to +30 % at the end of its range. A hit stops the game for a blink,
                // a ring of air bursts from the barrel and another one where the round lands
                Feel(w, 0.35f, 1.3f, VfxId.ShockRing, 0.9f, 1.15f, VfxId.ShockRing, 0.8f, 0.08f, 0.34f);
            }, w => { w.projectilePrefab = sniper; w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.Casing; w.backBlastVfx = VfxId.None; w.muzzleLight = 4f; });

            MakeWeapon("Minigun", w =>
            {
                w.displayName = "Minigun"; w.tier = 4; w.tierColor = Hex("FF8A3D"); w.kind = FireKind.Bullet; w.handModel = "w_pkm"; w.animSet = 0; w.heavy = true;
                w.damage = 34f; w.pellets = 1; w.burstCount = 22; w.burstInterval = 0.04f; w.spreadDeg = 10f; w.evenSpread = false;
                w.projectileSpeed = 32f; w.speedJitter = 0f; w.projectileRadius = 0.13f; w.range = 8.5f; w.cooldown = 0.4f;
                Crit(w, 0.05f, 1.7f);
                // a hose: it fires for as long as it is held, but it is heavy to swing around
                w.automatic = true; w.aimTurnSpeed = 170f; w.homing = 25f;
                w.ammoMax = 2; w.reloadTime = 3.2f; w.reserveShots = 6; w.pierce = 0; w.pierceDamageMul = 1f; w.hitVfx = VfxId.HitBullet;
                Magazine(w, 44, 0.045f, 2.8f, 20f);
                w.knockback = 0.7f; w.chipRadius = 0.5f; w.chipDepth = 0.14f; w.structureDamageMul = 1.6f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleRifle; w.muzzleScale = 0.85f; w.fireSfx = SfxId.ShotMinigun; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0.05f; w.cameraShake = 0.06f; w.recoil = 0.1f; w.moveSpeedMul = 0.68f; w.aimWidth = 1f;
                // a hose: 22 rounds a burst (700 damage if all of it lands), wide, slow to carry and slow to reload
                Feel(w, 0.6f, 0.75f, VfxId.None, 1f, 0.6f, VfxId.None, 1f, 0f, 0.02f);
            }, w => { w.projectilePrefab = Prefab("P_MiniBullet"); w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.Casing; w.backBlastVfx = VfxId.None; w.muzzleLight = 2.6f; });

            MakeWeapon("ClusterLauncher", w =>
            {
                w.displayName = "Cluster"; w.tier = 4; w.tierColor = Hex("FF5A5A"); w.kind = FireKind.Lob; w.handModel = "w_smaw"; w.animSet = 1; w.heavy = true;
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 0f;
                w.damage = 0f; w.pellets = 4; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 0f; w.evenSpread = false;
                w.projectileSpeed = 12f; w.projectileRadius = 0.2f; w.range = 9.5f; w.cooldown = 0.6f;
                w.ammoMax = 1; w.reloadTime = 4f; w.reserveShots = 4; w.pierce = 0;
                w.knockback = 0f; w.chipRadius = 0f; w.chipDepth = 0f; w.structureDamageMul = 1f; w.explosive = true;
                w.explosion = new ExplosionSpec { radius = 2.3f, damage = 190f, edgeDamage = 0.4f, force = 7f, carveRadius = 1.8f, carveDepth = 0.75f, vfx = VfxId.ExplosionSmall, vfxScale = 1.2f, sfx = SfxId.ExplosionSmall, shake = 0.3f, hitStop = 0.015f, flash = 6f };
                w.lobHeight = 5.2f; w.lobMinTime = 0.6f; w.lobMaxTime = 1.1f; w.lobScatter = 2.4f;
                w.muzzleVfx = VfxId.MuzzleGrenade; w.muzzleScale = 1.1f; w.fireSfx = SfxId.ShotGrenade; w.firePitch = 0.85f; w.fireVolume = 1f;
                w.cameraKick = 0.4f; w.cameraShake = 0.18f; w.recoil = 2.4f; w.moveSpeedMul = 0.75f; w.aimWidth = 0.6f;
                Feel(w, 1f, 1f, VfxId.MuzzleSmoke, 1.2f, 1f, VfxId.None, 1f, 0f, 0f);
            }, w => { w.projectilePrefab = grenade; w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.None; w.backBlastVfx = VfxId.BackBlast; w.muzzleLight = 3f; });

            // the helicopter's nose gun: a stream that is walked over the ground with the aim stick
            MakeWeapon("HeliGun", w =>
            {
                w.displayName = "Nose Gun"; w.tier = 3; w.tierColor = Hex("7FD0FF"); w.kind = FireKind.Bullet; w.handModel = ""; w.animSet = 0; w.heavy = false;
                // 26 Dec, late: 34 damage, 11 m and 0.8 s a bar cleared the map, and it outranged nearly every gun that could shoot back.
                // Now a full stream (four bars) is about one soldier, and whoever holds a rifle can answer. (22 and 1.2 s were weaker than a rifle.)
                w.damage = 26f; w.pellets = 1; w.burstCount = 8; w.burstInterval = 0.055f; w.spreadDeg = 4.5f; w.evenSpread = false;
                w.projectileSpeed = 60f; w.projectileRadius = 0.14f; w.range = 8.5f; w.cooldown = 0.2f;
                w.ammoMax = 4; w.reloadTime = 1f; w.reserveShots = 0; w.pierce = 0;
                w.automatic = true; w.aimTurnSpeed = 220f; w.homing = 0f;
                w.knockback = 0.8f; w.chipRadius = 0.55f; w.chipDepth = 0.14f; w.structureDamageMul = 1.3f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleRifle; w.muzzleScale = 1.3f; w.fireSfx = SfxId.ShotMachineGun; w.firePitch = 1.08f; w.fireVolume = 1f;
                w.cameraKick = 0.03f; w.cameraShake = 0.035f; w.recoil = 0f; w.moveSpeedMul = 1f; w.aimWidth = 0.8f;
                // every round throws up a column of dust where it lands, so a pass leaves a line across the ground
                Feel(w, 1f, 1f, VfxId.None, 1f, 1.3f, VfxId.None, 1f, 0f, 0.02f);
            }, w => { w.projectilePrefab = Prefab("P_HeliBullet"); w.pickupModel = null; w.casingVfx = VfxId.Casing; w.backBlastVfx = VfxId.None; w.muzzleLight = 3f; });

            // the bomb every fighter can throw when it is charged (scenes that set GameManager.superWeapon)
            MakeWeapon("Dynamite", w =>
            {
                w.displayName = "Dynamite"; w.tier = 3; w.tierColor = Hex("FF7A3D"); w.kind = FireKind.Lob; w.handModel = ""; w.animSet = 0; w.heavy = false;
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 0f;
                w.damage = 0f; w.pellets = 1; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 0f; w.evenSpread = false;
                w.projectileSpeed = 12f; w.projectileRadius = 0.2f; w.range = 8.5f; w.cooldown = 0.3f;
                w.ammoMax = 1; w.reloadTime = 1f; w.reserveShots = 0; w.pierce = 0;
                w.knockback = 0f; w.chipRadius = 0f; w.chipDepth = 0f; w.structureDamageMul = 1f; w.explosive = true;
                w.explosion = new ExplosionSpec { radius = 3f, damage = 320f, edgeDamage = 0.4f, force = 9f, carveRadius = 2.6f, carveDepth = 1.15f, vfx = VfxId.ExplosionMedium, vfxScale = 1.1f, sfx = SfxId.ExplosionSmall, shake = 0.45f, hitStop = 0.03f, flash = 8f };
                w.lobHeight = 4f; w.lobMinTime = 0.5f; w.lobMaxTime = 0.95f; w.lobScatter = 1.2f;
                w.muzzleVfx = VfxId.None; w.muzzleScale = 1f; w.fireSfx = SfxId.ShotGrenade; w.firePitch = 1.2f; w.fireVolume = 0.9f;
                w.cameraKick = 0f; w.cameraShake = 0f; w.recoil = 0f; w.moveSpeedMul = 1f; w.aimWidth = 0.5f;
                Feel(w, 1f, 1f, VfxId.None, 1f, 1f, VfxId.None, 1f, 0f, 0f);
            }, w => { w.projectilePrefab = dynamite; w.pickupModel = null; w.casingVfx = VfxId.None; w.backBlastVfx = VfxId.None; w.muzzleLight = 0f; });
        }

        // ------------------------------------------------------------------ helicopter

        /// <summary>
        /// The pack's helicopter is one mesh, so the rotors could not spin. This cuts it into its loose pieces and
        /// returns the body, the main rotor and the tail rotor blades as separate meshes (rotors centered on their hubs).
        /// </summary>
        static void SplitHelicopter(Mesh src, out Mesh body, out Mesh rotor, out Vector3 rotorPivot, out Mesh tail, out Vector3 tailPivot)
        {
            Vector3[] v = src.vertices;
            int[] t = src.triangles;
            int n = v.Length;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            System.Func<int, int> find = null;
            find = x =>
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            };
            // vertices at the same position belong together (the mesh is split along UV seams)
            var byPosition = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < n; i++)
            {
                var key = new Vector3Int(Mathf.RoundToInt(v[i].x * 2000f), Mathf.RoundToInt(v[i].y * 2000f), Mathf.RoundToInt(v[i].z * 2000f));
                int other;
                if (byPosition.TryGetValue(key, out other)) parent[find(i)] = find(other);
                else byPosition[key] = i;
            }
            for (int k = 0; k < t.Length; k += 3)
            {
                int a = find(t[k]);
                parent[find(t[k + 1])] = a;
                parent[find(t[k + 2])] = a;
            }

            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < n; i++)
            {
                int r = find(i);
                Bounds b;
                if (!bounds.TryGetValue(r, out b)) b = new Bounds(v[i], Vector3.zero);
                b.Encapsulate(v[i]);
                bounds[r] = b;
            }

            Bounds all = src.bounds;
            var rotorParts = new HashSet<int>();
            var tailParts = new HashSet<int>();
            Vector3 rotorSum = Vector3.zero, tailSum = Vector3.zero;
            foreach (var kv in bounds)
            {
                Bounds b = kv.Value;
                // main rotor: wide and flat. Tail blades: paper-thin pieces at the tail end (the nose is +X).
                if (b.size.x > all.size.x * 0.6f && b.size.z > all.size.z * 0.8f && b.size.y < all.size.y * 0.2f)
                {
                    rotorParts.Add(kv.Key);
                    rotorSum += b.center;
                }
                else if (b.center.x < all.min.x + all.size.x * 0.2f && b.size.z < all.size.z * 0.02f)
                {
                    tailParts.Add(kv.Key);
                    tailSum += b.center;
                }
            }
            rotorPivot = rotorParts.Count > 0 ? rotorSum / rotorParts.Count : new Vector3(0f, all.max.y, 0f);
            tailPivot = tailParts.Count > 0 ? tailSum / tailParts.Count : new Vector3(all.min.x, all.center.y, 0f);

            body = Extract(src, v, t, find, r => !rotorParts.Contains(r) && !tailParts.Contains(r), Vector3.zero, "Heli_Body");
            rotor = Extract(src, v, t, find, r => rotorParts.Contains(r), rotorPivot, "Heli_Rotor");
            tail = Extract(src, v, t, find, r => tailParts.Contains(r), tailPivot, "Heli_TailRotor");
        }

        static Mesh Extract(Mesh src, Vector3[] v, int[] t, System.Func<int, int> find, System.Func<int, bool> keep, Vector3 pivot, string name)
        {
            Vector3[] normals = src.normals;
            Vector2[] uv = src.uv;
            var map = new Dictionary<int, int>();
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int k = 0; k < t.Length; k += 3)
            {
                if (!keep(find(t[k]))) continue;
                for (int c = 0; c < 3; c++)
                {
                    int old = t[k + c], now;
                    if (!map.TryGetValue(old, out now))
                    {
                        now = verts.Count;
                        map[old] = now;
                        verts.Add(v[old] - pivot);
                        norms.Add(normals != null && normals.Length == v.Length ? normals[old] : Vector3.up);
                        uvs.Add(uv != null && uv.Length == v.Length ? uv[old] : Vector2.zero);
                    }
                    tris.Add(now);
                }
            }
            var mesh = new Mesh();
            mesh.name = name;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            System.IO.Directory.CreateDirectory(MeshDir);
            return CreateOrReplace(mesh, MeshDir + "/" + name + ".asset");
        }

        static GameObject MeshPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static void BuildHelicopter()
        {
            const float S = 3.4f;
            GameObject src = Load<GameObject>(Army + "/Prefabs/Airplanes/Helicopter_Green.prefab");
            if (src == null) return;
            MeshFilter srcFilter = src.GetComponentInChildren<MeshFilter>();
            MeshRenderer srcRenderer = src.GetComponentInChildren<MeshRenderer>();
            if (srcFilter == null || srcFilter.sharedMesh == null) return;
            Material mat = srcRenderer != null ? srcRenderer.sharedMaterial : Mat("M_Metal_Dark");
            if (mat != null) EnableEmission(mat);

            Mesh body, rotor, tail;
            Vector3 rotorPivot, tailPivot;
            SplitHelicopter(srcFilter.sharedMesh, out body, out rotor, out rotorPivot, out tail, out tailPivot);

            var root = new GameObject("Helicopter");
            root.layer = GameLayers.Vehicle;
            GameObject tilt = Child("Tilt", root.transform, Vector3.zero);
            // the model's nose points along +X; turn it to our forward (+Z)
            GameObject model = Child("Model", tilt.transform, Vector3.zero);
            model.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            model.transform.localScale = Vector3.one * S;
            MeshPart("Body", model.transform, body, mat, Vector3.zero);
            GameObject mainRotor = MeshPart("MainRotor", model.transform, rotor, mat, rotorPivot);
            GameObject tailRotor = MeshPart("TailRotor", model.transform, tail, mat, tailPivot);
            Bounds b = srcFilter.sharedMesh.bounds;
            // nose gun: a little under the nose
            GameObject muzzle = Child("Muzzle", tilt.transform, new Vector3(0f, b.min.y * S + 0.25f * S, b.max.x * S + 0.1f));

            // flat blob on the ground under it: shows where it is while it flies
            GameObject marker = Child("GroundMarker", root.transform, new Vector3(0f, 0.06f, 0f));
            Shape("Shade", "Quad", marker.transform, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 4.6f, Mat("M_Heli_Shade"), false);
            Shape("Ring", "Quad", marker.transform, new Vector3(0f, 0.01f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 3.4f, Mat("M_Ring_Player"), false);
            marker.SetActive(false);

            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, b.center.y * S, b.center.x * S);
            box.size = new Vector3(0.5f * S, b.size.y * S * 0.9f, b.size.x * S * 0.85f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            SetLayerRecursive(root, GameLayers.Vehicle);

            var health = root.AddComponent<Health>();
            // 26 Dec: 900, was 1500
            health.maxHealth = 900f;
            health.team = Teams.Neutral;
            health.bulletDamageMul = 0.7f;
            health.explosiveDamageMul = 1f;
            var targetable = root.AddComponent<Targetable>();
            targetable.priority = 0;
            targetable.aimHeight = b.center.y * S;
            targetable.radius = 1.4f;
            targetable.health = health;
            var holder = root.AddComponent<WeaponHolder>();
            holder.muzzle = muzzle.transform;
            holder.ownerRoot = root.transform;
            var flash = AddFlash(root);
            flash.renderers = tilt.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray();
            flash.duration = 0.1f;

            var heli = root.AddComponent<HelicopterController>();
            heli.health = health;
            heli.holder = holder;
            heli.targetable = targetable;
            heli.flash = flash;
            heli.tilt = tilt.transform;
            heli.mainRotor = mainRotor.transform;
            heli.tailRotor = tailRotor.transform;
            heli.groundMarker = marker.transform;
            heli.gun = Weapon("HeliGun");
            heli.displayName = "HELI";
            heli.enterPrompt = "FLY";
            heli.enterRange = 3.8f;
            heli.respawnDelay = 12f;
            heli.barHeight = 3.6f;
            heli.cameraZoom = 1.3f;
            // 27 Dec, the user: "helicopter moves too fast" (it was 9.5 m/s; a soldier runs 4.1)
            heli.maxSpeed = 6f;
            heli.acceleration = 9f;
            // where the wreck comes down: the biggest blast in the game, then a string of smaller ones around it
            heli.deathExplosion = new ExplosionSpec { radius = 5.2f, damage = 420f, edgeDamage = 0.3f, force = 15f, carveRadius = 3.8f, carveDepth = 1.45f, vfx = VfxId.ExplosionHuge, vfxScale = 1.15f, sfx = SfxId.ExplosionHuge, shake = 1f, hitStop = 0.07f, flash = 16f };
            heli.secondaryExplosion = new ExplosionSpec { radius = 2.3f, damage = 130f, edgeDamage = 0.4f, force = 7f, carveRadius = 1.5f, carveDepth = 0.6f, vfx = VfxId.ExplosionMedium, vfxScale = 1f, sfx = SfxId.ExplosionSmall, shake = 0.3f, hitStop = 0f, flash = 7f };
            heli.secondaryBlasts = 4;
            heli.burnTime = 7f;
            SavePrefab(root, "Helicopter");
        }

        // ------------------------------------------------------------------ pickups + mode props

        static void BuildAmmoPickup()
        {
            var root = new GameObject("AmmoPickup");
            root.layer = GameLayers.Pickup;
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 1f;
            trigger.center = new Vector3(0f, 0.6f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            GameObject visuals = Child("Visuals", root.transform, Vector3.zero);
            GameObject model = Child("Model", visuals.transform, new Vector3(0f, 0.55f, 0f));
            Shape("Box", "Cube", model.transform, Vector3.zero, Vector3.zero, new Vector3(0.78f, 0.44f, 0.5f), Mat("M_Ammo_Box"));
            Shape("Stripe", "Cube", model.transform, new Vector3(0f, 0.02f, 0f), Vector3.zero, new Vector3(0.2f, 0.47f, 0.53f), Mat("M_Ammo_Stripe"));
            Shape("Lid", "Cube", model.transform, new Vector3(0f, 0.24f, 0f), Vector3.zero, new Vector3(0.84f, 0.07f, 0.56f), Mat("M_Metal_Dark"));
            Shape("Ring", "Quad", visuals.transform, new Vector3(0f, 0.08f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 1.7f, Mat("M_Ring_Ammo"), false);

            var labelGo = Child("Label", visuals.transform, new Vector3(0f, 1.5f, 0f));
            var label = labelGo.AddComponent<TextMeshPro>();
            label.font = GameFont();
            if (GameFontOutline() != null) label.fontSharedMaterial = GameFontOutline();
            label.fontSize = 3.2f;
            label.alignment = TextAlignmentOptions.Center;
            label.text = "AMMO";
            label.color = Hex("FFB040");
            label.rectTransform.sizeDelta = new Vector2(8f, 1f);
            SetLayerRecursive(root, GameLayers.Pickup);

            var ammo = root.AddComponent<AmmoPickup>();
            ammo.model = model.transform;
            ammo.visuals = visuals;
            ammo.label = label;
            SavePrefab(root, "AmmoPickup");
        }

        static void BuildModeProps()
        {
            // bunker core: the thing the attackers have to destroy
            {
                var root = new GameObject("BunkerCore");
                root.layer = GameLayers.Structure;
                GameObject visual = Child("Visual", root.transform, Vector3.zero);
                Shape("Base", "Cylinder", visual.transform, new Vector3(0f, 0.25f, 0f), Vector3.zero, new Vector3(2.4f, 0.25f, 2.4f), Mat("M_Core_Body"));
                Shape("Column", "Cylinder", visual.transform, new Vector3(0f, 1.1f, 0f), Vector3.zero, new Vector3(1.1f, 0.6f, 1.1f), Mat("M_Core_Body"));
                Shape("Antenna", "Cylinder", visual.transform, new Vector3(0f, 3.3f, 0f), Vector3.zero, new Vector3(0.08f, 0.6f, 0.08f), Mat("M_Core_Body"));
                GameObject orb = Shape("Orb", "Sphere", root.transform, new Vector3(0f, 2.2f, 0f), Vector3.zero, Vector3.one * 1.35f, Mat("M_Core_Orb"));
                GameObject band = Shape("Band", "Cylinder", root.transform, new Vector3(0f, 0.56f, 0f), Vector3.zero, new Vector3(2.5f, 0.06f, 2.5f), Mat("M_Core_Orb"));
                var col = root.AddComponent<CapsuleCollider>();
                col.radius = 1.15f;
                col.height = 3f;
                col.center = new Vector3(0f, 1.5f, 0f);
                SetLayerRecursive(root, GameLayers.Structure);

                var health = root.AddComponent<Health>();
                // blasts open the bunker, bullets kill the core: lobbing grenades over the wall is not enough
                health.maxHealth = 4500f;
                health.explosiveDamageMul = 0.35f;
                var targetable = root.AddComponent<Targetable>();
                targetable.priority = 0;
                targetable.aimHeight = 1.4f;
                targetable.radius = 1.15f;
                targetable.health = health;
                var flash = AddFlash(root);
                flash.renderers = visual.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray();
                var core = root.AddComponent<BunkerCore>();
                core.health = health;
                core.targetable = targetable;
                core.flash = flash;
                core.teamRenderers = new Renderer[] { orb.GetComponent<Renderer>(), band.GetComponent<Renderer>() };
                core.deathExplosion = new ExplosionSpec { radius = 5f, damage = 300f, edgeDamage = 0.3f, force = 13f, carveRadius = 3.2f, carveDepth = 1.2f, vfx = VfxId.ExplosionHuge, vfxScale = 1.1f, sfx = SfxId.ExplosionHuge, shake = 1f, hitStop = 0.1f, flash = 14f };
                SavePrefab(root, "BunkerCore");
            }
            // buried loot: an X on the ground, the gun is underneath
            {
                var root = new GameObject("BuriedCache");
                GameObject marker = Shape("Marker", "Quad", root.transform, new Vector3(0f, 0.07f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 1.5f, Mat("M_XMark"), false);
                var cache = root.AddComponent<BuriedCache>();
                cache.marker = marker.transform;
                SavePrefab(root, "BuriedCache");
            }
        }

        // ------------------------------------------------------------------ scene helpers

        struct SceneRoots
        {
            public UnityEngine.SceneManagement.Scene scene;
            public Transform managers, lighting, cameras, environment, gameplay, ui, dynamic;
        }

        static SceneRoots BeginScene(string path)
        {
            var r = new SceneRoots();
            r.scene = OpenScene(path);
            Transform setup = FindOrCreateRoot("--- SETUP ---");
            r.managers = FindOrCreateChild(setup, "Managers");
            r.lighting = FindOrCreateChild(setup, "Lighting");
            r.cameras = FindOrCreateChild(setup, "Cameras");
            r.environment = FindOrCreateRoot("Environment");
            r.gameplay = FindOrCreateRoot("Gameplay");
            r.ui = FindOrCreateRoot("UI");
            r.dynamic = FindOrCreateRoot("_Dynamic");
            ClearChildren(r.managers);
            ClearChildren(r.environment);
            ClearChildren(r.gameplay);
            ClearChildren(r.ui);
            ClearChildren(r.dynamic);
            BuildLighting(r.lighting);
            return r;
        }

        static void EndScene(SceneRoots r)
        {
            EditorSceneManager.MarkSceneDirty(r.scene);
            EditorSceneManager.SaveScene(r.scene);
        }

        static T AddManager<T>(Transform managers, string name) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(managers, false);
            return go.AddComponent<T>();
        }

        /// <summary>Gentle hill you can walk up: high ground.</summary>
        static TerrainStamp Hill(string name, float x, float z, float radius, float height, float edge)
        {
            var s = new TerrainStamp();
            s.name = name;
            s.a = new Vector2(x, z);
            s.b = new Vector2(x, z);
            s.radius = radius;
            s.height = height;
            s.edge = edge;
            s.gentle = true;
            return s;
        }

        static void AmmoAt(Transform parent, DestructibleTerrain terrain, float x, float z)
        {
            // (hidden in the game while guns never run dry, see WeaponRules.limitedAmmo)
            Place("AmmoPickup", parent, terrain, x, z, 0f, "Ammo box (only with limited ammo)");
        }

        static void CacheAt(Transform parent, DestructibleTerrain terrain, string weapon, float x, float z, float digDepth)
        {
            GameObject go = Place("BuriedCache", parent, terrain, x, z, 0f, "Cache " + weapon);
            if (go == null) return;
            BuriedCache c = go.GetComponent<BuriedCache>();
            c.weapon = Weapon(weapon);
            c.digDepth = digDepth;
            Keep(c);
        }

        static Transform SpawnPoint(Transform parent, string name, float x, float z, float yaw)
        {
            Transform t = Child(name, parent, new Vector3(x, 0f, z)).transform;
            t.rotation = Quaternion.Euler(0f, yaw, 0f);
            return t;
        }

        // ------------------------------------------------------------------ Flood royale

        [MenuItem("LittleSoilders/Scenes/Build Flood Royale", priority = 31)]
        public static void BuildFloodRoyaleScene()
        {
            SceneRoots r = BeginScene(FloodScenePath);
            GameCamera gameCamera = BuildCamera(r.cameras);
            DestructibleTerrain terrain = BuildTerrain(r.environment, new[]
            {
                Hill("Center hill", 0f, 0f, 2.6f, 1.5f, 3.6f),
                Hill("North-west hill", -12f, 9f, 2.4f, 1.3f, 3.4f),
                Hill("South-east hill", 12f, -9f, 2.4f, 1.3f, 3.4f),
                Hill("South-west hill", -15f, -11f, 1.8f, 1.1f, 3f),
                Hill("North-east hill", 15f, 11f, 1.8f, 1.1f, 3f),
                Mound("North rock", -1.5f, 13f, 1.5f, 13f, 1.1f, 1.8f),
                Mound("South rock", -1.5f, -13f, 1.5f, -13f, 1.1f, 1.8f),
            });
            GameManager gm = BuildManagers(r.managers, r.dynamic);
            gm.defaultHoleMode = HoleMode.Water;
            AddManager<NavGrid>(r.managers, "NavGrid");
            FloodRoyaleMatch match = AddManager<FloodRoyaleMatch>(r.managers, "FloodRoyaleMatch");
            match.markerPrefab = Prefab("LandingMarker");
            match.bomb = new ExplosionSpec { radius = 3.2f, damage = 220f, edgeDamage = 0.35f, force = 10f, carveRadius = 2.8f, carveDepth = 1.25f, vfx = VfxId.ExplosionBig, vfxScale = 1f, sfx = SfxId.ExplosionBig, shake = 0.5f, hitStop = 0f, flash = 9f };

            Transform walls = Child("Walls (carvable, no physics)", r.environment, Vector3.zero).transform;
            Transform grass = Child("Grass", r.environment, Vector3.zero).transform;
            Transform props = Child("Props", r.environment, Vector3.zero).transform;
            Transform pickups = Child("Pickups", r.gameplay, Vector3.zero).transform;
            Transform spawns = Child("SpawnPoints", r.gameplay, Vector3.zero).transform;
            Transform fighters = Child("Fighters", r.gameplay, Vector3.zero).transform;

            PlaceWall("CarvableWall", walls, terrain, -6.5f, -4f, 0f, 4f);
            PlaceWall("CarvableWall", walls, terrain, 6.5f, 4f, 0f, 4f);
            PlaceWall("CarvableWall_Orange", walls, terrain, -17f, 3.5f, 90f, 4f);
            PlaceWall("CarvableWall_Orange", walls, terrain, 17f, -3.5f, 90f, 4f);
            PlaceGrass(grass, terrain, -19f, -5.5f, 5f, 4f);
            PlaceGrass(grass, terrain, 19f, 5.5f, 5f, 4f);
            PlaceGrass(grass, terrain, 5.5f, 9.5f, 6f, 3.5f);
            PlaceGrass(grass, terrain, -5.5f, -9.5f, 6f, 3.5f);

            // guns: the best one sits on the center hill
            PickupAt(pickups, terrain, "Rifle", -12f, -7.5f);
            PickupAt(pickups, terrain, "Rifle", 12f, 7.5f);
            PickupAt(pickups, terrain, "Shotgun", -17.5f, 0.5f);
            PickupAt(pickups, terrain, "SMG", 17.5f, -0.5f);
            PickupAt(pickups, terrain, "MachineGun", -6f, 12f);
            PickupAt(pickups, terrain, "Sniper", 6f, -12f);
            PickupAt(pickups, terrain, "GrenadeLauncher", -9f, -2f);
            PickupAt(pickups, terrain, "RocketLauncher", 9f, 2f);
            PickupAt(pickups, terrain, "Minigun", 0f, 0f);
            PickupAt(pickups, terrain, "GrenadeLauncher", 0f, -6.5f);
            Place("Crate_Supply", props, terrain, -3.5f, 6f, 20f);
            Place("Crate_Supply", props, terrain, 3.5f, -6f, 50f);
            Place("Crate_Supply", props, terrain, 20f, 13f, 10f);
            Place("Crate_Supply", props, terrain, -20f, -13f, 30f);
            AmmoAt(pickups, terrain, -12f, 2f);
            AmmoAt(pickups, terrain, 12f, -2f);
            AmmoAt(pickups, terrain, -7f, 14.5f);
            AmmoAt(pickups, terrain, 7f, -14.5f);
            // hand grenades: walk over one and it is in your hand, one throw
            PickupAt(pickups, terrain, "Grenade", -12f, -8f);
            PickupAt(pickups, terrain, "Grenade", 12f, 8f);
            PickupAt(pickups, terrain, "Grenade", -13f, 10f);
            PickupAt(pickups, terrain, "Grenade", 13f, -10f);
            Place("Barrel_Explosive", props, terrain, -6.5f, -2.5f, 0f);
            Place("Barrel_Explosive", props, terrain, 6.5f, 2.5f, 40f);
            Place("Barrel_Explosive", props, terrain, -14f, 13f, 80f);
            Place("Barrel_Explosive", props, terrain, 14f, -13f, 120f);
            Place("Helicopter", r.gameplay, terrain, 21f, -12.5f, -90f);

            // everyone for themselves: you and seven bots, each on a team of their own
            Transform playerSpawn = SpawnPoint(spawns, "PlayerSpawn", -23f, 0f, 90f);
            GameObject player = Place("Soldier_Player", fighters, terrain, -23f, 0f, 90f, "Player");
            float[,] botPos = { { 23f, 0f }, { -11f, 15f }, { 11f, -15f }, { -12f, -14.5f }, { 12f, 14.5f }, { -23f, 12.5f }, { 23f, 9f } };
            var bots = new List<Soldier>();
            var botSpawns = new List<Transform>();
            for (int i = 0; i < botPos.GetLength(0); i++)
            {
                float yaw = Mathf.Atan2(-botPos[i, 0], -botPos[i, 1]) * Mathf.Rad2Deg;
                Transform sp = SpawnPoint(spawns, "BotSpawn" + (i + 1), botPos[i, 0], botPos[i, 1], yaw);
                botSpawns.Add(sp);
                Soldier s = PlaceBot("Soldier_Bot", fighters, terrain, sp, "BOT " + (i + 1), BotRole.Hunter, Teams.Enemy + i);
                if (s == null) continue;
                s.homeSpawn = null;
                Keep(s);
                bots.Add(s);
            }
            AssignClasses(bots, "Assault", "Medic", "Engineer", "Sniper", "Heavy", "Assault", "Heavy");
            WirePlayerAim(r.gameplay, player);
            gm.player = player != null ? player.GetComponent<Soldier>() : null;
            gm.bots = bots.ToArray();
            gm.playerSpawn = playerSpawn;
            gm.botSpawns = botSpawns.ToArray();
            FocusCamera(gameCamera, player);
            BuildHud(r.ui, gm);
            EndScene(r);
        }

        // ------------------------------------------------------------------ Bunker buster

        [MenuItem("LittleSoilders/Scenes/Build Bunker Buster", priority = 32)]
        public static void BuildBunkerBusterScene()
        {
            const float BunkerX = 14f;
            SceneRoots r = BeginScene(BunkerScenePath);
            GameCamera gameCamera = BuildCamera(r.cameras);
            DestructibleTerrain terrain = BuildTerrain(r.environment, new[]
            {
                Mound("North ridge", -8f, 7.5f, -8f, 11f, 1.15f, 1.9f),
                Mound("South ridge", -8f, -11f, -8f, -7.5f, 1.15f, 1.9f),
                Mound("Middle rock", -1.5f, -0.8f, -1.5f, 0.8f, 1.2f, 1.8f),
                Mound("North knob", 4f, 13.5f, 5.5f, 13.5f, 1.2f, 1.7f),
                Mound("South knob", 4f, -13.5f, 5.5f, -13.5f, 1.2f, 1.7f),
                Pad("Core pad", BunkerX, 0f, 2.3f),
            });
            GameManager gm = BuildManagers(r.managers, r.dynamic);
            gm.playerRespawnDelay = 3f;
            gm.botRespawnDelay = 4f;
            gm.superWeapon = Weapon("Dynamite");
            gm.superChargeTime = 11f;
            AddManager<NavGrid>(r.managers, "NavGrid");
            BunkerBusterMatch match = AddManager<BunkerBusterMatch>(r.managers, "BunkerBusterMatch");

            Transform walls = Child("Walls (carvable, no physics)", r.environment, Vector3.zero).transform;
            Transform grass = Child("Grass", r.environment, Vector3.zero).transform;
            Transform props = Child("Props", r.environment, Vector3.zero).transform;
            Transform pickups = Child("Pickups", r.gameplay, Vector3.zero).transform;
            Transform spawns = Child("SpawnPoints", r.gameplay, Vector3.zero).transform;
            Transform fighters = Child("Fighters", r.gameplay, Vector3.zero).transform;

            // the bunker: a closed ring of wall around the core, with one small door at the back
            GameObject bunkerGo = Place("CarvableWall_Orange", walls, terrain, BunkerX, 0f, 0f, "Bunker");
            if (bunkerGo != null)
            {
                CarvableBlock b = bunkerGo.GetComponent<CarvableBlock>();
                b.boxes = new[]
                {
                    new Vector4(-4.9f, 0f, 1.2f, 11f),
                    new Vector4(0f, 4.9f, 11f, 1.2f),
                    new Vector4(0f, -4.9f, 11f, 1.2f),
                    new Vector4(4.9f, 3.3f, 1.2f, 4.4f),
                    new Vector4(4.9f, -3.3f, 1.2f, 4.4f),
                };
                b.height = 2.1f;
                Keep(b);
                b.Rebuild();
            }
            // outer shield walls the attackers have to pass or break first
            PlaceWall("CarvableWall", walls, terrain, 5f, 5.5f, 90f, 5f, "Shield north");
            PlaceWall("CarvableWall", walls, terrain, 5f, -5.5f, 90f, 5f, "Shield south");
            PlaceWall("CarvableWall_Blue", walls, terrain, -15f, 0f, 90f, 5f, "Attackers cover");

            GameObject coreGo = Place("BunkerCore", r.gameplay, terrain, BunkerX, 0f, 0f, "Core");
            match.core = coreGo != null ? coreGo.GetComponent<BunkerCore>() : null;

            PlaceGrass(grass, terrain, -13f, 13f, 7f, 4f);
            PlaceGrass(grass, terrain, -13f, -13f, 7f, 4f);
            PlaceGrass(grass, terrain, 0f, 9f, 5f, 4f);
            PlaceGrass(grass, terrain, 0f, -9f, 5f, 4f);

            // breaching tools on the way in, close-range guns inside for the defenders
            PickupAt(pickups, terrain, "Rifle", -19.5f, -1.8f);
            PickupAt(pickups, terrain, "GrenadeLauncher", -17f, 5f);
            PickupAt(pickups, terrain, "RocketLauncher", -17f, -5f);
            PickupAt(pickups, terrain, "MachineGun", -11.5f, 9f);
            PickupAt(pickups, terrain, "Sniper", -11.5f, -9f);
            PickupAt(pickups, terrain, "RocketLauncher", -4.5f, 5.5f);
            PickupAt(pickups, terrain, "Minigun", -4.5f, -5.5f);
            PickupAt(pickups, terrain, "Shotgun", BunkerX + 2.4f, 2.6f);
            PickupAt(pickups, terrain, "SMG", BunkerX + 2.4f, -2.6f);
            AmmoAt(pickups, terrain, -12f, 0f);
            AmmoAt(pickups, terrain, 1.5f, 5f);
            AmmoAt(pickups, terrain, 1.5f, -5f);
            AmmoAt(pickups, terrain, BunkerX - 2.6f, 0f);
            PickupAt(pickups, terrain, "Grenade", -18.5f, 2.2f);
            PickupAt(pickups, terrain, "Grenade", -18.5f, -2.2f);
            PickupAt(pickups, terrain, "Grenade", -8f, 0f);
            Place("Barrel_Explosive", props, terrain, 7.6f, 2.4f, 0f);
            Place("Barrel_Explosive", props, terrain, 7.6f, -2.4f, 40f);
            Place("Barrel_Explosive", props, terrain, BunkerX, 7f, 80f);
            Place("Barrel_Explosive", props, terrain, BunkerX, -7f, 120f);
            Place("Crate_Wood", props, terrain, -6f, 2.5f, 15f);
            Place("Crate_Wood", props, terrain, -6f, -2.5f, 40f);
            Place("Tank", r.gameplay, terrain, -20f, -11.5f, 90f);

            // spawns: attackers far west, defenders inside the bunker
            var attack = new List<Transform>();
            var defend = new List<Transform>();
            float[] az = { 0f, 3.6f, -3.6f };
            for (int i = 0; i < az.Length; i++) attack.Add(SpawnPoint(spawns, "Attack Spawn " + (i + 1), -23.5f, az[i], 90f));
            float[,] dpos = { { BunkerX - 2.6f, 2.4f }, { BunkerX - 2.6f, -2.4f }, { BunkerX + 2.4f, 0f } };
            for (int i = 0; i < dpos.GetLength(0); i++) defend.Add(SpawnPoint(spawns, "Defend Spawn " + (i + 1), dpos[i, 0], dpos[i, 1], -90f));
            match.attackSpawns = attack.ToArray();
            match.defendSpawns = defend.ToArray();

            // round 1 layout: blue (you + two allies) attacks, red defends. The match swaps everyone for round 2.
            GameObject player = Place("Soldier_Player", fighters, terrain, attack[0].position.x, attack[0].position.z, 90f, "Player");
            Soldier playerSoldier = player != null ? player.GetComponent<Soldier>() : null;
            if (playerSoldier != null)
            {
                playerSoldier.homeSpawn = attack[0];
                Keep(playerSoldier);
            }
            var bots = new List<Soldier>();
            bots.Add(PlaceBot("Soldier_Ally", fighters, terrain, attack[1], "ALLY 1", BotRole.Attacker, Teams.Player));
            bots.Add(PlaceBot("Soldier_Ally", fighters, terrain, attack[2], "ALLY 2", BotRole.Attacker, Teams.Player));
            for (int i = 0; i < 3; i++) bots.Add(PlaceBot("Soldier_Bot", fighters, terrain, defend[i], "RED " + (i + 1), BotRole.Defender, Teams.Enemy));
            bots.RemoveAll(b => b == null);
            // blue: an engineer to open the bunker and a heavy; red: medic, engineer, heavy
            AssignClasses(bots, "Engineer", "Heavy", "Medic", "Engineer", "Heavy");

            WirePlayerAim(r.gameplay, player);
            gm.player = playerSoldier;
            gm.bots = bots.ToArray();
            gm.playerSpawn = attack[0];
            gm.botSpawns = defend.ToArray();
            FocusCamera(gameCamera, player);
            BuildHud(r.ui, gm);
            EndScene(r);
        }

        // ------------------------------------------------------------------ Buried loot

        [MenuItem("LittleSoilders/Scenes/Build Buried Loot", priority = 33)]
        public static void BuildBuriedLootScene()
        {
            SceneRoots r = BeginScene(LootScenePath);
            GameCamera gameCamera = BuildCamera(r.cameras);
            DestructibleTerrain terrain = BuildTerrain(r.environment, new[]
            {
                Mound("Center mound", 0f, 0f, 0f, 0f, 1.9f, 2f),
                Mound("West mound north", -13f, 6f, -13f, 6f, 1.6f, 1.9f),
                Mound("West mound south", -13f, -6f, -13f, -6f, 1.6f, 1.9f),
                Mound("East mound north", 13f, 6f, 13f, 6f, 1.6f, 1.9f),
                Mound("East mound south", 13f, -6f, 13f, -6f, 1.6f, 1.9f),
                Mound("North-west mound", -5f, 12.5f, -5f, 12.5f, 1.5f, 1.8f),
                Mound("South-west mound", -5f, -12.5f, -5f, -12.5f, 1.5f, 1.8f),
                Mound("North-east mound", 5f, 12.5f, 5f, 12.5f, 1.5f, 1.8f),
                Mound("South-east mound", 5f, -12.5f, 5f, -12.5f, 1.5f, 1.8f),
            });
            GameManager gm = BuildManagers(r.managers, r.dynamic);
            gm.playerRespawnDelay = 3f;
            gm.botRespawnDelay = 4f;
            gm.superWeapon = Weapon("Dynamite");
            gm.superChargeTime = 9f;
            // guns are found by digging here, so nothing better than the starter gun drops for free
            gm.botWeapons = new[] { Weapon("Rifle") };
            AddManager<NavGrid>(r.managers, "NavGrid");
            DeathmatchMatch match = AddManager<DeathmatchMatch>(r.managers, "DeathmatchMatch");
            match.scoreToWin = 8;

            Transform walls = Child("Walls (carvable, no physics)", r.environment, Vector3.zero).transform;
            Transform grass = Child("Grass", r.environment, Vector3.zero).transform;
            Transform props = Child("Props", r.environment, Vector3.zero).transform;
            Transform pickups = Child("Pickups", r.gameplay, Vector3.zero).transform;
            Transform caches = Child("Buried loot", r.gameplay, Vector3.zero).transform;
            Transform spawns = Child("SpawnPoints", r.gameplay, Vector3.zero).transform;
            Transform fighters = Child("Fighters", r.gameplay, Vector3.zero).transform;

            var teamSpawns = new List<Transform>[] { new List<Transform>(), new List<Transform>() };
            for (int team = 0; team < 2; team++)
            {
                float s = team == Teams.Player ? -1f : 1f;
                string side = team == Teams.Player ? "Blue" : "Red";
                float[] spawnZ = { 0f, 3.6f, -3.6f };
                for (int i = 0; i < spawnZ.Length; i++)
                    teamSpawns[team].Add(SpawnPoint(spawns, side + " Spawn " + (i + 1), s * 23.5f, spawnZ[i], team == Teams.Player ? 90f : -90f));

                // walls: the one in the middle lane hides a gun
                PlaceWall("CarvableWall", walls, terrain, s * 8.5f, 0f, 90f, 5f, side + " lane wall");
                PlaceWall("CarvableWall_" + side, walls, terrain, s * 18.5f, 9f, 0f, 4f, side + " north wall");
                PlaceWall("CarvableWall_" + side, walls, terrain, s * 18.5f, -9f, 0f, 4f, side + " south wall");
                PlaceGrass(grass, terrain, s * 19f, 4.5f, 4.5f, 4f);
                PlaceGrass(grass, terrain, s * 6.5f, -6f, 4f, 4f);

                // buried guns (same on both sides): an easy one near the base under the floor, better ones in the mounds
                CacheAt(caches, terrain, "Shotgun", s * 17f, 0f, 0.55f);
                CacheAt(caches, terrain, "SMG", s * 8.5f, 0f, 0.55f);
                CacheAt(caches, terrain, "MachineGun", s * 13f, 6f, 0.6f);
                CacheAt(caches, terrain, "Sniper", s * 13f, -6f, 0.6f);
                CacheAt(caches, terrain, "GrenadeLauncher", s * 5f, 12.5f, 0.6f);
                CacheAt(caches, terrain, "Minigun", s * 5f, -12.5f, 0.6f);
                AmmoAt(pickups, terrain, s * 10.5f, 10.5f);
                AmmoAt(pickups, terrain, s * 10.5f, -10.5f);
                PickupAt(pickups, terrain, "Grenade", s * 14.5f, 0f);
                Place("Barrel_Explosive", props, terrain, s * 10.6f, 2.8f, 30f);
                Place("Crate_Wood", props, terrain, s * 16f, -3.5f, 20f);
            }
            // the best guns are in the middle, where both teams dig
            CacheAt(caches, terrain, "RocketLauncher", 0f, 0f, 0.6f);
            CacheAt(caches, terrain, "Minigun", 0f, 7.5f, 0.55f);
            CacheAt(caches, terrain, "RocketLauncher", 0f, -7.5f, 0.55f);
            AmmoAt(pickups, terrain, 0f, 14.5f);
            AmmoAt(pickups, terrain, 0f, -14.5f);
            PickupAt(pickups, terrain, "Grenade", 0f, 3.8f);
            PickupAt(pickups, terrain, "Grenade", 0f, -3.8f);

            GameObject player = Place("Soldier_Player", fighters, terrain, -23.5f, 0f, 90f, "Player");
            Soldier playerSoldier = player != null ? player.GetComponent<Soldier>() : null;
            if (playerSoldier != null)
            {
                playerSoldier.homeSpawn = teamSpawns[Teams.Player][0];
                Keep(playerSoldier);
            }
            var bots = new List<Soldier>();
            bots.Add(PlaceBot("Soldier_Ally", fighters, terrain, teamSpawns[Teams.Player][1], "ALLY 1", BotRole.Hunter, Teams.Player));
            bots.Add(PlaceBot("Soldier_Ally", fighters, terrain, teamSpawns[Teams.Player][2], "ALLY 2", BotRole.Hunter, Teams.Player));
            for (int i = 0; i < 3; i++) bots.Add(PlaceBot("Soldier_Bot", fighters, terrain, teamSpawns[Teams.Enemy][i], "RED " + (i + 1), BotRole.Hunter, Teams.Enemy));
            bots.RemoveAll(b => b == null);
            // guns are dug up here: classes bring their traits, but everyone starts with the rifle
            gm.classGuns = false;
            AssignClasses(bots, "Engineer", "Medic", "Engineer", "Heavy", "Assault");

            WirePlayerAim(r.gameplay, player);
            gm.player = playerSoldier;
            gm.bots = bots.ToArray();
            gm.playerSpawn = teamSpawns[Teams.Player][0];
            gm.botSpawns = teamSpawns[Teams.Enemy].ToArray();
            FocusCamera(gameCamera, player);
            BuildHud(r.ui, gm);
            EndScene(r);
        }
    }
}
