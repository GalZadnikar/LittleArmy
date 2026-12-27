using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Eighth-round content (26 Dec 2026, evening): the circle and the fuse of the bouncing grenade, critical hits, water you wade
    /// through, watchtowers, trees, steel walls, the vehicle mission, and the leaderboard on the HUD.
    /// </summary>
    public static partial class LSBuilder
    {
        public const string AudioDir = Root + "/Audio/Generated";

        // ------------------------------------------------------------------ textures + materials

        /// <summary>Signed distance to a box with round corners (inside positive), for the little pictures below.</summary>
        static float BoxShape(float u, float v, float cx, float cy, float hx, float hy, float r)
        {
            float x = Mathf.Abs(u - cx) - (hx - r), y = Mathf.Abs(v - cy) - (hy - r);
            float outside = Mathf.Sqrt(Mathf.Max(x, 0f) * Mathf.Max(x, 0f) + Mathf.Max(y, 0f) * Mathf.Max(y, 0f));
            return r - outside - Mathf.Min(0f, Mathf.Max(x, y));
        }

        static float ToSegment(float u, float v, float ax, float ay, float bx, float by)
        {
            Vector2 p = new Vector2(u - ax, v - ay), d = new Vector2(bx - ax, by - ay);
            return (p - d * Mathf.Clamp01(Vector2.Dot(p, d) / d.sqrMagnitude)).magnitude;
        }

        static void BuildFieldTextures()
        {
            // yellow and black stripes for the steel walls, without a seam from one plate to the next
            MakeTexture(TexDir + "/Hazard.png", 128, (u, v) =>
            {
                float s = Mathf.Repeat(u * 1.5f + v * 0.39f, 1f);
                float edge = Mathf.Clamp01(Mathf.Min(s, 0.5f - s) * 40f + 0.5f);
                return Color.Lerp(new Color(0.12f, 0.13f, 0.15f, 1f), new Color(1f, 0.76f, 0.1f, 1f), edge);
            }, false, Vector4.zero);
            // one leaf, for the burst when a tree is hit
            MakeTexture(TexDir + "/Leaf.png", 64, (u, v) =>
            {
                float w = 0.46f * Mathf.Cos(v * Mathf.PI * 0.5f);
                float rib = Mathf.Clamp01(Mathf.Abs(u) * 14f) * 0.25f + 0.75f;
                return new Color(rib, rib, rib, AA(w - Mathf.Abs(u), 64));
            }, false, Vector4.zero);
            // the hand grenade on its button: body with grooves, neck, lever, and the ring of the pin
            MakeTexture(UiDir + "/IconGrenade.png", 128, (u, v) =>
            {
                float bx = u / 0.54f, by = (v + 0.3f) / 0.62f;
                float body = (1f - Mathf.Sqrt(bx * bx + by * by)) * 0.54f;
                float groove = Mathf.Min(Mathf.Min(Mathf.Abs(v + 0.52f), Mathf.Abs(v + 0.24f)), Mathf.Abs(v - 0.04f));
                groove = Mathf.Min(groove, Mathf.Min(Mathf.Abs(u + 0.19f), Mathf.Abs(u - 0.19f)));
                float cut = body > 0.05f ? AA(0.028f - groove, 128) * 0.72f : 0f;
                float d = Mathf.Max(BoxShape(u, v, 0f, 0.42f, 0.2f, 0.14f, 0.04f), BoxShape(u, v, 0.04f, 0.62f, 0.3f, 0.09f, 0.05f));
                d = Mathf.Max(d, 0.075f - ToSegment(u, v, 0.3f, 0.62f, 0.6f, 0.4f));
                d = Mathf.Max(d, 0.075f - ToSegment(u, v, 0.6f, 0.4f, 0.68f, -0.12f));
                float rx = u + 0.44f, ry = v - 0.66f;
                d = Mathf.Max(d, 0.055f - Mathf.Abs(Mathf.Sqrt(rx * rx + ry * ry) - 0.2f));
                return new Color(1f, 1f, 1f, Mathf.Max(AA(body, 128) * (1f - cut), AA(d, 128)));
            }, true, Vector4.zero);
            // a speech bubble with three dots, for the text box that talks to the team
            MakeTexture(UiDir + "/IconTalk.png", 128, (u, v) =>
            {
                float d = BoxShape(u, v, 0f, 0.16f, 0.9f, 0.62f, 0.3f);
                // the point at the lower left
                float tail = Mathf.Min(Mathf.Min(v + 0.94f, 0.55f * (v + 0.94f) - (u + 0.62f)), u + 0.62f);
                if (v < -0.3f) d = Mathf.Max(d, tail);
                float dots = Mathf.Min(Mathf.Abs(u), Mathf.Min(Mathf.Abs(u - 0.42f), Mathf.Abs(u + 0.42f)));
                float dot = 0.13f - Mathf.Sqrt(dots * dots + (v - 0.16f) * (v - 0.16f));
                return new Color(1f, 1f, 1f, AA(d, 128) * (1f - AA(dot, 128)));
            }, true, Vector4.zero);
            // pictures for the marker of the vehicle mission
            MakeTexture(UiDir + "/IconTank.png", 128, (u, v) =>
            {
                float d = BoxShape(u, v, 0f, -0.42f, 0.8f, 0.2f, 0.2f);
                d = Mathf.Max(d, BoxShape(u, v, 0f, -0.1f, 0.66f, 0.15f, 0.06f));
                d = Mathf.Max(d, BoxShape(u, v, -0.14f, 0.22f, 0.36f, 0.19f, 0.1f));
                d = Mathf.Max(d, BoxShape(u, v, 0.56f, 0.26f, 0.42f, 0.06f, 0.03f));
                return new Color(1f, 1f, 1f, AA(d, 128));
            }, true, Vector4.zero);
            MakeTexture(UiDir + "/IconHelicopter.png", 128, (u, v) =>
            {
                float ex = (u - 0.2f) / 0.46f, ey = (v + 0.06f) / 0.3f;
                float d = (1f - Mathf.Sqrt(ex * ex + ey * ey)) * 0.3f;
                d = Mathf.Max(d, BoxShape(u, v, -0.46f, 0.04f, 0.46f, 0.07f, 0.04f));
                d = Mathf.Max(d, BoxShape(u, v, -0.88f, 0.12f, 0.05f, 0.24f, 0.04f));
                d = Mathf.Max(d, BoxShape(u, v, 0.2f, 0.32f, 0.05f, 0.14f, 0.02f));
                d = Mathf.Max(d, BoxShape(u, v, 0.2f, 0.48f, 0.78f, 0.05f, 0.04f));
                d = Mathf.Max(d, BoxShape(u, v, 0.2f, -0.54f, 0.5f, 0.045f, 0.04f));
                d = Mathf.Max(d, BoxShape(u, v, 0.02f, -0.42f, 0.035f, 0.14f, 0.02f));
                d = Mathf.Max(d, BoxShape(u, v, 0.4f, -0.42f, 0.035f, 0.14f, 0.02f));
                return new Color(1f, 1f, 1f, AA(d, 128));
            }, true, Vector4.zero);
        }

        static void BuildFieldMaterials()
        {
            Lit("M_Steel", Hex("66717F"), 0.5f, false);
            Lit("M_Steel_Dark", Hex("2B303A"), 0.42f, false);
            Lit("M_Hazard", Color.white, 0.3f, false, Tex("Hazard"));
            Lit("M_Plank", Hex("C2935A"), 0.1f, false);
            Lit("M_Plank_Dark", Hex("8A6238"), 0.1f, false);
            Lit("M_Trunk", Hex("7B5432"), 0.05f, false);
            // the circle around a grenade: fills up while the fuse burns (the colors come from whose grenade it is)
            var zone = new Material(Shader.Find("LittleSoilders/ReviveRing"));
            zone.name = "M_GrenadeZone";
            zone.SetFloat("_Inner", 0.9f);
            zone.SetFloat("_Outer", 0.99f);
            zone.SetFloat("_Inside", 0.2f);
            zone.renderQueue = 3012;
            CreateOrReplace(zone, MatDir + "/M_GrenadeZone.mat");
            OverlayMat("M_DropShadow", new Color(0.02f, 0.03f, 0.05f, 0.6f), Tex("DiscSoft"), false, false);
            OverlayMat("M_FxWaterRing", new Color(2.6f, 3.2f, 3.6f, 0.85f), Tex("RingThin"), false, false);
            OverlayMat("M_FxDrop", new Color(2.4f, 3.2f, 3.8f, 0.95f), Tex("DiscSoft"), false, false);
            OverlayMat("M_FxLeaf", new Color(0.32f, 0.72f, 0.24f, 1f), Tex("Leaf"), false, false);
        }

        // ------------------------------------------------------------------ effects

        /// <summary>A ring that opens flat on the ground (or on the water).</summary>
        static void FlatRing(Transform parent, Material mat, float life, float from, float to)
        {
            Ring(parent, mat, life, from, to, Color.white);
            var r = parent.GetChild(parent.childCount - 1).GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        }

        /// <summary>Drops that jump up and fall back.</summary>
        static void Drops(Transform parent, Material mat, int count, float sizeMin, float sizeMax, float speedMin, float speedMax, float cone)
        {
            ParticleSystem ps = Burst(parent, "Drops", mat, count, 0.35f, 0.6f, sizeMin, sizeMax, speedMin, speedMax, cone, false);
            ps.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var main = ps.main;
            main.gravityModifier = 1.3f;
        }

        static void BuildFieldVfx()
        {
            // a step in the water: a ring and a few drops
            var step = new GameObject("VFX_WaterStep");
            FlatRing(step.transform, Mat("M_FxWaterRing"), 0.6f, 0.35f, 1.9f);
            Drops(step.transform, Mat("M_FxDrop"), 4, 0.09f, 0.17f, 1.6f, 2.8f, 34f);
            SaveVfx(step);

            // going in, or something falling in
            var splash = new GameObject("VFX_WaterSplash");
            FlatRing(splash.transform, Mat("M_FxWaterRing"), 0.75f, 0.5f, 3.4f);
            FlatRing(splash.transform, Mat("M_FxWaterRing"), 0.5f, 0.3f, 2f);
            Drops(splash.transform, Mat("M_FxDrop"), 16, 0.1f, 0.26f, 2.6f, 5.4f, 30f);
            SaveVfx(splash);

            // a critical hit: a bigger, yellower star than a normal one, a ring and long sparks
            var crit = new GameObject("VFX_CritHit");
            Ring(crit.transform, Mat("M_FxRing"), 0.24f, 0.8f, 2.7f, new Color(1f, 0.55f, 0.08f, 1f));
            Burst(crit.transform, "Star", Mat("M_HitStar"), 1, 0.15f, 0.17f, 2.3f, 2.6f, 0f, 0f, 0f, false);
            Burst(crit.transform, "Core", Mat("M_HitCore"), 1, 0.12f, 0.14f, 1.4f, 1.6f, 0f, 0f, 0f, false).GetComponent<ParticleSystemRenderer>().sortingFudge = -1f;
            Burst(crit.transform, "Sparks", Mat("M_HitSpark"), 11, 0.18f, 0.3f, 0.2f, 0.3f, 9f, 18f, 70f, true).GetComponent<ParticleSystemRenderer>().sortingFudge = -2f;
            SaveVfx(crit);

            // leaves fly out of a tree
            var leaves = new GameObject("VFX_Leaves");
            ParticleSystem ps = Burst(leaves.transform, "Leaves", Mat("M_FxLeaf"), 12, 0.6f, 1.2f, 0.2f, 0.36f, 1.2f, 3.6f, 180f, false);
            var main = ps.main;
            main.gravityModifier = 0.45f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 1f, 0.6f), new Color(1f, 1f, 0.8f));
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;
            var turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-5f, 5f);
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 1f;
            drag.dampen = 0.08f;
            SaveVfx(leaves);
        }

        /// <summary>The effects of this round, for the list of the Vfx manager.</summary>
        static VfxEntry[] FieldVfx()
        {
            return new[]
            {
                V(VfxId.CritHit, Load<GameObject>(VfxDir + "/VFX_CritHit.prefab"), 1f, 0.6f),
                V(VfxId.WaterStep, Load<GameObject>(VfxDir + "/VFX_WaterStep.prefab"), 1f, 0.8f),
                V(VfxId.WaterSplash, Load<GameObject>(VfxDir + "/VFX_WaterSplash.prefab"), 1f, 1f),
                V(VfxId.Leaves, Load<GameObject>(VfxDir + "/VFX_Leaves.prefab"), 1f, 1.4f),
            };
        }

        /// <summary>The sounds of this round. They are small files made for the game, in Audio/Generated.</summary>
        static SfxEntry[] FieldSfx()
        {
            return new[]
            {
                Own(SfxId.Crit, 0.75f, 0.96f, 1.06f, 0.05f, "ls_crit"),
                Own(SfxId.FuseTick, 0.5f, 0.98f, 1.02f, 0.03f, "ls_tick"),
                Own(SfxId.Splash, 0.7f, 0.92f, 1.1f, 0.08f, "ls_splash"),
                Own(SfxId.Alert, 0.75f, 1f, 1f, 0.4f, "ls_alert"),
                Own(SfxId.Claimed, 0.9f, 1f, 1f, 0.3f, "ls_claimed"),
                Own(SfxId.TreeFall, 0.8f, 0.92f, 1.08f, 0.08f, "ls_treefall"),
                Own(SfxId.LootCommon, 0.85f, 0.98f, 1.03f, 0.05f, "ls_loot1"),
                Own(SfxId.LootRare, 0.9f, 1f, 1f, 0.05f, "ls_loot2"),
                Own(SfxId.LootEpic, 1f, 1f, 1f, 0.1f, "ls_loot3"),
                Own(SfxId.StepUp, 0.9f, 1f, 1f, 0.05f, "ls_stepup"),
                Own(SfxId.StepDown, 0.8f, 1f, 1f, 0.05f, "ls_stepdown"),
                Own(SfxId.Click, 0.6f, 1f, 1f, 0.03f, "ls_click"),
            };
        }

        static SfxEntry Own(SfxId id, float volume, float pitchMin, float pitchMax, float minInterval, string clip)
        {
            SfxEntry e = S(id, volume, pitchMin, pitchMax, minInterval);
            AudioClip c = Load<AudioClip>(AudioDir + "/" + clip + ".wav");
            e.clips = c != null ? new[] { c } : new AudioClip[0];
            return e;
        }

        // ------------------------------------------------------------------ prefabs

        static void BuildGrenadeMarker()
        {
            var root = new GameObject("GrenadeMarker");
            Shape("Quad", "Quad", root.transform, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one, Mat("M_GrenadeZone"), false);
            SavePrefab(root, "GrenadeMarker");
        }

        /// <summary>The pack's pines, three times as big: about as high as two soldiers. A fresher green than out there behind the rim.</summary>
        static void BuildTrees()
        {
            float[] heights = { 3.3f, 3.7f, 3f };
            Material green = null;
            for (int i = 0; i < 3; i++)
            {
                GameObject src = Load<GameObject>(Army + "/Prefabs/Terrain/Pine0" + (i + 1) + ".prefab");
                if (src == null) continue;
                MeshFilter mf = src.GetComponentInChildren<MeshFilter>();
                MeshRenderer mr = src.GetComponentInChildren<MeshRenderer>();
                Bounds b = mf.sharedMesh.bounds;
                float s = heights[i] / Mathf.Max(0.01f, b.size.y);

                var root = new GameObject("Tree_Pine" + (i + 1));
                GameObject visual = Child("Visual", root.transform, Vector3.zero);
                GameObject model = Child("Model", visual.transform, new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s));
                model.transform.localScale = Vector3.one * s;
                model.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = model.AddComponent<MeshRenderer>();
                if (green == null)
                {
                    green = new Material(mr.sharedMaterial);
                    green.name = "M_Pine";
                    green.SetColor("_BaseColor", new Color(1.2f, 1.62f, 0.95f, 1f));
                    CreateOrReplace(green, MatDir + "/M_Pine.mat");
                    green = Mat("M_Pine");
                }
                r.sharedMaterial = green;
                GameObject stump = Child("Stump", root.transform, Vector3.zero);
                Shape("Wood", "Cylinder", stump.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0f, 0f, 4f), new Vector3(0.4f, 0.16f, 0.4f), Mat("M_Trunk"));
                Shape("Cut", "Cylinder", stump.transform, new Vector3(0f, 0.285f, 0f), new Vector3(0f, 0f, 4f), new Vector3(0.34f, 0.012f, 0.34f), Mat("M_Plank"));
                stump.SetActive(false);

                var col = root.AddComponent<CapsuleCollider>();
                col.radius = 0.32f;
                col.height = 2.6f;
                col.center = new Vector3(0f, 1.3f, 0f);
                var health = root.AddComponent<Health>();
                health.maxHealth = 180f;
                var flash = AddFlash(root);
                flash.renderers = new Renderer[] { r };
                var tree = root.AddComponent<DestructibleTree>();
                tree.visual = visual.transform;
                tree.stump = stump;
                tree.trunk = col;
                tree.flash = flash;
                tree.health = health;
                tree.height = heights[i];
                SetLayerRecursive(root, GameLayers.Structure);
                SavePrefab(root, "Tree_Pine" + (i + 1));
            }
        }

        /// <summary>High ground for one: four posts, a deck a bit wider than a soldier, a ladder on its -Z side, hardly any railing.</summary>
        static void BuildWatchtower()
        {
            const float Deck = 3f, Half = 0.86f, Post = 0.66f;
            Material wood = Mat("M_Plank"), dark = Mat("M_Plank_Dark");
            var root = new GameObject("Watchtower");
            GameObject intact = Child("Intact", root.transform, Vector3.zero);
            GameObject sway = Child("Sway", intact.transform, Vector3.zero);
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? -1f : 1f, sz = i < 2 ? -1f : 1f;
                // the posts spread a little toward the ground and go into it, so a crater next to the tower does not leave it hanging
                Shape("Post" + i, "Cube", sway.transform, new Vector3(sx * (Post + 0.05f), Deck * 0.5f - 0.4f, sz * (Post + 0.05f)), new Vector3(-sz * 2.6f, 0f, sx * 2.6f), new Vector3(0.17f, Deck + 0.8f, 0.17f), dark);
            }
            // crossed planks on three sides (the ladder has the fourth)
            for (int side = 0; side < 3; side++)
            {
                GameObject face = Child("Face" + side, sway.transform, Vector3.zero);
                face.transform.localRotation = Quaternion.Euler(0f, side * 90f - 90f, 0f);
                Shape("CrossA", "Cube", face.transform, new Vector3(0f, 1.35f, Post + 0.1f), new Vector3(0f, 0f, 33f), new Vector3(0.12f, 2.5f, 0.06f), wood);
                Shape("CrossB", "Cube", face.transform, new Vector3(0f, 1.35f, Post + 0.13f), new Vector3(0f, 0f, -33f), new Vector3(0.12f, 2.5f, 0.06f), wood);
            }
            for (int i = 0; i < 2; i++)
                Shape("Beam" + i, "Cube", sway.transform, new Vector3(0f, Deck - 0.19f, i == 0 ? -Post : Post), Vector3.zero, new Vector3(Half * 2f, 0.16f, 0.16f), dark);
            for (int i = 0; i < 5; i++)
                Shape("Plank" + i, "Cube", sway.transform, new Vector3(-Half + 0.172f + i * 0.344f, Deck - 0.055f, 0f), Vector3.zero, new Vector3(0.325f, 0.11f, Half * 2f + (i % 2 == 0 ? 0.06f : -0.04f)), i % 2 == 0 ? wood : dark);
            // (no railing since 27 Dec: you can jump down on every side)
            // the ladder: from its foot 1.22 m in front of the middle up to the edge of the deck
            {
                Vector3 foot = new Vector3(0f, 0f, -1.3f), top = new Vector3(0f, Deck + 0.32f, -0.94f);
                GameObject ladder = Child("Ladder", sway.transform, foot);
                ladder.transform.localRotation = Quaternion.LookRotation((top - foot).normalized, Vector3.back);
                float len = (top - foot).magnitude;
                Shape("Left", "Cube", ladder.transform, new Vector3(-0.29f, 0f, len * 0.5f), Vector3.zero, new Vector3(0.09f, 0.09f, len), Mat("M_Ladder"));
                Shape("Right", "Cube", ladder.transform, new Vector3(0.29f, 0f, len * 0.5f), Vector3.zero, new Vector3(0.09f, 0.09f, len), Mat("M_Ladder"));
                for (int i = 0; i < 9; i++)
                    Shape("Rung" + i, "Cube", ladder.transform, new Vector3(0f, 0f, 0.26f + i * 0.35f), Vector3.zero, new Vector3(0.58f, 0.06f, 0.07f), Mat("M_Ladder"));
            }
            // what bullets, feet and grenades touch: the deck, and the timber under it as one block
            GameObject deck = Child("DeckCollider", intact.transform, Vector3.zero);
            var deckBox = deck.AddComponent<BoxCollider>();
            deckBox.center = new Vector3(0f, Deck - 0.1f, 0f);
            deckBox.size = new Vector3(Half * 2f, 0.2f, Half * 2f);
            GameObject trunk = Child("TimberCollider", intact.transform, Vector3.zero);
            var trunkBox = trunk.AddComponent<BoxCollider>();
            trunkBox.center = new Vector3(0f, Deck * 0.5f - 0.35f, 0f);
            trunkBox.size = new Vector3(1.4f, Deck + 0.3f, 1.4f);

            GameObject ruin = Child("Ruin", root.transform, Vector3.zero);
            for (int i = 0; i < 4; i++)
                Shape("Stub" + i, "Cube", ruin.transform, new Vector3(i % 2 == 0 ? -Post : Post, 0.1f + i * 0.04f, i < 2 ? -Post : Post), new Vector3(i * 4f - 6f, 0f, 5f - i * 3f), new Vector3(0.17f, 0.55f, 0.17f), dark);
            Shape("Lying", "Cube", ruin.transform, new Vector3(0.15f, 0.06f, 0.1f), new Vector3(0f, 34f, 3f), new Vector3(0.3f, 0.09f, 1.5f), wood);
            ruin.SetActive(false);
            SetLayerRecursive(root, GameLayers.Structure);

            var health = root.AddComponent<Health>();
            health.maxHealth = 750f;
            health.bulletDamageMul = 0.5f;
            var flash = AddFlash(root);
            flash.renderers = sway.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray();
            var tower = root.AddComponent<Watchtower>();
            tower.intact = intact;
            tower.ruin = ruin;
            tower.sway = sway.transform;
            tower.flash = flash;
            tower.health = health;
            tower.deckRadius = 0.5f;
            tower.jumpHold = 0.07f;
            tower.deckHeight = Deck;
            tower.plankMaterial = wood;
            SavePrefab(root, "Watchtower");
        }

        /// <summary>What a battlefield is made of since this round. Called from BuildAssets.</summary>
        static void BuildFieldPrefabs()
        {
            BuildTrees();
            BuildWatchtower();
        }

        // ------------------------------------------------------------------ placing them

        static GameObject TreeAt(Transform parent, DestructibleTerrain terrain, float x, float z)
        {
            int kind = Mathf.Abs(Mathf.RoundToInt(x * 7f + z * 13f)) % 3 + 1;
            return Place("Tree_Pine" + kind, parent, terrain, x, z, Mathf.Repeat(x * 53f + z * 31f, 360f), "Tree");
        }

        /// <summary><paramref name="yaw"/>: the way you walk into the ladder (0 = it is on the south side).</summary>
        static GameObject TowerAt(Transform parent, DestructibleTerrain terrain, float x, float z, float yaw, string rename = null)
        {
            return Place("Watchtower", parent, terrain, x, z, yaw, rename);
        }

        /// <summary>
        /// A steel wall that nothing destroys: plates a meter long with a hazard stripe, on a foundation deep enough that a crater
        /// beside it shows concrete and not air. <paramref name="yaw"/>: 0 = it runs east-west.
        /// </summary>
        static GameObject SteelWall(Transform parent, DestructibleTerrain terrain, float x, float z, float yaw, float length, string rename = null)
        {
            const float Tall = 1.9f, Thick = 0.8f;
            var root = new GameObject(string.IsNullOrEmpty(rename) ? "Steel wall" : rename);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(new Vector3(x, terrain != null ? terrain.SampleHeight(x, z) : 0f, z), Quaternion.Euler(0f, yaw, 0f));
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(length, Tall + 1.3f, Thick);
            box.center = new Vector3(0f, (Tall - 1.3f) * 0.5f, 0f);
            root.AddComponent<SolidWall>().size = new Vector2(length, Thick);
            int plates = Mathf.Max(1, Mathf.RoundToInt(length));
            float w = length / plates;
            Material steel = Mat("M_Steel"), dark = Mat("M_Steel_Dark"), hazard = Mat("M_Hazard");
            for (int i = 0; i < plates; i++)
            {
                float at = -length * 0.5f + (i + 0.5f) * w;
                Shape("Plate" + i, "Cube", root.transform, new Vector3(at, Tall * 0.5f, 0f), Vector3.zero, new Vector3(w * 0.94f, Tall - 0.1f, Thick * 0.76f), steel);
                Shape("Stripe" + i, "Cube", root.transform, new Vector3(at, Tall * 0.68f, 0f), Vector3.zero, new Vector3(w * 0.94f, 0.3f, Thick * 0.8f), hazard);
            }
            for (int i = 0; i <= plates; i++)
                Shape("Rib" + i, "Cube", root.transform, new Vector3(-length * 0.5f + i * w, Tall * 0.5f, 0f), Vector3.zero, new Vector3(0.14f, Tall + 0.04f, Thick * 0.95f), dark);
            Shape("Cap", "Cube", root.transform, new Vector3(0f, Tall, 0f), Vector3.zero, new Vector3(length + 0.1f, 0.13f, Thick), dark);
            Shape("Foot", "Cube", root.transform, new Vector3(0f, -0.55f, 0f), Vector3.zero, new Vector3(length + 0.12f, 1.45f, Thick * 1.18f), dark);
            SetLayerRecursive(root, GameLayers.Structure);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            return root;
        }

        /// <summary>
        /// The tank and the helicopter as a side mission. <paramref name="at"/>: where they can drop (a tank only takes low, flat spots).
        /// </summary>
        static VehicleMission Mission(Transform managers, Transform gameplay, DestructibleTerrain terrain, params Vector2[] at)
        {
            VehicleMission m = AddManager<VehicleMission>(managers, "VehicleMission");
            Transform spots = Child("Vehicle drops", gameplay, Vector3.zero).transform;
            m.spots = new Transform[at.Length];
            for (int i = 0; i < at.Length; i++) m.spots[i] = Spot(spots, terrain, "Drop " + (i + 1), at[i].x, at[i].y);
            WireMission(m);
            return m;
        }

        static void WireMission(VehicleMission m)
        {
            GameObject tank = Prefab("Tank"), helicopter = Prefab("Helicopter");
            m.prefabs = new[] { tank, helicopter }.Where(p => p != null).Select(p => p.GetComponent<Vehicle>()).ToArray();
            var ringGo = new GameObject("ClaimCircle", typeof(MeshFilter), typeof(MeshRenderer));
            ringGo.transform.SetParent(m.transform, false);
            var mr = ringGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = Mat("M_AimIndicator");
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            m.ring = ringGo.AddComponent<ZoneRing>();
            GameObject shadow = Shape("DropShadow", "Quad", m.transform, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one, Mat("M_DropShadow"), false);
            m.shadow = shadow.transform;
            Keep(m);
        }

        /// <summary>Everybody carries a grenade: ready at the start, then again after a while (the bomb button).</summary>
        static void GiveGrenades(GameManager gm)
        {
            gm.superWeapon = Weapon("Grenade");
            // 27 Dec, the user: "granated need higher cooldown" (it was 14)
            gm.superChargeTime = 26f;
            gm.superChargePerDamage = 0f;
            gm.superStartCharge = 1f;
            // nobody needs to find what he already has
            gm.crateItem = null;
            gm.crateItemChance = 0f;
            Keep(gm);
        }

        // ------------------------------------------------------------------ HUD

        /// <summary>
        /// Top right: everyone by kills, your row lit up. A tap opens the whole board in the middle of the screen; it also opens by
        /// itself when the match is over.
        /// </summary>
        static void BuildLeaderboard(Transform root, Hud hud)
        {
            const float W = 236f, RowH = 28f, Head = 30f;
            const int Rows = 8;
            Sprite rounded = UiSprite("Rounded");
            var lb = root.gameObject.AddComponent<Leaderboard>();
            lb.rowHeight = RowH;
            lb.headHeight = Head;

            Image plate = Img("Leaderboard", root, rounded, new Color(0.07f, 0.08f, 0.11f, 0.78f), true, true);
            Put(plate.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -32f), new Vector2(W, Head + 6 * RowH + 8f));
            lb.plate = plate.rectTransform;
            TextMeshProUGUI head = Txt("Head", plate.transform, "KILLS", 18f, new Color(1f, 1f, 1f, 0.62f), TextAlignmentOptions.Right);
            Put(head.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -5f), new Vector2(120f, 24f));
            var button = plate.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            button.transition = Selectable.Transition.None;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(lb.Toggle));

            lb.rows = new Leaderboard.Row[Rows];
            for (int i = 0; i < Rows; i++)
            {
                var r = new Leaderboard.Row();
                RectTransform row = UiRect("Row" + i, plate.transform);
                Put(row, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -Head - i * RowH), new Vector2(W - 12f, RowH - 2f));
                r.root = row;
                r.back = Img("Back", row, rounded, new Color(1f, 1f, 1f, 0.05f), false, true);
                Stretch(r.back.rectTransform);
                r.stripe = Img("Team", row, null, Color.white);
                Put(r.stripe.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(5f, 0f), new Vector2(5f, RowH - 10f));
                TextMeshProUGUI name = Txt("Name", row, "", 20f, Color.white, TextAlignmentOptions.Left);
                Put(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(150f, RowH));
                r.title = name;
                TextMeshProUGUI kills = Txt("Kills", row, "0", 22f, Hex("FFD24A"), TextAlignmentOptions.Right);
                Put(kills.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(50f, RowH));
                r.kills = kills;
                lb.rows[i] = r;
            }

            // ---- the whole board
            const float BW = 860f, BRow = 54f;
            const int BRows = 8;
            RectTransform board = UiRect("ScoreBoard", root);
            Put(board, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -56f), new Vector2(BW, 128f + BRows * BRow));
            lb.board = board.gameObject.AddComponent<CanvasGroup>();
            lb.board.alpha = 0f;
            lb.board.blocksRaycasts = false;
            Image back = Img("Back", board, rounded, new Color(0.05f, 0.06f, 0.09f, 0.93f), true, true);
            Stretch(back.rectTransform);
            var close = back.gameObject.AddComponent<Button>();
            close.targetGraphic = back;
            close.transition = Selectable.Transition.None;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(close.onClick, new UnityEngine.Events.UnityAction(lb.Toggle));
            TextMeshProUGUI title = Txt("Title", board, "SCORES", 40f, Color.white, TextAlignmentOptions.Left);
            Put(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -14f), new Vector2(420f, 54f));
            lb.boardTitle = title;
            string[] heads = { "KILLS", "DEATHS", "FLAGS" };
            float[] columns = { -330f, -190f, -50f };
            for (int i = 0; i < heads.Length; i++)
            {
                TextMeshProUGUI h = Txt(heads[i], board, heads[i], 21f, new Color(1f, 1f, 1f, 0.6f), TextAlignmentOptions.Center);
                Put(h.rectTransform, new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(columns[i] - 20f, -34f), new Vector2(130f, 30f));
                if (i == 2) lb.flagsHead = h.gameObject;
                if (i == 0) lb.pointHeads = new TMP_Text[] { head, h };
            }
            RectTransform list = UiRect("Rows", board);
            Put(list, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(BW - 40f, BRows * BRow));
            lb.boardRowHeight = BRow;
            lb.boardRows = new Leaderboard.Row[BRows];
            for (int i = 0; i < BRows; i++)
            {
                var r = new Leaderboard.Row();
                RectTransform row = UiRect("Row" + i, list);
                Put(row, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -i * BRow), new Vector2(BW - 40f, BRow - 5f));
                r.root = row;
                r.back = Img("Back", row, rounded, new Color(1f, 1f, 1f, 0.05f), false, true);
                Stretch(r.back.rectTransform);
                r.stripe = Img("Team", row, null, Color.white);
                Put(r.stripe.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(7f, BRow - 18f));
                TextMeshProUGUI rank = Txt("Rank", row, "1", 28f, new Color(1f, 1f, 1f, 0.55f), TextAlignmentOptions.Center);
                Put(rank.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(44f, BRow));
                r.rank = rank;
                TextMeshProUGUI name = Txt("Name", row, "", 31f, Color.white, TextAlignmentOptions.Left);
                Put(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(78f, 0f), new Vector2(340f, BRow));
                r.title = name;
                for (int c = 0; c < 3; c++)
                {
                    TextMeshProUGUI n = Txt(heads[c], row, "0", 33f, c == 0 ? Hex("FFD24A") : Color.white, TextAlignmentOptions.Center);
                    Put(n.rectTransform, new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(columns[c], 0f), new Vector2(120f, BRow));
                    if (c == 0) r.kills = n;
                    else if (c == 1) r.deaths = n;
                    else r.flags = n;
                }
                lb.boardRows[i] = r;
            }
        }

        /// <summary>
        /// The text box under the health bar (under the map where there is one) and the buttons it opens: what to tell the team.
        /// </summary>
        static void BuildTeamOrders(Transform root, Hud hud)
        {
            const float BoxW = 300f, BoxH = 60f, W = 262f, H = 88f, Gap = 10f;
            Sprite rounded = UiSprite("Rounded");
            var orders = root.gameObject.AddComponent<TeamOrderBox>();

            Image box = Img("TeamBox", root, rounded, orders.idleColor, true, true);
            Put(box.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -126f), new Vector2(BoxW, BoxH));
            orders.box = box.gameObject.AddComponent<CanvasGroup>();
            orders.boxBack = box;
            Image icon = Img("Icon", box.transform, UiSprite("IconTalk"), new Color(1f, 1f, 1f, 0.95f));
            Put(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, -1f), new Vector2(38f, 38f));
            TextMeshProUGUI text = Txt("Text", box.transform, orders.idleText, 24f, Color.white, TextAlignmentOptions.Left);
            Put(text.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(60f, 0f), new Vector2(BoxW - 70f, BoxH));
            text.enableAutoSizing = true;
            text.fontSizeMin = 14f;
            text.fontSizeMax = 24f;
            orders.boxText = text;
            var open = box.gameObject.AddComponent<Button>();
            open.targetGraphic = box;
            open.transition = Selectable.Transition.None;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(open.onClick, new UnityEngine.Events.UnityAction(orders.Toggle));

            // the buttons: big enough for a thumb, beside the box, over the move stick and left of the soldier
            Image plate = Img("TeamPanel", root, rounded, new Color(0.05f, 0.06f, 0.09f, 0.86f), true, true);
            Put(plate.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f + BoxW + 10f, -126f), new Vector2(W * 2f + Gap * 3f, H * 3f + Gap * 4f));
            orders.panel = plate.gameObject.AddComponent<CanvasGroup>();
            orders.choices = new[]
            {
                Say(TeamOrder.Follow, "FOLLOW ME", "TEAM FOLLOWS YOU", "COMING!", "RIGHT BEHIND YOU!", "ON MY WAY!"),
                Say(TeamOrder.Hold, "HOLD THIS SPOT", "TEAM HOLDS THE SPOT", "HOLDING!", "GOT IT!", "I STAY HERE!"),
                Say(TeamOrder.Attack, "GET THEIR FLAG", "TEAM ATTACKS", "GOING IN!", "LET'S GO!", "ON IT!"),
                Say(TeamOrder.Defend, "DEFEND OUR FLAG", "TEAM DEFENDS", "ON GUARD!", "NOBODY GETS PAST!", "GOT IT!"),
                Say(TeamOrder.Free, "DO YOUR THING", orders.idleText, "OK!", "GOT IT!", "SURE!"),
                Say(TeamOrder.Vehicle, "TAKE THE TANK", "TEAM GOES FOR IT", "ON IT!", "IT'S OURS!", "GOING!"),
            };
            for (int i = 0; i < orders.choices.Length; i++)
            {
                TeamOrderBox.Choice c = orders.choices[i];
                Image back = Img("Say " + c.text, plate.transform, rounded, orders.choiceColor, true, true);
                Put(back.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Gap + (i % 2) * (W + Gap), -Gap - (i / 2) * (H + Gap)), new Vector2(W, H));
                TextMeshProUGUI label = Txt("Label", back.transform, c.text, 27f, Color.white, TextAlignmentOptions.Center);
                Stretch(label.rectTransform);
                label.margin = new Vector4(14f, 0f, 14f, 0f);
                label.enableAutoSizing = true;
                label.fontSizeMin = 16f;
                label.fontSizeMax = 27f;
                var button = back.gameObject.AddComponent<Button>();
                button.targetGraphic = back;
                button.transition = Selectable.Transition.None;
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(orders.Pick), i);
                c.root = back.gameObject;
                c.back = back;
                c.label = label;
            }
            // the kill feed makes room
            foreach (TMP_Text line in hud.feedLines)
            {
                if (line != null) line.rectTransform.anchoredPosition += new Vector2(0f, -(BoxH + 6f));
            }
        }

        static TeamOrderBox.Choice Say(TeamOrder order, string text, string status, params string[] answers)
        {
            var c = new TeamOrderBox.Choice();
            c.order = order;
            c.text = text;
            c.status = status;
            c.answers = answers;
            return c;
        }

        /// <summary>The marker that leads to the tank or the helicopter.</summary>
        static void BuildMissionMarker(Transform root, Hud hud)
        {
            RectTransform marker, pointer;
            TextMeshProUGUI text;
            Image badge;
            BuildMarker(root, "MissionMarker", Hex("FFD24A"), out marker, out pointer, out text, out badge);
            hud.missionMarker = marker;
            hud.missionPointer = pointer;
            hud.missionText = text;
            hud.missionImage = badge;
            Image icon = marker.Find("Icon").GetComponent<Image>();
            Stretch(icon.rectTransform, 11f);
            icon.sprite = UiSprite("IconTank");
            icon.color = new Color(0.08f, 0.09f, 0.12f, 1f);
            hud.missionIcon = icon;
            hud.tankIcon = UiSprite("IconTank");
            hud.helicopterIcon = UiSprite("IconHelicopter");
        }
    }
}
