using UnityEngine;
using UnityEngine.EventSystems;

namespace SnowGame.Prototype
{
    public sealed class PrototypeInput : MonoBehaviour
    {
        public float Steer { get; private set; }
        public float AirSteer => Mathf.Abs(touchSteer) > .01f ? touchSteer : rawKeyboardSteer;
        public bool Brake { get; private set; }
        public float Throttle { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool Enabled = true;
        public bool Freestyle;
        public bool TrickHeld { get { return Enabled && (touchTrick || keyboardTrick); } }
        AirTrick queuedAirTrick;
        public TrickController Skills;
        bool touchNose, keyboardNose, touchIndy, keyboardIndy;
        public bool NoseHeld => Enabled && (touchNose || keyboardNose);
        public bool IndyHeld => Enabled && (touchIndy || keyboardIndy);
        internal static readonly KeyCode[] TrickKeys = { KeyCode.E, KeyCode.Q, KeyCode.F, KeyCode.N };
        readonly AirTrick[] slots = { AirTrick.Grab, AirTrick.Spin180, AirTrick.BackFlip, AirTrick.NoseGrab };
        const string SlotPreference = "SnowGame.AirTrickSlot.";

        internal AirTrick GetSlot(int slot) => slots[slot];
        internal void LoadTrickSlots()
        {
            var restored = (AirTrick[])slots.Clone();
            for (int i = 0; i < slots.Length; i++)
            {
                restored[i] = (AirTrick)PlayerPrefs.GetInt(SlotPreference + i, (int)slots[i]);
                if (AirTrickLibrary.Find(restored[i]) == null || System.Array.IndexOf(restored, restored[i], 0, i) >= 0)
                    return;
            }
            restored.CopyTo(slots, 0);
        }

        internal void EquipTrick(int slot, AirTrick action)
        {
            int otherSlot = System.Array.IndexOf(slots, action);
            if (otherSlot >= 0) slots[otherSlot] = slots[slot];
            slots[slot] = action;
            for (int i = 0; i < slots.Length; i++) PlayerPrefs.SetInt(SlotPreference + i, (int)slots[i]);
            PlayerPrefs.Save();
        }

        public void SetNoseHeld(bool held)
        {
            touchNose = Enabled && held;
            if (touchNose) QueueAirTrick(AirTrick.NoseGrab);
        }
        public void SetIndyHeld(bool held)
        {
            touchIndy = Enabled && held;
            if (touchIndy) QueueAirTrick(AirTrick.IndyAir);
        }
        float touchSteer;
        float keyboardSteer;
        float rawKeyboardSteer;
        bool touchBrake;
        bool jumpQueued;
        bool jumpReleased;
        float touchThrottle;
        bool touchJump;
        bool trickQueued, spinQueued, touchTrick, keyboardTrick;

        void Update()
        {
            if (!Enabled) { Clear(); return; }
            rawKeyboardSteer = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0)
                - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            keyboardSteer = Freestyle ? Mathf.MoveTowards(keyboardSteer, rawKeyboardSteer, 3.5f * Time.deltaTime) : rawKeyboardSteer;
            Steer = Mathf.Abs(touchSteer) > .01f ? touchSteer : keyboardSteer;
            Brake = touchBrake || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
            Throttle = Mathf.Max(touchThrottle, Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)
                ? (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? .5f : 1f) : 0f);
            if (Input.GetKeyDown(KeyCode.Space)) jumpQueued = true;
            if (Input.GetKeyUp(KeyCode.Space)) jumpReleased = true;
            JumpHeld = touchJump || Input.GetKey(KeyCode.Space);
            if (Freestyle) ReadTrickSlots();
            else
            {
                keyboardTrick = Input.GetKey(KeyCode.E);
                if (Input.GetKeyDown(KeyCode.E)) trickQueued = true;
                if (Input.GetKeyDown(KeyCode.Q)) spinQueued = true;
            }
        }

