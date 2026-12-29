using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// DEMO, easy to remove: a house the horde can conquer. Steer up to it and the zombies climb the walls, cover the roof and
    /// tear it apart piece by piece until it falls. The climbing itself is in HordeSimJob. To take the demo out: delete this
    /// script and the lines marked HOUSE DEMO in HordeJobs, HordeManager and HordeSceneBuilder.
    /// </summary>
    public class HordeHouse : MonoBehaviour
    {
        [Tooltip("The ground the house stands on. Must not be turned.")]
        public BoxCollider footprint;
        public float wallHeight = 3.2f;
        public float roofRise = 2.4f;
        [Tooltip("Every zombie on the house takes one point per second.")]
        public float health = 2600f;
        [Tooltip("The attack starts when the leader (or the steering point) is this close to the walls.")]
        public float attackDistance = 6f;
        [Tooltip("Zombies up to this far from the walls join in.")]
        public float reach = 13f;
        [Tooltip("The house stands again this long after it fell, once the horde has left.")]
        public float rebuildAfter = 10f;

        struct Piece
        {
            public Vector3 home, pos, size, vel;
            public Quaternion homeTurn, turn;
            public Vector3 spinAxis;
            public float spin;
            public float life;
            public int paint;
            public bool loose, gone, stays;
        }

        const int Paints = 4; // 0 = roof, 1 = roof darker, 2 = wall, 3 = windows and doors

        HordeManager m;
        HouseShape shape;
        Piece[] pieces;
        int[] order;
        int loosened;
        float left;
        float fallenFor;
        bool attacked;
        Mesh box;
        readonly Material[] paint = new Material[Paints];
        readonly Matrix4x4[][] matrices = new Matrix4x4[Paints][];
        readonly int[] draw = new int[Paints];
        Matrix4x4 inside;
        System.Random random = new System.Random(5);

        RectTransform bar, fill;
        Text title;
        Canvas canvas;

        public void Init(HordeManager manager)
        {
            m = manager;
            Bounds b = footprint.bounds;
            shape = new HouseShape
            {
                present = 1, standing = 1, centre = new Unity.Mathematics.float2(b.center.x, b.center.z),
                half = new Unity.Mathematics.float2(b.extents.x, b.extents.z), wall = wallHeight, rise = roofRise, reach = reach,
            };
            box = HordeMeshes.Bar();
            paint[0] = m.Tint("House Roof", new Color(0.72f, 0.34f, 0.22f), Color.white, Color.black, 0f);
            paint[1] = m.Tint("House Roof Dark", new Color(0.56f, 0.25f, 0.18f), Color.white, Color.black, 0f);
            paint[2] = m.Tint("House Wall", new Color(0.86f, 0.8f, 0.66f), Color.white, Color.black, 0f);
            paint[3] = m.Tint("House Dark", new Color(0.13f, 0.12f, 0.16f), Color.white, Color.black, 0f);
            BuildPieces(b);
            for (int p = 0; p < Paints; p++) matrices[p] = new Matrix4x4[pieces.Length + 1];
            left = health;
            BuildBar();
        }

        void OnDestroy()
        {
            if (box != null) Destroy(box);
            foreach (Material p in paint) if (p != null) Destroy(p);
        }

        public bool Standing { get { return shape.standing != 0; } }

        public HouseShape Shape(Unity.Mathematics.float2 focus)
        {
            if (m == null) return default(HouseShape);
            attacked = shape.standing != 0 && shape.Outside(focus) < attackDistance;
            shape.attack = (byte)(attacked ? 1 : 0);
            return shape;
        }

        public void Step(float dt, int zombies)
        {
            if (m == null) return;
            if (shape.standing != 0)
            {
                if (attacked && zombies > 0)
                {
                    left -= zombies * dt;
                    // half of it goes piece by piece, the rest when it falls
                    int due = Mathf.Min((int)((1f - left / health) * 0.5f * order.Length), order.Length);
                    while (loosened < due) Loosen(order[loosened++], 1f);
                    if (left <= 0f) Fall();
                }
            }
            else
            {
                fallenFor += dt;
                if (fallenFor > rebuildAfter)
                {
                    if (m.AnyZombieNear(shape.centre, Mathf.Max(shape.half.x, shape.half.y) + 4f)) fallenFor = rebuildAfter - 1f;
                    else Restore();
                }
            }

            for (int i = 0; i < pieces.Length; i++)
            {
                if (!pieces[i].loose || pieces[i].gone) continue;
                Piece p = pieces[i];
                if (p.vel.sqrMagnitude > 0.0001f || p.pos.y > 0.12f)
                {
                    p.vel.y -= 16f * dt;
                    p.pos += p.vel * dt;
                    p.turn = Quaternion.AngleAxis(p.spin * dt, p.spinAxis) * p.turn;
                    if (p.pos.y < 0.12f)
                    {
                        p.pos.y = 0.12f;
                        p.vel = Vector3.zero;
                        p.turn = Quaternion.Euler(0f, p.spin, 0f) * Quaternion.Euler(Mathf.Abs(p.size.y) > 0.3f ? 90f : 0f, 0f, 0f);
                    }
                }
                else if (!p.stays)
                {
                    p.life -= dt;
                    if (p.life <= 0f) p.gone = true;
                }
                pieces[i] = p;
            }
        }

        void Fall()
        {
            left = 0f;
            fallenFor = 0f;
            attacked = false;
            shape.standing = 0;
            shape.attack = 0;
            for (int i = 0; i < pieces.Length; i++) if (!pieces[i].loose) Loosen(i, 1.6f);
            for (int i = 0; m.threats != null && i < 16; i++)
            {
                Vector3 at = new Vector3(shape.centre.x + Range(-1f, 1f) * shape.half.x, Range(0.3f, wallHeight), shape.centre.y + Range(-1f, 1f) * shape.half.y);
                m.threats.AddDust(at, 3.2f, Range(0.8f, 1.5f));
            }
            m.SetHouseSolid(false);
        }

        /// <summary>The house as new.</summary>
        public void Restore()
        {
            if (m == null) return;
            for (int i = 0; i < pieces.Length; i++)
            {
                pieces[i].loose = false;
                pieces[i].gone = false;
                pieces[i].pos = pieces[i].home;
                pieces[i].turn = pieces[i].homeTurn;
            }
            loosened = 0;
            left = health;
            shape.standing = 1;
            shape.attack = 0;
            attacked = false;
            m.SetHouseSolid(true);
        }

        void Loosen(int i, float force)
        {
            if (pieces[i].loose) return;
            Vector3 centre = new Vector3(shape.centre.x, wallHeight * 0.5f, shape.centre.y);
            Vector3 away = pieces[i].pos - centre;
            away.y = 0f;
            away = away.normalized + new Vector3(Range(-0.5f, 0.5f), 0f, Range(-0.5f, 0.5f));
            pieces[i].loose = true;
            pieces[i].vel = away * Range(1.5f, 4.5f) * force + Vector3.up * Range(3f, 7f) * force;
            pieces[i].spinAxis = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)).normalized;
            pieces[i].spin = Range(200f, 700f);
            pieces[i].life = Range(1.5f, 4f);
            pieces[i].stays = random.NextDouble() < 0.35;
            if (m.threats != null) m.threats.AddDust(pieces[i].pos, 1.1f, 0.5f);
        }

        float Range(float a, float b)
        {
            return a + (b - a) * (float)random.NextDouble();
        }

        public void Render()
        {
            if (m == null) return;
            for (int p = 0; p < Paints; p++) draw[p] = 0;
            if (shape.standing != 0) matrices[3][draw[3]++] = inside;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].gone) continue;
                int p = pieces[i].paint;
                float shrink = pieces[i].loose && !pieces[i].stays ? Mathf.Clamp01(pieces[i].life / 0.4f) : 1f;
                matrices[p][draw[p]++] = Matrix4x4.TRS(pieces[i].pos, pieces[i].turn, pieces[i].size * shrink);
            }
            for (int p = 0; p < Paints; p++)
            {
                if (draw[p] > 0) Graphics.RenderMeshInstanced(m.Params(paint[p], true), box, 0, matrices[p], draw[p]);
            }
            ShowBar();
        }

        // ------------------------------------------------------------------ building it

        void BuildPieces(Bounds b)
        {
            List<Piece> list = new List<Piece>();
            float hx = b.extents.x, hz = b.extents.z;
            Vector3 c = new Vector3(b.center.x, 0f, b.center.z);

            // roof: two slopes, the ridge along x
            const int Along = 8, Up = 4;
            float slope = Mathf.Sqrt(hz * hz + roofRise * roofRise);
            float angle = Mathf.Atan2(roofRise, hz) * Mathf.Rad2Deg;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int x = 0; x < Along; x++)
                {
                    for (int u = 0; u < Up; u++)
                    {
                        float t = (u + 0.5f) / Up;
                        Vector3 at = c + new Vector3((x + 0.5f) / Along * 2f * hx - hx, wallHeight + roofRise * t - 0.12f, side * hz * (1f - t));
                        Add(list, at, Quaternion.Euler(side * angle, 0f, 0f), new Vector3(2f * hx / Along * 0.97f, 0.16f, slope / Up * 0.98f), (x + u) % 2);
                    }
                }
            }
            // walls, two rows of panels; some are windows, one is the door
            for (int row = 0; row < 2; row++)
            {
                float y = wallHeight * (row + 0.5f) / 2f;
                const int Long = 8, Short = 6;
                for (int i = 0; i < Long; i++)
                {
                    float x = (i + 0.5f) / Long * 2f * hx - hx;
                    bool window = row == 1 && i % 3 == 1;
                    bool door = row == 0 && i == 4;
                    Add(list, c + new Vector3(x, y, -hz + 0.12f), Quaternion.identity, new Vector3(2f * hx / Long * 0.98f, wallHeight / 2f * 0.98f, 0.24f), window || door ? 3 : 2);
                    Add(list, c + new Vector3(x, y, hz - 0.12f), Quaternion.identity, new Vector3(2f * hx / Long * 0.98f, wallHeight / 2f * 0.98f, 0.24f), window ? 3 : 2);
                }
                for (int i = 0; i < Short; i++)
                {
                    float z = (i + 0.5f) / Short * 2f * hz - hz;
                    bool window = row == 1 && (i == 1 || i == 4);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Add(list, c + new Vector3(side * (hx - 0.12f), y, z), Quaternion.identity, new Vector3(0.24f, wallHeight / 2f * 0.98f, 2f * hz / Short * 0.98f), window ? 3 : 2);
                    }
                }
            }
            // the pointed ends under the roof, in steps
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 4; k++)
                {
                    float t = (k + 0.5f) / 4f;
                    Add(list, c + new Vector3(side * (hx - 0.15f), wallHeight + roofRise * t - 0.2f, 0f), Quaternion.identity, new Vector3(0.24f, roofRise / 4f, 2f * hz * (1f - t) * 0.94f), 2);
                }
            }
            pieces = list.ToArray();
            inside = Matrix4x4.TRS(c + Vector3.up * wallHeight * 0.5f, Quaternion.identity, new Vector3(2f * hx - 0.6f, wallHeight, 2f * hz - 0.6f));

            // the order in which they come off: at random, but the roof mostly first
            order = new int[pieces.Length];
            float[] when = new float[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
            {
                order[i] = i;
                when[i] = (float)random.NextDouble() + (pieces[i].paint < 2 ? 0f : 0.35f);
            }
            System.Array.Sort(when, order);
        }

        static void Add(List<Piece> list, Vector3 at, Quaternion turn, Vector3 size, int paintIndex)
        {
            list.Add(new Piece { home = at, pos = at, homeTurn = turn, turn = turn, size = size, paint = paintIndex });
        }

        // ------------------------------------------------------------------ the bar over the house

        void BuildBar()
        {
            GameObject go = new GameObject("House Bar", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            bar = Panel("Back", canvas.transform, new Color(0.2f, 0.05f, 0.06f, 0.9f));
            bar.sizeDelta = new Vector2(330f, 34f);
            fill = Panel("Fill", bar, new Color(1f, 0.5f, 0.15f));
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(4f, 4f);
            fill.offsetMax = new Vector2(-4f, -4f);
            GameObject t = new GameObject("Title", typeof(RectTransform), typeof(Text));
            t.transform.SetParent(bar, false);
            title = t.GetComponent<Text>();
            title.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            title.fontSize = 30;
            title.fontStyle = FontStyle.Bold;
            title.alignment = TextAnchor.LowerCenter;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.raycastTarget = false;
            title.rectTransform.anchoredPosition = new Vector2(0f, 42f);
            title.rectTransform.sizeDelta = new Vector2(400f, 40f);
            canvas.enabled = false;
        }

        static RectTransform Panel(string panelName, Transform parent, Color color)
        {
            GameObject go = new GameObject(panelName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return go.GetComponent<RectTransform>();
        }

        int shownPercent = -1;

        void ShowBar()
        {
            Camera cam = Camera.main;
            bool show = cam != null && shape.standing != 0 && (attacked || left < health);
            if (canvas.enabled != show) canvas.enabled = show;
            if (!show) return;
            Vector3 at = cam.WorldToScreenPoint(new Vector3(shape.centre.x, wallHeight + roofRise + 2.6f, shape.centre.y));
            at.z = 0f;
            at.x = Mathf.Clamp(at.x, 190f * canvas.scaleFactor, Screen.width - 190f * canvas.scaleFactor);
            at.y = Mathf.Min(at.y, Screen.height - 75f * canvas.scaleFactor);
            bar.position = at;
            float part = Mathf.Clamp01(left / health);
            fill.anchorMax = new Vector2(Mathf.Max(part, 0.02f), 1f);
            int percent = Mathf.CeilToInt(part * 100f);
            if (percent == shownPercent) return;
            shownPercent = percent;
            title.text = "HOUSE HP  " + percent + "%";
        }
    }
}
