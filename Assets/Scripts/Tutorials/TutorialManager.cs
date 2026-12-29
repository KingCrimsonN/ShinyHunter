using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shows a tutorial the first time the player gets to a part of the game, once
/// per save. Whatever opens that part calls TryShow(topic) right after it opened
/// (and froze the player); already seen, or no tutorial for it = nothing happens.
///
/// The tutorial sits on top of whatever is open. It stops time (the capture
/// wheel's timer, the expedition's clock) and puts back what it found when it
/// closes. Time being stopped doesn't stop input: anything reading keys or
/// clicks behind it has to check IsOpen. Escape is handled by UIManager.
///
/// Persistent, on GameManagers; its panel is on its own canvas under it, above
/// every other canvas.
/// </summary>
public class TutorialManager : MonoBehaviour, ISaveable
{
    public static TutorialManager Instance { get; private set; }

    [SerializeField] private TutorialPanelUI panel;
    [SerializeField] private List<TutorialData> tutorials = new List<TutorialData>();

    private readonly HashSet<TutorialTopic> seen = new HashSet<TutorialTopic>();
    private float timeScaleBefore = 1f;
    private bool frozeThePlayer;
    private bool open;

    /// <summary>A tutorial is on screen.</summary>
    public static bool IsOpen => Instance != null && Instance.open;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SaveManager.Register(this);

        if (panel != null) panel.Hide();
    }

    private void OnEnable()
    {
        if (panel != null) panel.OnCloseRequested += Close;
    }

    private void OnDisable()
    {
        if (panel != null) panel.OnCloseRequested -= Close;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        if (open) Time.timeScale = timeScaleBefore; // the session ended with one open
        SaveManager.Unregister(this);
        Instance = null;
    }

    /// <summary>Shows this part's tutorial if the player hasn't seen it yet. Safe to call every time it opens.</summary>
    public static void TryShow(TutorialTopic topic)
    {
        if (Instance != null && !Instance.open && !Instance.seen.Contains(topic)) Instance.Show(topic);
    }

    private void Show(TutorialTopic topic)
    {
        var tutorial = tutorials.Find(t => t != null && t.topic == topic);
        if (tutorial == null || tutorial.PageCount == 0 || panel == null) return;

        seen.Add(topic);
        open = true;
        timeScaleBefore = Time.timeScale;
        Time.timeScale = 0f;

        // Usually a popup underneath already holds the player - then it also releases them.
        var player = PlayerStateManager.Instance;
        frozeThePlayer = player != null && !player.IsFrozen;
        if (frozeThePlayer) player.Freeze();

        panel.Show(tutorial);
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        panel.Hide();
        Time.timeScale = timeScaleBefore;
        if (frozeThePlayer && PlayerStateManager.Instance != null) PlayerStateManager.Instance.Unfreeze();
    }

    // ---------------- Save ----------------

    public string SaveKey => "Tutorials";

    public void Save(SaveSection section)
    {
        var names = new List<string>();
        foreach (var topic in seen) names.Add(topic.ToString());
        section.Write("seen", names);
    }

    public void Load(SaveSection section)
    {
        seen.Clear();
        foreach (var name in section.Read("seen", new List<string>()))
            if (Enum.TryParse(name, out TutorialTopic topic)) seen.Add(topic);
    }

    [ContextMenu("Forget Seen Tutorials (testing, in Play mode)")]
    private void ForgetSeen() => seen.Clear();
}