        void ReadTrickSlots()
        {
            keyboardTrick = keyboardNose = keyboardIndy = false;
            for (int i = 0; i < slots.Length; i++)
            {
                AirTrick action = slots[i];
                KeyCode key = TrickKeys[i];
                if (action == AirTrick.Grab) keyboardTrick = Input.GetKey(key);
                if (action == AirTrick.NoseGrab) keyboardNose = Input.GetKey(key);
                if (action == AirTrick.IndyAir) keyboardIndy = Input.GetKey(key);
                if (!Input.GetKeyDown(key)) continue;
                if (action == AirTrick.Grab) trickQueued = true;
                else if (action == AirTrick.Spin180) spinQueued = true;
                else QueueAirTrick(action);
            }
        }

        public bool ConsumeJump()
        {
            bool result = jumpQueued;
            jumpQueued = false;
            return result;
        }
        public bool ConsumeJumpRelease()
        {
            bool result = jumpReleased;
            jumpReleased = false;
            return result;
        }
        public void SetThrottle(float value) { touchThrottle = Enabled ? Mathf.Clamp01(value) : 0; Throttle = touchThrottle; }

        public void SetSteer(float value) { touchSteer = Enabled ? Mathf.Clamp(value, -1, 1) : 0; Steer = touchSteer; }
        public void SetBrake(bool value) { touchBrake = Enabled && value; Brake = touchBrake; }
        public void SetJoystick(Vector2 axis)
        {
            axis = Vector2.ClampMagnitude(axis, 1);
            float horizontal = Mathf.Abs(axis.x) <= .15f ? 0
                : Mathf.Sign(axis.x) * Mathf.Clamp01((Mathf.Abs(axis.x) - .15f) / .55f);
            SetSteer(horizontal);
            SetThrottle(axis.y >= .65f ? 1f : axis.y >= .24f ? .5f : 0f);
            SetBrake(axis.y <= -.24f);
        }
        public void Jump() { if (Enabled) { jumpQueued = true; touchJump = true; JumpHeld = true; } }
        public void ReleaseJump() { touchJump = false; JumpHeld = false; jumpReleased = Enabled; }
        public void SetTrick(bool held) { if (Enabled && held && !touchTrick) trickQueued = true; touchTrick = Enabled && held; }
        public void QueueAirTrick(AirTrick trick)
        {
            if (!Enabled || !Freestyle) return;
            if (Skills && Skills.TryStartClip(trick))
            {
                queuedAirTrick = AirTrick.None;
                return;
            }
            queuedAirTrick = trick;
        }
        public AirTrick ConsumeAirTrick()
        {
            var result = queuedAirTrick;
            queuedAirTrick = AirTrick.None;
            return result;
        }
        public void Spin() { if (Enabled) spinQueued = true; }
        public bool ConsumeTrick() { bool result = trickQueued; trickQueued = false; return result; }
        public bool ConsumeSpin() { bool result = spinQueued; spinQueued = false; return result; }
        public void Clear() { queuedAirTrick = AirTrick.None; touchNose = keyboardNose = touchIndy = keyboardIndy = false; touchSteer = touchThrottle = keyboardSteer = rawKeyboardSteer = 0; touchBrake = touchJump = false; Steer = Throttle = 0; Brake = JumpHeld = false; jumpQueued = jumpReleased = false; touchTrick = keyboardTrick = trickQueued = spinQueued = false; }
        void OnDisable() { Clear(); }
    }

    // One pointer owns the left stick, leaving the other fingers free for jump and tricks.
    public sealed class PrototypeJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public PrototypeInput Input;
        public RectTransform Base;
        public RectTransform Thumb;
        int pointer = int.MinValue;
        Vector2 origin;

        public void OnPointerDown(PointerEventData e)
        {
            if (pointer != int.MinValue || !Input || !Input.Enabled || !Base || !Thumb) return;
            if (!LocalPoint(e, out origin)) return;
            pointer = e.pointerId;
            Base.anchoredPosition = origin;
            Thumb.anchoredPosition = Vector2.zero;
            Base.gameObject.SetActive(true);
            Input.SetJoystick(Vector2.zero);
        }

        public void OnDrag(PointerEventData e) { if (pointer == e.pointerId) Move(e); }
        public void OnPointerUp(PointerEventData e) { if (pointer == e.pointerId) Release(); }

        void Move(PointerEventData e)
        {
            if (!LocalPoint(e, out var local)) return;
            float radius = Mathf.Max(1, Mathf.Min(Base.rect.width, Base.rect.height) * .5f - Thumb.rect.width * .5f);
            Vector2 axis = Vector2.ClampMagnitude((local - origin) / radius, 1);
            Thumb.anchoredPosition = axis * radius;
            if (Input) Input.SetJoystick(axis);
        }

        bool LocalPoint(PointerEventData e, out Vector2 local) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out local);

        public void Release()
        {
            pointer = int.MinValue;
            if (Thumb) Thumb.anchoredPosition = Vector2.zero;
            if (Base) Base.gameObject.SetActive(false);
            if (Input) Input.SetJoystick(Vector2.zero);
        }

        void OnDisable() { Release(); }
    }

    // Each control owns its pointer: another finger cannot release or hijack it.
    public sealed class PrototypeTouchControl : MonoBehaviour, ICanvasRaycastFilter, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public PrototypeInput Input;
        public bool IsSteering;
        public bool IsThrottle;
        public bool IsJump;
        public bool IsTrick;

        public AirTrick AirAction;
        public bool RoundHit;
        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!RoundHit) return true;
            var rect = (RectTransform)transform;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint, eventCamera, out var p)
                && p.sqrMagnitude <= rect.rect.width * rect.rect.width * .25f;
        }
        int pointer = int.MinValue;
        public void OnPointerDown(PointerEventData e)
        {
            if (pointer != int.MinValue) return;
            pointer = e.pointerId;
            if (IsJump) Input.Jump();
            else if (IsTrick || AirAction == AirTrick.Grab) Input.SetTrick(true);
            else if (AirAction == AirTrick.Spin180) Input.Spin();
            else if (AirAction == AirTrick.NoseGrab) Input.SetNoseHeld(true);
            else if (AirAction == AirTrick.IndyAir) Input.SetIndyHeld(true);
            else if (AirAction != AirTrick.None) Input.QueueAirTrick(AirAction);
            else if (IsSteering || IsThrottle) SetPosition(e); else Input.SetBrake(true);
        }
        public void OnDrag(PointerEventData e) { if (pointer == e.pointerId && (IsSteering || IsThrottle)) SetPosition(e); }
        public void OnPointerUp(PointerEventData e)
        {
            if (pointer != e.pointerId) return;
            Release();
        }
        void SetPosition(PointerEventData e)
        {
            var rect = (RectTransform)transform;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, e.position, e.pressEventCamera, out var local))
            {
                if (IsSteering) Input.SetSteer(Mathf.Clamp(local.x / (rect.rect.width * .4f), -1, 1));
                if (IsThrottle) Input.SetThrottle(Mathf.Clamp01((local.y + rect.rect.height * .5f) / rect.rect.height));
            }
        }
        public void Release()
        {
            pointer = int.MinValue;
            if (!Input) return;
            if (IsJump) { Input.ReleaseJump(); return; }
            if (IsTrick || AirAction == AirTrick.Grab) { Input.SetTrick(false); return; }
            if (AirAction == AirTrick.NoseGrab) Input.SetNoseHeld(false);
            if (AirAction == AirTrick.IndyAir) Input.SetIndyHeld(false);
            if (AirAction != AirTrick.None) return;
            if (IsSteering) Input.SetSteer(0); else if (IsThrottle) Input.SetThrottle(0); else Input.SetBrake(false);
        }
        void OnDisable() { Release(); }
    }
}
