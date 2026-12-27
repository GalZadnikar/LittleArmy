using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Hovl
{
    public class HS_DemoShooting2D : MonoBehaviour
    {
        public GameObject FirePoint;
        public Camera Cam;
        public float MaxLength;
        public GameObject[] Prefabs;

        private const float SwitchDelay = 0.4f;
        private float windowDpi;
        private int prefabIndex;
        private float hSliderValue = 0.1f;
        private float fireCountdown;
        private float switchCountdown;

        private void Start()
        {
            windowDpi = Mathf.Max(1f, Screen.dpi / 200f);
            if (Cam == null)
                Cam = Camera.main;
        }

        private void Update()
        {
            // In Both mode read one backend so a single press only fires once.
#if ENABLE_INPUT_SYSTEM
            var pointer = Pointer.current;
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            var gamepad = Gamepad.current;

            if (pointer != null)
                Aim(pointer.position.ReadValue());

            bool singleShot = (pointer != null && pointer.press.wasPressedThisFrame)
                || (keyboard != null && keyboard.leftCtrlKey.wasPressedThisFrame)
                || (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame);
            bool rapidFire = mouse != null && mouse.rightButton.isPressed;
            bool previous = keyboard != null && (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed);
            bool next = keyboard != null && (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed);
            if (gamepad != null)
            {
                float horizontal = gamepad.leftStick.ReadValue().x;
                previous |= gamepad.dpad.left.isPressed || horizontal < -0.2f;
                next |= gamepad.dpad.right.isPressed || horizontal > 0.2f;
            }
#else
            Aim(Input.mousePosition);
            bool singleShot = Input.GetButtonDown("Fire1");
            bool rapidFire = Input.GetMouseButton(1);
            float horizontal = Input.GetAxisRaw("Horizontal");
            bool previous = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) || horizontal < 0f;
            bool next = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) || horizontal > 0f;
#endif

            if (Prefabs == null || Prefabs.Length == 0)
                return;

            switchCountdown -= Time.deltaTime;
            if (previous != next && switchCountdown <= 0f)
            {
                prefabIndex = (prefabIndex + (next ? 1 : -1) + Prefabs.Length) % Prefabs.Length;
                switchCountdown = SwitchDelay;
            }

            fireCountdown -= Time.deltaTime;
            bool repeatShot = rapidFire && fireCountdown <= 0f;
            if (!singleShot && !repeatShot)
                return;

            if (prefabIndex >= Prefabs.Length)
                prefabIndex = 0;

            if (FirePoint == null || Prefabs[prefabIndex] == null)
                return;

            Transform muzzle = FirePoint.transform;
            Instantiate(Prefabs[prefabIndex], muzzle.position, muzzle.rotation);
            if (repeatShot)
                fireCountdown = hSliderValue;
        }

        private void Aim(Vector2 screenPosition)
        {
            if (Cam == null)
                return;

            Ray ray = Cam.ScreenPointToRay(screenPosition);
            Plane plane = new Plane(Vector3.forward, transform.position);
            if (!plane.Raycast(ray, out float distance))
                return;

            Vector3 direction = ray.GetPoint(distance) - transform.position;
            direction.z = 0f;
            if (direction.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.LookRotation(Vector3.forward, direction);
        }

        //GUI Text
        private void OnGUI()
        {
            GUI.Label(new Rect(10 * windowDpi, 5 * windowDpi, 400 * windowDpi, 20 * windowDpi), "Use left mouse button to single shoot!");
            GUI.Label(new Rect(10 * windowDpi, 25 * windowDpi, 400 * windowDpi, 20 * windowDpi), "Use and hold the right mouse button for quick shooting!");
            GUI.Label(new Rect(10 * windowDpi, 45 * windowDpi, 400 * windowDpi, 20 * windowDpi), "Fire rate:");
            hSliderValue = GUI.HorizontalSlider(new Rect(70 * windowDpi, 50 * windowDpi, 100 * windowDpi, 20 * windowDpi), hSliderValue, 0.0f, 1.0f);
            GUI.Label(new Rect(10 * windowDpi, 65 * windowDpi, 400 * windowDpi, 20 * windowDpi), "Use the keyboard buttons A/<- and D/-> to change projectiles!");
        }
    }
}
