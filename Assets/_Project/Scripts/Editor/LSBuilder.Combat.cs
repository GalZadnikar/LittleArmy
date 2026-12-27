using UnityEditor;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Fourth-round content: a bullet of its own for every gun, the one-time hand grenade,
    /// the ammo count over guns on the ground, and the markers for the downed / revive option.
    /// </summary>
    public static partial class LSBuilder
    {
        // ------------------------------------------------------------------ textures + materials

        static float BulletShape(float u, float v)
        {
            const int N = 128;
            float body = Mathf.Min(AA(0.26f - Mathf.Abs(u), N), Mathf.Min(AA(v + 0.62f, N), AA(0.15f - v, N)));
            float ex = u / 0.26f, ey = (v - 0.15f) / 0.7f;
            float tip = v >= 0.15f ? AA((1f - Mathf.Sqrt(ex * ex + ey * ey)) * 0.26f, N) : 0f;
            float rim = Mathf.Min(AA(0.33f - Mathf.Abs(u), N), Mathf.Min(AA(v + 0.9f, N), AA(-0.7f - v, N)));
            return Mathf.Max(body, Mathf.Max(tip, rim));
        }

        static void BuildCombatTextures()
        {
            // a thin ring for bursts that open up
            MakeTexture(TexDir + "/RingThin.png", 256, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Min(AA(0.96f - r, 256), AA(r - 0.84f, 256))));
            }, false, Vector4.zero);
            // two bullets side by side: "this many attacks are in it"
            MakeTexture(TexDir + "/AmmoIcon.png", 128, (u, v) =>
            {
                float a = Mathf.Max(BulletShape(u + 0.4f, v), BulletShape(u - 0.4f, v));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            }, false, Vector4.zero);
        }

        static void BuildCombatMaterials()
        {
            Lit("M_HandGrenade", Hex("4E6B2E"), 0.3f, false);
            Lit("M_HandGrenade_Band", Hex("FFC83D"), 0.3f, true);
            OverlayMat("M_AmmoIcon", Hex("FFC83D"), Tex("AmmoIcon"), false, false);
            // bullets: one material for the bullet and one for its tail, each gun brings its own two colors.
            // Alpha blended on purpose: glowing (additive) tracers turn white on the light ground
            TracerMat("M_Bullet", 0f, 3021);
            TracerMat("M_BulletTail", 1f, 3019);
            // a bullet that hits: orange star, bright middle, sparks that fly on, a puff
            OverlayMat("M_HitStar", new Color(4f, 0.3f, 0.01f, 1f), Tex("Star"), false, false);
            OverlayMat("M_HitCore", new Color(4f, 2.6f, 0.7f, 1f), Tex("Star"), false, false);
            OverlayMat("M_HitSpark", new Color(4f, 1.2f, 0.05f, 1f), Tex("Streak"), false, false);
            OverlayMat("M_ToonPuff", new Color(1.5f, 1.45f, 1.35f, 1f), Load<Texture2D>(Etfx + "/Textures/cloud_2x2_hardshadow.png"), false, false);
            // white shapes for effects that take their color from whoever causes them (a kill, a flag)
            OverlayMat("M_FxRing", new Color(3.2f, 3.2f, 3.2f, 1f), Tex("RingThin"), false, false);
            OverlayMat("M_FxStar", new Color(3.2f, 3.2f, 3.2f, 1f), Tex("Star"), false, false);
            OverlayMat("M_FxSpark", new Color(3.2f, 3.2f, 3.2f, 1f), Tex("Streak"), false, false);
            // the circle around a downed soldier: orange, fills up green while a teammate stands in it
            var revive = new Material(Shader.Find("LittleSoilders/ReviveRing"));
            revive.name = "M_Ring_Revive";
            revive.SetColor("_BaseColor", new Color(1f, 0.55f, 0.15f, 0.9f));
            revive.SetColor("_FillColor", new Color(0.35f, 1f, 0.45f, 1f));
            CreateOrReplace(revive, MatDir + "/M_Ring_Revive.mat");
        }

        // ------------------------------------------------------------------ bullets

        static void TracerMat(string name, float shape, int queue)
        {
            var m = new Material(Shader.Find("LittleSoilders/Tracer"));
            m.name = name;
            m.SetFloat("_Shape", shape);
            m.renderQueue = queue;
            CreateOrReplace(m, MatDir + "/" + name + ".mat");
        }

        /// <summary>Flat card lying along +Z: across = u, from back to tip = v. The bullet is drawn on it by the shader.</summary>
        static void BuildBulletCard()
        {
            var m = new Mesh();
            m.name = "BulletCard";
            m.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            CreateOrReplace(m, MeshDir + "/BulletCard.asset");
        }

        /// <summary>
        /// The tail of a bullet: a flat strip behind it along -Z, one unit long, that narrows to a fifth of its width.
        /// u runs from the bullet (0) to the end (1), v across: the layout the tail half of the Tracer shader expects.
        /// </summary>
        static void BuildTailCard()
        {
            const int Segments = 6;
            var vertices = new Vector3[(Segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[Segments * 6];
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                float half = Mathf.Lerp(0.485f, 0.1f, t);
                vertices[i * 2] = new Vector3(-half, 0f, -t);
                vertices[i * 2 + 1] = new Vector3(half, 0f, -t);
                uv[i * 2] = new Vector2(t, 0f);
                uv[i * 2 + 1] = new Vector2(t, 1f);
                normals[i * 2] = normals[i * 2 + 1] = Vector3.up;
                if (i == Segments) break;
                int v = i * 2, k = i * 6;
                triangles[k] = v; triangles[k + 1] = v + 1; triangles[k + 2] = v + 2;
                triangles[k + 3] = v + 1; triangles[k + 4] = v + 3; triangles[k + 5] = v + 2;
            }
            var m = new Mesh();
            m.name = "TailCard";
            m.vertices = vertices;
            m.uv = uv;
            m.normals = normals;
            m.triangles = triangles;
            m.RecalculateBounds();
            CreateOrReplace(m, MeshDir + "/TailCard.asset");
        }

        /// <summary>
        /// One toon bullet: <paramref name="width"/> and <paramref name="length"/> in meters, a bright core with a dark rim and a
        /// white-hot middle, and a tail of <paramref name="tailLength"/> meters. <paramref name="nose"/>: how much of the length is
        /// the rounded point (1 = a ball). <paramref name="smokeTime"/>: above 0, a thin line hangs in the air behind it for that
        /// many seconds (the sniper).
        /// </summary>
        static void Bullet(string name, float width, float length, float nose, float rimWidth, float hot, float tailLength, Color core, Color rim, Color enemyCore, Color enemyRim, float smokeTime = 0f)
        {
            // the tip sits a little ahead of the point that is tested for hits
            const float Tip = 0.15f;
            var go = new GameObject(name);
            var p = go.AddComponent<Projectile>();
            // bullet and tail turn together: along the path as the moving camera sees it
            GameObject visual = Child("Visual", go.transform, Vector3.zero);
            GameObject card = Child("Bullet", visual.transform, new Vector3(0f, 0f, Tip - length * 0.5f));
            card.transform.localScale = new Vector3(width, 1f, length);
            card.AddComponent<MeshFilter>().sharedMesh = Load<Mesh>(MeshDir + "/BulletCard.asset");
            var r = card.AddComponent<MeshRenderer>();
            r.sharedMaterial = Mat("M_Bullet");
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            GameObject tail = Child("Tail", visual.transform, new Vector3(0f, 0f, Tip - length * 0.93f));
            tail.transform.localScale = new Vector3(width * 0.97f, 1f, tailLength);
            tail.AddComponent<MeshFilter>().sharedMesh = Load<Mesh>(MeshDir + "/TailCard.asset");
            var tr = tail.AddComponent<MeshRenderer>();
            tr.sharedMaterial = Mat("M_BulletTail");
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            p.model = visual;
            p.visual = visual.transform;
            p.card = r;
            p.tail = tr;
            p.tailLength = tailLength;
            p.nose = nose;
            p.rim = rimWidth;
            p.hot = hot;
            p.playerCore = core;
            p.playerRim = rim;
            p.enemyCore = enemyCore;
            p.enemyRim = enemyRim;
            p.lingerAfterHit = 0f;
            if (smokeTime > 0f)
            {
                // the line a heavy round leaves in the air: it stays where the round flew, so this one is a real trail
                GameObject smoke = Child("Line", go.transform, new Vector3(0f, 0f, Tip - length));
                TrailRenderer trail = AddTrail(smoke, smokeTime, width * 0.42f, Mat("M_BulletTail"));
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, width * 0.42f), new Keyframe(1f, width * 0.12f));
                trail.minVertexDistance = 0.15f;
                trail.numCapVertices = 0;
                p.trail = trail;
                p.lingerAfterHit = smokeTime + 0.03f;
            }
            SavePrefab(go, name);
        }

        /// <summary>
        /// Every gun fires its own bullet, and they differ in shape as much as in color, so you can tell what is shooting from the
        /// bullet alone: the pistol a fat pill, the rifle a long dart, the shotgun a fan of round red-hot balls, the sniper a long
        /// cold bolt that leaves a line in the air. All of them are short: a long streak seems to slide sideways when you run.
        /// The player's family is yellow to orange (the sniper is blue); everything that comes from an enemy is red.
        /// Colors: the game's tonemapper needs about 4 for a full-bright channel, so (4, 1.5, 0.06) is a clean yellow.
        /// </summary>
        static void BuildBullets()
        {
            BuildBulletCard();
            BuildTailCard();
            Color yellow = new Color(4f, 1.48f, 0.06f), gold = new Color(4f, 1.05f, 0.03f), orange = new Color(4f, 0.6f, 0.02f);
            Color rimOrange = new Color(4f, 0.22f, 0.01f), rimRed = new Color(2.6f, 0.06f, 0.01f), rimDark = new Color(1.5f, 0.02f, 0.01f);
            Color foe = new Color(4f, 1.2f, 0.9f), foeRim = new Color(2.2f, 0.01f, 0.04f);
            // pistol: a short fat pill
            Bullet("P_PistolBullet", 0.3f, 0.52f, 0.8f, 0.3f, 0.5f, 0.75f, yellow, rimOrange, foe, foeRim);
            // rifle: a long slim dart with a sharp point, gold with a red rim
            Bullet("P_Bullet", 0.21f, 0.86f, 0.5f, 0.36f, 0.35f, 1.15f, gold, rimRed, foe, foeRim);
            // SMG: small pale dashes, many of them
            Bullet("P_SmgBullet", 0.17f, 0.42f, 0.6f, 0.3f, 0.6f, 0.6f, new Color(4f, 2.2f, 0.3f), rimOrange, foe, foeRim);
            // machine gun: the heaviest of the streams, thick and deep orange
            Bullet("P_MgBullet", 0.29f, 0.8f, 0.42f, 0.4f, 0.3f, 1.2f, orange, rimRed, foe, foeRim);
            // minigun: thin hot needles that join into a line
            Bullet("P_MiniBullet", 0.15f, 0.95f, 0.3f, 0.3f, 0.7f, 1.3f, new Color(4f, 0.45f, 0.02f), rimDark, foe, foeRim);
            // shotgun: until 27 Dec round balls, which nobody saw go through somebody (the user: "need longer bullets because they pierce").
            // Now long red-hot slugs with a tail: a blast is a fan of streaks that comes out on the other side of whoever it hits
            Bullet("P_Pellet", 0.27f, 1.15f, 0.42f, 0.38f, 0.8f, 1.5f, new Color(4f, 0.75f, 0.03f), new Color(3.2f, 0.05f, 0.01f), foe, foeRim);
            // sniper: one long cold bolt, and the line it leaves behind
            Bullet("P_SniperBullet", 0.32f, 1.5f, 0.4f, 0.34f, 0.8f, 2.6f, new Color(1.8f, 3.4f, 4f), new Color(0.02f, 0.3f, 4f), new Color(4f, 1.6f, 2.6f), new Color(2.6f, 0.01f, 0.5f), 0.32f);
            // helicopter nose gun, seen from above as the rounds go down into the ground
            Bullet("P_HeliBullet", 0.24f, 0.9f, 0.5f, 0.34f, 0.4f, 1f, gold, rimOrange, foe, foeRim);
        }

        // ------------------------------------------------------------------ toon effects

        /// <summary>One layer of a toon effect: solid particles that are all born at once and fly along +Z inside a cone.</summary>
        static ParticleSystem Burst(Transform parent, string name, Material mat, int count, float lifeMin, float lifeMax, float sizeMin, float sizeMax, float speedMin, float speedMax, float cone, bool stretch)
        {
            GameObject go = Child(name, parent, Vector3.zero);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.3f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = stretch ? new ParticleSystem.MinMaxCurve(0f) : new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = count * 2;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = cone;
            sh.radius = 0.03f;
            var over = ps.colorOverLifetime;
            over.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            over.color = g;
            // pops up at once, then shrinks away: nothing lingers over the fight
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.25f, 1f), new Keyframe(1f, stretch ? 0.1f : 0.45f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (stretch)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0f;
                r.lengthScale = 3.2f;
            }
            return ps;
        }

        /// <summary>Little toon clouds (the four shapes of the Epic Toon FX cloud sheet) that are braked quickly.</summary>
        static void Puffs(Transform parent, int count, float lifeMin, float lifeMax, float sizeMin, float sizeMax, float speedMin, float speedMax, float cone)
        {
            ParticleSystem ps = Burst(parent, "Puffs", Mat("M_ToonPuff"), count, lifeMin, lifeMax, sizeMin, sizeMax, speedMin, speedMax, cone, false);
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 2;
            sheet.numTilesY = 2;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 0.4f;
            limit.dampen = 0.16f;
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = 2f;
        }

        static void SaveVfx(GameObject root)
        {
            PrefabUtility.SaveAsPrefabAsset(root, VfxDir + "/" + root.name + ".prefab");
            Object.DestroyImmediate(root);
        }

        static void BuildToonVfx()
        {
            // a bullet hits a fighter
            var hit = new GameObject("VFX_HitBullet");
            Puffs(hit.transform, 2, 0.2f, 0.3f, 0.32f, 0.5f, 3f, 7f, 38f);
            Burst(hit.transform, "Star", Mat("M_HitStar"), 1, 0.09f, 0.11f, 1.25f, 1.5f, 0f, 0f, 0f, false);
            Burst(hit.transform, "Core", Mat("M_HitCore"), 1, 0.07f, 0.08f, 0.7f, 0.85f, 0f, 0f, 0f, false).GetComponent<ParticleSystemRenderer>().sortingFudge = -1f;
            Burst(hit.transform, "Sparks", Mat("M_HitSpark"), 6, 0.12f, 0.2f, 0.14f, 0.22f, 9f, 16f, 34f, true).GetComponent<ParticleSystemRenderer>().sortingFudge = -2f;
            SaveVfx(hit);

            // the shotgun goes off: a fan of streaks, a big star, a cloud that hangs for a moment
            var blast = new GameObject("VFX_ShotgunBlast");
            Puffs(blast.transform, 5, 0.3f, 0.5f, 0.5f, 0.95f, 3f, 9f, 24f);
            Burst(blast.transform, "Star", Mat("M_HitStar"), 1, 0.09f, 0.1f, 2f, 2.3f, 0f, 0f, 0f, false);
            Burst(blast.transform, "Core", Mat("M_HitCore"), 1, 0.08f, 0.09f, 1.1f, 1.3f, 0f, 0f, 0f, false).GetComponent<ParticleSystemRenderer>().sortingFudge = -1f;
            Burst(blast.transform, "Fan", Mat("M_HitSpark"), 9, 0.1f, 0.17f, 0.24f, 0.38f, 14f, 26f, 13f, true).GetComponent<ParticleSystemRenderer>().sortingFudge = -2f;
            SaveVfx(blast);

            // a little smoke at the barrel
            var puff = new GameObject("VFX_ToonPuff");
            Puffs(puff.transform, 3, 0.25f, 0.4f, 0.35f, 0.6f, 1.5f, 4f, 25f);
            SaveVfx(puff);

            // somebody is killed: a big gold star, a ring that opens, sparks in every direction and a few clouds
            var kill = new GameObject("VFX_KillBurst");
            Puffs(kill.transform, 5, 0.35f, 0.55f, 0.55f, 0.95f, 2.5f, 6f, 180f);
            Ring(kill.transform, Mat("M_FxRing"), 0.3f, 1.2f, 4.6f, new Color(1f, 0.8f, 0.25f, 1f));
            Burst(kill.transform, "Star", Mat("M_HitStar"), 1, 0.16f, 0.18f, 3.1f, 3.5f, 0f, 0f, 0f, false);
            Burst(kill.transform, "Core", Mat("M_HitCore"), 1, 0.13f, 0.15f, 1.9f, 2.2f, 0f, 0f, 0f, false).GetComponent<ParticleSystemRenderer>().sortingFudge = -1f;
            Burst(kill.transform, "Sparks", Mat("M_HitSpark"), 14, 0.22f, 0.36f, 0.2f, 0.32f, 10f, 20f, 180f, true).GetComponent<ParticleSystemRenderer>().sortingFudge = -2f;
            SaveVfx(kill);

            // a flag is taken, returned or brought home: white shapes that are tinted with the color of the team
            var flag = new GameObject("VFX_FlagBurst");
            Ring(flag.transform, Mat("M_FxRing"), 0.4f, 1f, 5.5f, Color.white);
            Burst(flag.transform, "Star", Mat("M_FxStar"), 1, 0.18f, 0.2f, 2.6f, 3f, 0f, 0f, 0f, false);
            Burst(flag.transform, "Sparks", Mat("M_FxSpark"), 16, 0.3f, 0.5f, 0.22f, 0.34f, 7f, 15f, 180f, true).GetComponent<ParticleSystemRenderer>().sortingFudge = -2f;
            SaveVfx(flag);
        }

        /// <summary>A ring that lies on the ground plane as the camera sees it and opens from one size to another while it fades.</summary>
        static void Ring(Transform parent, Material mat, float life, float from, float to, Color color)
        {
            ParticleSystem ps = Burst(parent, "Ring", mat, 1, life, life, to, to, 0f, 0f, 0f, false);
            var main = ps.main;
            main.startColor = color;
            main.startRotation = 0f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, from / to), new Keyframe(0.35f, 0.8f), new Keyframe(1f, 1f)));
            var over = ps.colorOverLifetime;
            over.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            over.color = g;
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = 1f;
        }

        // ------------------------------------------------------------------ hand grenade

        /// <summary>The pineapple: body, yellow band, cap and lever. Shared by the thrown grenade, the pickup and the one in the hand.</summary>
        static GameObject GrenadeModel(Transform parent, float s)
        {
            var model = new GameObject("Model");
            model.transform.SetParent(parent, false);
            Shape("Body", "Sphere", model.transform, Vector3.zero, Vector3.zero, new Vector3(0.34f, 0.42f, 0.34f) * s, Mat("M_HandGrenade"));
            Shape("Band", "Cylinder", model.transform, Vector3.zero, Vector3.zero, new Vector3(0.355f, 0.03f, 0.355f) * s, Mat("M_HandGrenade_Band"));
            Shape("Cap", "Cylinder", model.transform, new Vector3(0f, 0.22f, 0f) * s, Vector3.zero, new Vector3(0.13f, 0.06f, 0.13f) * s, Mat("M_Metal_Dark"));
            Shape("Lever", "Cube", model.transform, new Vector3(0.1f, 0.2f, 0f) * s, new Vector3(0f, 0f, -35f), new Vector3(0.05f, 0.26f, 0.08f) * s, Mat("M_Metal_Dark"));
            return model;
        }

        static void BuildGrenade()
        {
            // out of the launcher: the same, but purple like the gun, with the circle that fills up while it ticks
            {
                var go = new GameObject("P_LauncherGrenade");
                var p = go.AddComponent<Projectile>();
                var model = new GameObject("Model");
                model.transform.SetParent(go.transform, false);
                Shape("Body", "Sphere", model.transform, Vector3.zero, Vector3.zero, new Vector3(0.36f, 0.42f, 0.36f), Mat("M_Grenade"));
                Shape("Band", "Cylinder", model.transform, Vector3.zero, Vector3.zero, new Vector3(0.38f, 0.035f, 0.38f), Mat("M_HandGrenade_Band"));
                Shape("Cap", "Cylinder", model.transform, new Vector3(0f, 0.22f, 0f), Vector3.zero, new Vector3(0.13f, 0.05f, 0.13f), Mat("M_Metal_Dark"));
                GameObject shine = Shape("Glow", "Quad", model.transform, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 0.7f, Mat("M_Glow"), false);
                p.model = model;
                p.tintRenderers = new Renderer[] { shine.GetComponent<Renderer>() };
                p.glow = 1.3f;
                p.trail = AddTrail(go, 0.3f, 0.16f, Mat("M_Tracer"));
                p.spin = 620f;
                p.landingMarkerPrefab = Prefab("GrenadeMarker");
                p.markerFills = true;
                p.lingerAfterHit = 0.3f;
                SavePrefab(go, "P_LauncherGrenade");
            }
            // in the air
            {
                var go = new GameObject("P_HandGrenade");
                var p = go.AddComponent<Projectile>();
                // toy sized: it has to be seen lying there, and it is your only warning
                GameObject model = GrenadeModel(go.transform, 0.95f);
                GameObject glow = Shape("Glow", "Quad", model.transform, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 0.6f, Mat("M_Glow"), false);
                p.model = model;
                p.tintRenderers = new Renderer[] { glow.GetComponent<Renderer>() };
                p.glow = 1.3f;
                p.trail = AddTrail(go, 0.3f, 0.14f, Mat("M_Tracer"));
                p.spin = 480f;
                p.landingMarkerPrefab = Prefab("GrenadeMarker");
                p.markerFills = true;
                p.lingerAfterHit = 0.3f;
                SavePrefab(go, "P_HandGrenade");
            }
            // on the ground: small next to the guns (they are about 1.25 m long there, this is a quarter of that)
            {
                var root = new GameObject("PickupModel_Grenade");
                GameObject model = GrenadeModel(root.transform, 0.8f);
                model.transform.localRotation = Quaternion.Euler(0f, 0f, 18f);
                SavePrefab(root, "PickupModel_Grenade");
            }
        }

        /// <summary>
        /// The soldier pack has no grenade to hold, so one is built into the right hand next to the guns.
        /// Like every gun it has a "Muzzle" child: the throw starts there.
        /// </summary>
        static void AddHandGrenade(Transform hand)
        {
            if (hand == null) return;
            var g = new GameObject("w_grenade");
            g.transform.SetParent(hand, false);
            // guns in this pack point along +Z with "up" on -X; stand the grenade up the same way
            GameObject model = GrenadeModel(g.transform, 0.42f);
            model.transform.localPosition = new Vector3(-0.02f, 0f, 0.04f);
            model.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Child("Muzzle", g.transform, new Vector3(0f, 0f, 0.12f));
            g.SetActive(false);
        }

        // ------------------------------------------------------------------ weapon numbers that came with this round

        /// <summary>Range falloff and the extra effects of a gun. Part of a weapon's defaults, so tuned assets keep theirs.</summary>
        static void Feel(WeaponDefinition w, float falloffStart, float falloffEnd, VfxId muzzleExtra, float muzzleExtraScale, float impactScale, VfxId impactExtra, float impactExtraScale, float hitStop, float hitShake)
        {
            w.falloffStart = falloffStart;
            w.falloffEnd = falloffEnd;
            w.muzzleExtraVfx = muzzleExtra;
            w.muzzleExtraScale = muzzleExtraScale;
            w.impactScale = impactScale;
            w.impactExtraVfx = impactExtra;
            w.impactExtraScale = impactExtraScale;
            w.hitStop = hitStop;
            w.hitShake = hitShake;
        }

        /// <summary>Chance of a critical hit and what it multiplies the damage by.</summary>
        static void Crit(WeaponDefinition w, float chance, float mul)
        {
            w.critChance = chance;
            w.critMul = mul;
        }

        /// <summary>The magazine of a bullet gun: rounds, seconds between two of them, seconds to change it, and the extra spread at a full run.</summary>
        static void Magazine(WeaponDefinition w, int size, float interval, float reload, float runSpread)
        {
            w.magazineSize = size;
            w.magazineInterval = interval;
            w.magazineReload = reload;
            w.runSpreadDeg = runSpread;
        }

        /// <summary>The gun everyone starts with while the pistol-start rule is on: the slowest to kill, but four clicks do it. Never empty.</summary>
        static void BuildPistolWeapon()
        {
            MakeWeapon("Pistol", w =>
            {
                w.displayName = "Pistol"; w.tier = 1; w.tierColor = Hex("AEB6C2"); w.kind = FireKind.Bullet; w.handModel = "w_colt1911"; w.animSet = 2; w.heavy = false; w.consumable = false;
                w.damage = 180f; w.pellets = 1; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 1.5f; w.evenSpread = false;
                // short range, and a little slower since the evening of 26 Dec (0.26 s and 0.95 s): up close it was the fastest killer of the lot
                w.projectileSpeed = 25f; w.speedJitter = 0f; w.projectileRadius = 0.16f; w.range = 6f; w.cooldown = 0.32f;
                Crit(w, 0.12f, 1.7f);
                w.ammoMax = 3; w.reloadTime = 1.35f; w.reserveShots = 0; w.pierce = 0; w.pierceDamageMul = 1f; w.hitVfx = VfxId.HitBullet;
                Magazine(w, 7, 0.3f, 1.2f, 22f);
                w.knockback = 1.6f; w.chipRadius = 0.4f; w.chipDepth = 0.1f; w.structureDamageMul = 0.8f; w.explosive = false;
                w.muzzleVfx = VfxId.MuzzleSmall; w.muzzleScale = 0.8f; w.fireSfx = SfxId.ShotPistol; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0.2f; w.cameraShake = 0.07f; w.recoil = 0.8f; w.moveSpeedMul = 1.05f; w.aimWidth = 0.45f;
                w.automatic = false; w.aimTurnSpeed = 0f; w.homing = 70f;
                // one heavy shot at a time, three before he has to wait; four hits kill, near or far
                Feel(w, 1f, 1f, VfxId.None, 1f, 1f, VfxId.None, 1f, 0.02f, 0.06f);
            }, w => { w.projectilePrefab = Prefab("P_PistolBullet"); w.pickupModel = BuildPickupModel(w.handModel); w.casingVfx = VfxId.Casing; w.backBlastVfx = VfxId.None; w.muzzleLight = 1.8f; });
        }

        static void BuildGrenadeWeapon()
        {
            GameObject handGrenade = Prefab("P_HandGrenade");
            MakeWeapon("Grenade", w =>
            {
                w.displayName = "Grenade"; w.tier = 2; w.tierColor = Hex("8BD450"); w.kind = FireKind.Lob; w.handModel = "w_grenade"; w.animSet = 0; w.heavy = false; w.consumable = true;
                w.damage = 0f; w.pellets = 1; w.burstCount = 1; w.burstInterval = 0f; w.spreadDeg = 0f; w.evenSpread = false;
                w.projectileSpeed = 12f; w.projectileRadius = 0.22f; w.range = 8.5f; w.cooldown = 0.2f;
                // it bounces off the ground and off walls, rolls out and goes off this long after it first touched something
                w.fuseTime = 1.2f; w.bounce = 0.44f;
                w.ammoMax = 1; w.reloadTime = 0.6f; w.reserveShots = 1; w.pierce = 0;
                w.knockback = 0f; w.chipRadius = 0f; w.chipDepth = 0f; w.structureDamageMul = 1f; w.explosive = true;
                w.explosion = new ExplosionSpec { radius = 2.8f, damage = 340f, edgeDamage = 0.35f, force = 10f, carveRadius = 2.2f, carveDepth = 1.1f, vfx = VfxId.ExplosionMedium, vfxScale = 1.2f, sfx = SfxId.ExplosionSmall, shake = 0.5f, hitStop = 0.03f, flash = 9f };
                w.lobHeight = 3.2f; w.lobMinTime = 0.45f; w.lobMaxTime = 0.85f; w.lobScatter = 0f;
                w.muzzleVfx = VfxId.None; w.muzzleScale = 1f; w.fireSfx = SfxId.Throw; w.firePitch = 1f; w.fireVolume = 1f;
                w.cameraKick = 0f; w.cameraShake = 0f; w.recoil = 0f; w.moveSpeedMul = 1f; w.aimWidth = 0.5f;
                Feel(w, 1f, 1f, VfxId.None, 1f, 1f, VfxId.None, 1f, 0f, 0f);
            }, w => { w.projectilePrefab = handGrenade; w.pickupModel = Prefab("PickupModel_Grenade"); w.casingVfx = VfxId.None; w.backBlastVfx = VfxId.None; w.muzzleLight = 0f; });
        }

        // ------------------------------------------------------------------ ammo count over a gun on the ground

        /// <summary>Icon + number over the name of a pickup. It hangs on the label, so it turns to the camera with it.</summary>
        static void AddAmmoTag(WeaponPickup pickup, Transform label)
        {
            // above the name: under it the tag would sit in front of the gun
            GameObject root = Child("Ammo", label, new Vector3(0f, 0.5f, 0f));
            Shape("Icon", "Quad", root.transform, new Vector3(-0.3f, 0f, 0f), Vector3.zero, Vector3.one * 0.46f, Mat("M_AmmoIcon"), false);
            var textGo = Child("Count", root.transform, new Vector3(0.22f, 0f, 0f));
            var text = textGo.AddComponent<TMPro.TextMeshPro>();
            text.font = GameFont();
            if (GameFontOutline() != null) text.fontSharedMaterial = GameFontOutline();
            text.fontSize = 3.4f;
            text.alignment = TMPro.TextAlignmentOptions.Left;
            text.text = "0";
            text.rectTransform.pivot = new Vector2(0f, 0.5f);
            text.rectTransform.sizeDelta = new Vector2(2f, 0.8f);
            pickup.ammoRoot = root.transform;
            pickup.ammoLabel = text;
        }
    }
}
