using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A place where a crate stands. When the crate is broken a new one drops in after a while, so a long match does not
    /// run out of loot. The crate is made when the game starts: in the editor only this marker shows.
    /// </summary>
    public class CrateSpawner : MonoBehaviour
    {
        public GameObject prefab;
        [Tooltip("Off: once broken it stays gone (battle royale).")]
        public bool comesBack = true;
        [Tooltip("Seconds from the moment the crate is broken to the next one...")]
        public float respawnTime = 30f;
        [Tooltip("...plus up to this many, so not every crate of the map comes back at once.")]
        public float jitter = 8f;
        [Tooltip("No new crate while a fighter stands this close (meters).")]
        public float clearRadius = 1.6f;

        GameObject current;
        float respawnAt;
        bool waiting;

        /// <summary>A crate stands here right now.</summary>
        public bool HasCrate { get { return current != null; } }

        void Start()
        {
            Spawn(false);
        }

        void Update()
        {
            if (current != null || !comesBack) return;
            if (!waiting)
            {
                waiting = true;
                respawnAt = Time.time + respawnTime + Random.Range(0f, jitter);
                return;
            }
            if (Time.time < respawnAt) return;
            GameManager gm = GameManager.I;
            if (gm != null)
            {
                if (Near(gm.player)) return;
                for (int i = 0; i < gm.bots.Length; i++)
                {
                    if (Near(gm.bots[i])) return;
                }
            }
            Spawn(true);
        }

        bool Near(Soldier s)
        {
            if (s == null || !s.IsAlive) return false;
            Vector3 d = s.transform.position - transform.position;
            d.y = 0f;
            return d.sqrMagnitude < clearRadius * clearRadius;
        }

        void Spawn(bool effect)
        {
            waiting = false;
            if (prefab == null) return;
            Vector3 p = transform.position;
            if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p);
            current = Instantiate(prefab, p, transform.rotation, transform);
            if (!effect) return;
            Vfx.Spawn(VfxId.DustPoof, p + Vector3.up * 0.2f, Quaternion.identity, 1.2f);
            Sfx.Play(SfxId.Respawn, p, 0.6f, 1.2f);
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.9f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.6f, new Vector3(1.2f, 1.2f, 1.2f));
        }
#endif
    }
}
