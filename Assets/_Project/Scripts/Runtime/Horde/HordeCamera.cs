using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// Looks down on the horde from an angle. Frames a point between the leader and the middle of the horde, leads a little
    /// in the direction of travel and pulls back as the horde grows or spreads (a split, a long stream through a gap).
    /// </summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(Camera))]
    public class HordeCamera : MonoBehaviour
    {
        public HordeManager horde;
        public float pitch = 57f;
        public float yaw = 0f;
        public float fieldOfView = 34f;
        [Tooltip("Distance with a horde of no size at all.")]
        public float baseDistance = 27f;
        [Tooltip("Extra distance per metre of horde radius.")]
        public float distancePerMetre = 1.9f;
        public float maxDistance = 85f;
        [Tooltip("0 = watch the leader, 1 = watch the middle of the horde.")]
        [Range(0f, 1f)] public float hordeWeight = 0.45f;
        [Tooltip("The same in group control: there is no leader to watch, so the camera sits on the mass.")]
        [Range(0f, 1f)] public float groupWeight = 0.8f;
        public float lookAhead = 0.5f;
        public float followTime = 0.22f;
        public float zoomTime = 0.7f;

        Camera cam;
        Vector3 focus;
        Vector3 focusVelocity;
        float distance;
        float distanceVelocity;
        bool started;
        int jumps;
        float trauma;
        float drama;
        float dramaVelocity;

        /// <summary>0..1, set every frame by whoever has something big going on: the camera moves in and lower.</summary>
        [System.NonSerialized] public float wantDrama;

        /// <summary>Kick the camera. 0.2 = a bump, 1 = a building comes down.</summary>
        public void Shake(float amount)
        {
            trauma = Mathf.Clamp01(trauma + amount);
        }

        /// <summary>Keep it trembling at least this much.</summary>
        public void Rumble(float amount)
        {
            trauma = Mathf.Max(trauma, amount);
        }

        void Awake()
        {
            cam = GetComponent<Camera>();
        }

        void LateUpdate()
        {
            if (horde == null) return;
            float weight = horde.control == HordeControl.Group ? groupWeight : hordeWeight;
            Vector3 want = Vector3.Lerp(horde.LeaderPosition, horde.Centroid, weight) + horde.LeaderVelocity * lookAhead;
            float wantDistance = Mathf.Min(baseDistance + horde.Extent * distancePerMetre, maxDistance);
            if (jumps != horde.Jumps)
            {
                jumps = horde.Jumps;
                started = false; // the horde was put somewhere else: cut
                focusVelocity = Vector3.zero;
            }
            if (!started)
            {
                started = true;
                focus = want;
                distance = wantDistance;
            }
            focus = Vector3.SmoothDamp(focus, want, ref focusVelocity, followTime);
            distance = Mathf.SmoothDamp(distance, wantDistance, ref distanceVelocity, zoomTime);

            drama = Mathf.SmoothDamp(drama, wantDrama, ref dramaVelocity, 0.8f);
            trauma = Mathf.Max(0f, trauma - Time.unscaledDeltaTime * 1.3f);
            float power = trauma * trauma;
            float t = Time.unscaledTime * 21f;
            Vector3 noise = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(1.7f, t) - 0.5f, Mathf.PerlinNoise(t, 5.1f) - 0.5f) * 2f * power;

            Quaternion rotation = Quaternion.Euler(pitch - 9f * drama + noise.y * 1.2f, yaw + noise.x * 1.2f, noise.z * 2.5f);
            transform.rotation = rotation;
            transform.position = focus + new Vector3(noise.x, 0f, noise.y) * 1.3f - rotation * Vector3.forward * (distance * (1f - 0.24f * drama));
            cam.fieldOfView = fieldOfView;
        }
    }
}
