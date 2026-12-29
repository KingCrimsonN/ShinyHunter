using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The tutorial screen: title, picture, text, side arrows, and one dot per page.
/// Only shows what TutorialManager gives it. Pages turn with the arrows on
/// screen or Left/Right (A/D). The close button appears on the last page;
/// Escape closes it at any time (UIManager).
///
/// On an object that stays active, with Panel Root as a child: time is stopped
/// while it's open, so nothing here may depend on scaled time.
/// </summary>
public class TutorialPanelUI : MonoBehaviour
{
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Image pageImage;
    [SerializeField] private TMP_Text pageText;

    [Header("Pages")]
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;
    [Tooltip("Shown on the last page. Without one, Next stays on the last page and closes the tutorial.")]
    [SerializeField] private Button closeButton;
    [Tooltip("A layout group; gets one dot per page.")]
    [SerializeField] private Transform dotsParent;
    [SerializeField] private Image dotPrefab;
    [SerializeField] private Sprite dotSprite;
    [Tooltip("The current page's dot.")]
    [SerializeField] private Sprite currentDotSprite;
    [Tooltip("The current page's dot is this much bigger.")]
    [SerializeField, Min(1f)] private float currentDotScale = 1.6f;

    [SerializeField] private AudioClip pageSound;

    /// <summary>The player is done with it.</summary>
    public event Action OnCloseRequested;

    private readonly List<Image> dots = new List<Image>();
    private TutorialData tutorial;
    private int page;

    private bool IsLastPage => page >= tutorial.PageCount - 1;

    private void Awake()
    {
        if (previousButton != null) previousButton.onClick.AddListener(() => Turn(-1));
        if (nextButton != null) nextButton.onClick.AddListener(Next);
        if (closeButton != null) closeButton.onClick.AddListener(() => OnCloseRequested?.Invoke());
    }

    private void Update()
    {
        if (tutorial == null) return;
        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Turn(-1);
        else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Turn(1);
    }

    public void Show(TutorialData data)
    {
        tutorial = data;
        page = 0;
        if (titleText != null) titleText.text = data.DisplayTitle;
        CreateDots(data.PageCount);
        if (panelRoot != null) panelRoot.SetActive(true);
        ShowPage();
    }

    public void Hide()
    {
        tutorial = null;
        if (panelRoot != null) panelRoot.SetActive(false);
    }

    private void Next()
    {
        if (IsLastPage) OnCloseRequested?.Invoke(); // only reachable without a close button
        else Turn(1);
    }

    private void Turn(int direction)
    {
        int target = Mathf.Clamp(page + direction, 0, tutorial.PageCount - 1);
        if (target == page) return;
        page = target;
        if (pageSound != null && SoundFXManager.instance != null) SoundFXManager.instance.PlaySoundFX(pageSound, transform, 0.5f);
        ShowPage();
    }

    private void ShowPage()
    {
        var image = tutorial.GetImage(page);
        if (pageImage != null)
        {
            pageImage.sprite = image;
            pageImage.enabled = image != null;
        }
        if (pageText != null) pageText.text = tutorial.GetText(page);

        if (previousButton != null) previousButton.gameObject.SetActive(page > 0);
        if (nextButton != null) nextButton.gameObject.SetActive(!IsLastPage || closeButton == null);
        if (closeButton != null) closeButton.gameObject.SetActive(IsLastPage);

        for (int i = 0; i < tutorial.PageCount && i < dots.Count; i++)
        {
            bool current = i == page;
            var sprite = current && currentDotSprite != null ? currentDotSprite : dotSprite;
            if (sprite != null) dots[i].sprite = sprite;
            dots[i].transform.localScale = Vector3.one * (current ? currentDotScale : 1f);
        }
    }

    /// <summary>One dot per page (none for a single page). Spare ones from a longer tutorial are hidden.</summary>
    private void CreateDots(int count)
    {
        if (dotPrefab == null || dotsParent == null) return;
        while (dots.Count < count) dots.Add(Instantiate(dotPrefab, dotsParent));
        for (int i = 0; i < dots.Count; i++) dots[i].gameObject.SetActive(count > 1 && i < count);
    }
}
