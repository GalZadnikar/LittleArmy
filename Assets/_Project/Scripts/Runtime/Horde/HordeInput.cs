using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// One-thumb steering for the horde. Press anywhere and drag: the stick appears under the thumb. The on-screen buttons
    /// (split, +100, demo ...) are checked first. Keyboard for the editor: WASD or arrows, Space = split / rally,
    /// = and - add or remove zombies, P = demo walk (in a stage: it plays by itself), M = switch between leader and group
    /// control, T = next test area, R = refill (in a stage: play again), H = real shadows. Debug: E = all enemies off / on,
    /// 1 = police, 2 = army, 3 = cars. 4 = houses in pieces or whole.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class HordeInput : MonoBehaviour
    {
        public HordeManager horde;
        public HordeHud hud;
        [Tooltip("Stick travel as a share of the screen height.")]
        public float stickRadius = 0.11f;

        [Header("Demo walk")]
        [Tooltip("The leader walks through the children of this object, in order, when the demo is on. A child with 'Split' in its name splits the horde on arrival, 'Rally' calls it back.")]
        public Transform demoPath;
        public bool demo;
        [Tooltip("Stages only: plays by itself when the demo is on.")]
        public HordeBot bot;

        /// <summary>-1..1, x = right, y = up on the screen.</summary>
        public Vector2 Move { get; private set; }
        public bool StickHeld { get; private set; }
        public Vector2 StickOrigin { get; private set; }
        public Vector2 StickPosition { get; private set; }

        const int NoPointer = int.MinValue;
        const int MousePointer = -2;
        int stickPointer = NoPointer;
        readonly List<int> ids = new List<int>();
        readonly List<Vector2> positions = new List<Vector2>();
        readonly HashSet<int> known = new HashSet<int>();
        readonly List<int> gone = new List<int>();
        int demoIndex;

        void Update()
        {
            ReadPointers();
            float radius = Mathf.Max(20f, stickRadius * Screen.height);

            // new presses: a button, or the stick
            for (int i = 0; i < ids.Count; i++)
            {
                if (known.Contains(ids[i])) continue;
                known.Add(ids[i]);
                HordeButton button = hud != null ? hud.ButtonAt(positions[i]) : HordeButton.None;
                if (button != HordeButton.None) Press(button);
                else if (stickPointer == NoPointer)
                {
                    stickPointer = ids[i];
                    StickOrigin = positions[i];
                    StickPosition = positions[i];
                }
            }

            // releases
            gone.Clear();
            foreach (int id in known)
            {
                if (!ids.Contains(id)) gone.Add(id);
            }
            for (int i = 0; i < gone.Count; i++)
            {
                known.Remove(gone[i]);
                if (gone[i] == stickPointer) stickPointer = NoPointer;
            }

            Vector2 stick = Vector2.zero;
            StickHeld = stickPointer != NoPointer;
            if (StickHeld)
            {
                int at = ids.IndexOf(stickPointer);
                StickPosition = positions[at];
                Vector2 delta = StickPosition - StickOrigin;
                float length = delta.magnitude;
                // the base follows a thumb that runs past the edge, so turning back is always a short move
                if (length > radius)
                {
                    StickOrigin += delta * ((length - radius) / length);
                    delta = StickPosition - StickOrigin;
                    length = radius;
                }
                float amount = Mathf.InverseLerp(radius * 0.12f, radius * 0.85f, length);
                if (length > 0.001f) stick = delta / length * amount;
            }

            Vector2 keys = Vector2.zero;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) keys.y += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) keys.y -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) keys.x += 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) keys.x -= 1f;
                if (keys.sqrMagnitude > 1f) keys.Normalize();
                if (keyboard.spaceKey.wasPressedThisFrame) Press(HordeButton.Split);
                if (keyboard.equalsKey.wasPressedThisFrame || keyboard.numpadPlusKey.wasPressedThisFrame) Press(HordeButton.More);
                if (keyboard.minusKey.wasPressedThisFrame || keyboard.numpadMinusKey.wasPressedThisFrame) Press(HordeButton.Fewer);
                if (keyboard.pKey.wasPressedThisFrame) Press(HordeButton.Demo);
                if (keyboard.mKey.wasPressedThisFrame) Press(HordeButton.Mode);
                if (keyboard.tKey.wasPressedThisFrame) Press(HordeButton.Area);
                if (keyboard.rKey.wasPressedThisFrame) Press(horde != null && horde.stage != null ? HordeButton.Restart : HordeButton.Refill);
                if (keyboard.hKey.wasPressedThisFrame) Press(HordeButton.Shadows);
                if (keyboard.eKey.wasPressedThisFrame) Press(HordeButton.Enemies);
                if (keyboard.digit1Key.wasPressedThisFrame) Press(HordeButton.Police);
                if (keyboard.digit2Key.wasPressedThisFrame) Press(HordeButton.Army);
                if (keyboard.digit3Key.wasPressedThisFrame) Press(HordeButton.Cars);
                if (keyboard.digit4Key.wasPressedThisFrame) Press(HordeButton.Houses);
            }

            Vector2 player = keys.sqrMagnitude > 0.01f ? keys : stick;
            if (demo && player.sqrMagnitude > 0.04f) demo = false; // touching the controls takes over
            Move = demo ? DemoMove() : player;
        }

        void Press(HordeButton button)
        {
            if (horde == null) return;
            switch (button)
            {
                case HordeButton.Split: horde.ToggleSplit(); break;
                case HordeButton.More: horde.AddZombies(horde.MoreStep); break;
                case HordeButton.Detail: horde.ToggleDetail(); break;
                case HordeButton.Houses: if (horde.buildings != null) horde.buildings.ToggleHouses(); break;
                case HordeButton.Extra: hud.PressExtra(); break;
                case HordeButton.Fewer: horde.AddZombies(-100); break;
                case HordeButton.Demo: demo = !demo; break;
                case HordeButton.Mode: horde.ToggleControl(); break;
                case HordeButton.Area: horde.NextArea(); break;
                case HordeButton.Refill: horde.refill = !horde.refill; break;
                case HordeButton.Shadows: horde.ToggleShadows(); break;
                case HordeButton.Restart: if (horde.stage != null) horde.stage.Restart(); break;
                case HordeButton.Enemies: horde.withPolice = horde.withArmy = horde.withCars = !horde.WithEnemies; break;
                case HordeButton.Police: horde.withPolice = !horde.withPolice; break;
                case HordeButton.Army: horde.withArmy = !horde.withArmy; break;
                case HordeButton.Cars: horde.withCars = !horde.withCars; break;
                case HordeButton.Scene: SceneManager.LoadScene((SceneManager.GetActiveScene().buildIndex + 1) % SceneManager.sceneCountInBuildSettings); break;
            }
        }

        /// <summary>The demo walk of a test area, from its first point.</summary>
        public void UsePath(Transform path)
        {
            demoPath = path;
            demoIndex = 0;
        }

        void ReadPointers()
        {
            ids.Clear();
            positions.Clear();
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                for (int i = 0; i < touchscreen.touches.Count; i++)
                {
                    TouchControl touch = touchscreen.touches[i];
                    if (!touch.press.isPressed) continue;
                    ids.Add(touch.touchId.ReadValue());
                    positions.Add(touch.position.ReadValue());
                }
            }
            Mouse mouse = Mouse.current;
            if (ids.Count == 0 && mouse != null && mouse.leftButton.isPressed)
            {
                ids.Add(MousePointer);
                positions.Add(mouse.position.ReadValue());
            }
        }

        Vector2 DemoMove()
        {
            if (horde == null) return Vector2.zero;
            if (bot != null && horde.stage != null) return ToStick(bot.Steer(Time.deltaTime));
            if (demoPath == null || demoPath.childCount == 0) return Vector2.zero;
            demoIndex %= demoPath.childCount;
            Transform point = demoPath.GetChild(demoIndex);
            Vector3 to = point.position - horde.LeaderPosition;
            to.y = 0f;
            if (to.magnitude < 1.6f)
            {
                HordeBuildings.Site site = point.name.Contains("House") ? BuildingAt(point.position) : null;
                if (site != null) return ToStick((site.middle - horde.LeaderPosition).normalized); // push into it until it falls
                if (point.name.Contains("Split")) horde.SetSplit(true);
                if (point.name.Contains("Rally")) horde.SetSplit(false);
                demoIndex = (demoIndex + 1) % demoPath.childCount;
                return Vector2.zero;
            }
            return ToStick(to.normalized);
        }

        /// <summary>The standing building next to this place.</summary>
        HordeBuildings.Site BuildingAt(Vector3 place)
        {
            if (horde.buildings == null) return null;
            foreach (HordeBuildings.Site s in horde.buildings.Sites) if (s.Standing && s.Outside(new float2(place.x, place.z)) < 5f) return s;
            return null;
        }

        Vector2 ToStick(float2 world)
        {
            return ToStick(new Vector3(world.x, 0f, world.y));
        }

        /// <summary>A direction in the world back to the stick; the manager turns the stick by the camera's yaw.</summary>
        Vector2 ToStick(Vector3 world)
        {
            float yaw = horde.cameraTransform != null ? horde.cameraTransform.eulerAngles.y * Mathf.Deg2Rad : 0f;
            Vector2 right = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
            Vector2 forward = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
            Vector2 flat = new Vector2(world.x, world.z);
            return new Vector2(Vector2.Dot(flat, right), Vector2.Dot(flat, forward));
        }
    }
}
