using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// A building the horde can take. Only numbers and colours; <see cref="HordeBuildings"/> does the rest and draws it from
    /// boxes. Move it, copy it and change the numbers in the scene as you like. It must not be turned.
    /// </summary>
    public class HordeBuilding : MonoBehaviour
    {
        public string title = "HOUSE";
        [Tooltip("Width, height up to the roof, depth. The ground under it is solid until it falls.")]
        public Vector3 size = new Vector3(9f, 3.2f, 8f);
        [Tooltip("Height of a pointed roof on top. 0 = flat roof.")]
        public float roofRise;
        [Range(1, 12)] public int floors = 1;

        [Header("Taking it")]
        [Tooltip("The horde has to be this big. With fewer they climb as far as they can and fall down again.")]
        public int zombiesNeeded = 20;
        [Tooltip("People inside. They join the horde when it falls.")]
        public int people = 8;
        [Tooltip("Who they are: 0 = civilians, 1 = policemen, 2 = soldiers.")]
        [Range(0, 2)] public int peopleKind;
        [Tooltip("Seconds from the first zombies on the roof to the fall, with exactly enough zombies. More are faster.")]
        public float secondsToFall = 3.5f;
        [Tooltip("The stage is won when this one falls.")]
        public bool goal;

        [Header("Look")]
        public Color wall = new Color(0.86f, 0.8f, 0.66f);
        public Color windows = new Color(0.13f, 0.12f, 0.16f);
        public Color roof = new Color(0.66f, 0.31f, 0.21f);
        [Tooltip("The plain block you see in the editor. The game hides it and draws the real thing.")]
        public GameObject preview;

        [Header("Whole house (HOUSES button)")]
        [Tooltip("Any house model or prefab. It is stretched to the size above. Empty = one is made from the pictures of the Toony Tiny City demo.")]
        public GameObject model;
        [Tooltip("The same house badly damaged, if there is one. It takes over half-way.")]
        public GameObject broken;

        /// <summary>Highest point.</summary>
        public float Top { get { return size.y + roofRise; } }

        /// <summary>
        /// All the boxes it is made of, measured from the middle of its ground. paint: 0 = wall, 1 = window, 2 = roof, doors.
        /// </summary>
        public void Boxes(List<Matrix4x4> boxes, List<int> paint, System.Random random)
        {
            float hx = size.x * 0.5f, hz = size.z * 0.5f, high = size.y;
            const float Thick = 0.24f;

            // walls: two rows on every floor, the windows in the upper one
            float floor = high / floors;
            int across = Mathf.Max(3, Mathf.RoundToInt(size.x / 1.5f)), deep = Mathf.Max(3, Mathf.RoundToInt(size.z / 1.5f));
            for (int f = 0; f < floors; f++)
            {
                for (int row = 0; row < 2; row++)
                {
                    float tall = floor * (row == 0 ? 0.42f : 0.58f);
                    float y = f * floor + (row == 0 ? tall * 0.5f : floor * 0.42f + tall * 0.5f);
                    for (int side = 0; side < 4; side++)
                    {
                        bool wide = side < 2;
                        float sign = side % 2 == 0 ? -1f : 1f;
                        int n = wide ? across : deep;
                        float step = (wide ? size.x : size.z) / n;
                        for (int i = 0; i < n; i++)
                        {
                            float at = (i + 0.5f) * step - n * step * 0.5f;
                            int middle = Mathf.Abs(i * 2 + 1 - n);
                            bool window = row == 1 && i > 0 && i < n - 1 && (n < 6 ? middle > 0 : Mathf.Min(i, n - 1 - i) % 3 != 0) && random.NextDouble() < 0.86;
                            bool door = f == 0 && side == 0 && middle < 2;
                            Vector3 place = wide ? new Vector3(at, y, sign * (hz - Thick * 0.5f)) : new Vector3(sign * (hx - Thick * 0.5f), y, at);
                            Vector3 box = wide ? new Vector3(step * 0.975f, tall * 0.975f, Thick) : new Vector3(Thick, tall * 0.975f, step * 0.975f);
                            boxes.Add(Matrix4x4.TRS(place, Quaternion.identity, box));
                            paint.Add(door ? 2 : (window ? 1 : 0));
                        }
                    }
                }
            }

            if (roofRise > 0f)
            {
                // two slopes, the ridge along x
                const int Up = 4;
                int along = Mathf.Max(4, Mathf.RoundToInt(size.x / 1.35f));
                float slope = Mathf.Sqrt(hz * hz + roofRise * roofRise);
                float angle = Mathf.Atan2(roofRise, hz) * Mathf.Rad2Deg;
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int x = 0; x < along; x++)
                    {
                        for (int u = 0; u < Up; u++)
                        {
                            float t = (u + 0.5f) / Up;
                            boxes.Add(Matrix4x4.TRS(new Vector3((x + 0.5f) / along * size.x - hx, high + roofRise * t - 0.12f, side * hz * (1f - t)),
                                Quaternion.Euler(side * angle, 0f, 0f), new Vector3(size.x / along * 0.97f, 0.16f, slope / Up * 0.98f)));
                            paint.Add(2);
                        }
                    }
                    // the pointed ends under it, in steps
                    for (int k = 0; k < 3; k++)
                    {
                        // as wide as the roof is at the top of the step, or its corners would stick out
                        float width = size.z * Mathf.Max(0.06f, 1f - (k + 1f) / 3f + 0.25f / roofRise) * 0.92f;
                        int parts = 3 - k;
                        for (int i = 0; i < parts; i++)
                        {
                            boxes.Add(Matrix4x4.TRS(new Vector3(side * (hx - 0.15f), high + roofRise * (k + 0.5f) / 3f - 0.25f, ((i + 0.5f) / parts - 0.5f) * width), Quaternion.identity, new Vector3(Thick, roofRise / 3f, width / parts * 0.98f)));
                            paint.Add(0);
                        }
                    }
                }
                return;
            }

            // flat roof with a low rim
            int nx = Mathf.Max(3, Mathf.RoundToInt(size.x / 2.1f)), nz = Mathf.Max(3, Mathf.RoundToInt(size.z / 2.1f));
            for (int x = 0; x < nx; x++)
            {
                for (int z = 0; z < nz; z++)
                {
                    boxes.Add(Matrix4x4.TRS(new Vector3((x + 0.5f) / nx * size.x - hx, high - 0.1f, (z + 0.5f) / nz * size.z - hz), Quaternion.identity, new Vector3(size.x / nx * 0.98f, 0.24f, size.z / nz * 0.98f)));
                    paint.Add(2);
                }
            }
            for (int side = 0; side < 4; side++)
            {
                bool wide = side < 2;
                float sign = side % 2 == 0 ? -1f : 1f;
                int n = wide ? nx : nz;
                float step = (wide ? size.x : size.z) / n;
                for (int i = 0; i < n; i++)
                {
                    float at = (i + 0.5f) * step - n * step * 0.5f;
                    boxes.Add(Matrix4x4.TRS(wide ? new Vector3(at, high + 0.2f, sign * (hz - 0.12f)) : new Vector3(sign * (hx - 0.12f), high + 0.2f, at), Quaternion.identity,
                        wide ? new Vector3(step * 0.985f, 0.4f, Thick) : new Vector3(Thick, 0.4f, step * 0.985f)));
                    paint.Add(0);
                }
            }
        }

        void OnDrawGizmos()
        {
            Gizmos.color = goal ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 1f, 1f, 0.35f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * size.y * 0.5f, size);
        }

        void OnValidate()
        {
            if (preview == null) return;
            preview.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);
            preview.transform.localScale = size;
        }
    }
}
