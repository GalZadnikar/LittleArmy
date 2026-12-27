using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// One place that turns touch sticks, keyboard and mouse into game intent.
    /// Touch: left stick moves; what the right stick does depends on the control scheme (<see cref="ControlRules"/>, read by PlayerController).
    /// This class only reports what the thumb is doing: clicked, held, dragged how far and where.
    /// Desktop: WASD moves (with Shift: walk slowly), Space / right mouse = the fire button, hold left mouse = aim at the cursor and fire, E = action,
    /// X or the mouse wheel = swap the two guns.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class GameInput : MonoBehaviour
    {
        public static GameInput I { get; private set; }

        public VirtualStick moveStick;
        public VirtualStick aimStick;
        [Tooltip("The grenade button: tap or drag to aim.")]
        public BombButton bombButton;
        [Tooltip("Keep the thumb on the fire stick this long without dragging and it keeps firing; anything shorter is a click.")]
        public float holdTime = 0.24f;
        [Tooltip("Off (the rule since 26 Dec 2026): nothing fires while the thumb is on the fire stick. Lifting it shoots: at the ring after a tap, along the drag after a drag.")]
        public bool holdFires = false;
        [Tooltip("A bullet gun shoots the moment the thumb touches the fire stick. Off: when the thumb lifts.")]
        public bool clickOnTouch = false;
        [Tooltip("Letting go with the stick pulled back inside this deflection cancels the aimed shot.")]
        public float cancelZone = 0.25f;
        [Tooltip("Move stick: pushes below this share of the radius do nothing.")]
        public float moveDeadZone = 0.14f;
        [Tooltip("Move stick: full speed from this share of the radius on (at 100% sensitivity).")]
        public float moveFullAt = 0.6f;

        [Header("Scripted input (automated playtests)")]
        public bool scripted;
        public Vector2 scriptedMove;
        [Tooltip("The thumb is on the fire stick. Switching it off again lets go.")]
        public bool scriptedThumb;
        [Tooltip("Where the thumb on the fire stick is dragged (zero = not dragged).")]
        public Vector2 scriptedAim;
        [Tooltip("Click the fire stick once.")]
        public bool scriptedClick;
        [Tooltip("Press the bomb button once.")]
        public bool scriptedSuper;
        [Tooltip("Where the thumb on the bomb button is dragged (zero = a tap when scriptedSuper is set).")]
        public Vector2 scriptedSuperAim;
        [Tooltip("Swap the two guns once.")]
        public bool scriptedSwap;

        /// <summary>Which way and how fast (0..1) to go, after dead zone and sensitivity.</summary>
        public Vector2 Move { get; private set; }
        /// <summary>The fire stick is dragged out of the middle.</summary>
        public bool StickAiming { get; private set; }
        public Vector2 StickAim { get; private set; }
        public float StickAimStrength { get; private set; }
        /// <summary>A thumb is on the fire stick, dragging or not.</summary>
        public bool AimHeld { get; private set; }
        /// <summary>The fire button is down, by thumb or by key, from the first moment on.</summary>
        public bool FireHeld { get; private set; }
        /// <summary>The fire button has been held for a moment without dragging: keep firing.</summary>
        public bool AutoFireHeld { get; private set; }
        /// <summary>
        /// Set by the player every frame: the gun in the hands is one a touch may fire right away (a bullet gun).
        /// Rockets and grenades wait for the thumb to lift: a drag aims them, and a rocket cannot be taken back.
        /// </summary>
        [System.NonSerialized] public bool touchFires;
        /// <summary>The fire key or the right mouse button is down.</summary>
        public bool KeyAutoHeld { get; private set; }
        /// <summary>A thumb aims a grenade right now, and where to.</summary>
        public bool SuperAiming { get; private set; }
        public Vector2 SuperAim { get; private set; }
        public bool MouseAimHeld { get; private set; }
        public Vector2 MousePosition { get; private set; }
        public bool UsedKeyboardOrMouse { get; private set; }

        struct FireRequest
        {
            public bool manual;
            public Vector2 dir;
            public float strength;
        }

        readonly Queue<FireRequest> fireQueue = new Queue<FireRequest>();
        bool actionQueued;
        bool superQueued;
        Vector2 superAim;
        bool giveUpQueued;
        bool swapQueued;
        bool mouseStartedOnWorld;
        float keyTime;
        // scripted thumb
        bool thumbWasDown, thumbDragged;
        // this touch already fired its click when it landed
        bool touchFired;
        float thumbTime;
        Vector2 lastScriptedAim;
        float lastScrollSwap = -9f;

        void Awake()
        {
            I = this;
        }

        void OnEnable()
        {
            if (aimStick != null)
            {
                aimStick.Pressed += OnAimPressed;
                aimStick.Released += OnAimReleased;
            }
        }

        void Start()
        {
            // With a mouse (editor, desktop builds) the sticks only react close to them,
            // so the rest of the screen is free for click-to-aim. Touch devices keep the big zones.
            bool desktop = !Application.isMobilePlatform && Touchscreen.current == null && Mouse.current != null;
            if (!desktop) return;
            if (moveStick != null) moveStick.UseCompactZone(new Vector2(360f, 360f));
            if (aimStick != null) aimStick.UseCompactZone(new Vector2(400f, 400f));
        }

        void OnDisable()
        {
            if (aimStick != null)
            {
                aimStick.Pressed -= OnAimPressed;
                aimStick.Released -= OnAimReleased;
            }
        }

        void OnAimPressed()
        {
            touchFired = clickOnTouch && touchFires;
            if (touchFired) fireQueue.Enqueue(new FireRequest());
        }

        void OnAimReleased(Vector2 value, bool dragged, float heldTime)
        {
            bool fired = touchFired;
            touchFired = false;
            if (dragged)
            {
                if (value.magnitude < cancelZone) return; // pulled back to the middle: cancel
                QueueAimed(value);
            }
            // however long the thumb rested there: lifting it without a drag is the shot at the ring
            else if (!fired && (!holdFires || heldTime < holdTime)) fireQueue.Enqueue(new FireRequest());
        }

        void QueueAimed(Vector2 value)
        {
            FireRequest r = new FireRequest();
            r.manual = true;
            r.dir = value.normalized;
            r.strength = Mathf.Clamp01(value.magnitude);
            fireQueue.Enqueue(r);
        }

        /// <summary>Called by the action button on the HUD.</summary>
        public void PressAction()
        {
            actionQueued = true;
        }

        /// <summary>What the thumb did last: a click (manual = false) or a drag that was let go.</summary>
        public bool TryDequeueFire(out bool manual, out Vector2 dir, out float strength)
        {
            if (fireQueue.Count == 0)
            {
                manual = false;
                dir = Vector2.zero;
                strength = 0f;
                return false;
            }
            FireRequest r = fireQueue.Dequeue();
            manual = r.manual;
            dir = r.dir;
            strength = r.strength;
            return true;
        }

        public bool ConsumeAction()
        {
            bool a = actionQueued;
            actionQueued = false;
            return a;
        }

        /// <summary>The bomb button was tapped: throw at whoever is closest.</summary>
        public void PressSuper()
        {
            superQueued = true;
            superAim = Vector2.zero;
        }

        /// <summary>The bomb button was dragged and let go: throw that way, the farther it was dragged the farther.</summary>
        public void PressSuper(Vector2 aim)
        {
            superQueued = true;
            superAim = aim;
        }

        /// <summary><paramref name="aim"/>: the drag of the thumb, zero for a tap.</summary>
        public bool ConsumeSuper(out Vector2 aim)
        {
            bool a = superQueued;
            aim = superAim;
            superQueued = false;
            superAim = Vector2.zero;
            return a;
        }

        public bool ConsumeSuper()
        {
            Vector2 aim;
            return ConsumeSuper(out aim);
        }

        /// <summary>Called by a tap on the gun card of the gun on the back.</summary>
        public void PressSwap()
        {
            swapQueued = true;
        }

        public bool ConsumeSwap()
        {
            bool a = swapQueued;
            swapQueued = false;
            return a;
        }

        /// <summary>Called by the GIVE UP button that shows while the player is down.</summary>
        public void PressGiveUp()
        {
            giveUpQueued = true;
        }

        public bool ConsumeGiveUp()
        {
            bool a = giveUpQueued;
            giveUpQueued = false;
            return a;
        }

        public void ClearQueues()
        {
            fireQueue.Clear();
            actionQueued = false;
            superQueued = false;
            swapQueued = false;
        }

        /// <summary>Dead zone and sensitivity of the move stick: how far it is pushed becomes how fast you go.</summary>
        Vector2 MoveCurve(Vector2 v)
        {
            float push = v.magnitude;
            if (push <= moveDeadZone) return Vector2.zero;
            float full = Mathf.Clamp(moveFullAt / Mathf.Max(0.1f, StickSettings.sensitivity.Value), moveDeadZone + 0.06f, 1f);
            return v / push * Mathf.Clamp01(Mathf.InverseLerp(moveDeadZone, full, push));
        }

        void UpdateScripted()
        {
            if (scriptedSuper)
            {
                scriptedSuper = false;
                PressSuper(scriptedSuperAim);
                scriptedSuperAim = Vector2.zero;
            }
            SuperAim = scriptedSuperAim;
            SuperAiming = scriptedSuperAim.sqrMagnitude > 0.01f;
            if (scriptedSwap)
            {
                scriptedSwap = false;
                swapQueued = true;
            }
            if (scriptedClick)
            {
                scriptedClick = false;
                fireQueue.Enqueue(new FireRequest());
            }
            Move = Vector2.ClampMagnitude(scriptedMove, 1f);
            bool thumbWasDownBefore = thumbWasDown, draggedBefore = thumbDragged;
            MouseAimHeld = false;
            KeyAutoHeld = false;
            thumbTime = scriptedThumb ? thumbTime + Time.unscaledDeltaTime : 0f;
            if (scriptedThumb && !thumbWasDown && clickOnTouch && touchFires) fireQueue.Enqueue(new FireRequest());
            StickAiming = scriptedThumb && scriptedAim.magnitude >= cancelZone;
            thumbDragged = scriptedThumb && (thumbDragged || StickAiming);
            if (StickAiming)
            {
                StickAim = scriptedAim.normalized;
                StickAimStrength = Mathf.Clamp01(scriptedAim.magnitude);
            }
            if (scriptedThumb) lastScriptedAim = scriptedAim;
            else if (thumbWasDown && lastScriptedAim.magnitude >= cancelZone) QueueAimed(lastScriptedAim);
            thumbWasDown = scriptedThumb;
            AimHeld = scriptedThumb;
            FireHeld = scriptedThumb;
            // the scripted thumb lifts without a drag: the same click a real thumb makes
            if (!scriptedThumb && thumbWasDownBefore && !draggedBefore && !holdFires && !(clickOnTouch && touchFires)) fireQueue.Enqueue(new FireRequest());
            AutoFireHeld = holdFires && scriptedThumb && !thumbDragged && thumbTime >= holdTime;
        }

        void Update()
        {
            if (scripted)
            {
                UpdateScripted();
                return;
            }

            // a button or slider that was just used must not listen to the movement keys
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null && !EventSystem.current.alreadySelecting)
                EventSystem.current.SetSelectedGameObject(null);

            SuperAiming = bombButton != null && bombButton.Aiming;
            SuperAim = SuperAiming ? bombButton.Value : Vector2.zero;
            Vector2 move = moveStick != null ? MoveCurve(moveStick.Value) : Vector2.zero;
            bool keyHeld = false, keyPressed = false;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1f;
                if (k.sqrMagnitude > 0f)
                {
                    move = k.normalized * (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed ? 0.35f : 1f);
                    UsedKeyboardOrMouse = true;
                }
                if (kb.eKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame) actionQueued = true;
                if (kb.qKey.wasPressedThisFrame)
                {
                    PressSuper();
                    UsedKeyboardOrMouse = true;
                }
                if (kb.gKey.wasPressedThisFrame) giveUpQueued = true;
                if (kb.xKey.wasPressedThisFrame) swapQueued = true;
                if (kb.rKey.wasPressedThisFrame && GameManager.I != null) GameManager.I.ResetArena();
                if (kb.spaceKey.isPressed) keyHeld = true;
                if (kb.spaceKey.wasPressedThisFrame) keyPressed = true;
            }
            Move = Vector2.ClampMagnitude(move, 1f);

            bool stickHeld = false;
            StickAiming = false;
            AimHeld = aimStick != null && aimStick.Held;
            if (AimHeld)
            {
                if (aimStick.Dragged)
                {
                    Vector2 v = aimStick.Value;
                    if (v.magnitude >= cancelZone)
                    {
                        StickAiming = true;
                        StickAim = v.normalized;
                        StickAimStrength = v.magnitude;
                    }
                }
                else stickHeld = aimStick.HeldTime >= holdTime;
            }

            MouseAimHeld = false;
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                    mouseStartedOnWorld = !overUi;
                }
                if (!mouse.leftButton.isPressed) mouseStartedOnWorld = false;
                if (mouse.leftButton.isPressed && mouseStartedOnWorld)
                {
                    MouseAimHeld = true;
                    MousePosition = mouse.position.ReadValue();
                    UsedKeyboardOrMouse = true;
                }
                if (mouse.rightButton.isPressed) keyHeld = true;
                if (mouse.rightButton.wasPressedThisFrame) keyPressed = true;
                if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f && Time.unscaledTime - lastScrollSwap > 0.3f)
                {
                    lastScrollSwap = Time.unscaledTime;
                    swapQueued = true;
                }
            }

            // the key is the fire button: a press is a click right away, holding it keeps firing
            if (keyPressed) fireQueue.Enqueue(new FireRequest());
            keyTime = keyHeld ? keyTime + Time.unscaledDeltaTime : 0f;
            KeyAutoHeld = keyHeld;
            FireHeld = AimHeld || keyHeld;
            AutoFireHeld = (holdFires && stickHeld) || keyTime >= holdTime;
        }
    }
}
