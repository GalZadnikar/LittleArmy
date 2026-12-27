using UnityEngine;
using UnityEngine.EventSystems;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The grenade button. A tap throws at the nearest enemy (or a few meters ahead). A drag aims: the landing circle shows on the
    /// ground, letting go throws, letting go back in the middle does nothing. Like everything else, it goes off when the thumb lifts.
    /// </summary>
    public class BombButton : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler, IPointerUpHandler
    {
        [Tooltip("Moves with the thumb while aiming.")]
        public RectTransform knob;
        [Tooltip("How far the thumb goes for a throw at full range, in canvas units.")]
        public float radius = 170f;
        [Tooltip("Share of that distance that still counts as a tap.")]
        [Range(0f, 0.5f)] public float tapZone = 0.18f;

        /// <summary>The thumb is on the button and has been dragged out of the middle.</summary>
        public bool Aiming { get; private set; }
        /// <summary>-1..1 on both axes.</summary>
        public Vector2 Value { get; private set; }

        int pointerId = int.MinValue;
        Vector2 start;
        bool dragged;

        void OnDisable()
        {
            Release();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Release();
        }

        void Release()
        {
            pointerId = int.MinValue;
            Aiming = false;
            dragged = false;
            Value = Vector2.zero;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
        }

        bool Local(PointerEventData e, out Vector2 p)
        {
            return RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform.parent, e.position, e.pressEventCamera, out p);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            eventData.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            Vector2 p;
            if (pointerId != int.MinValue || !Local(eventData, out p)) return;
            pointerId = eventData.pointerId;
            start = p;
            dragged = false;
            Value = Vector2.zero;
        }

        public void OnDrag(PointerEventData eventData)
        {
            Vector2 p;
            if (eventData.pointerId != pointerId || !Local(eventData, out p)) return;
            Value = Vector2.ClampMagnitude((p - start) / Mathf.Max(1f, radius), 1f);
            if (Value.magnitude > tapZone) dragged = true;
            Aiming = dragged && Value.magnitude > tapZone;
            if (knob != null) knob.anchoredPosition = dragged ? Value * 34f : Vector2.zero;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != pointerId) return;
            Vector2 value = Value;
            bool wasDragged = dragged, aiming = Aiming;
            Release();
            if (GameInput.I == null) return;
            if (!wasDragged) GameInput.I.PressSuper();
            else if (aiming) GameInput.I.PressSuper(value);
        }
    }
}
