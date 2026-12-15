using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Grows a control a little while it's focused (navigated to or pointed at, see
/// MenuNavigation) - for buttons whose colour alone doesn't show it clearly.
/// Goes on the Button itself. Uses unscaled time.
/// </summary>
public class FocusScale : MonoBehaviour, ISelectHandler, IDeselectHandler
{
    [SerializeField, Min(1f)] private float focusedScale = 1.1f;
    [SerializeField, Min(0.1f)] private float speed = 18f;

    private Vector3 baseScale;
    private float current = 1f;
    private bool focused;

    /// <summary>Adds it to a control, unless it already has one (set up by hand).</summary>
    public static void AddTo(Selectable control, float scale)
    {
        if (control != null && control.GetComponent<FocusScale>() == null)
            control.gameObject.AddComponent<FocusScale>().focusedScale = scale;
    }

    private void Awake() => baseScale = transform.localScale;

    private void OnDisable()
    {
        focused = false;
        current = 1f;
        transform.localScale = baseScale;
    }

    public void OnSelect(BaseEventData eventData) => focused = true;
    public void OnDeselect(BaseEventData eventData) => focused = false;

    private void Update()
    {
        float target = focused ? focusedScale : 1f;
        if (Mathf.Approximately(current, target)) return;
        current = Mathf.Abs(current - target) < 0.002f ? target : Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
        transform.localScale = baseScale * current;
    }
}
