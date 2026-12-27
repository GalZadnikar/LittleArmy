using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Keeps a world-space label facing the camera, whatever camera preset is in use.</summary>
    public class Billboard : MonoBehaviour
    {
        void LateUpdate()
        {
            if (GameCamera.I != null) transform.rotation = GameCamera.I.transform.rotation;
        }
    }
}
