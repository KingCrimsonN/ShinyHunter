using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Makes a menu canvas work the same with mouse, keyboard and controller: there
/// is always exactly ONE focused control, and whatever was used last moves it.
///   - Arrows/WASD/stick/d-pad move the focus, Submit (Enter / gamepad A) presses
///     it - that part is Unity's own UI navigation.
///   - Pointing at a control with the mouse focuses it too (Select On Hover), so
///     there's never one button hovered and another one selected.
///   - The focus is never lost (clicking the background, a panel closing...).
///   - Focusing something off-screen in a ScrollRect scrolls to it.
///   - Focused controls use their hover look; buttons without one get Focus Tint.
///
/// One per menu canvas. MainMenuController adds it by itself; add it by hand only
/// to change its values. Panels use the static helpers: Focus when they open,
/// LinkVertical/LinkPair for their order, CreateBackAction for Escape / gamepad B.
/// </summary>
public class MenuNavigation : MonoBehaviour
{
    [Tooltip("Pointing at a control with the mouse focuses it, as if it was navigated to.")]
    [SerializeField] private bool selectOnHover = true;
    [Tooltip("Colour of a focused button (Color Tint transition) whose own selected and highlighted colours can't be told from its normal one.")]
    [SerializeField] private Color focusTint = new Color(0.7f, 0.7f, 0.7f, 1f);

    private const float VisibleColorDifference = 0.1f;
    private const float ScrollMarginRows = 1.5f; // also shows the neighbouring row, or most section titles above

    /// <summary>While this is set and visible (a prompt on top of a panel), the focus can't leave it.</summary>
    public static GameObject Modal { get; set; }

    private static bool scrollToFocus; // set by Focus(): the next focus change scrolls even without navigation input

    private readonly List<RaycastResult> hits = new List<RaycastResult>();
    private InputSystemUIInputModule inputModule;
    private GameObject lastFocused;

    private void Awake()
    {
        foreach (var control in GetComponentsInChildren<Selectable>(true)) Prepare(control);
    }

    private void Start()
    {
        if (EventSystem.current == null) return;
        inputModule = EventSystem.current.GetComponent<InputSystemUIInputModule>();
        if (inputModule != null) inputModule.deselectOnBackgroundClick = false;
    }

    /// <summary>After the EventSystem handled this frame's input.</summary>
    private void LateUpdate()
    {
        var events = EventSystem.current;
        if (events == null) return;

        if (selectOnHover) FocusHovered(events);

        if (!CanHaveFocus(events.currentSelectedGameObject))
            events.SetSelectedGameObject(CanHaveFocus(lastFocused) ? lastFocused : TopmostControl());

        var focused = events.currentSelectedGameObject;
        if (focused != lastFocused && focused != null && (scrollToFocus || IsNavigating())) ScrollTo(focused);
        lastFocused = focused;
        scrollToFocus = false;
    }

    // ---------------- For the panels ----------------

    /// <summary>Focuses a control (a panel opened, a prompt closed...). False if it can't be focused.</summary>
    public static bool Focus(GameObject control)
    {
        if (EventSystem.current == null || !IsFocusable(control)) return false;
        EventSystem.current.SetSelectedGameObject(control);
        scrollToFocus = true;
        return true;
    }

    public static bool Focus(Selectable control) => control != null && Focus(control.gameObject);

    public static GameObject Focused => EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

    /// <summary>Up/down goes through these in order, and nowhere else. Left/right is cleared (sliders then use it for their value).</summary>
    public static void LinkVertical(IList<Selectable> controls)
    {
        for (int i = 0; i < controls.Count; i++)
        {
            controls[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = i > 0 ? controls[i - 1] : null,
                selectOnDown = i < controls.Count - 1 ? controls[i + 1] : null
            };
        }
    }

