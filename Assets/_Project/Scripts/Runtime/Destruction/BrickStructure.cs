using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A wall, bunker or stack built from Brick children. Keeps a "who touches whom" graph and, whenever bricks are removed
    /// or the ground under it is blown away, drops every brick that is no longer connected to a grounded one.
    /// </summary>
    public class BrickStructure : MonoBehaviour
    {
        [Tooltip("How far the ground may drop under a bottom brick before it loses its footing.")]
        public float groundTolerance = 0.35f;

        Brick[] bricks;
        Bounds bounds;
        bool dirty;
        float checkAt;
        int stamp;
        readonly Queue<Brick> queue = new Queue<Brick>();

        void Start()
        {
            bricks = GetComponentsInChildren<Brick>();
            if (bricks.Length == 0) return;

            Physics.SyncTransforms();
            bounds = bricks[0].WorldBounds;
            var boxes = new Bounds[bricks.Length];
            for (int i = 0; i < bricks.Length; i++)
            {
                bricks[i].structure = this;
                Bounds b = bricks[i].WorldBounds;
                bounds.Encapsulate(b);
                b.Expand(0.08f);
                boxes[i] = b;
            }
            for (int i = 0; i < bricks.Length; i++)
            {
                for (int j = i + 1; j < bricks.Length; j++)
                {
                    if (!boxes[i].Intersects(boxes[j])) continue;
                    bricks[i].neighbors.Add(bricks[j]);
                    bricks[j].neighbors.Add(bricks[i]);
                }
            }

            DestructibleTerrain terrain = DestructibleTerrain.I;
            float lowest = bounds.min.y;
            for (int i = 0; i < bricks.Length; i++)
            {
                Bounds b = bricks[i].WorldBounds;
                float groundY = terrain != null ? terrain.SampleHeight(b.center.x, b.center.z) : lowest;
                bricks[i].grounded = b.min.y - groundY < groundTolerance;
            }

            if (terrain != null) terrain.Carved += OnTerrainCarved;
        }

        void OnDestroy()
        {
            if (DestructibleTerrain.I != null) DestructibleTerrain.I.Carved -= OnTerrainCarved;
        }

        public void NotifyRemoved(Brick brick)
        {
            dirty = true;
            checkAt = Time.time + 0.04f;
        }

        void OnTerrainCarved(Vector3 center, float radius)
        {
            if (bricks == null) return;
            float reach = radius + 1.2f;
            if (bounds.SqrDistance(center) > reach * reach) return;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            bool any = false;
            for (int i = 0; i < bricks.Length; i++)
            {
                Brick b = bricks[i];
                if (b == null || !b.Attached || !b.grounded) continue;
                Bounds wb = b.WorldBounds;
                if (wb.min.y - terrain.SampleHeight(wb.center.x, wb.center.z) > groundTolerance)
                {
                    b.grounded = false;
                    any = true;
                }
            }
            if (any)
            {
                dirty = true;
                checkAt = Time.time + 0.04f;
            }
        }

        void Update()
        {
            if (dirty && Time.time >= checkAt)
            {
                dirty = false;
                CheckSupport();
            }
        }

        void CheckSupport()
        {
            stamp++;
            queue.Clear();
            for (int i = 0; i < bricks.Length; i++)
            {
                Brick b = bricks[i];
                if (b == null || !b.Attached || !b.grounded) continue;
                b.visitStamp = stamp;
                queue.Enqueue(b);
            }
            while (queue.Count > 0)
            {
                Brick b = queue.Dequeue();
                var ns = b.neighbors;
                for (int k = 0; k < ns.Count; k++)
                {
                    Brick nb = ns[k];
                    if (nb == null || !nb.Attached || nb.visitStamp == stamp) continue;
                    nb.visitStamp = stamp;
                    queue.Enqueue(nb);
                }
            }
            for (int i = 0; i < bricks.Length; i++)
            {
                Brick b = bricks[i];
                if (b == null || !b.Attached || b.visitStamp == stamp) continue;
                float delay = Random.Range(0.02f, 0.16f) + Mathf.Max(0f, b.transform.position.y - bounds.min.y) * 0.04f;
                StartCoroutine(DropLater(b, delay));
            }
        }

        IEnumerator DropLater(Brick b, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (b != null && b.Attached)
            {
                Vector3 v = new Vector3(Random.Range(-0.7f, 0.7f), -0.5f, Random.Range(-0.7f, 0.7f));
                b.Detach(v, false);
            }
        }
    }
}
