using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>The numbers of Gunner and Bazooka are also the 'kind' of the human in the horde arrays (0 = civilian).</summary>
    public enum PostKind { Gunner = 1, Bazooka = 2, Car = 3 }

    /// <summary>Marks a place in the scene where <see cref="HordeThreats"/> puts a soldier or a car.</summary>
    public class HordePost : MonoBehaviour
    {
        public PostKind kind = PostKind.Gunner;
        [Tooltip("Cars only: the car drives round the children of this object, in order.")]
        public Transform route;
        [Tooltip("Cars only: which point of the route it starts at.")]
        public int startPoint;

        void OnDrawGizmos()
        {
            Gizmos.color = kind == PostKind.Car ? Color.cyan : (kind == PostKind.Bazooka ? new Color(1f, 0.5f, 0.1f) : Color.yellow);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, 0.5f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.5f, transform.forward * 1.5f);
        }
    }
}
