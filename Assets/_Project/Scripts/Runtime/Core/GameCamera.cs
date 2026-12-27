using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>One camera setup to try from the debug panel.</summary>
    [System.Serializable]
    public class CameraPreset
    {
        public string name = "Brawl";
        public float pitch = 56f;
        public float yaw = 0f;
        public float distance = 22.5f;
        public float fieldOfView = 30f;
        [Tooltip("Shift of the framing in the camera's own ground directions: x = right, z = forward (away from the camera).")]
        public Vector3 focusOffset = new Vector3(0f, 0f, -1.3f);
        public bool useBounds = true;
    }

    /// <summary>
    /// Follow camera with look-ahead, trauma shake, directional kick and zoom. The default is the top-down "Brawl" view;
    /// other presets (low angle, behind the player) can be switched live from the debug panel.
    /// The sticks are always read relative to the camera's yaw, so "up" on the stick is "away from the camera" in every preset.
    /// Replaces the Cinemachine rig from the template (the builder disables it) so shake and kick are fully under our control.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class GameCamera : MonoBehaviour
    {
        public static GameCamera I { get; private set; }

        public Transform target;
        [Header("Framing")]
        public float pitch = 56f;
        public float yaw = 0f;
        public float distance = 25f;
        public float fieldOfView = 30f;
        [Tooltip("Shifts the framing. The tilted view shows more ground above the target than below it; a small pull toward the camera evens that out.")]
        public Vector3 focusOffset = new Vector3(0f, 0f, -1.3f);
        public float followSmooth = 0.11f;
        public float lookAhead = 1.8f;
        public float lookAheadSmooth = 0.28f;
        public bool useBounds = true;
        public Vector2 boundsMin = new Vector2(-20f, -14f);
        public Vector2 boundsMax = new Vector2(20f, 14f);

        [Header("Presets (debug panel, CAMERA tab)")]
        public CameraPreset[] presets = new CameraPreset[0];
        /// <summary>Preset in use. Static, so it survives arena resets and scene switches.</summary>
        public static int PresetIndex { get; private set; }
        /// <summary>Turn the "behind the player" presets around by 180 degrees (the player's side attacks from the other end).</summary>
        public static bool FlipBehind;

        [Header("Shake")]
        public float maxShakeOffset = 0.75f;
        public float maxShakeRoll = 2.2f;
        public float traumaDecay = 1.9f;
        public float shakeFrequency = 24f;
        public float shakeMultiplier = 1f;

        Camera cam;
        Vector3 focus, focusVel;
        Vector3 look, lookVel, lookTarget;
        float trauma;
        Vector3 kick, kickVel;
        float zoom = 1f, zoomTarget = 1f, zoomVel;
        float fovPunch, fovPunchVel;
        bool snapped;
        bool lockGround;
        float lockedGroundY;

        public Vector3 Focus { get { return focus; } }
        public Camera Cam { get { return cam; } }
        /// <summary>
        /// How fast the view travels over the ground, in meters per second of real time (shake and kick left out).
        /// Bullets are drawn along their path as this moving view sees it.
        /// </summary>
        public static Vector3 Velocity { get; private set; }
        Vector3 lastFocus;
        bool hasLastFocus;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            PresetIndex = 0;
            FlipBehind = false;
            Velocity = Vector3.zero;
        }

        void Awake()
        {
            I = this;
            cam = GetComponent<Camera>();
        }

        void OnDisable()
        {
            PlayerPrefs.Save();
        }

        void Start()
        {
            if (PresetIndex >= presets.Length) PresetIndex = 0;
            if (presets.Length > 0) ApplyPreset(PresetIndex);
        }

        /// <summary>Flying targets: look between them and the ground instead of following their full height.</summary>
        public void SetGroundLock(bool on, float groundY)
        {
            lockGround = on;
            lockedGroundY = groundY;
        }

        /// <summary>Turn a stick direction (x = right, y = up on screen) into a world ground direction for the current view.</summary>
        public static Vector3 StickToWorld(Vector2 stick)
        {
            Vector3 v = new Vector3(stick.x, 0f, stick.y);
            return I != null ? Quaternion.Euler(0f, I.yaw, 0f) * v : v;
        }

        public void ApplyPreset(int index)
        {
            if (index < 0 || index >= presets.Length || presets[index] == null) return;
            CameraPreset p = presets[index];
            PresetIndex = index;
            pitch = p.pitch;
            yaw = p.yaw;
            if (FlipBehind && Mathf.Abs(Mathf.DeltaAngle(p.yaw, 0f)) > 1f) yaw += 180f;
            distance = p.distance;
            fieldOfView = p.fieldOfView;
            focusOffset = p.focusOffset;
            useBounds = p.useBounds;
            snapped = false;
            ownZoom = ownZoomNow = Mathf.Clamp(PlayerPrefs.GetFloat(ZoomKey, 1f), NearZoom, FarZoom);
        }

        public void SetTarget(Transform t, bool snap)
        {
            target = t;
            if (snap) snapped = false;
        }

        // ---- the zoom slider: how near the person playing likes it, remembered for every camera on its own

        public const float NearZoom = 0.62f, FarZoom = 1.4f;
        float ownZoom = 1f, ownZoomNow = 1f;

        string ZoomKey { get { return "ls_cam_zoom_" + (PresetIndex < presets.Length && presets[PresetIndex] != null ? presets[PresetIndex].name : "default"); } }

        /// <summary>1 = as this camera was made, smaller = closer, bigger = farther away. Saved on the device for the camera in use.</summary>
        public float OwnZoom
        {
            get { return ownZoom; }
            set
            {
                ownZoom = Mathf.Clamp(value, NearZoom, FarZoom);
                PlayerPrefs.SetFloat(ZoomKey, ownZoom);
            }
        }

        /// <summary>World-space XZ direction the player is aiming or moving; the view leans that way.</summary>
        public void SetLook(Vector3 dirXZ)
        {
            lookTarget = Vector3.ClampMagnitude(MathUtil.Flat(dirXZ), 1f);
        }

        public void SetZoom(float multiplier)
        {
            zoomTarget = multiplier;
        }

        public static void Shake(float amount)
        {
            if (I == null) return;
            I.trauma = Mathf.Clamp01(I.trauma + amount * I.shakeMultiplier);
        }

        float hurtAt = -9f, hurtSum;

        /// <summary>
        /// The person playing was hit for this much. A big hit is felt, a stream of small ones is not: hits do not add up (a machine gun
        /// lands twelve a second and used to hold the shake at its maximum), and after the first of a stream only a trace is left.
        /// Pellets that arrive together count as one hit.
        /// </summary>
        public static void ShakeHurt(float damage)
        {
            if (I == null) return;
            float now = Time.time, since = now - I.hurtAt;
            bool same = since >= 0f && since < 0.05f;
            I.hurtSum = same ? I.hurtSum + damage : damage;
            bool stream = !same && since >= 0f && since < 0.7f && damage < 130f;
            if (!same) I.hurtAt = now;
            float level = stream ? 0.07f : Mathf.Clamp(0.14f + I.hurtSum / 900f, 0f, 0.55f);
            I.trauma = Mathf.Max(I.trauma, level * I.shakeMultiplier);
        }

        /// <summary>Shake that fades with distance from what the camera is looking at.</summary>
        public static void ShakeAt(Vector3 position, float amount, float radius)
        {
            if (I == null) return;
            float d = Vector3.Distance(MathUtil.Flat(position), MathUtil.Flat(I.focus));
            float k = 1f - Mathf.Clamp01(d / Mathf.Max(0.01f, radius));
            if (k > 0f) Shake(amount * k);
        }

        /// <summary>Push the camera along a world direction; it springs back. Used for recoil.</summary>
        public static void Kick(Vector3 worldDir, float amount)
        {
            if (I == null) return;
            I.kickVel += worldDir.normalized * amount * 14f;
        }

        public static void FovPunch(float degrees)
        {
            if (I == null) return;
            I.fovPunchVel += degrees * 18f;
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (target != null)
            {
                look = Vector3.SmoothDamp(look, lookTarget * lookAhead, ref lookVel, lookAheadSmooth, Mathf.Infinity, dt);
                Vector3 anchor = target.position;
                // flying target: look at a point between it and the ground, so both it and what it shoots at stay in view
                if (lockGround) anchor.y = Mathf.Lerp(lockedGroundY, anchor.y, 0.55f);
                Vector3 desired = anchor + Quaternion.Euler(0f, yaw, 0f) * focusOffset + look;
                if (useBounds)
                {
                    desired.x = Mathf.Clamp(desired.x, boundsMin.x, boundsMax.x);
                    desired.z = Mathf.Clamp(desired.z, boundsMin.y, boundsMax.y);
                }
                if (!snapped)
                {
                    focus = desired;
                    focusVel = Vector3.zero;
                    snapped = true;
                    hasLastFocus = false;
                }
                else
                {
                    focus = Vector3.SmoothDamp(focus, desired, ref focusVel, followSmooth, Mathf.Infinity, dt);
                }
            }
            // a jump of the view (respawn, into a vehicle) is not a speed
            Vector3 moved = hasLastFocus && dt > 0.0005f ? Vector3.ClampMagnitude((focus - lastFocus) / dt, 14f) : Vector3.zero;
            Velocity = Vector3.Lerp(Velocity, moved, 0.5f);
            lastFocus = focus;
            hasLastFocus = true;

            zoom = Mathf.SmoothDamp(zoom, zoomTarget, ref zoomVel, 0.4f, Mathf.Infinity, dt);
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            ownZoomNow = Mathf.Lerp(ownZoomNow, ownZoom, 1f - Mathf.Exp(-14f * dt));
            Vector3 pos = focus - rot * Vector3.forward * (distance * zoom * ownZoomNow);

            trauma = Mathf.Max(0f, trauma - traumaDecay * dt);
            float s = trauma * trauma;
            float t = Time.unscaledTime * shakeFrequency;
            Vector3 shake = rot * new Vector3(
                (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f,
                (Mathf.PerlinNoise(0.71f, t) - 0.5f) * 2f, 0f) * (maxShakeOffset * s);
            float roll = (Mathf.PerlinNoise(t, t + 3.3f) - 0.5f) * 2f * maxShakeRoll * s;

            kick = MathUtil.Spring(kick, Vector3.zero, ref kickVel, 260f, 26f, dt);
            fovPunch = MathUtil.Spring(fovPunch, 0f, ref fovPunchVel, 200f, 22f, dt);

            transform.SetPositionAndRotation(pos + shake + kick, rot * Quaternion.Euler(0f, 0f, roll));
            cam.fieldOfView = fieldOfView + fovPunch;
        }
    }
}
