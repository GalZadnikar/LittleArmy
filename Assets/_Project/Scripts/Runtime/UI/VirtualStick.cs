using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// On-screen stick. Put it on a transparent Image that covers the touch zone; the base jumps to where the thumb lands,
    /// so a press is always the middle of the stick. Works with touch and mouse through the Input System UI module.
    /// Size and click zone come from <see cref="StickSettings"/>.
    /// </summary>
    public class VirtualStick : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform baseRect;
        public RectTransform knob;
        [Tooltip("How far the knob travels, in canvas units, at stick size 100%.")]
        public float radius = 110f;
        [Tooltip("The base jumps to the touch point. Switched off, every press away from the middle counts as a drag: only for tests.")]
        public bool floating = true;
        [Tooltip("The base is pulled along when the thumb goes past the edge, so turning around is always a short move (move stick).")]
        public bool follow;
        [Tooltip("Fire stick: a slip of the thumb inside the click zone (StickSettings) is still a click, and the knob stays in the middle until the thumb leaves that zone.")]
        public bool clicks;
        public CanvasGroup fadeGroup;
        public float idleAlpha = 0.55f;
        public float activeAlpha = 1f;

        /// <summary>-1..1 on both axes. A fire stick reports zero until the thumb has left the click zone.</summary>
        public Vector2 Value { get; private set; }
        public bool Held { get; private set; }
        /// <summary>The thumb has left the click zone since it went down.</summary>
        public bool Dragged { get; private set; }
        public float HeldTime { get; private set; }

        public event Action Pressed;
        /// <summary>value at release, was it dragged, how long it was held.</summary>
        public event Action<Vector2, bool, float> Released;

        RectTransform zone;
        Vector2 homePosition;
        int pointerId = int.MinValue;
        float shownSize = -1f;

        void Awake()
        {
            zone = (RectTransform)transform;
            if (baseRect != null) homePosition = baseRect.anchoredPosition;
            if (fadeGroup != null) fadeGroup.alpha = idleAlpha;
            ApplySize();
        }

        void OnDisable()
        {
            ResetStick(false);
        }

        void OnApplicationPause(bool paused)
        {
            // the thumb is gone, and nobody will tell us
            if (paused) ResetStick(false);
        }

        /// <summary>
        /// Shrink the touch zone to a box around the stick. Used with a mouse, so clicks elsewhere on the screen
        /// can aim and shoot instead of grabbing the stick.
        /// </summary>
        public void UseCompactZone(Vector2 size)
        {
            if (baseRect == null) return;
            if (zone == null) zone = (RectTransform)transform;
            Vector3 baseWorld = baseRect.position;
            zone.anchorMin = new Vector2(0.5f, 0.5f);
            zone.anchorMax = new Vector2(0.5f, 0.5f);
            zone.pivot = new Vector2(0.5f, 0.5f);
            zone.sizeDelta = size;
            zone.position = baseWorld;
            baseRect.position = baseWorld;
            homePosition = baseRect.anchoredPosition;
        }

        void ApplySize()
        {
            float size = StickSettings.size.Value;
            if (baseRect == null || Mathf.Approximately(size, shownSize)) return;
            shownSize = size;
            baseRect.localScale = new Vector3(size, size, 1f);
        }

        void Update()
        {
            ApplySize();
            if (Held) HeldTime += Time.unscaledDeltaTime;
            if (fadeGroup != null)
                fadeGroup.alpha = Mathf.MoveTowards(fadeGroup.alpha, Held ? activeAlpha : idleAlpha, Time.unscaledDeltaTime * 6f);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Held) return;
            pointerId = eventData.pointerId;
            Held = true;
            Dragged = false;
            HeldTime = 0f;
            Vector2 p;
            if (floating && baseRect != null && ToParent(eventData, out p)) MoveBase(p);
            UpdateValue(eventData);
            if (Pressed != null) Pressed();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            // every millimeter counts on a stick: do not wait for the system's drag distance
            eventData.useDragThreshold = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!Held || eventData.pointerId != pointerId) return;
            UpdateValue(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!Held || eventData.pointerId != pointerId) return;
            UpdateValue(eventData);
            ResetStick(true);
        }

        bool ToParent(PointerEventData eventData, out Vector2 local)
        {
            return RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)baseRect.parent, eventData.position, eventData.pressEventCamera, out local);
        }

        void MoveBase(Vector2 local)
        {
            baseRect.localPosition = new Vector3(local.x, local.y, 0f);
        }

        void UpdateValue(PointerEventData eventData)
        {
            Vector2 p;
            if (baseRect == null || !ToParent(eventData, out p)) return;
            float reach = Mathf.Max(1f, radius * StickSettings.size.Value);
            Vector2 center = baseRect.localPosition;
            Vector2 offset = p - center;
            float length = offset.magnitude;
            if (follow && length > reach)
            {
                center += offset * ((length - reach) / length);
                MoveBase(center);
                offset = p - center;
            }
            Vector2 v = Vector2.ClampMagnitude(offset / reach, 1f);
            if (!Dragged && v.magnitude > (clicks ? StickSettings.clickZone.Value : 0.02f)) Dragged = true;
            // still a click: nothing moves, so a slipping thumb does not look like aiming
            if (clicks && !Dragged) v = Vector2.zero;
            Value = v;
            if (knob != null) knob.anchoredPosition = v * radius;
        }

        void ResetStick(bool notify)
        {
            Vector2 value = Value;
            bool dragged = Dragged;
            float held = HeldTime;
            bool wasHeld = Held;
            Held = false;
            Dragged = false;
            Value = Vector2.zero;
            pointerId = int.MinValue;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
            if (baseRect != null && zone != null) baseRect.anchoredPosition = homePosition;
            if (notify && wasHeld && Released != null) Released(value, dragged, held);
        }
    }
}
