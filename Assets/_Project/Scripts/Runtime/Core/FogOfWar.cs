using System;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>What the part of the map nobody of your side sees looks like. The rule is the same in all of them: no enemies in there.</summary>
    public enum FogLook
    {
        /// <summary>Thick white clouds: nothing at all shows through.</summary>
        Smog = 0,
        /// <summary>The same clouds, see-through: the map stays visible.</summary>
        Thin = 1,
        /// <summary>No clouds: the whole map is visible, the unseen part is only darker (League of Legends).</summary>
        Dark = 2
    }

    /// <summary>
    /// The fog-of-war switches. Static, so they survive arena resets and scene switches; the debug panel sets them.
    /// On / off and how far you see are remembered on the device, like the control scheme.
    /// </summary>
    public static class FogRules
    {
        // "ls_fog_view2": the default went from 12 m to 8 m on 26 Dec, every device starts on the new one once
        const string OnKey = "ls_fog_on", ViewKey = "ls_fog_view2", LookKey = "ls_fog_look";
        /// <summary>What a fresh install starts with: the fog is part of the look of the game.</summary>
        public const bool DefaultOn = true;
        public const float DefaultView = 8f;
        /// <summary>Standing this high above the floor (the high ground you climb a ladder to) you see farther through the fog...</summary>
        public const float HighGround = 2f;
        /// <summary>...by this much: 0.5 = half as far again, 12 m where the floor gives 8.</summary>
        public const float HighGroundBonus = 0.5f;

        static bool loaded;
        static bool isOn = DefaultOn;
        static float view = DefaultView;
        static FogLook shownAs = FogLook.Smog;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            isOn = PlayerPrefs.GetInt(OnKey, DefaultOn ? 1 : 0) != 0;
            view = Mathf.Clamp(PlayerPrefs.GetFloat(ViewKey, DefaultView), 3f, 40f);
            shownAs = (FogLook)Mathf.Clamp(PlayerPrefs.GetInt(LookKey, 0), 0, 2);
        }

        public static FogLook look
        {
            get { Load(); return shownAs; }
            set
            {
                Load();
                if (shownAs == value) return;
                shownAs = value;
                PlayerPrefs.SetInt(LookKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>The map shows through: whatever has to stay secret in there must not be drawn (thick smog simply covers it).</summary>
        public static bool SeeThrough { get { return on && look != FogLook.Smog; } }

        public static bool on
        {
            get { Load(); return isOn; }
            set
            {
                Load();
                if (isOn == value) return;
                isOn = value;
                PlayerPrefs.SetInt(OnKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>How far a fighter sees through the fog, in meters.</summary>
        public static float viewRadius
        {
            get { Load(); return view; }
            set
            {
                Load();
                if (Mathf.Approximately(view, value)) return;
                view = value;
                PlayerPrefs.SetFloat(ViewKey, value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Seconds a blast keeps its spot clear before the fog flows back.</summary>
        public static float blastClearTime = 6f;
        /// <summary>Bullets and rockets cut a narrow path through the fog that closes again after a moment.</summary>
        public static bool bulletsClear = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            loaded = false;
            blastClearTime = 6f;
            bulletsClear = true;
        }
    }

    /// <summary>
    /// Fog of war: thick white smog over the whole map (or a thinner or a dark look, see FogLook). It is clear around the person
    /// playing, wherever something
    /// blew up it stays clear for a few seconds, and bullets cut a narrow path that closes again right behind them.
    /// The picture is drawn by FogOfWarFeature + the LittleSoilders/FogOfWar shader from a small "what is clear" texture kept here.
    /// The same rule decides who can see whom: inside your own view radius, or anything standing in a blast clearing or a bullet path.
    /// That goes for bots too, and auto-aim never locks on to something the fog covers.
    /// </summary>
    [DefaultExecutionOrder(-70)]
    public class FogOfWar : MonoBehaviour
    {
        public static FogOfWar I { get; private set; }
        /// <summary>0..1, how much of the fog is on screen right now (it fades in and out). The renderer feature reads this.</summary>
        public static float Amount { get; private set; }

        [Header("Map")]
        [Tooltip("Size of one cell of the clear-mask in meters. Smaller = sharper, more work.")]
        public float cellSize = 0.4f;
        [Tooltip("The mask reaches this far beyond the arena.")]
        public float margin = 3f;

        [Header("Feel")]
        [Tooltip("Width of the soft edge of a clear area, in meters. The cloud puffs live inside this band.")]
        public float edgeSoftness = 3.4f;
        [Tooltip("Seconds the fog takes to close in behind the player.")]
        public float closeBehind = 0.9f;
        [Tooltip("Seconds a blast clearing takes to fill up again once its time is over.")]
        public float refillTime = 1.6f;
        [Tooltip("A blast clears this many times its damage radius...")]
        public float blastRadiusMul = 1.5f;
        [Tooltip("...but at least this many meters.")]
        public float blastMinRadius = 3.6f;
        [Tooltip("Seconds the whole fog takes to appear or go away when it is switched.")]
        public float switchTime = 0.6f;

        [Header("Bullet paths")]
        [Tooltip("Half width of the path a bullet cuts, in meters.")]
        public float trailRadius = 1.15f;
        [Tooltip("Seconds the path stays open...")]
        public float trailHold = 0.55f;
        [Tooltip("...and seconds it takes to close.")]
        public float trailRefill = 0.9f;

        [Header("Clouds")]
        [Tooltip("How fast the puffs drift, in puff sizes per second.")]
        public float drift = 0.05f;

        static readonly int MaskId = Shader.PropertyToID("_LS_FogMask");
        static readonly int RectId = Shader.PropertyToID("_LS_FogRect");
        static readonly int ParamsId = Shader.PropertyToID("_LS_FogParams");
        static readonly int NoiseId = Shader.PropertyToID("_LS_FogNoise");
        static readonly int DriftId = Shader.PropertyToID("_LS_FogDrift");
        static readonly int SizeId = Shader.PropertyToID("_LS_FogSize");

        /// <summary>The noise texture repeats after this many puffs.</summary>
        const int NoiseCells = 8;
        // 32 points per puff: fine enough that plain texture filtering draws round puffs, no corners
        const int NoiseSize = 256;
        Texture2D noise;
        Vector4 driftOffset;

        /// <summary>One sheet of clear spots: how clear each cell was stamped and when it starts to fill up again.</summary>
        class Layer
        {
            public float[] shape;
            public float[] until;
            public float refill;

            public Layer(int cells)
            {
                shape = new float[cells];
                until = new float[cells];
            }

            public float Remaining(int idx, float now)
            {
                float s = shape[idx];
                if (s <= 0f) return 0f;
                float over = now - until[idx];
                if (over <= 0f) return s;
                float k = 1f - over / Mathf.Max(0.01f, refill);
                if (k > 0f) return s * k;
                shape[idx] = 0f;
                return 0f;
            }

            public void Clear()
            {
                System.Array.Clear(shape, 0, shape.Length);
            }
        }

        Texture2D mask;
        byte[] pixels;
        Layer view;         // around the player: follows him, closes quickly behind him
        Layer blasts;       // where something blew up: stays for a while
        Layer trails;       // where bullets flew: closes again quickly
        int nx, nz;
        Vector2 origin;
        float terrainY;
        // cells that may ever be clear: the playing field, not the rim wall and what lies behind it
        int openI0, openI1, openJ0, openJ1;
        bool dirty;
        float nextMap;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null;
            Amount = 0f;
        }

        void OnEnable()
        {
            I = this;
            Explosion.Detonated += OnBlast;
        }

        void OnDisable()
        {
            Explosion.Detonated -= OnBlast;
            if (I == this)
            {
                I = null;
                Amount = 0f;
                Shader.SetGlobalVector(ParamsId, Vector4.zero);
            }
        }

        void OnDestroy()
        {
            if (mask != null) Destroy(mask);
            if (noise != null) Destroy(noise);
        }

        /// <summary>
        /// The puffs of the cloud bank come from a small picture that repeats, not from arithmetic in the shader:
        /// noise worked out per pixel falls apart into blocks and streaks on phones (less exact numbers), a picture cannot.
        /// Two different patterns, in the red and the green channel.
        /// </summary>
        void BuildNoise()
        {
            var lattice = new float[2, NoiseCells, NoiseCells];
            var random = new System.Random(7341);
            for (int c = 0; c < 2; c++)
                for (int j = 0; j < NoiseCells; j++)
                    for (int i = 0; i < NoiseCells; i++)
                        lattice[c, j, i] = (float)random.NextDouble();
            var data = new Color32[NoiseSize * NoiseSize];
            float cell = NoiseSize / (float)NoiseCells;
            for (int y = 0; y < NoiseSize; y++)
            {
                float fy = (y + 0.5f) / cell;
                int j0 = Mathf.FloorToInt(fy) % NoiseCells, j1 = (j0 + 1) % NoiseCells;
                float ty = fy - Mathf.Floor(fy);
                // the smoothest of the usual fades (no kink where two cells meet), so the puffs come out round
                ty = ty * ty * ty * (ty * (ty * 6f - 15f) + 10f);
                for (int x = 0; x < NoiseSize; x++)
                {
                    float fx = (x + 0.5f) / cell;
                    int i0 = Mathf.FloorToInt(fx) % NoiseCells, i1 = (i0 + 1) % NoiseCells;
                    float tx = fx - Mathf.Floor(fx);
                    tx = tx * tx * tx * (tx * (tx * 6f - 15f) + 10f);
                    float r = Mathf.Lerp(Mathf.Lerp(lattice[0, j0, i0], lattice[0, j0, i1], tx), Mathf.Lerp(lattice[0, j1, i0], lattice[0, j1, i1], tx), ty);
                    float g = Mathf.Lerp(Mathf.Lerp(lattice[1, j0, i0], lattice[1, j0, i1], tx), Mathf.Lerp(lattice[1, j1, i0], lattice[1, j1, i1], tx), ty);
                    data[y * NoiseSize + x] = new Color32((byte)(r * 255f + 0.5f), (byte)(g * 255f + 0.5f), 0, 255);
                }
            }
            noise = new Texture2D(NoiseSize, NoiseSize, TextureFormat.RGBA32, false, true);
            noise.name = "FogOfWar Noise";
            noise.wrapMode = TextureWrapMode.Repeat;
            noise.filterMode = FilterMode.Bilinear;
            noise.SetPixels32(data);
            noise.Apply(false, true);
        }

        void Start()
        {
            // the fog keeps its on/off state across an arena reset: show it at once instead of fading in again
            Amount = FogRules.on ? 1f : 0f;
            Build();
        }

        void Build()
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            Vector2 half = terrain != null ? terrain.HalfSize : new Vector2(30f, 20f);
            Vector3 c = terrain != null ? terrain.transform.position : Vector3.zero;
            terrainY = c.y;
            float rim = terrain != null ? terrain.rimWidth : 0f;
            Vector2 field = half - new Vector2(rim, rim) * 0.6f;
            half += new Vector2(margin, margin);
            origin = new Vector2(c.x - half.x, c.z - half.y);
            nx = Mathf.Clamp(Mathf.CeilToInt(half.x * 2f / cellSize), 8, 512);
            nz = Mathf.Clamp(Mathf.CeilToInt(half.y * 2f / cellSize), 8, 512);
            openI0 = Mathf.Clamp(Mathf.CeilToInt((c.x - field.x - origin.x) / cellSize), 0, nx - 1);
            openI1 = Mathf.Clamp(Mathf.FloorToInt((c.x + field.x - origin.x) / cellSize) - 1, 0, nx - 1);
            openJ0 = Mathf.Clamp(Mathf.CeilToInt((c.z - field.y - origin.y) / cellSize), 0, nz - 1);
            openJ1 = Mathf.Clamp(Mathf.FloorToInt((c.z + field.y - origin.y) / cellSize) - 1, 0, nz - 1);
            int n = nx * nz;
            pixels = new byte[n];
            view = new Layer(n);
            blasts = new Layer(n);
            trails = new Layer(n);
            mask = new Texture2D(nx, nz, TextureFormat.R8, false, true);
            mask.name = "FogOfWar Mask";
            mask.wrapMode = TextureWrapMode.Clamp;
            mask.filterMode = FilterMode.Bilinear;
            mask.LoadRawTextureData(pixels);
            mask.Apply(false, false);
            if (noise == null) BuildNoise();
        }

        // ------------------------------------------------------------------ who sees what

        /// <summary>Does the fog hide <paramref name="target"/> from someone standing at <paramref name="viewer"/>?</summary>
        public static bool Hides(Vector3 viewer, Vector3 target, float viewMul)
        {
            if (I == null || !FogRules.on) return false;
            float r = FogRules.viewRadius * Mathf.Max(0.1f, viewMul);
            Vector2 t = new Vector2(target.x, target.z);
            if ((t - new Vector2(viewer.x, viewer.z)).sqrMagnitude <= r * r) return false;
            return !I.InClearing(t);
        }

        /// <summary>A bullet or rocket is at this spot: open the fog around it for a moment.</summary>
        public static void Trail(Vector3 position)
        {
            if (I == null || !FogRules.on || !FogRules.bulletsClear || I.trails == null) return;
            I.trails.refill = I.trailRefill;
            I.Stamp(I.trails, new Vector2(position.x, position.z), I.trailRadius, I.trailHold);
        }

        /// <summary>
        /// Draw this or not, without touching what else switches it on and off: vehicles and flags under a fog one can look through.
        /// Returns what is set now, so the caller can remember it.
        /// </summary>
        public static bool Cover(Renderer[] renderers, bool hide, bool was)
        {
            if (hide == was || renderers == null) return was;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) renderers[i].forceRenderingOff = hide;
            }
            return hide;
        }

        /// <summary>Is this spot under the fog for the person playing?</summary>
        public static bool HiddenFromPlayer(Vector3 position)
        {
            if (I == null || !FogRules.on) return false;
            GameManager gm = GameManager.I;
            Soldier player = gm != null ? gm.player : null;
            if (player != null)
            {
                // his own circle, and the circle of everyone on his side: a team sees together
                if (player.IsAlive && InView(player, position)) return false;
                Vector3 body;
                if (BodyOf(player, out body) && MathUtil.Flat(position - body).magnitude <= FogRules.viewRadius * DeadView) return false;
                Soldier[] bots = gm.bots;
                for (int i = 0; i < bots.Length; i++)
                {
                    Soldier b = bots[i];
                    if (b != null && b.team == player.team && b.IsAlive && InView(b, position)) return false;
                }
            }
            return !I.InClearing(new Vector2(position.x, position.z));
        }

        /// <summary>Dead, he still sees this share of his view around his body: he watches himself fall, and who did it.</summary>
        const float DeadView = 0.8f;

        static bool BodyOf(Soldier player, out Vector3 at)
        {
            Ragdoll body = player.IsAlive || player.visual == null ? null : player.visual.LastBody;
            bool there = body != null && body.Active;
            at = there ? body.Center.position : Vector3.zero;
            return there;
        }

        static bool InView(Soldier s, Vector3 position)
        {
            float r = FogRules.viewRadius * Mathf.Max(0.1f, s.FogViewMul);
            Vector3 p = s.transform.position;
            float dx = position.x - p.x, dz = position.z - p.z;
            return dx * dx + dz * dz <= r * r;
        }

        /// <summary>Open for everybody to see: a blast clearing or a fresh bullet path (not the player's own circle).</summary>
        bool InClearing(Vector2 p)
        {
            if (blasts == null) return false;
            int i = Mathf.FloorToInt((p.x - origin.x) / cellSize);
            int j = Mathf.FloorToInt((p.y - origin.y) / cellSize);
            if (i < 0 || j < 0 || i >= nx || j >= nz) return false;
            int idx = j * nx + i;
            float now = Time.time;
            return blasts.Remaining(idx, now) > 0.5f || trails.Remaining(idx, now) > 0.5f;
        }

        // ------------------------------------------------------------------ clearing

        /// <summary>Open the fog around a spot for a while, for everybody (a fight for a vehicle).</summary>
        public static void Open(Vector3 position, float radius, float seconds)
        {
            if (I == null || !FogRules.on || I.blasts == null) return;
            I.Stamp(I.blasts, new Vector2(position.x, position.z), radius, seconds);
        }

        void OnBlast(Vector3 position, ExplosionSpec spec, int team)
        {
            if (!FogRules.on || spec == null || blasts == null) return;
            float radius = Mathf.Max(blastMinRadius, spec.radius * blastRadiusMul);
            float hold = Mathf.Max(0.5f, FogRules.blastClearTime);
            blasts.refill = refillTime;
            Stamp(blasts, new Vector2(position.x, position.z), radius, hold);
        }

        /// <summary>
        /// Clear a soft circle on a layer: fully clear inside, 50 % at <paramref name="radius"/>, fog again half an edge width
        /// further out. The cells stay like that for <paramref name="hold"/> seconds and then fill up again.
        /// </summary>
        void Stamp(Layer layer, Vector2 center, float radius, float hold)
        {
            float soft = Mathf.Min(edgeSoftness, radius * 0.9f);
            float outer = radius + soft * 0.5f, inner = radius - soft * 0.5f;
            int i0 = Mathf.Max(openI0, Mathf.FloorToInt((center.x - outer - origin.x) / cellSize));
            int i1 = Mathf.Min(openI1, Mathf.CeilToInt((center.x + outer - origin.x) / cellSize));
            int j0 = Mathf.Max(openJ0, Mathf.FloorToInt((center.y - outer - origin.y) / cellSize));
            int j1 = Mathf.Min(openJ1, Mathf.CeilToInt((center.y + outer - origin.y) / cellSize));
            if (i0 > i1 || j0 > j1) return;
            float now = Time.time;
            float end = now + hold;
            float span = Mathf.Max(0.01f, outer - inner);
            for (int j = j0; j <= j1; j++)
            {
                float dz = origin.y + (j + 0.5f) * cellSize - center.y;
                int row = j * nx;
                for (int i = i0; i <= i1; i++)
                {
                    float dx = origin.x + (i + 0.5f) * cellSize - center.x;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d >= outer) continue;
                    float k = Mathf.Clamp01((outer - d) / span);
                    k = k * k * (3f - 2f * k);
                    int idx = row + i;
                    // only ever make a cell clearer or keep it clear for longer
                    if (k >= layer.Remaining(idx, now))
                    {
                        layer.shape[idx] = k;
                        layer.until[idx] = end;
                    }
                }
            }
            dirty = true;
        }

        void LateUpdate()
        {
            float target = FogRules.on ? 1f : 0f;
            Amount = Mathf.MoveTowards(Amount, target, Time.unscaledDeltaTime / Mathf.Max(0.05f, switchTime));
            if (Amount <= 0f)
            {
                if (dirty && view != null)
                {
                    // switched off: forget every clearing, so the next time it starts as a closed bank
                    view.Clear();
                    blasts.Clear();
                    trails.Clear();
                    dirty = false;
                }
                Shader.SetGlobalVector(ParamsId, Vector4.zero);
                return;
            }
            if (view == null) return;

            // the two puff layers drift in different directions; kept between 0 and 1, so the numbers stay small however long a round lasts
            float step = Time.deltaTime * drift / NoiseCells;
            driftOffset.x = Mathf.Repeat(driftOffset.x + step, 1f);
            driftOffset.y = Mathf.Repeat(driftOffset.y + step * 0.6f, 1f);
            driftOffset.z = Mathf.Repeat(driftOffset.z - step * 1.3f * 2.3f, 1f);
            driftOffset.w = Mathf.Repeat(driftOffset.w - step * 0.4f * 2.3f, 1f);
            Shader.SetGlobalVector(ParamsId, new Vector4(Amount, terrainY, 1f / NoiseCells, (int)FogRules.look));
            Shader.SetGlobalVector(DriftId, driftOffset);

            // the map of what is clear is worked out about 30 times a second, not 60: it is the expensive part on the processor,
            // and in between the edge moves 13 cm at most, inside a soft band of more than 3 m
            if (Time.unscaledTime < nextMap && dirty) return;
            nextMap = Time.unscaledTime + 0.024f;

            // the person playing: on foot, in the tank or in the helicopter (the hidden driver rides along)
            GameManager gm = GameManager.I;
            Soldier player = gm != null ? gm.player : null;
            view.refill = closeBehind;
            if (player != null && player.IsAlive)
            {
                Vector3 p = player.transform.position;
                Stamp(view, new Vector2(p.x, p.z), FogRules.viewRadius * player.FogViewMul, 0f);
            }
            Vector3 fallen;
            if (player != null && BodyOf(player, out fallen)) Stamp(view, new Vector2(fallen.x, fallen.z), FogRules.viewRadius * DeadView, 0f);
            // everyone on his side clears the fog around himself too: going together shows more
            if (player != null && gm.bots != null)
            {
                for (int i = 0; i < gm.bots.Length; i++)
                {
                    Soldier mate = gm.bots[i];
                    if (mate == null || mate.team != player.team || !mate.IsAlive) continue;
                    Vector3 at = mate.transform.position;
                    Stamp(view, new Vector2(at.x, at.z), FogRules.viewRadius * mate.FogViewMul, 0f);
                }
            }

            float now = Time.time;
            int n = pixels.Length;
            float[] a = view.shape, b = blasts.shape, c = trails.shape;
            for (int i = 0; i < n; i++)
            {
                if (a[i] <= 0f && b[i] <= 0f && c[i] <= 0f)
                {
                    pixels[i] = 0;
                    continue;
                }
                float v = Mathf.Max(view.Remaining(i, now), blasts.Remaining(i, now));
                if (c[i] > 0f) v = Mathf.Max(v, trails.Remaining(i, now));
                pixels[i] = (byte)(v * 255f + 0.5f);
            }
            mask.LoadRawTextureData(pixels);
            mask.Apply(false, false);

            Shader.SetGlobalTexture(MaskId, mask);
            Shader.SetGlobalTexture(NoiseId, noise);
            Shader.SetGlobalVector(RectId, new Vector4(origin.x, origin.y, 1f / (nx * cellSize), 1f / (nz * cellSize)));
            Shader.SetGlobalVector(SizeId, new Vector4(nx, nz, 0f, 0f));
        }
    }
}
