using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A steel wall nothing gets through: no bullet, no blast, no tank. Bullets spark off it. It is only a collider on the Structure
    /// layer without any health; this component is here so the minimap knows where it stands.
    /// </summary>
    public class SolidWall : MonoBehaviour
    {
        public static readonly List<SolidWall> All = new List<SolidWall>();

        [Tooltip("Length and thickness in meters.")]
        public Vector2 size = new Vector2(5f, 0.9f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }
    }
}