    /// <summary>Two side-by-side buttons (Yes/No): left/right switches, and the focus can't leave them.</summary>
    public static void LinkPair(Selectable a, Selectable b)
    {
        if (a == null || b == null) return;
        a.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = b, selectOnRight = b };
        b.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = a, selectOnRight = a };
    }

    /// <summary>Escape / gamepad B. The caller enables, disables and disposes it.</summary>
    public static InputAction CreateBackAction(Action onBack)
    {
        var action = new InputAction("MenuBack", InputActionType.Button);
        action.AddBinding("<Keyboard>/escape");
        action.AddBinding("<Gamepad>/buttonEast");
        action.performed += _ => onBack();
        return action;
    }

    // ---------------- Focus ----------------

    private static bool IsFocusable(GameObject go)
    {
        return go != null && go.activeInHierarchy && go.TryGetComponent(out Selectable control) && IsFocusable(control);
    }

    private static bool IsFocusable(Selectable control) =>
        control.IsActive() && control.IsInteractable() && control.navigation.mode != Navigation.Mode.None;

    private static bool CanHaveFocus(GameObject go) => IsFocusable(go) && IsInsideModal(go.transform);

    private static bool IsInsideModal(Transform t) => Modal == null || !Modal.activeInHierarchy || t.IsChildOf(Modal.transform);

    /// <summary>Only when the mouse actually moves - one lying still must not fight the keyboard/controller.</summary>
    private void FocusHovered(EventSystem events)
    {
        var mouse = Mouse.current;
        if (mouse == null || !Cursor.visible || mouse.leftButton.isPressed || mouse.delta.ReadValue() == Vector2.zero) return;

        hits.Clear();
        events.RaycastAll(new PointerEventData(events) { position = mouse.position.ReadValue() }, hits);
        if (hits.Count == 0) return;

        var control = hits[0].gameObject.GetComponentInParent<Selectable>();
        if (control == null || !IsFocusable(control) || !control.transform.IsChildOf(transform) || !IsInsideModal(control.transform)) return;

        // An open dropdown list keeps the focus (its full-screen click blocker is a Button too).
        var focused = events.currentSelectedGameObject;
        var dropdown = focused != null ? focused.GetComponentInParent<TMP_Dropdown>() : null;
        if (dropdown != null && dropdown.IsExpanded && !control.transform.IsChildOf(dropdown.transform)) return;

        events.SetSelectedGameObject(control.gameObject);
    }

    private GameObject TopmostControl()
    {
        Canvas.ForceUpdateCanvases(); // on the first frame the layout groups haven't placed anything yet
        Selectable best = null;
        foreach (var control in GetComponentsInChildren<Selectable>())
            if (CanHaveFocus(control.gameObject) && (best == null || control.transform.position.y > best.transform.position.y + 0.01f))
                best = control;
        return best != null ? best.gameObject : null;
    }

    private bool IsNavigating()
    {
        if (inputModule == null) return false;
        var move = inputModule.move != null ? inputModule.move.action : null;
        var submit = inputModule.submit != null ? inputModule.submit.action : null;
        return (move != null && move.ReadValue<Vector2>() != Vector2.zero) || (submit != null && submit.IsPressed());
    }

    // ---------------- Scrolling ----------------

    private static void ScrollTo(GameObject focused)
    {
        var scroll = focused.GetComponentInParent<ScrollRect>();
        if (scroll == null || !scroll.vertical || scroll.content == null || !focused.transform.IsChildOf(scroll.content)) return;

        // The whole row, not just the control in it.
        Transform row = focused.transform;
        while (row.parent != scroll.content && row != scroll.content) row = row.parent;
        if (!(row is RectTransform rowRect) || row == scroll.content) return;

        Canvas.ForceUpdateCanvases(); // the panel may have opened this very frame
        var view = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
        float hidden = scroll.content.rect.height - view.rect.height;
        if (hidden <= 0f) return;

        // First/last control: all the way, so titles above it (or notes below it) show too.
        bool first = !HasControl(scroll.content, 0, row.GetSiblingIndex());
        bool last = !HasControl(scroll.content, row.GetSiblingIndex() + 1, scroll.content.childCount);
        if (first || last)
        {
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = first ? 1f : 0f;
            return;
        }

        var corners = new Vector3[4];
        rowRect.GetWorldCorners(corners);
        float bottom = view.InverseTransformPoint(corners[0]).y;
        float top = view.InverseTransformPoint(corners[1]).y;
        float margin = Mathf.Clamp((view.rect.height - (top - bottom)) / 2f, 0f, (top - bottom) * ScrollMarginRows);

        float move = 0f; // how far the content has to go up
        if (top + margin > view.rect.yMax) move = view.rect.yMax - (top + margin);
        else if (bottom - margin < view.rect.yMin) move = view.rect.yMin - (bottom - margin);
        if (Mathf.Approximately(move, 0f)) return;

        scroll.StopMovement();
        scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition - move / hidden);
    }

    private static bool HasControl(Transform content, int from, int to)
    {
        for (int i = from; i < to; i++)
            if (content.GetChild(i).gameObject.activeSelf && content.GetChild(i).GetComponentInChildren<Selectable>() != null) return true;
        return false;
    }

    // ---------------- Look ----------------

    /// <summary>Scrollbars can't be focused (the rows scroll by themselves); everything else shows its focus.</summary>
    private void Prepare(Selectable control)
    {
        if (control is Scrollbar)
        {
            control.navigation = new Navigation { mode = Navigation.Mode.None };
            return;
        }

        var colors = control.colors;
        if (!LooksDifferent(colors.selectedColor, colors.normalColor))
        {
            if (LooksDifferent(colors.highlightedColor, colors.normalColor)) colors.selectedColor = colors.highlightedColor;
            else if (control is Button || control is HoldToConfirmButton) colors.selectedColor = focusTint;
            // Sliders, toggles and dropdowns: their panel highlights the whole row (SettingsMenuUI).
        }

        var sprites = control.spriteState;
        if (sprites.selectedSprite == null) sprites.selectedSprite = sprites.highlightedSprite;

        if (selectOnHover)
        {
            // Hovering focuses, so a separate hover look would only show under a mouse that's lying still
            // while the keyboard/controller has moved on - a second, wrong highlight.
            colors.highlightedColor = colors.normalColor;
            sprites.highlightedSprite = null;
        }

        control.colors = colors;
        control.spriteState = sprites;
    }

    private static bool LooksDifferent(Color a, Color b) =>
        Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b), Mathf.Abs(a.a - b.a)) > VisibleColorDifference;
}
