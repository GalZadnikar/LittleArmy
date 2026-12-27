using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Pieces of wood that fly out of something that bursts and lie around for a while.</summary>
    public static class Planks
    {
        public static void Burst(Vector3 at, Material material, int count, float speed, float lift)
        {
            if (material == null) return;
            for (int i = 0; i < count; i++)
            {
                float turn = (i + Random.value * 0.7f) / count * 360f;
                Vector3 way = Quaternion.Euler(0f, turn, 0f) * Vector3.forward;
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Plank";
                go.layer = GameLayers.Debris;
                go.transform.SetPositionAndRotation(at + way * 0.45f + Vector3.up * Random.Range(-0.2f, 0.4f), Quaternion.Euler(Random.Range(-60f, 60f), turn, Random.Range(-60f, 60f)));
                go.transform.localScale = new Vector3(Random.Range(0.16f, 0.26f), 0.07f, Random.Range(0.55f, 1.05f));
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 2f;
                rb.angularDamping = 0.5f;
                rb.linearVelocity = way * (speed * Random.Range(0.6f, 1.25f)) + Vector3.up * (lift * Random.Range(0.7f, 1.3f));
                rb.angularVelocity = Random.insideUnitSphere * 16f;
                DebrisManager.Register(go, Random.Range(2.6f, 4.2f));
            }
        }
    }
}
