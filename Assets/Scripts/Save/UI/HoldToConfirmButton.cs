using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A button that only fires after being HELD for Hold Duration (the slot menu's
/// delete) - a plain click can't destroy a save by accident. Fill (optional,
/// an Image set to Filled) shows the progress; letting go early resets it.
/// Works with the mouse/touch and with Submit (Enter / gamepad A) when selected.
/// Uses unscaled time.
/// </summary>
public class HoldToConfirmButton : Selectable, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ISubmitHandler
{
    [SerializeField, Min(0.1f)] private float holdDuration = 1.2f;
    [Tooltip("Optional: an Image (Type = Filled) whose fill shows how long it's been held.")]
    [SerializeField] private Image fill;
    public UnityEvent onConfirmed = new UnityEvent();

    private bool pointerHolding;
    private bool submitHolding;
    private float held;

    protected override void OnDisable()
    {
        base.OnDisable();
        ResetHold();
    }

    public override void OnPointerDown(PointerEventData eventData)
    {
        base.OnPointerDown(eventData);
        if (eventData.button == PointerEventData.InputButton.Left && IsInteractable()) pointerHolding = true;
    }

    public override void OnPointerUp(PointerEventData eventData)
    {
        base.OnPointerUp(eventData);
        pointerHolding = false;
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        pointerHolding = false;
    }

    /// <summary>Submit (Enter / gamepad A) starts a hold that lasts while the Submit control stays down.</summary>
    public void OnSubmit(BaseEventData eventData)
    {
        if (IsInteractable()) submitHolding = true;
    }

    private void Update()
    {
        if (submitHolding && !SubmitStillHeld()) submitHolding = false;

        if (!(pointerHolding || submitHolding) || !IsInteractable())
        {
            if (held > 0f) ResetHold();
            return;
        }

        held += Time.unscaledDeltaTime;
        SetFill(held / holdDuration);

        if (held >= holdDuration)
        {
            ResetHold();
            pointerHolding = submitHolding = false;
            onConfirmed.Invoke();
        }
    }

    private static bool SubmitStillHeld()
    {
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        var gamepad = UnityEngine.InputSystem.Gamepad.current;
        return (keyboard != null && (keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed || keyboard.spaceKey.isPressed))
               || (gamepad != null && gamepad.buttonSouth.isPressed);
    }

    private void ResetHold()
    {
        held = 0f;
        SetFill(0f);
    }

    private void SetFill(float amount)
    {
        if (fill != null) fill.fillAmount = Mathf.Clamp01(amount);
    }
}
