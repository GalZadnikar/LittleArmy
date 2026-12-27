using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A gun hidden in the level: under a mound, under the floor, or inside a carvable wall. An X marks the spot.
    /// When enough of what covers it has been blown away, the gun pops out.
    /// </summary>
    public class BuriedCache : MonoBehaviour
    {
        public WeaponDefinition weapon;
        [Tooltip("How far the ground over it has to be dug down (meters). Ignored inside a wall: there the wall has to be gone at this spot.")]
        public float digDepth = 0.8f;
        [Tooltip("The X on the surface.")]
        public Transform marker;
        public float sparkleInterval = 2.2f;

        /// <summary>Every gun that is still buried.</summary>
        public static readonly List<BuriedCache> All = new List<BuriedCache>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
        }

        void OnEnable()
        {
            All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        /// <summary>The closest buried gun to a point, or null when everything has been dug up.</summary>
        public static BuriedCache Nearest(Vector3 from)
        {
            BuriedCache best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < All.Count; i++)
            {
                float d = (MathUtil.Flat(All[i].transform.position) - MathUtil.Flat(from)).sqrMagnitude;
                if (d >= bestD) continue;
                bestD = d;
                best = All[i];
            }
            return best;
        }

        float startHeight;
        CarvableBlock block;
        float nextCheck, nextSparkle;
        bool revealed;

        void Start()
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            Vector3 p = transform.position;
            startHeight = terrain != null ? terrain.SampleHeight(p) : p.y;
            block = CarvableBlock.FindAt(new Vector3(p.x, startHeight + 0.5f, p.z));
            nextSparkle = Time.time + Random.Range(0.3f, sparkleInterval);
            PlaceMarker(terrain);
        }

        void PlaceMarker(DestructibleTerrain terrain)
        {
            if (marker == null) return;
            Vector3 p = transform.position;
            float y = terrain != null ? terrain.SampleHeight(p) : p.y;
            if (block != null) y = block.transform.position.y + block.height;
            marker.position = new Vector3(p.x, y + 0.07f, p.z);
        }

        void Update()
        {
            if (revealed) return;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (Time.time >= nextSparkle)
            {
                nextSparkle = Time.time + sparkleInterval * Random.Range(0.8f, 1.3f);
                if (marker != null) Vfx.Spawn(VfxId.Sparkle, marker.position + Vector3.up * 0.3f, Quaternion.identity, 0.7f);
            }
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 0.2f;
            PlaceMarker(terrain);

            Vector3 p = transform.position;
            bool open;
            if (block != null) open = !block.SolidAt(new Vector3(p.x, block.transform.position.y + 0.5f, p.z));
            else open = terrain != null && terrain.SampleHeight(p) < startHeight - digDepth;
            if (open) Reveal(terrain);
        }

        void Reveal(DestructibleTerrain terrain)
        {
            revealed = true;
            Vector3 p = transform.position;
            if (terrain != null) p.y = terrain.SampleHeight(p);
            if (GameManager.I != null && weapon != null) GameManager.I.SpawnPickup(weapon, p, p + Vector3.up * 0.2f);
            Vfx.Spawn(VfxId.Sparkle, p + Vector3.up * 0.8f, Quaternion.identity, 1.6f);
            Vfx.Spawn(VfxId.PickupCollect, p + Vector3.up * 0.5f, Quaternion.identity, 1.2f);
            Sfx.Play(SfxId.Pickup, p, 1f, 0.8f);
            Soldier player = GameManager.I != null ? GameManager.I.player : null;
            if (player != null && Hud.I != null && weapon != null && Vector3.Distance(MathUtil.Flat(player.transform.position), MathUtil.Flat(p)) < 14f)
                Hud.I.Toast("LOOT: " + weapon.displayName.ToUpperInvariant(), weapon.tierColor);
            Destroy(gameObject);
        }
    }
}
