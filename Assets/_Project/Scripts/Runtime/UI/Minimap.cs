using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The small map in the corner of the screen. It shows the ground as it is (high ground, water, rock, walls, tall grass),
    /// your team, the bases and the flags. Enemies show only while your team sees them, and the enemy flag only once
    /// somebody of your side has found it: the map is no way around the fog.
    /// </summary>
    public class Minimap : MonoBehaviour
    {
        public RawImage ground;
        [Tooltip("Parent of the markers; covers the same rectangle as the ground picture.")]
        public RectTransform dots;
        public Sprite dot;
        public Sprite flag;
        public Sprite ring;
        [Tooltip("Points across the picture of the ground (its height follows from the shape of the arena).")]
        public int width = 128;
        [Tooltip("Seconds between two pictures of the ground (walls fall, holes are dug).")]
        public float refreshEvery = 2.5f;

        [Header("Ground")]
        public Color floorColor = new Color(0.55f, 0.57f, 0.52f, 1f);
        public Color highColor = new Color(0.86f, 0.82f, 0.68f, 1f);
        public Color lowColor = new Color(0.4f, 0.36f, 0.3f, 1f);
        public Color rockColor = new Color(0.2f, 0.22f, 0.27f, 1f);
        public Color waterColor = new Color(0.25f, 0.6f, 0.95f, 1f);
        public Color wallColor = new Color(0.13f, 0.14f, 0.18f, 1f);
        public Color grassColor = new Color(0.36f, 0.66f, 0.3f, 1f);
        [Tooltip("Walls that cannot be destroyed.")]
        public Color solidColor = new Color(0.03f, 0.04f, 0.07f, 1f);
        public Color towerColor = new Color(0.62f, 0.43f, 0.22f, 1f);

        [Header("Markers")]
        public Color selfColor = Color.white;
        public Color friendColor = new Color(0.3f, 0.7f, 1f, 1f);
        public Color foeColor = new Color(1f, 0.3f, 0.25f, 1f);
        public Color vehicleColor = new Color(0.75f, 0.85f, 0.35f, 1f);
        public Color crateColor = new Color(1f, 0.82f, 0.25f, 1f);

        Texture2D picture;
        Color32[] pixels;
        // the ground without the storm on it
        Color32[] plain;
        float nextStorm;
        [Header("Battle royale")]
        public Color stormColor = new Color(0.46f, 0.2f, 0.85f, 1f);
        public Color nextCircleColor = Color.white;
        int w, h;
        Vector2 min, size;
        float nextRefresh;
        GrassPatch[] grass;
        readonly List<Image> pool = new List<Image>();
        int used;

        void OnDestroy()
        {
            if (picture != null) Destroy(picture);
        }

        bool Prepare()
        {
            if (picture != null) return true;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null || !terrain.Ready) return false;
            // the part you can walk on, with a thin frame of the rock around it
            Vector2 half = terrain.HalfSize - Vector2.one * Mathf.Max(0f, terrain.rimWidth - 1.2f);
            Vector3 c = terrain.transform.position;
            min = new Vector2(c.x - half.x, c.z - half.y);
            size = half * 2f;
            w = Mathf.Clamp(width, 32, 256);
            h = Mathf.Max(8, Mathf.RoundToInt(w * size.y / size.x));
            pixels = new Color32[w * h];
            picture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            picture.name = "Minimap";
            picture.wrapMode = TextureWrapMode.Clamp;
            picture.filterMode = FilterMode.Bilinear;
            if (ground != null) ground.texture = picture;
            grass = FindObjectsByType<GrassPatch>(FindObjectsSortMode.None);
            return true;
        }

        /// <summary>Paint the ground: one sample of the terrain per point, then tall grass and whatever is left of the walls.</summary>
        void Paint()
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null) return;
            Color32 floor = floorColor, high = highColor, low = lowColor, rock = rockColor, water = waterColor;
            Color32 deep = Color.Lerp(waterColor, Color.black, 0.28f);
            Color32 mid = Color.Lerp(floorColor, highColor, 0.5f);
            for (int j = 0; j < h; j++)
            {
                float z = min.y + (j + 0.5f) / h * size.y;
                int row = j * w;
                for (int i = 0; i < w; i++)
                {
                    float x = min.x + (i + 0.5f) / w * size.x;
                    Color32 c;
                    if (terrain.IsSolidWall(x, z)) c = rock;
                    else if (terrain.WaterDepth(x, z) > 0.08f) c = terrain.WaterDepth(x, z) > 0.45f ? deep : water;
                    else
                    {
                        float y = terrain.SampleHeight(x, z);
                        c = y > 1.2f ? high : y > 0.5f ? mid : y < -0.45f ? low : floor;
                    }
                    pixels[row + i] = c;
                }
            }
            if (grass != null)
            {
                for (int k = 0; k < grass.Length; k++)
                {
                    if (grass[k] == null) continue;
                    Box(grass[k].transform, grass[k].size, grassColor, 0.75f);
                }
            }
            List<CarvableBlock> walls = CarvableBlock.All;
            for (int k = 0; k < walls.Count; k++)
            {
                CarvableBlock b = walls[k];
                if (b == null || b.Remaining < 0.3f) continue;
                if (b.boxes != null && b.boxes.Length > 0) continue;
                Box(b.transform, b.size, wallColor, 1f);
            }
            for (int k = 0; k < SolidWall.All.Count; k++)
            {
                SolidWall s = SolidWall.All[k];
                if (s != null) Box(s.transform, s.size + new Vector2(0f, 0.3f), solidColor, 1f);
            }
            for (int k = 0; k < Watchtower.All.Count; k++)
            {
                Watchtower t = Watchtower.All[k];
                if (t != null && t.Standing) Box(t.transform, new Vector2(1.7f, 1.7f), towerColor, 1f);
            }
            if (RoyaleMatch.I != null)
            {
                if (plain == null) plain = new Color32[pixels.Length];
                pixels.CopyTo(plain, 0);
                PaintStorm();
                return;
            }
            picture.SetPixels32(pixels);
            picture.Apply(false);
        }

        /// <summary>The storm lies purple over everything outside the circle, and a white line shows where the next one will be.</summary>
        void PaintStorm()
        {
            RoyaleMatch m = RoyaleMatch.I;
            float r2 = m.Radius * m.Radius, px = size.x / w, edge = px * 0.75f;
            Color32 storm = stormColor, line = nextCircleColor;
            for (int j = 0; j < h; j++)
            {
                float z = min.y + (j + 0.5f) / h * size.y;
                float dz = z - m.Center.z, nz = z - m.NextCenter.z;
                for (int i = 0; i < w; i++)
                {
                    float x = min.x + (i + 0.5f) * px;
                    float dx = x - m.Center.x, nx = x - m.NextCenter.x;
                    Color32 c = plain[j * w + i];
                    if (dx * dx + dz * dz > r2) c = Color32.Lerp(c, storm, 0.62f);
                    if (m.NextRadius < m.Radius - 0.5f && Mathf.Abs(Mathf.Sqrt(nx * nx + nz * nz) - m.NextRadius) < edge) c = line;
                    pixels[j * w + i] = c;
                }
            }
            picture.SetPixels32(pixels);
            picture.Apply(false);
        }

        /// <summary>A rectangle on the ground (its transform's position and turn, size.x along its right, size.y along its forward).</summary>
        void Box(Transform t, Vector2 boxSize, Color color, float strength)
        {
            Vector3 p = t.position;
            Vector3 right = t.right, forward = t.forward;
            float hx = boxSize.x * 0.5f, hz = boxSize.y * 0.5f;
            float reach = Mathf.Sqrt(hx * hx + hz * hz);
            int i0 = Mathf.Clamp(Mathf.FloorToInt((p.x - reach - min.x) / size.x * w), 0, w - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((p.x + reach - min.x) / size.x * w), 0, w - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((p.z - reach - min.y) / size.y * h), 0, h - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((p.z + reach - min.y) / size.y * h), 0, h - 1);
            // a thin wall is still at least one point wide
            float padX = size.x / w * 0.5f, padZ = size.y / h * 0.5f;
            float pad = Mathf.Max(padX, padZ);
            for (int j = j0; j <= j1; j++)
            {
                float z = min.y + (j + 0.5f) / h * size.y - p.z;
                for (int i = i0; i <= i1; i++)
                {
                    float x = min.x + (i + 0.5f) / w * size.x - p.x;
                    float lx = x * right.x + z * right.z, lz = x * forward.x + z * forward.z;
                    if (Mathf.Abs(lx) > hx + pad || Mathf.Abs(lz) > hz + pad) continue;
                    int idx = j * w + i;
                    pixels[idx] = Color32.Lerp(pixels[idx], color, strength);
                }
            }
        }

        void Mark(Vector3 world, Sprite sprite, Color color, float sizePx)
        {
            if (dots == null) return;
            Image img;
            if (used < pool.Count) img = pool[used];
            else
            {
                var go = new GameObject("Mark", typeof(RectTransform));
                go.layer = gameObject.layer;
                go.transform.SetParent(dots, false);
                img = go.AddComponent<Image>();
                img.raycastTarget = false;
                pool.Add(img);
            }
            used++;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            img.sprite = sprite;
            img.color = color;
            RectTransform r = img.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(Mathf.Clamp01((world.x - min.x) / size.x), Mathf.Clamp01((world.z - min.y) / size.y));
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = new Vector2(sizePx, sizePx);
        }

        void LateUpdate()
        {
            if (!Prepare()) return;
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + refreshEvery;
                Paint();
            }
            if (plain != null && RoyaleMatch.I != null && Time.unscaledTime >= nextStorm)
            {
                nextStorm = Time.unscaledTime + 0.25f;
                PaintStorm();
            }
            used = 0;
            GameManager gm = GameManager.I;
            Soldier player = gm != null ? gm.player : null;
            if (player != null)
            {
                float pxPerMeter = dots != null ? dots.rect.width / Mathf.Max(1f, size.x) : 1f;
                CtfMatch match = CtfMatch.I;
                if (match != null)
                {
                    for (int team = 0; team < 2; team++)
                        Mark(match.BasePosition(team), ring, team == player.team ? friendColor : foeColor, 20f);
                }
                List<DestructibleProp> crates = DestructibleProp.LootCrates;
                for (int i = 0; i < crates.Count; i++)
                {
                    if (crates[i] != null && !FogOfWar.HiddenFromPlayer(crates[i].transform.position)) Mark(crates[i].transform.position, dot, crateColor, 7f);
                }
                for (int i = 0; i < Vehicle.All.Count; i++)
                {
                    Vehicle v = Vehicle.All[i];
                    if (v != null && !FogOfWar.HiddenFromPlayer(v.transform.position)) Mark(v.transform.position, dot, vehicleColor, 13f);
                }
                // the tank or helicopter that can be claimed: everybody knows where it is, fog or not
                VehicleMission mission = VehicleMission.I;
                if (mission != null && mission.Active && ring != null)
                {
                    int team = mission.Now == VehicleMission.Phase.Claimed && mission.Current != null ? mission.Current.OwnerTeam : mission.ClaimTeam;
                    Color mc = VehicleMission.TeamColor(team);
                    float beat = 1f + 0.18f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * (mission.Claiming || mission.Contested ? 7f : 2.5f)));
                    Mark(mission.Spot, ring, mc, Mathf.Max(20f, mission.radius * 2f * pxPerMeter) * beat);
                    Mark(mission.Spot, dot, mc, 12f);
                }
                // how far each of your side sees: the circles the fog leaves open
                if (FogRules.on && ring != null && player.IsAlive)
                    Mark(player.transform.position, ring, new Color(1f, 1f, 1f, 0.35f), FogRules.viewRadius * player.FogViewMul * 2f * pxPerMeter);
                for (int i = 0; i < gm.bots.Length; i++)
                {
                    Soldier s = gm.bots[i];
                    if (s == null || !s.IsAlive) continue;
                    bool friend = s.team == player.team;
                    if (!friend && !s.CarryingFlag && (s.Concealed || FogOfWar.HiddenFromPlayer(s.transform.position))) continue;
                    Mark(s.transform.position, dot, friend ? friendColor : foeColor, 11f);
                }
                if (match != null)
                {
                    Flag ours = match.FlagOf(player.team), theirs = match.EnemyFlagOf(player.team);
                    if (ours != null) Mark(ours.transform.position, flag, friendColor, 24f);
                    if (theirs != null && (match.Knows(player.team) || theirs.Current != Flag.State.Home)) Mark(theirs.transform.position, flag, foeColor, 24f);
                }
                if (player.IsAlive) Mark(player.transform.position, dot, selfColor, 14f);
            }
            for (int i = used; i < pool.Count; i++)
            {
                if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
            }
        }
    }
}
