using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Where fighters of a team come back after dying. The Level Builder makes one under every fighter it places.</summary>
    public class SpawnPoint : MonoBehaviour
    {
        public int team;
#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = team == Teams.Player ? new Color(0.3f, 0.7f, 1f, 0.9f) : new Color(1f, 0.35f, 0.3f, 0.9f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.1f, 0.6f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.1f, transform.position + Vector3.up * 0.1f + transform.forward * 1.1f);
        }
#endif
    }
}
