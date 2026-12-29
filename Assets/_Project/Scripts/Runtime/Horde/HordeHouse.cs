using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// DEMO, easy to remove: a house the horde can take. Push the horde into it: with enough zombies the mass heaps up against
    /// the walls, floods over the roof and shakes the house until it comes down under them. With too few they only scratch at it.
    /// Steer away at any moment and they let go. The climbing itself is in HordeSimJob. To take the demo out: delete this script
    /// and the lines marked HOUSE DEMO in HordeJobs, HordeManager, HordeInput and HordeSceneBuilder.
    /// </summary>
    public class HordeHouse : MonoBehaviour
    {
        [Tooltip("The ground the house stands on. Must not be turned.")]
        public BoxCollider footprint;
        public float wallHeight = 3.2f;
        public float roofRise = 2.4f;

        [Header("Taking it")]
        [Tooltip("The horde has to be this big to bring the house down.")]
        public int zombiesNeeded = 200;
        [Tooltip("How much it takes. 420 = about 9 seconds with 300 zombies, faster with more.")]
        public float toughness = 420f;
        [Tooltip("The attack starts when you push towards the house from this close, in metres.")]
        public float grabDistance = 5f;
        [Tooltip("Share of the horde that goes up on the roof once it is big enough.")]
        [Range(0f, 1f)] public float roofShare = 0.94f;
        [Tooltip("A moment of slow motion when it falls.")]
        public bool slowMotion = true;
        [Tooltip("The house stands again this long after it fell, once the horde has left.")]
        public float rebuildAfter = 10f;

        struct Piece
        {
            public Matrix4x4 home;
            public Vector3 pos, size, vel, spinAxis;
            public Quaternion turn;
            public float spin, life;
            public int paint;
            public bool loose, gone, stays;
        }

        const int Paints = 4; // 0 = roof, 1 = roof darker, 2 = wall, 3 = windows and doors
        const float FallTime = 0.7f;

        HordeManager m;
        HordeCamera cam;
        HouseShape shape;
        Piece[] pieces;
        int[] order;
        int loosened;
        float left;
        float fallenFor;
        bool attacked, enough, falling;
        float leaving, attackTime, fall, pile, dustDebt;
        float slowFor;
        int horde, onHouse;
        Vector3 middle;
        Mesh box;
        readonly Material[] paint = new Material[Paints];
        readonly Matrix4x4[][] matrices = new Matrix4x4[Paints][];
        readonly int[] draw = new int[Paints];
        Matrix4x4 inside;
        Matrix4x4 root = Matrix4x4.identity;
        Quaternion rootTurn = Quaternion.identity;
        readonly System.Random random = new System.Random(5);

        public bool Standing { get { return shape.standing != 0; } }

        /// <summary>Extra room for the steering point. While the horde sits on the house its middle is the house, so without this the point could never get away.</summary>
        public float LeashBonus { get { return m != null && (attacked || shape.released < 2.5f) ? 9f : 0f; } }

        public void Init(HordeManager manager)
        {
            m = manager;
            cam = m.cameraTransform != null ? m.cameraTransform.GetComponent<HordeCamera>() : null;
            Bounds b = footprint.bounds;
            middle = new Vector3(b.center.x, 0f, b.center.z);
            shape = new HouseShape
            {
                present = 1, standing = 1, centre = new float2(b.center.x, b.center.z), half = new float2(b.extents.x, b.extents.z),
                wall = wallHeight, rise = roofRise, rush = 1f, released = 99f,
            };
            box = HordeMeshes.Bar();
            paint[0] = m.Tint("House Roof", new Color(0.72f, 0.34f, 0.22f), Color.white, Color.black, 0f);
            paint[1] = m.Tint("House Roof Dark", new Color(0.56f, 0.25f, 0.18f), Color.white, Color.black, 0f);
            paint[2] = m.Tint("House Wall", new Color(0.86f, 0.8f, 0.66f), Color.white, Color.black, 0f);
            paint[3] = m.Tint("House Dark", new Color(0.13f, 0.12f, 0.16f), Color.white, Color.black, 0f);
            BuildPieces(b.extents.x, b.extents.z);
            for (int p = 0; p < Paints; p++) matrices[p] = new Matrix4x4[pieces.Length + 1];
            left = toughness;
            BuildSigns();
        }

        void OnDestroy()
        {
            if (slowFor > 0f) Time.timeScale = 1f;
            if (box != null) Destroy(box);
            foreach (Material p in paint) if (p != null) Destroy(p);
        }

        // ------------------------------------------------------------------ the fight

        /// <summary>
        /// Before the horde moves: is it attacking? It starts by pushing the stick towards the house from close by, goes on while
        /// the stick is let go, and ends as soon as the stick points along the wall or away from it.
        /// </summary>
        public HouseShape Shape(float2 focus, float2 wish, int zombies, float packRadius, float dt)
        {
            if (m == null) return default(HouseShape);
            horde = zombies;
            float outside = shape.Outside(focus);
            bool steering = math.lengthsq(wish) > 0.3f;
            float2 nearest = math.clamp(focus, shape.centre - shape.half, shape.centre + shape.half);
            float2 towards = math.normalizesafe(outside > 0.05f ? nearest - focus : shape.centre - focus);
            float push = steering ? math.dot(math.normalize(wish), towards) : 0f;
            shape.released += dt;

            if (falling) attacked = true;
            else if (shape.standing == 0) attacked = false;
            else if (!attacked)
            {
                if (steering && push > 0.35f && outside < grabDistance)
                {
                    attacked = true;
                    leaving = 0f;
                    attackTime = 0f;
                    enough = zombies >= zombiesNeeded;
                    if (enough) Overrun();
                }
            }
            else
            {
                leaving = steering && push < 0.15f ? leaving + dt : 0f;
                if (leaving > 0.1f || outside > grabDistance + packRadius + 6f)
                {
                    attacked = false;
                    shape.released = 0f;
                }
                // infected people can tip the scale in the middle of it
                if (!enough && zombies >= zombiesNeeded)
                {
                    enough = true;
                    attackTime = 0f;
                    Overrun();
                }
            }

            if (attacked) attackTime += dt;
            float mass = Mathf.Clamp01((zombies - zombiesNeeded) / 400f);
            float wantPile = !attacked ? 0f : (enough ? 0.62f + 0.38f * mass : 0.12f);
            pile = Mathf.MoveTowards(pile, wantPile, dt * (attacked ? 0.55f : 2.5f));
            shape.attack = (byte)(attacked ? 1 : 0);
            shape.climbers = enough ? roofShare : 0.12f;
            shape.pile = pile;
            shape.ramp = 0.6f + 3f * pile;
            shape.rush = enough ? 1.25f + 0.25f * mass : 0.8f;
            shape.reach = 9f + packRadius;
            return shape;
        }

        /// <summary>After the horde has moved.</summary>
        public void Step(float dt, int zombiesOnHouse)
        {
            if (m == null) return;
            onHouse = zombiesOnHouse;
            float hp = Mathf.Clamp01(left / toughness);
            float heat = 0f;

            if (falling) StepFall(dt);
            else if (shape.standing != 0)
            {
                if (attacked && enough && zombiesOnHouse > 0)
                {
                    // more zombies are faster, but not in proportion, and it takes two seconds to get going
                    left -= Mathf.Pow(zombiesOnHouse, 0.7f) * Mathf.Clamp01(attackTime / 2f) * dt;
                    hp = Mathf.Clamp01(left / toughness);
                    heat = Mathf.Clamp01(attackTime / 1.5f) * (0.35f + 0.65f * (1f - hp));
                    int due = Mathf.Min((int)((1f - hp) * 0.42f * order.Length), order.Length);
                    while (loosened < due) Loosen(order[loosened++], 1f);
                    AssaultDust(dt, heat);
                    if (cam != null) cam.Rumble(0.2f + 0.3f * heat);
                    if (left <= 0f) StartFall();
                }
                // it sinks and leans as it gives way, and trembles while they are on it
                float sag = (1f - hp) * (1f - hp) * 0.7f;
                float t = Time.time;
                Vector3 tremble = new Vector3(Mathf.Sin(t * 47f), 0f, Mathf.Cos(t * 53f)) * (0.03f + 0.07f * heat) * (heat > 0f ? 1f : 0f);
                rootTurn = Quaternion.Euler(Mathf.Sin(t * 5.3f) * 1.4f * heat, 0f, Mathf.Sin(t * 4.1f) * 2.2f * heat + (1f - hp) * 1.5f);
                root = Matrix4x4.TRS(middle + tremble + Vector3.down * sag, rootTurn, Vector3.one);
                if (!falling)
                {
                    shape.wall = wallHeight - sag;
                    shape.rise = roofRise;
                }
            }
            else
            {
                fallenFor += dt;
                if (fallenFor > rebuildAfter)
                {
                    if (m.AnyZombieNear(shape.centre, math.cmax(shape.half) + 4f)) fallenFor = rebuildAfter - 1f;
                    else Restore();
                }
            }
            if (cam != null) cam.wantDrama = falling ? 1f : (attacked && enough ? Mathf.Clamp01(0.55f + 0.45f * (1f - hp)) : 0f);
            StepPieces(dt);
        }

        void Overrun()
        {
            Announce("OVERRUN!", new Color(0.45f, 1f, 0.4f));
            if (cam != null) cam.Shake(0.45f);
            for (int i = 0; m.threats != null && i < 14; i++) m.threats.AddDust(OnEdge(0.6f), new Vector3(0f, 1.2f, 0f), Range(1f, 1.8f), Range(0.5f, 0.9f));
        }

        void AssaultDust(float dt, float heat)
        {
            if (m.threats == null) return;
            dustDebt += dt * (8f + 20f * heat);
            while (dustDebt > 1f)
            {
                dustDebt -= 1f;
                Vector3 at = OnEdge(0.9f);
                at.y = Range(0.2f, wallHeight);
                m.threats.AddDust(at, (at - middle).normalized * 1.5f + Vector3.up, Range(0.5f, 1.2f), Range(0.35f, 0.8f));
            }
        }

        void StartFall()
        {
            left = 0f;
            falling = true;
            fall = 0f;
            if (cam != null) cam.Shake(1f);
            if (slowMotion && Mathf.Approximately(Time.timeScale, 1f)) slowFor = 0.75f;
        }

        /// <summary>The walls give way and the roof comes down with everybody on it.</summary>
        void StepFall(float dt)
        {
            fall += dt / FallTime;
            float f = Mathf.Clamp01(fall);
            float down = f * f;
            root = Matrix4x4.TRS(middle, Quaternion.Euler(3f * down, 0f, 7f * down), new Vector3(1f + 0.12f * down, 1f - 0.9f * down, 1f + 0.12f * down));
            rootTurn = Quaternion.Euler(3f * down, 0f, 7f * down);
            shape.wall = Mathf.Max(0.2f, wallHeight * (1f - 0.95f * down));
            shape.rise = roofRise * (1f - 0.9f * down);
            int due = Mathf.Min((int)((0.42f + 0.3f * f) * order.Length), order.Length);
            while (loosened < due) Loosen(order[loosened++], 1.3f);
            if (f < 1f) return;

            falling = false;
            attacked = false;
            fallenFor = 0f;
            shape.standing = 0;
            shape.attack = 0;
            pile = 0f;
            for (int i = 0; i < pieces.Length; i++) if (!pieces[i].loose) Loosen(i, 1.7f);
            if (cam != null) cam.Shake(1f);
            Announce("DEMOLISHED!", new Color(1f, 0.75f, 0.2f));
            if (m.threats != null)
            {
                for (int i = 0; i < 28; i++)
                {
                    float a = Mathf.PI * 2f * i / 28f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    m.threats.AddDust(middle + Vector3.Scale(d, new Vector3(shape.half.x, 0f, shape.half.y)) + Vector3.up * 0.6f, d * Range(9f, 14f) + Vector3.up, Range(2f, 3.2f), Range(0.8f, 1.3f));
                }
                for (int i = 0; i < 14; i++) m.threats.AddDust(middle + new Vector3(Range(-1f, 1f) * shape.half.x, Range(0.5f, 2f), Range(-1f, 1f) * shape.half.y), new Vector3(0f, Range(3f, 7f), 0f), Range(2f, 3.5f), Range(0.9f, 1.6f));
            }
            m.SetHouseSolid(false);
        }

        void Update()
        {
            if (slowFor <= 0f) return;
            slowFor -= Time.unscaledDeltaTime;
            Time.timeScale = slowFor > 0f ? Mathf.Lerp(1f, 0.28f, Mathf.Clamp01(slowFor / 0.3f)) : 1f;
        }

        /// <summary>The house as new.</summary>
        public void Restore()
        {
            if (m == null) return;
            for (int i = 0; i < pieces.Length; i++)
            {
                pieces[i].loose = false;
                pieces[i].gone = false;
            }
            loosened = 0;
            left = toughness;
            attacked = false;
            enough = false;
            falling = false;
            pile = 0f;
            root = Matrix4x4.Translate(middle);
            rootTurn = Quaternion.identity;
            shape.standing = 1;
            shape.attack = 0;
            shape.released = 99f;
            shape.wall = wallHeight;
            shape.rise = roofRise;
            m.SetHouseSolid(true);
        }

        // ------------------------------------------------------------------ pieces

        void StepPieces(float dt)
        {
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
                        p.turn = Quaternion.Euler(0f, p.spin, 0f) * Quaternion.Euler(p.size.y > 0.3f ? 90f : 0f, 0f, 0f);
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

        void Loosen(int i, float force)
        {
            if (pieces[i].loose) return;
            Matrix4x4 now = root * pieces[i].home;
            Vector3 at = now.GetColumn(3);
            Vector3 away = at - middle;
            away.y = 0f;
            away = away.normalized + new Vector3(Range(-0.5f, 0.5f), 0f, Range(-0.5f, 0.5f));
            pieces[i].loose = true;
            pieces[i].pos = at;
            pieces[i].turn = rootTurn * pieces[i].home.rotation;
            pieces[i].vel = away * Range(2f, 6f) * force + Vector3.up * Range(4f, 8.5f) * force;
            pieces[i].spinAxis = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)).normalized;
            pieces[i].spin = Range(200f, 700f);
            pieces[i].life = Range(1.2f, 3.5f);
            pieces[i].stays = random.NextDouble() < 0.3;
            if (m.threats != null && random.NextDouble() < 0.6) m.threats.AddDust(at, 1.1f, 0.5f);
        }

        float Range(float a, float b)
        {
            return a + (b - a) * (float)random.NextDouble();
        }

        /// <summary>Some place around the walls, at half a metre high.</summary>
        Vector3 OnEdge(float out_)
        {
            float x = Range(-1f, 1f), z = Range(-1f, 1f);
            if (random.NextDouble() < 0.5) x = x < 0f ? -1f : 1f;
            else z = z < 0f ? -1f : 1f;
            return middle + new Vector3(x * (shape.half.x + out_), 0.5f, z * (shape.half.y + out_));
        }

        public void Render()
        {
            if (m == null) return;
            for (int p = 0; p < Paints; p++) draw[p] = 0;
            if (shape.standing != 0) matrices[3][draw[3]++] = root * inside;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].gone) continue;
                int p = pieces[i].paint;
                if (!pieces[i].loose) matrices[p][draw[p]++] = root * pieces[i].home;
                else matrices[p][draw[p]++] = Matrix4x4.TRS(pieces[i].pos, pieces[i].turn, pieces[i].size * (pieces[i].stays ? 1f : Mathf.Clamp01(pieces[i].life / 0.4f)));
            }
            for (int p = 0; p < Paints; p++)
            {
                if (draw[p] > 0) Graphics.RenderMeshInstanced(m.Params(paint[p], true), box, 0, matrices[p], draw[p]);
            }
            ShowSigns();
        }

        void BuildPieces(float hx, float hz)
        {
            List<Piece> list = new List<Piece>();
            // roof: two slopes, the ridge along x
            const int Along = 10, Up = 5;
            float slope = Mathf.Sqrt(hz * hz + roofRise * roofRise);
            float angle = Mathf.Atan2(roofRise, hz) * Mathf.Rad2Deg;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int x = 0; x < Along; x++)
                {
                    for (int u = 0; u < Up; u++)
                    {
                        float t = (u + 0.5f) / Up;
                        Vector3 at = new Vector3((x + 0.5f) / Along * 2f * hx - hx, wallHeight + roofRise * t - 0.12f, side * hz * (1f - t));
                        Add(list, at, Quaternion.Euler(side * angle, 0f, 0f), new Vector3(2f * hx / Along * 0.97f, 0.16f, slope / Up * 0.98f), (x + u) % 2);
                    }
                }
            }
            // walls in three rows; the middle one has the windows, the lower two the door
            const int Rows = 3, Long = 10, Short = 8;
            float tall = wallHeight / Rows;
            for (int row = 0; row < Rows; row++)
            {
                float y = tall * (row + 0.5f);
                for (int i = 0; i < Long; i++)
                {
                    float x = (i + 0.5f) / Long * 2f * hx - hx;
                    bool window = row == 1 && (i == 1 || i == 2 || i == 7 || i == 8);
                    bool door = row < 2 && (i == 4 || i == 5);
                    Vector3 size = new Vector3(2f * hx / Long * 0.98f, tall * 0.98f, 0.24f);
                    Add(list, new Vector3(x, y, -hz + 0.12f), Quaternion.identity, size, window || door ? 3 : 2);
                    Add(list, new Vector3(x, y, hz - 0.12f), Quaternion.identity, size, window ? 3 : 2);
                }
                for (int i = 0; i < Short; i++)
                {
                    float z = (i + 0.5f) / Short * 2f * hz - hz;
                    bool window = row == 1 && (i == 1 || i == 2 || i == 5 || i == 6);
                    Vector3 size = new Vector3(0.24f, tall * 0.98f, 2f * hz / Short * 0.98f);
                    Add(list, new Vector3(-hx + 0.12f, y, z), Quaternion.identity, size, window ? 3 : 2);
                    Add(list, new Vector3(hx - 0.12f, y, z), Quaternion.identity, size, window ? 3 : 2);
                }
            }
            // the pointed ends under the roof, in steps
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 4; k++)
                {
                    float width = 2f * hz * (1f - (k + 0.5f) / 4f) * 0.94f;
                    int parts = 4 - k;
                    for (int i = 0; i < parts; i++)
                    {
                        Add(list, new Vector3(side * (hx - 0.15f), wallHeight + roofRise * (k + 0.5f) / 4f - 0.2f, ((i + 0.5f) / parts - 0.5f) * width), Quaternion.identity, new Vector3(0.24f, roofRise / 4f, width / parts * 0.98f), 2);
                    }
                }
            }
            pieces = list.ToArray();
            inside = Matrix4x4.TRS(Vector3.up * wallHeight * 0.5f, Quaternion.identity, new Vector3(2f * hx - 0.6f, wallHeight, 2f * hz - 0.6f));
            root = Matrix4x4.Translate(middle);

            // the order in which they come off: at random, but the roof mostly first
            order = new int[pieces.Length];
            float[] when = new float[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
            {
                order[i] = i;
                when[i] = (float)random.NextDouble() + (pieces[i].paint < 2 ? 0f : 0.3f);
            }
            System.Array.Sort(when, order);
        }

        static void Add(List<Piece> list, Vector3 at, Quaternion turn, Vector3 size, int paintIndex)
        {
            list.Add(new Piece { home = Matrix4x4.TRS(at, turn, size), size = size, paint = paintIndex });
        }

        // ------------------------------------------------------------------ the sign over the house and the big words

        Canvas canvas;
        RectTransform bar, fill;
        Image fillImage;
        Text title, shout;
        float shoutAge = 99f;
        int shownNumber = -1, shownState = -1;

        void BuildSigns()
        {
            GameObject go = new GameObject("House Signs", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            bar = Panel("Back", canvas.transform, new Color(0.12f, 0.05f, 0.06f, 0.9f));
            bar.sizeDelta = new Vector2(380f, 36f);
            fill = Panel("Fill", bar, Color.white);
            fillImage = fill.GetComponent<Image>();
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(4f, 4f);
            fill.offsetMax = new Vector2(-4f, -4f);
            title = Words("Title", bar, 34);
            title.rectTransform.anchoredPosition = new Vector2(0f, 44f);
            shout = Words("Shout", canvas.transform, 130);
            shout.rectTransform.anchorMin = shout.rectTransform.anchorMax = new Vector2(0.5f, 0.72f);
            shout.rectTransform.anchoredPosition = Vector2.zero;
            shout.gameObject.SetActive(false);
            bar.gameObject.SetActive(false);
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

        static Text Words(string wordsName, Transform parent, int size)
        {
            GameObject go = new GameObject(wordsName, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            Outline outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0.03f, 0.05f, 0.04f, 0.95f);
            outline.effectDistance = Vector2.one * Mathf.Max(2f, size * 0.045f);
            return text;
        }

        void Announce(string words, Color color)
        {
            shout.text = words;
            shout.color = color;
            shoutAge = 0f;
        }

        void ShowSigns()
        {
            shoutAge += Time.unscaledDeltaTime;
            bool shouting = shoutAge < 1.3f;
            if (shout.gameObject.activeSelf != shouting) shout.gameObject.SetActive(shouting);
            if (shouting)
            {
                float pop = shoutAge < 0.12f ? Mathf.Lerp(0.4f, 1.25f, shoutAge / 0.12f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((shoutAge - 0.12f) / 0.15f));
                shout.rectTransform.localScale = Vector3.one * pop * (1f - 0.5f * Mathf.Clamp01((shoutAge - 1f) / 0.3f));
                shout.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(shoutAge * 40f) * 3f * Mathf.Clamp01(1f - shoutAge * 2.5f));
            }

            Camera view = Camera.main;
            bool close = (m.LeaderPosition - middle).sqrMagnitude < 34f * 34f;
            bool show = view != null && Standing && !falling && close;
            if (bar.gameObject.activeSelf != show) bar.gameObject.SetActive(show);
            if (!show) return;

            Vector3 at = view.WorldToScreenPoint(middle + Vector3.up * (wallHeight + roofRise + 2.8f));
            float s = canvas.scaleFactor;
            at.x = Mathf.Clamp(at.x, 210f * s, Screen.width - 210f * s);
            at.y = Mathf.Clamp(at.y, 60f * s, Screen.height - 215f * s);
            at.z = 0f;
            bar.position = at;

            // before the attack: how many are needed. during it: how much of the house is left
            bool taking = attacked && enough || left < toughness * 0.995f;
            bool big = horde >= zombiesNeeded;
            int state = taking ? 2 : (big ? 1 : 0);
            int number = taking ? Mathf.CeilToInt(left / toughness * 100f) : horde;
            float part = taking ? left / toughness : Mathf.Clamp01(horde / (float)Mathf.Max(zombiesNeeded, 1));
            fill.anchorMax = new Vector2(Mathf.Clamp(part, 0.02f, 1f), 1f);
            bar.localScale = Vector3.one * (attacked && enough ? 1.08f + 0.06f * Mathf.Sin(Time.unscaledTime * 16f) : 1f);
            if (state == shownState && number == shownNumber) return;
            shownState = state;
            shownNumber = number;
            fillImage.color = state == 2 ? new Color(1f, 0.45f, 0.12f) : (state == 1 ? new Color(0.4f, 0.95f, 0.35f) : new Color(0.75f, 0.25f, 0.25f));
            title.color = state == 1 ? new Color(0.6f, 1f, 0.5f) : Color.white;
            title.text = state == 2 ? "HOUSE  " + number + "%" : (state == 1 ? "BIG ENOUGH!  " : "TOO SMALL  ") + number + " / " + zombiesNeeded;
        }
    }
}
