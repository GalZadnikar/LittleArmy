using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>1, 2 and 3 are also the 'kind' of the human in the horde arrays (0 = civilian).</summary>
    public enum PostKind { Police = 1, Rifle = 2, Bazooka = 3, PoliceCar = 4, Truck = 5 }

    /// <summary>
    /// A place in a test area that always has the same enemy: a soldier who stands here, or a car on these roads. When he is
    /// gone a new one comes after a while. A stage does not need these, there <see cref="HordeStage"/> sends everybody.
    /// </summary>
    public class HordePost : MonoBehaviour
    {
        public PostKind kind = PostKind.Rifle;
        [Tooltip("Cars only: the roads it drives on.")]
        public HordeRoads roads;

        public bool IsCar { get { return kind >= PostKind.PoliceCar; } }

        void OnDrawGizmos()
        {
            Gizmos.color = IsCar ? Color.cyan : (kind == PostKind.Bazooka ? new Color(1f, 0.5f, 0.1f) : Color.yellow);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, 0.5f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.5f, transform.forward * 1.5f);
        }
    }
}
