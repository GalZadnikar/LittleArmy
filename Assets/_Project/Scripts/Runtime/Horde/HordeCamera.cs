using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// Looks down on the horde from an angle. Closer and lower with a handful of zombies, further away and steeper the bigger the
    /// horde gets. From close by every movement of the camera counts double, so with a small horde it only looks ahead a little,
    /// takes its time when the stick turns, and hardly zooms. It pulls back when they spread out (a split, a stream through a gap)
    /// and when police or army is near, so their reach stays in the picture, and comes closer again when it is quiet. Next to a
    /// tall building it looks flatter and higher up, so the top stays in the picture. It never shakes: when something big happens
    /// it gives once, softly, and comes back.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(Camera))]
    public class HordeCamera : MonoBehaviour
    {
        public HordeManager horde;
        public float yaw = 0f;
        public float fieldOfView = 34f;

        [Header("Distance: grows with the horde")]
        [Tooltip("Distance with a horde of no size at all, in metres. Smaller = it starts closer.")]
        public float startDistance = 22.5f;
        [Tooltip("Extra distance per metre of horde radius. Larger = it pulls back more as the horde grows. (12 zombies = 1.4 m, 100 = 4.1 m, 300 = 7.2 m)")]
        public float growDistance = 3.4f;
        [Tooltip("Extra distance per metre that the horde is wider than it has to be: split, or streaming through a gap.")]
        public float spreadDistance = 1.3f;
        [Tooltip("...but never more than this share of the distance. X = a handful of zombies, Y = a big horde. A few that run after somebody make a small horde look very wide, that must not move the picture.")]
        public Vector2 spreadLimit = new Vector2(0.05f, 0.3f);
        public float maxDistance = 85f;
        [Tooltip("With police or army near, it is at least this far away...")]
        public float dangerDistance = 27f;
        [Tooltip("...plus this for every metre of horde radius.")]
        public float dangerGrow = 2.6f;
        [Tooltip("Pulls back by this share at full speed and comes closer by the same share when the horde stands. A handful of zombies gets a quarter of it.")]
        [Range(0f, 0.3f)] public float runDistance = 0.07f;
        [Tooltip("Seconds it takes to follow a change of distance.")]
        public float zoomTime = 0.9f;

        [Header("Angle")]
        [Tooltip("With a handful of zombies: lower, you look further ahead.")]
        public float startPitch = 50f;
        [Tooltip("With a big horde.")]
        public float pitch = 57f;
        [Tooltip("Next to a very tall building.")]
        public float tallPitch = 47f;

        [Header("Following")]
        [Tooltip("0 = watch the leader, 1 = watch the middle of the horde.")]
        [Range(0f, 1f)] public float hordeWeight = 0.45f;
        [Tooltip("The same in group control: 0 = the steering point, which does what the stick says, 1 = the middle of those who are with it.")]
        [Range(0f, 1f)] public float groupWeight = 0.35f;
        [Tooltip("Seconds it looks ahead of a big horde.")]
        public float lookAhead = 0.35f;
        [Tooltip("The same with a handful of zombies.")]
        public float startLookAhead = 0.25f;
        [Tooltip("With a handful of zombies: seconds it takes to look the other way when the stick turns. Short = the picture swings with every turn, and that makes people sick.")]
        public float turnTime = 0.9f;
        public float followTime = 0.22f;

        [Header("Big moments")]
        [Tooltip("How far the camera gives, once, when a building comes down or a car hits the crowd. 0 = it does not move at all.")]
        [Range(0f, 1f)] public float impact = 0.5f;
        [Tooltip("How much it moves in while the horde brings a building down. 0 = not at all.")]
        [Range(0f, 1f)] public float moveIn = 0.35f;
        [Tooltip("Stages only: seconds of an opening from right behind the first zombies. 0 = none, it starts where it belongs. Anything else is hard on the stomach when the player moves at once.")]
        public float opening = 0f;

        const float Spring = 9f;

        Camera cam;
        Vector3 focus, focusVelocity;
        float distance, distanceVelocity, angle, angleVelocity;
        bool started;
        int jumps;
        Vector3 kick, kickVelocity;
        float kickAge = 9f, kickSize;
        float drama, dramaVelocity;
        float near, nearVelocity;
        float danger, dangerVelocity, dangerFor;
        float run, runVelocity;
        float opened, shown;
        Vector3 lead, leadVelocity;
        float wide, wideVelocity;
        Vector3 site;
        float siteHeight;

        /// <summary>0..1, set every frame by whoever has something big going on: the camera moves in a little.</summary>
        [System.NonSerialized] public float wantDrama;
        /// <summary>0..1, set every frame: how much the building given to <see cref="Show"/> matters.</summary>
        [System.NonSerialized] public float wantNear;

        /// <summary>
        /// One soft push of this many metres, out and back in half a second. A second one while the first is still going only
        /// counts when it is clearly bigger, so a row of small hits never adds up to a shake.
        /// </summary>
        public void Kick(Vector3 way, float metres)
        {
            float size = metres * impact * 2f;
            if (size < 0.01f || (kickAge < 0.6f && size < kickSize * 1.5f)) return;
            kickAge = 0f;
            kickSize = size;
            kickVelocity = way.normalized * (size * Spring * 2.718f);
        }

        /// <summary>The building the camera should keep in the picture.</summary>
        public void Show(Vector3 middle, float height)
        {
            if (near < 0.05f)
            {
                site = middle;
                siteHeight = height;
                return;
            }
            // from one building to the next: glide
            float k = 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime);
            site = Vector3.Lerp(site, middle, k);
            siteHeight = Mathf.Lerp(siteHeight, height, k);
        }

        void Awake()
        {
            cam = GetComponent<Camera>();
        }

        void LateUpdate()
        {
            if (horde == null) return;
            if (jumps != horde.Jumps)
            {
                jumps = horde.Jumps;
                started = false; // the horde was put somewhere else: cut
                near = drama = danger = run = 0f;
                nearVelocity = dramaVelocity = dangerVelocity = runVelocity = 0f;
                dangerFor = 0f;
                opened = 0f;
                wide = wideVelocity = 0f;
                lead = leadVelocity = Vector3.zero;
            }

            near = Mathf.SmoothDamp(near, wantNear, ref nearVelocity, 0.55f);
            drama = Mathf.SmoothDamp(drama, wantDrama, ref dramaVelocity, 0.8f);
            float tall = Mathf.Clamp01((siteHeight - 3f) / 12f) * near;

            // stays back for a while after the last danger, so it does not go in and out with every car
            dangerFor = horde.InDanger ? 3f : dangerFor - Time.deltaTime;
            danger = Mathf.SmoothDamp(danger, dangerFor > 0f ? 1f : 0f, ref dangerVelocity, 0.8f);
            float speed = Mathf.Clamp01(horde.LeaderVelocity.magnitude / Mathf.Max(horde.settings.leaderSpeed, 0.1f));
            run = Mathf.SmoothDamp(run, speed, ref runVelocity, 0.7f);

            float radius = horde.PackRadius(horde.Count), size = Mathf.Clamp01((radius - 1.2f) / 4.5f);
            float wantDistance = startDistance + radius * growDistance;
            wantDistance = Mathf.Lerp(wantDistance, Mathf.Max(wantDistance, dangerDistance + radius * dangerGrow), danger);
            wantDistance *= 1f + (run * 2f - 1f) * runDistance * Mathf.Lerp(0.25f, 1f, size);
            float spread = Mathf.Max(0f, horde.Extent - radius * 1.35f - 0.5f) * spreadDistance;
            wide = Mathf.SmoothDamp(wide, Mathf.Min(spread, wantDistance * Mathf.Lerp(spreadLimit.x, spreadLimit.y, size)), ref wideVelocity, Mathf.Lerp(1.5f, 0.2f, size));
            wantDistance = Mathf.Min(wantDistance + wide + siteHeight * 0.8f * near, maxDistance);
            float wantAngle = Mathf.Lerp(Mathf.Lerp(startPitch, pitch, Mathf.Max(size, danger * 0.7f)), tallPitch, tall);

            // a few metres ahead. The bigger the horde the further away the camera, and the less a change of this shows
            lead = Vector3.SmoothDamp(lead, horde.LeaderVelocity * Mathf.Lerp(startLookAhead, lookAhead, size), ref leadVelocity, Mathf.Lerp(turnTime, 0.35f, size));
            Vector3 want = (horde.control == HordeControl.Group ? Vector3.Lerp(horde.LeaderPosition, horde.Core, groupWeight) : Vector3.Lerp(horde.LeaderPosition, horde.Centroid, hordeWeight)) + lead;
            want = Vector3.Lerp(want, new Vector3(site.x, 0f, site.z), 0.3f * near) + Vector3.up * (siteHeight * Mathf.Lerp(0.3f, 0.52f, tall) * near);

            if (!started)
            {
                started = true;
                focus = want;
                distance = wantDistance;
                angle = wantAngle;
                focusVelocity = Vector3.zero;
                distanceVelocity = angleVelocity = 0f;
                kick = Vector3.zero;
                kickVelocity = Vector3.zero;
            }
            focus = Vector3.SmoothDamp(focus, want, ref focusVelocity, followTime * Mathf.Lerp(1.35f, 1f, size), horde.settings.leaderSpeed * Mathf.Lerp(1.35f, 2.2f, size));
            distance = Mathf.SmoothDamp(distance, wantDistance, ref distanceVelocity, zoomTime);
            angle = Mathf.SmoothDamp(angle, wantAngle, ref angleVelocity, zoomTime);

            // a spring that comes back without swinging
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.034f);
            kickAge += dt;
            kickVelocity += (-Spring * Spring * kick - 2f * Spring * kickVelocity) * dt;
            kick += kickVelocity * dt;

            // the opening: from close behind the first zombies back to where it belongs
            float close = 0f;
            if (opening > 0f && horde.stage != null && opened < opening)
            {
                opened += dt;
                close = 1f - Mathf.SmoothStep(0f, 1f, opened / opening);
            }

            Quaternion rotation = Quaternion.Euler(angle - 12f * close, yaw, 0f);
            transform.rotation = rotation;
            shown = distance * (1f - moveIn * 0.4f * drama) * (1f - 0.45f * close);
            transform.position = focus + kick - rotation * Vector3.forward * shown;
            cam.fieldOfView = fieldOfView;
        }
    }
}
