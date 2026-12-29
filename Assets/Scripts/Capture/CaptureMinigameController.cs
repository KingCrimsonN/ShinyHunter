using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using DG.Tweening;
using UnityEngine.Pool;

/// <summary>
/// Drives the capture minigame: spins a needle around a wheel with randomly
/// placed hit arcs ("barriers"). Player gets a number of attempts and a time
/// limit to hit as many as possible; final capture chance = points/barriers
/// (a barrier is worth 1 point, a sparkly one ToolData.sparklyBarrierPoints),
/// plus Capture Power's meal bonus and the tool's own family bonus, if
/// either applies - see RollResult.
///
/// Before play starts, a head-start may run (HeadStartRoutine): first Capture
/// Power breaks barriers, then a family doll used on its family activates and
/// turns barriers sparkly.
///
/// Every run is configured from three independent sources (see BeginCapture
/// and decision log):
///   - The EQUIPPED TOOL (ToolData): time limit, attempt count, barrier
///     orbit-speed multiplier, extra-ingredient chance, family capture bonus,
///     and its quirk (DollQuirk, run by DollQuirkRunner).
///   - The CREATURE'S RARITY (CaptureMinigameConfig): barrier count/width,
///     and how fast barriers orbit the wheel.
///   - The ACTIVE MEAL (ExpeditionMealManager): Capture Power's time bonus
///     and hit-power bonus (the latter applied by PlayerCapture, not here),
///     both family-scoped like every other modifier - and its smell, which
///     speeds the barriers up or slows them down (favorite / hated scent).
///
/// Freezes player movement/capture input for the duration (camera stays
/// static - see class docs on the project's rendering approach for why this
/// is a plain Screen Space Overlay Canvas rather than anything world-space).
///
/// Scene-scoped (holds direct references to player components), so unlike
/// InventoryManager/ToolInventoryManager this is NOT DontDestroyOnLoad.
/// </summary>
public class CaptureMinigameController : MonoBehaviour
{
    public static CaptureMinigameController Instance { get; private set; }

    [Header("Player refs")]
    [Tooltip("Gets a short extra cooldown when the wheel closes, so the closing click doesn't also use the tool. (Freezing the player is PlayerStateManager's job.)")]
    [SerializeField] private ToolEquipController toolEquip;

    [Header("Balance Config")]
    [Tooltip("Rarity-driven barrier count/size/movement and creature health. See CaptureMinigameConfig - CreatureAI reads health values through this controller (GetMaxHealthForRarity / GetFailedCaptureHealthRestoreFraction).")]
    [SerializeField] private CaptureMinigameConfig config;

    [Header("UI - Attempts")]
    [SerializeField] private GameObject attemptPrefab;
    [SerializeField] private GameObject attemptsParent;

    [Header("UI - Popup")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private Image centerIcon;
    [Tooltip("Shown if no tool is currently equipped.")]
    [SerializeField] private Sprite defaultCenterIcon;
    [SerializeField] private Slider timerSlider;
    [Tooltip("On low settings, stop drawing the 3D world while the wheel is open (WorldRenderPause): it is most of a frame's cost, and the panel covers it almost entirely (the faint world behind it turns black). Applies when the quality level - Project Settings > Quality, picked in the Settings menu - is at or below this index: 0 = the lowest ('Mobile'). -1 = never.")]
    [SerializeField, Min(-1)] private int hideWorldUpToQualityLevel = -1;

    [Header("UI - Wheel")]
    [Tooltip("The needle's pivot (it spins), positioned at the wheel's center.")]
    [SerializeField] private RectTransform needleTransform;
    [Tooltip("The needle image under it, which stabs toward the doll on each attempt (a tween - see Needle Stab).")]
    [SerializeField] private RectTransform needleBody;
    [Tooltip("Legacy: the old stab Animator. If set, it is switched off and its object used as Needle Body. Remove the Animator component from the needle and clear this.")]
    [SerializeField] private Animator needleAnimator;
    [Tooltip("Parent for spawned hit-area arcs, positioned at the wheel's center (pivot 0.5, 0.5).")]
    [SerializeField] private RectTransform hitAreaParent;
    [SerializeField] private CaptureHitAreaUI hitAreaPrefab;

    [Header("Needle Marks")]
    [SerializeField] private GameObject needleHitMark;
    [Tooltip("Distance from the wheel's center to place needle marks - should roughly match the doll sprite's edge radius, in this canvas's local UI units (pixels under the Canvas). Tune this by eye once the doll art is in.")]
    [SerializeField] private float needleMarkRadius = 100f;
    [Tooltip("If true, a mark is left for every attempt (hit or miss). If false, only successful hits leave one.")]
    [SerializeField] private bool markOnMissToo = true;

    [Header("Needle Stab")]
    [Tooltip("How far the needle body moves (down its own length, toward the doll) at the deepest point of a stab.")]
    [SerializeField] private float stabDistance = 226.55f;
    [Tooltip("Seconds to reach the deepest point.")]
    [SerializeField, Min(0f)] private float stabInDuration = 0.035f;
    [Tooltip("Seconds to come back.")]
    [SerializeField, Min(0f)] private float stabOutDuration = 0.09f;

    [Header("Needle held by the doll (the Plant doll's quirk)")]
    [Tooltip("Optional: shown while the needle is held, e.g. an image of vines. Put it under the Needle (so it turns with it), inactive.")]
    [SerializeField] private GameObject needleGrabEffect;
    [Tooltip("How far the needle shakes when it is caught (degrees).")]
    [SerializeField, Min(0f)] private float needleGrabShake = 6f;

    [Header("Default Settings (fallbacks - see Balance Config / ToolData for the real per-run values)")]
    [Tooltip("Fallback barrier count/attempt count, used only if config or the equipped tool is unassigned.")]
    [SerializeField] private int defaultHitAreaCount = 3;
    [Tooltip("Fallback barrier width, used only if config is unassigned.")]
    [SerializeField] private float defaultHitAreaWidthDegrees = 30f;
    [Tooltip("Base degrees per second the NEEDLE spins. The equipped tool scales it (ToolData.needleSpeedMultiplier); the creature's rarity does not.")]
    [SerializeField] private float defaultNeedleSpeed = 180f;
    [Tooltip("Fallback time limit, used only if the equipped tool is unassigned.")]
    [SerializeField] private float defaultTimeLimit = 5f;
    [Tooltip("Minimum angular gap enforced between adjacent arcs, on top of their width, so they never touch or overlap.")]
    [SerializeField] private float minGapBetweenAreasDegrees = 10f;
    [SerializeField] private KeyCode hitKey = KeyCode.Mouse0;

    [Header("Head-start (Capture Power, then the doll activation)")]
    [Tooltip("Seconds the wheel sits still after opening before the head-start does anything (Capture Power breaks its first barrier, or the doll activates) - so you see it happen. The needle, timer and input wait for the head-start to finish.")]
    [SerializeField, Min(0f)] private float autoBreakDelay = 0.6f;
    [Tooltip("Seconds between barriers when it breaks more than one, and after the last before play starts.")]
    [SerializeField, Min(0f)] private float autoBreakInterval = 0.4f;
    [Tooltip("Optional full-screen vignette (e.g. an Image with a dark-edged sprite, Raycast Target OFF) faded in for the head-start only. Leave it inactive or at alpha 0 in the editor - it is reset either way.")]
    [SerializeField] private Graphic breakVignette;
    [Tooltip("Vignette opacity while the head-start plays.")]
    [SerializeField, Range(0f, 1f)] private float vignetteAlpha = 1f;
    [Tooltip("Seconds to fade the vignette in/out.")]
    [SerializeField, Min(0f)] private float vignetteFade = 0.2f;
    [Tooltip("Seconds the nails (attempt icons) take to pop in once the head-start is over.")]
    [SerializeField, Min(0f)] private float nailsAppearDuration = 0.2f;
    [SerializeField] private float defaultCooldown = 0.3f;

    [Header("Doll activation (a family doll used on its family)")]
    [Tooltip("Played on the doll when it activates, unless the doll's ToolData has its own Activation Particles. Recoloured to the doll's Activation Color.")]
    [SerializeField] private GameObject defaultActivationParticles;
    [Tooltip("The doll grows to this scale and settles back.")]
    [SerializeField, Min(0f)] private float dollActivationScale = 1.25f;
    [Tooltip("Seconds for the whole grow-and-settle. The barriers turn sparkly at its peak.")]
    [SerializeField, Min(0f)] private float dollActivationDuration = 0.5f;
    [Tooltip("Seconds between sparkly barriers when there is more than one, and after the last before play starts.")]
    [SerializeField, Min(0f)] private float sparkleInterval = 0.4f;
    [SerializeField] private AudioClip activationSound;
    [Tooltip("Optional: spawned (like the break particles) when a SPARKLY barrier breaks - on top of the normal break particles. Recoloured to the doll's Activation Color.")]
    [SerializeField] private GameObject sparklyBreakParticlesPrefab;

    [Header("Break particles")]
    [Tooltip("Spawned at a barrier's middle each time one breaks (player hit or Capture Power), under Hit Area Parent. Every ParticleSystem in it is played; the instance is removed after FX Lifetime or when the wheel closes.")]
    [SerializeField] private GameObject breakParticlesPrefab;
    [Tooltip("Distance from the wheel centre to spawn it - match the barrier ring's radius (canvas units, like Needle Mark Radius).")]
    [SerializeField] private float breakParticlesRadius = 100f;
    [Tooltip("Rotate it so its local up points outward from the wheel at the barrier (for directional bursts). Off = prefab's own rotation.")]
    [SerializeField] private bool alignBreakParticles = true;
    [Tooltip("Seconds before a spawned particle instance (break or success) is destroyed.")]
    [SerializeField, Min(0.1f)] private float fxLifetime = 3f;

    [Header("Result reveal (after the last attempt)")]
    [Tooltip("What shrinks away with the nails at the end - defaults to the Timer Slider's object.")]
    [SerializeField] private Transform timerRoot;
    [Tooltip("Seconds the nails and timer take to shrink away.")]
    [SerializeField, Min(0f)] private float resultHideDuration = 0.2f;
    [Tooltip("The doll (Center Icon) first shrinks to this scale...")]
    [SerializeField, Min(0f)] private float dollShrinkScale = 0.75f;
    [SerializeField, Min(0f)] private float dollShrinkDuration = 0.35f;
    [Tooltip("...then bounces up to this scale before the result.")]
    [SerializeField, Min(0f)] private float dollBounceScale = 1.2f;
    [SerializeField, Min(0f)] private float dollBounceDuration = 0.3f;
    [Tooltip("Played at the doll when the capture succeeds (same handling as the break particles).")]
    [SerializeField] private GameObject successParticlesPrefab;
    [Tooltip("Seconds the success stays on screen before the wheel closes.")]
    [SerializeField, Min(0f)] private float successHold = 0.9f;
    [Tooltip("Seconds the doll takes to vanish on a failed capture.")]
    [SerializeField, Min(0f)] private float failVanishDuration = 0.25f;
    [Tooltip("Seconds after vanishing before the wheel closes.")]
    [SerializeField, Min(0f)] private float failHold = 0.35f;

    [Header("Audio")]
    [SerializeField] private AudioClip hitSound;
    [SerializeField] private AudioClip missSound;
    [SerializeField] private AudioClip successSound;
    [SerializeField] private AudioClip failSound;

    /// <summary>Fires each time the player scores a hit on an arc.</summary>
    public event Action OnHitScored;
    /// <summary>Fires each time the player's press misses every arc.</summary>
    public event Action OnMiss;
    /// <summary>Fires when the minigame ends, with whether the capture succeeded.</summary>
    public event Action<bool> OnMinigameEnded;

    public bool IsRunning { get; private set; }

    private ICapturable targetCreature;
    private CreatureData creatureData;
    private readonly List<CaptureHitAreaUI> activeHitAreas = new List<CaptureHitAreaUI>();
    private readonly List<GameObject> activeNeedleMarks = new List<GameObject>();
    /// <summary>This run's nails, in order: the one at index attemptsRemaining hides when an attempt is spent.</summary>
    private readonly List<GameObject> attemptIcons = new List<GameObject>();

    private int hitAreaCount;
    private float hitAreaWidthDegrees;
    private float needleSpeed;
    private float timeRemaining;
    private int attemptsRemaining;
    /// <summary>Barriers broken - the wheel ends when every one is.</summary>
    private int hitsScored;
    /// <summary>What the capture chance is worked out from: 1 per barrier broken, more for a sparkly one.</summary>
    private int pointsScored;
    private float needleAngle;
    /// <summary>Degrees the needle moved this frame, and the barriers (orbit) - a press is judged over the whole step (see HandleHitAttempt).</summary>
    private float needleStep;
    private float orbitStep;

    private bool ending;
    /// <summary>No new attempt before this time (Default Cooldown after each one).</summary>
    private float cooldownUntil;
    /// <summary>The head-start (Capture Power breaking barriers, the doll activating) is playing - the wheel is on hold.</summary>
    private bool autoBreaking;
    /// <summary>The result reveal is playing (ResultRoutine) - no input, the wheel is frozen.</summary>
    private bool revealing;

    // Result is rolled ONCE when the wheel ends (RollResult) and applied to the creature when it closes (CloseMinigame).
    private bool resultRolled;
    private bool rolledSuccess;
    private bool resultSoundPlayed;

    private Vector3 dollBaseScale = Vector3.one;
    private Color dollBaseColor = Color.white;
    private Vector3 needleBaseScale = Vector3.one;
    private Vector2 needleRestPosition;
    private Quaternion needleRestRotation = Quaternion.identity;
    private Graphic needleGraphic;
    private Color needleBaseColor = Color.white;
    private bool worldHidden;

    // ---------------- Pools: everything the wheel spawns is reused across presses and runs, never destroyed mid-wheel ----------------

    private ObjectPool<CaptureHitAreaUI> hitAreaPool;
    private ObjectPool<GameObject> nailPool;
    private ObjectPool<GameObject> markPool;
    /// <summary>One pool per effect prefab, and apart for recoloured copies (EffectRecolor greys their colour-over-lifetime for good).</summary>
    private readonly Dictionary<(GameObject prefab, bool recolored), ObjectPool<GameObject>> fxPools = new Dictionary<(GameObject, bool), ObjectPool<GameObject>>();
    private struct LiveFx { public GameObject instance; public ObjectPool<GameObject> pool; public float until; }
    private readonly List<LiveFx> activeFx = new List<LiveFx>();
    private static readonly List<ParticleSystem> particleBuffer = new List<ParticleSystem>();

    // ---------------- Per-run config, resolved once in BeginCapture from the equipped tool + creature rarity + active meal ----------------

    /// <summary>Whichever tool triggered this attempt (e.g. the doll) - cached once at the start, since the player can't switch tools while frozen mid-minigame anyway. Null-safe everywhere it's read.</summary>
    private ToolData equippedToolForThisRun;
    private float timeLimitForThisRun;
    private int attemptsAtStart;

    /// <summary>What this run's doll does to the wheel now and then (ToolData.quirk).</summary>
    private DollQuirkRunner quirk;

    // ---------------- Moving barriers ----------------

    /// <summary>Degrees/second: rarity x tool x scent.</summary>
    private float barrierOrbitSpeed;
    private float barrierOrbitDirection;
    private float barrierOrbitOffset;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (popupRoot != null) popupRoot.SetActive(false);
        HideVignetteNow();
        if (timerRoot == null && timerSlider != null) timerRoot = timerSlider.transform;
        if (centerIcon != null)
        {
            dollBaseScale = centerIcon.rectTransform.localScale;
            dollBaseColor = centerIcon.color;
        }
        if (needleTransform != null) needleBaseScale = needleTransform.localScale;

        // The stab used to be an Animator, which wrote the needle's position every frame even at rest (and could
        // get stuck half-way - see decision log). It is a tween now; an Animator still assigned is switched off.
        if (needleAnimator != null)
        {
            if (needleBody == null) needleBody = needleAnimator.transform as RectTransform;
            needleAnimator.enabled = false;
        }
        if (needleBody != null)
        {
            needleRestPosition = needleBody.anchoredPosition;
            needleRestRotation = needleBody.localRotation;
            needleGraphic = needleBody.GetComponent<Graphic>();
            if (needleGraphic != null) needleBaseColor = needleGraphic.color;
        }
        if (needleGrabEffect != null) needleGrabEffect.SetActive(false);
        quirk = new DollQuirkRunner(activeHitAreas, TeleportBarriers, SetNeedleGrabbed);

        CreatePools();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ShowWorld(); // a scene unloading with the wheel open
    }

    private void Update()
    {
        ReleaseExpiredFx();
        if (!IsRunning || autoBreaking || revealing) return;
        if (TutorialManager.IsOpen) return; // time is stopped, but its clicks must not use up nails

        if (!ending) quirk.Tick(Time.deltaTime);
        TickNeedle();
        TickBarrierOrbit();
        TickTimer();

        // Not once the wheel is ending: the needle keeps spinning through EndSequence's short delay, and a press
        // there used to score with a nail that was already spent.
        if (!ending && Input.GetKeyDown(hitKey))
            HandleHitAttempt();

        if (timeRemaining <= 0f || attemptsRemaining <= 0 || hitsScored >= hitAreaCount)
            if (!ending)
            {
                ending = true;
                quirk.Stop();
                StartCoroutine(EndSequence(0.5f)); // short delay so player sees the last hit/miss feedback, then the result reveal
            }

    }

    /// <summary>Max health for a creature of the given rarity - see CaptureMinigameConfig.healthPerRarity. Falls back to 10 if no config is assigned.</summary>
    public float GetMaxHealthForRarity(CreatureData.Rarity rarity)
    {
        return config != null ? config.GetMaxHealth(rarity) : 10f;
    }

    /// <summary>Fraction of base health restored when a stun ends without a capture - see CaptureMinigameConfig.failedCaptureHealthRestoreFraction. Falls back to 0.5 if no config is assigned.</summary>
    public float GetFailedCaptureHealthRestoreFraction()
    {
        return config != null ? config.failedCaptureHealthRestoreFraction : 0.5f;
    }

    /// <summary>Instant "blink" distance for a post-hit dash, for a creature of the given rarity - see CaptureMinigameConfig.dashBlinkDistancePerRarity. Falls back to 0 (no blink) if no config is assigned.</summary>
    public float GetDashBlinkDistance(CreatureData.Rarity rarity)
    {
        return config != null ? config.GetDashBlinkDistance(rarity) : 0f;
    }

    /// <summary>Flee-speed multiplier for a post-hit "dash", for a creature of the given rarity - see CaptureMinigameConfig.dashSpeedMultiplierPerRarity. Falls back to 1 (no dash) if no config is assigned.</summary>
    public float GetDashSpeedMultiplier(CreatureData.Rarity rarity)
    {
        return config != null ? config.GetDashSpeedMultiplier(rarity) : 1f;
    }

    /// <summary>How long a post-hit dash lasts, for a creature of the given rarity - see CaptureMinigameConfig.dashDurationPerRarity. Falls back to 0 (no dash) if no config is assigned.</summary>
    public float GetDashDuration(CreatureData.Rarity rarity)
    {
        return config != null ? config.GetDashDuration(rarity) : 0f;
    }

    /// <summary>
    /// Entry point - call this instead of ICapturable.TryCapture directly.
    /// Configures the whole run from three sources (see class docs and
    /// decision log): the equipped tool (time limit, attempt count, barrier
    /// speed multiplier, family capture bonus), the creature's rarity
    /// (barrier count/size, how fast they move - CaptureMinigameConfig),
    /// and the active meal (Capture Power's time bonus, family-scoped, and its smell).
    /// </summary>
    /// <returns>True if the minigame started. False if it didn't (already running, or the creature is gone / no longer stunned) - callers must not consume anything for a capture that never began.</returns>
    public bool BeginCapture(ICapturable creature)
    {
        if (IsRunning || creature == null || !creature.IsStunned) return false;
        // The run is over (time ran out while the doll was in the air, etc.) - no wheel over the summary.
        if (PlayerHealth.Instance != null && !PlayerHealth.Instance.IsRunning) return false;
        if (popupRoot != null) popupRoot.SetActive(true);


        targetCreature = creature;
        creatureData = creature.Data;
        // Keeps the creature stunned until EndMinigame resolves the attempt -
        // the wheel's own timer plus the end-of-minigame delay can outlast the
        // creature's normal stun, which used to discard the result.
        targetCreature.StartCapture();

        ending = false;
        cooldownUntil = 0f;
        revealing = false;
        resultRolled = false;
        rolledSuccess = false;
        resultSoundPlayed = false;
        ResetRevealVisuals(); // defensive - the previous close already did this

        // Cached once - the player can't swap tools while frozen mid-minigame
        // (ToolEquipController is disabled by PlayerStateManager.Freeze below),
        // so re-fetching later would only risk reading something stale anyway.
        equippedToolForThisRun = ToolInventoryManager.Instance != null ? ToolInventoryManager.Instance.EquippedSlot?.data : null;

        CreatureData.Rarity rarity = creature.Rarity;
        hitAreaCount = config != null ? config.GetBarrierCount(rarity) : defaultHitAreaCount;
        hitAreaWidthDegrees = config != null ? config.GetBarrierWidthDegrees(rarity) : defaultHitAreaWidthDegrees;

        float toolSpeedMultiplier = equippedToolForThisRun != null ? equippedToolForThisRun.barrierSpeedMultiplier : 1f;
        barrierOrbitSpeed = (config != null ? config.GetBarrierOrbitSpeed(rarity) : 0f) * toolSpeedMultiplier * ScentSpeedMultiplier();
        barrierOrbitDirection = UnityEngine.Random.value < 0.5f ? 1f : -1f; // not always clockwise
        barrierOrbitOffset = 0f;

        needleSpeed = defaultNeedleSpeed * (equippedToolForThisRun != null ? equippedToolForThisRun.needleSpeedMultiplier : 1f);

        float toolTimeLimit = equippedToolForThisRun != null ? equippedToolForThisRun.minigameTimeLimit : defaultTimeLimit;
        float captureTimeBonus = ExpeditionMealManager.Instance != null && creatureData != null
            ? ExpeditionMealManager.Instance.GetCaptureTimeBonus(creatureData.family)
            : 0f;
        timeLimitForThisRun = toolTimeLimit + captureTimeBonus;
        timeRemaining = timeLimitForThisRun;

        attemptsAtStart = equippedToolForThisRun != null ? equippedToolForThisRun.minigameAttemptCount : hitAreaCount;
        attemptsRemaining = attemptsAtStart;
        hitsScored = 0;
        pointsScored = 0;
        needleAngle = 0f;
        needleStep = 0f;
        orbitStep = 0f;
        IsRunning = true;

        PlayerStateManager.Instance.Freeze();
        // if (QualitySettings.GetQualityLevel() <= hideWorldUpToQualityLevel) HideWorld();

        SetupAttemptsUI();
        SetupCenterIcon();
        SpawnHitAreas();
        StartHeadStart();
        ClearNeedleMarks(); // defensive - a previous session should have already cleared these in EndMinigame
        UpdateTimerUI();
        UpdateAttemptsUI();
        quirk.Start(equippedToolForThisRun != null ? equippedToolForThisRun.quirk : null);
        TutorialManager.TryShow(TutorialTopic.Capturing);
        return true;
    }

    /// <summary>The meal's smell on the barriers' speed: faster for the critter's favorite scent, slower for its hated one.</summary>
    private float ScentSpeedMultiplier()
    {
        var meals = ExpeditionMealManager.Instance;
        if (config == null || meals == null || creatureData == null) return 1f;
        creatureData.GetScentAffinity(meals.GetScents(), meals.ScentMax, out float loved, out float hated);
        return config.GetScentSpeedMultiplier(loved, hated);
    }

    /// <summary>
    /// The head-start, if anything earns one: Capture Power breaks some barriers without spending attempts (only for
    /// the meal's family), then a family doll used on its own family activates and turns barriers sparkly. Staged
    /// (HeadStartRoutine) rather than instant, so the player sees it happen.
    /// </summary>
    private void StartHeadStart()
    {
        int autoBreakCount = ExpeditionMealManager.Instance != null && creatureData != null
            ? Mathf.Min(ExpeditionMealManager.Instance.GetCaptureAutoBreakCount(creatureData.family), activeHitAreas.Count)
            : 0;
        int sparklyCount = equippedToolForThisRun != null && creatureData != null
            ? equippedToolForThisRun.SparklyBarriersFor(creatureData.family)
            : 0;

        // Every barrier already broken by Capture Power leaves nothing to make sparkly (and the wheel ends at once).
        if (autoBreakCount >= activeHitAreas.Count) sparklyCount = 0;

        if (autoBreakCount > 0 || sparklyCount > 0) StartCoroutine(HeadStartRoutine(autoBreakCount, sparklyCount));
    }

    /// <summary>Wheel on hold: a beat, then Capture Power's barriers break one by one, then the doll activates, then play starts.</summary>
    private IEnumerator HeadStartRoutine(int count, int sparklyCount)
    {
        autoBreaking = true;

        // Nails stay hidden until play starts; the vignette darkens the edges so the eye goes to the wheel.
        if (attemptsParent != null) attemptsParent.SetActive(false);
        if (breakVignette != null)
        {
            breakVignette.DOKill();
            breakVignette.gameObject.SetActive(true);
            breakVignette.color = WithAlpha(breakVignette.color, 0f);
            breakVignette.DOFade(vignetteAlpha, vignetteFade).SetLink(breakVignette.gameObject);
        }

        yield return new WaitForSeconds(autoBreakDelay);

        for (int i = 0; i < count; i++)
        {
            activeHitAreas[i].MarkHit();
            activeHitAreas[i].PlayBreakFocus();
            SpawnBreakParticles(activeHitAreas[i]);
            hitsScored++;
            pointsScored++;
            if (hitSound != null) SoundFXManager.instance.PlaySoundFX(hitSound, transform, 0.5f);
            yield return new WaitForSeconds(autoBreakInterval);
        }

        if (sparklyCount > 0) yield return DollActivationRoutine(sparklyCount);

        if (breakVignette != null)
            breakVignette.DOFade(0f, vignetteFade).SetLink(breakVignette.gameObject)
                .OnComplete(() => breakVignette.gameObject.SetActive(false));
        ShowNails();

        autoBreaking = false;
    }

    /// <summary>
    /// The family doll activates: it grows and settles back while its particles play, and at the peak barriers that
    /// are still whole turn sparkly (random ones), one by one.
    /// </summary>
    private IEnumerator DollActivationRoutine(int sparklyCount)
    {
        RectTransform doll = centerIcon != null && centerIcon.enabled ? centerIcon.rectTransform : null;
        float half = dollActivationDuration * 0.5f;

        if (doll != null)
        {
            doll.DOKill();
            DOTween.Sequence()
                .Append(doll.DOScale(dollBaseScale * dollActivationScale, half).SetEase(Ease.OutBack))
                .Append(doll.DOScale(dollBaseScale, half).SetEase(Ease.InOutQuad))
                .SetLink(doll.gameObject);
        }

        var particles = equippedToolForThisRun != null && equippedToolForThisRun.activationParticles != null
            ? equippedToolForThisRun.activationParticles
            : defaultActivationParticles;
        Color color = ActivationColor;
        if (doll != null) SpawnFx(particles, doll.parent, doll.localPosition, Quaternion.identity, color);
        else SpawnFx(particles, hitAreaParent, Vector3.zero, Quaternion.identity, color);
        if (activationSound != null && SoundFXManager.instance != null) SoundFXManager.instance.PlaySoundFX(activationSound, transform, 0.5f);

        if (half > 0f) yield return new WaitForSeconds(half);

        var whole = activeHitAreas.FindAll(a => a != null && !a.IsHit && !a.IsSparkly);
        for (int i = 0; i < sparklyCount && whole.Count > 0; i++)
        {
            int pick = UnityEngine.Random.Range(0, whole.Count);
            whole[pick].MakeSparkly(color);
            whole.RemoveAt(pick);
            yield return new WaitForSeconds(sparkleInterval);
        }
    }

    /// <summary>The doll's colour (ToolData.activationColor): its activation particles and sparkly barriers take it.</summary>
    private Color ActivationColor => equippedToolForThisRun != null ? equippedToolForThisRun.activationColor : new Color(1f, 0.85f, 0.3f, 1f);

    /// <summary>The attempt nails come back (popping in) once the head-start is done.</summary>
    private void ShowNails()
    {
        if (attemptsParent == null || attemptsParent.activeSelf) return;

        attemptsParent.SetActive(true);
        var t = attemptsParent.transform;
        t.DOKill();
        t.localScale = Vector3.zero;
        t.DOScale(1f, nailsAppearDuration).SetEase(Ease.OutBack).SetLink(attemptsParent);
    }

    private void HideVignetteNow()
    {
        if (breakVignette == null) return;
        breakVignette.DOKill();
        breakVignette.color = WithAlpha(breakVignette.color, 0f);
        breakVignette.gameObject.SetActive(false);
    }

    private static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    private void HideWorld()
    {
        if (worldHidden) return;
        worldHidden = true;
        WorldRenderPause.Pause();
    }

    private void ShowWorld()
    {
        if (!worldHidden) return;
        worldHidden = false;
        WorldRenderPause.Resume();
    }

    private void SetupAttemptsUI()
    {
        ClearAttemptsUI();
        if (nailPool == null) return;

        for (int i = 0; i < attemptsAtStart; i++)
        {
            var icon = nailPool.Get();
            icon.transform.SetAsLastSibling(); // the layout shows them in attemptIcons order
            attemptIcons.Add(icon);
        }
    }

    private void ClearAttemptsUI()
    {
        foreach (var icon in attemptIcons)
            if (icon != null) nailPool.Release(icon);
        attemptIcons.Clear();
    }

    private void TickNeedle()
    {
        needleStep = needleSpeed * quirk.NeedleMultiplier * Time.deltaTime;
        needleAngle = (needleAngle + needleStep) % 360f;

        if (needleTransform != null)
            needleTransform.localRotation = Quaternion.Euler(0f, 0f, -needleAngle); // see CaptureHitAreaUI for the sign note
    }

    private void TickTimer()
    {
        timeRemaining -= Time.deltaTime;
        UpdateTimerUI();
    }

    /// <summary>
    /// Orbits every still-active (not yet hit) barrier by the same amount,
    /// as one rigid ring - their relative spacing never changes, so they can
    /// never drift into overlapping each other regardless of how long the
    /// wheel runs. Already-hit barriers stop moving where they were hit, as
    /// a visual "broken" marker of progress.
    /// </summary>
    private void TickBarrierOrbit()
    {
        orbitStep = barrierOrbitDirection * barrierOrbitSpeed * quirk.OrbitMultiplier * Time.deltaTime;
        if (orbitStep == 0f) return;
        barrierOrbitOffset += orbitStep;

        foreach (var area in activeHitAreas)
        {
            if (area == null || area.IsHit) continue;
            area.UpdateAngle(area.BaseStartAngle + barrierOrbitOffset);
        }
    }

    /// <summary>
    /// One attempt. A press is judged over the needle's whole step since the last frame, not just where it ended
    /// up: the click happened somewhere in that step, and at a low frame rate a step is 6-9 degrees or more (180
    /// degrees/s at 30-20 FPS) - judging only the end point made the wheel feel late and unfair on slower PCs.
    /// </summary>
    private void HandleHitAttempt()
    {
        if (Time.time < cooldownUntil || ending || attemptsRemaining <= 0) return; // no nails left = no hit, whatever is still on screen
        attemptsRemaining--;
        PlayStab(lastNail: attemptsRemaining <= 0);

        float markAngle = needleAngle;
        bool hitSomething = false;
        foreach (var area in activeHitAreas)
        {
            if (area.IsHit) continue;
            // Moving barriers turned too this frame, so the step is measured against them (needle minus orbit).
            float step = needleStep - orbitStep;
            if (area.OverlapsSweep(needleAngle - step, step))
            {
                markAngle = area.ClosestAngleTo(needleAngle);
                bool sparkly = area.IsSparkly;
                area.MarkHit();
                SpawnBreakParticles(area);
                hitsScored++;
                pointsScored += sparkly && equippedToolForThisRun != null ? equippedToolForThisRun.sparklyBarrierPoints : 1;
                if (sparkly)
                {
                    area.PlayBreakFocus(); // the extra pop says "this one counted double"
                    SpawnBreakParticles(area, sparklyBreakParticlesPrefab, ActivationColor);
                    quirk.OnSparklyBroken();
                }
                hitSomething = true;
                break;
            }
        }

        if (hitSomething)
        {
            SoundFXManager.instance.PlaySoundFX(hitSound, transform, 0.5f);
            OnHitScored?.Invoke();
        }
        else
        {
            SoundFXManager.instance.PlaySoundFX(missSound, transform, 0.5f);
            OnMiss?.Invoke();
        }

        if (hitSomething || markOnMissToo)
            SpawnNeedleMark(markAngle);

        UpdateAttemptsUI();
        cooldownUntil = Time.time + defaultCooldown;
    }

    /// <summary>
    /// Rolls the capture ONCE, from the hits plus the meal's and the tool's
    /// bonuses. Nothing is applied to the creature yet - CloseMinigame does that
    /// after the reveal, so the world capture effects and the capture popup
    /// still happen as the wheel closes, not hidden behind it.
    /// </summary>
    private bool RollResult()
    {
        if (resultRolled) return rolledSuccess;
        resultRolled = true;

        // A sparkly barrier counts as more than one, so this can pass 1 before the bonuses (clamped below).
        float ratio = hitAreaCount > 0 ? (float)pointsScored / hitAreaCount : 0f;

        float mealBonus = ExpeditionMealManager.Instance != null && creatureData != null
            ? ExpeditionMealManager.Instance.GetCaptureChanceBonus(creatureData.family)
            : 0f;

        // Tool's own family bonus (ToolData.bonusFamily/bonusFamilyCaptureChance) -
        // stacks additively with the meal's Capture Power bonus above.
        float toolBonus = 0f;
        if (equippedToolForThisRun != null && creatureData != null && creatureData.family == equippedToolForThisRun.bonusFamily)
            toolBonus = equippedToolForThisRun.bonusFamilyCaptureChance;

        ratio = Mathf.Clamp01(ratio + mealBonus + toolBonus);
        rolledSuccess = targetCreature != null && UnityEngine.Random.value <= ratio;
        return rolledSuccess;
    }

    /// <summary>
    /// The end of a normal run: a beat so the last hit/miss reads, then the
    /// reveal - nails and timer shrink away, the doll shrinks, bounces up, and
    /// either bursts (success particles) or vanishes - then the wheel closes.
    /// </summary>
    private IEnumerator EndSequence(float delay)
    {
        yield return new WaitForSeconds(delay);

        revealing = true;
        bool success = RollResult();

        HideForReveal(attemptsParent != null ? attemptsParent.transform : null);
        HideForReveal(timerRoot);
        // The needle and the marks it left on the doll go too (a stab still playing is cut, so the needle shrinks
        // away from its rest position, not half-way into the doll).
        ResetNeedle();
        HideForReveal(needleTransform);
        foreach (var mark in activeNeedleMarks)
            if (mark != null) HideForReveal(mark.transform);
        if (resultHideDuration > 0f) yield return new WaitForSeconds(resultHideDuration);

        RectTransform doll = centerIcon != null && centerIcon.enabled ? centerIcon.rectTransform : null;
        PlayResultSound(success);
        if (doll != null)
        {
            doll.DOKill();
            var anticipation = DOTween.Sequence()
                .Append(doll.DOScale(dollBaseScale * dollShrinkScale, dollShrinkDuration).SetEase(Ease.OutQuad))
                .Append(doll.DOScale(dollBaseScale * dollBounceScale, dollBounceDuration).SetEase(Ease.OutBack))
                .SetLink(doll.gameObject);
            yield return anticipation.WaitForCompletion();
        }


        if (success)
        {
            if (doll != null)
            {
                SpawnFx(successParticlesPrefab, doll.parent, doll.localPosition, Quaternion.identity);
                doll.DOPunchScale(dollBaseScale * 0.1f, 0.3f, 6, 0.5f).SetLink(doll.gameObject);
            }
            else SpawnFx(successParticlesPrefab, hitAreaParent, Vector3.zero, Quaternion.identity);
            if (successHold > 0f) yield return new WaitForSeconds(successHold);
        }
        else
        {
            if (doll != null)
            {
                doll.DOScale(0f, failVanishDuration).SetEase(Ease.InBack).SetLink(doll.gameObject);
                centerIcon.DOFade(0f, failVanishDuration).SetLink(doll.gameObject);
            }
            float wait = failVanishDuration + failHold;
            if (wait > 0f) yield return new WaitForSeconds(wait);
        }

        CloseMinigame();
    }

    /// <summary>
    /// Applies the rolled result to the creature and closes the wheel.
    /// </summary>
    /// <param name="forceEnd">
    /// True when ending because something else took over the player (see
    /// ForceEndMinigame): the player is deliberately left FROZEN for that
    /// caller instead of being released here.
    /// </param>
    private void CloseMinigame(bool forceEnd = false)
    {
        bool rolled = RollResult(); // already rolled unless force-ended before the reveal

        IsRunning = false;
        ending = false;
        autoBreaking = false; // a ForceEndMinigame mid head-start stops the routine
        revealing = false;
        quirk.Stop();
        HideVignetteNow();
        ResetRevealVisuals();

        // The tool is remembered from when the wheel STARTED (equippedToolForThisRun) -
        // the doll was consumed the moment the throw landed, so for the last
        // one in a stack the live inventory no longer has it.
        float extraYieldChance = equippedToolForThisRun != null ? equippedToolForThisRun.extraIngredientChance : 0f;

        bool success = targetCreature != null && targetCreature.ResolveCapture(rolled, extraYieldChance);

        if (popupRoot != null) popupRoot.SetActive(false);
        ShowWorld();

        if (!forceEnd)
        {
            PlayerStateManager.Instance.Unfreeze();
            // Unfreeze() already set toolEquip.CanUse = true, but this minigame
            // specifically wants a brief extra cooldown before the tool can be
            // used again (so closing the wheel doesn't also fire the equipped
            // tool via the same key) - EnableUse() runs its own short delay and
            // overrides CanUse back to true afterward, on top of the generic unfreeze.
            if (toolEquip != null) toolEquip.EnableUse();
        }

        ClearHitAreas();
        ClearNeedleMarks();
        ClearAttemptsUI();
        targetCreature = null;
        creatureData = null;

        if (!resultSoundPlayed) PlayResultSound(success);

        OnMinigameEnded?.Invoke(success);
    }

    private void PlayResultSound(bool success)
    {
        resultSoundPlayed = true;
        var clip = success ? successSound : failSound;
        if (clip != null && SoundFXManager.instance != null)
            SoundFXManager.instance.PlaySoundFX(clip, transform, 0.5f);
    }

    private void HideForReveal(Transform t)
    {
        if (t == null || !t.gameObject.activeInHierarchy) return;
        t.DOKill();
        t.DOScale(0f, resultHideDuration).SetEase(Ease.InBack).SetLink(t.gameObject);
    }

    /// <summary>Puts everything the head-start and the reveal touched back to its editor state.</summary>
    private void ResetRevealVisuals()
    {
        if (attemptsParent != null)
        {
            attemptsParent.transform.DOKill();
            attemptsParent.transform.localScale = Vector3.one;
            attemptsParent.SetActive(true);
        }
        if (timerRoot != null)
        {
            timerRoot.DOKill();
            timerRoot.localScale = Vector3.one;
        }
        if (needleTransform != null)
        {
            needleTransform.DOKill();
            needleTransform.localScale = needleBaseScale;
        }
        ResetNeedle();
        SetNeedleVisible(true); // the last nail takes it away (PlayStab)
        // (needle marks are destroyed on close - ClearNeedleMarks - so they need no reset)
        if (centerIcon != null)
        {
            centerIcon.rectTransform.DOKill();
            centerIcon.DOKill();
            centerIcon.rectTransform.localScale = dollBaseScale;
            centerIcon.color = dollBaseColor;
        }
        ClearFx();
    }

    /// <summary>The needle body stabs toward the doll and back (it used to be an Animator - see Awake).</summary>
    /// <param name="lastNail">It stays in the doll (its mark): there is no nail left to go on spinning.</param>
    private void PlayStab(bool lastNail)
    {
        if (needleBody == null)
        {
            if (lastNail) SetNeedleVisible(false);
            return;
        }

        ResetNeedle();
        var stab = DOTween.Sequence()
            .Append(needleBody.DOAnchorPos(needleRestPosition + Vector2.down * stabDistance, stabInDuration).SetEase(Ease.OutQuad));
        if (lastNail) stab.AppendCallback(() => SetNeedleVisible(false));
        else stab.Append(needleBody.DOAnchorPos(needleRestPosition, stabOutDuration).SetEase(Ease.InOutSine));
        stab.SetTarget(needleBody).SetLink(needleBody.gameObject);
    }

    /// <summary>Cuts a stab (or the shake of being held) short and puts the needle body back at rest.</summary>
    private void ResetNeedle()
    {
        if (needleBody == null) return;
        needleBody.DOKill(complete: false);
        needleBody.anchoredPosition = needleRestPosition;
        needleBody.localRotation = needleRestRotation;
    }

    private void SetNeedleVisible(bool visible)
    {
        var needle = needleBody != null ? needleBody : needleTransform;
        if (needle != null) needle.gameObject.SetActive(visible);
    }

    /// <summary>The doll holds the needle (DollQuirk.Kind.GrabNeedle), or lets go of it (null). Its speed is TickNeedle's job.</summary>
    private void SetNeedleGrabbed(DollQuirk by)
    {
        if (needleGrabEffect != null) needleGrabEffect.SetActive(by != null);

        if (needleGraphic != null)
        {
            needleGraphic.DOKill();
            if (by != null) needleGraphic.DOColor(by.color, by.transition).SetLink(needleGraphic.gameObject);
            else needleGraphic.color = needleBaseColor;
        }

        if (by != null && needleBody != null && needleGrabShake > 0f)
        {
            ResetNeedle();
            needleBody.DOPunchRotation(Vector3.forward * needleGrabShake, by.duration, 12, 0.5f).SetLink(needleBody.gameObject);
        }
    }

    /// <summary>
    /// Every whole barrier jumps to a random free place (DollQuirk.Kind.TeleportBarriers). New places also keep clear
    /// of where the barriers are now, so one that finds no room can safely stay where it is.
    /// </summary>
    private void TeleportBarriers()
    {
        var taken = new List<float>();
        foreach (var area in activeHitAreas)
            if (!area.IsHit) taken.Add(area.StartAngle);

        foreach (var area in activeHitAreas)
        {
            if (area.IsHit || !TryFindFreeStart(taken, out float start)) continue;
            area.MoveTo(start, barrierOrbitOffset);
            taken.Add(start);
        }
    }

    /// <summary>Break particles at the barrier's middle, on the barrier ring.</summary>
    private void SpawnBreakParticles(CaptureHitAreaUI area, GameObject prefab = null, Color? recolor = null)
    {
        if (prefab == null) prefab = breakParticlesPrefab;
        if (prefab == null || area == null || hitAreaParent == null) return;

        Quaternion rotation = Quaternion.Euler(0f, 0f, -area.MidAngle); // clockwise-from-top -> Unity Z
        Vector3 position = rotation * Vector3.up * breakParticlesRadius;
        SpawnFx(prefab, hitAreaParent, position, alignBreakParticles ? rotation : Quaternion.identity, recolor);
    }

    /// <param name="recolor">Give the effect this colour (EffectRecolor) before it plays. Null = its own colours.</param>
    private void SpawnFx(GameObject prefab, Transform parent, Vector3 localPosition, Quaternion localRotation, Color? recolor = null)
    {
        if (prefab == null || parent == null) return;

        var pool = FxPool(prefab, recolor.HasValue);
        var fx = pool.Get();
        var t = fx.transform;
        t.SetParent(parent, false);
        t.localPosition = new Vector3(localPosition.x, localPosition.y, prefab.transform.localPosition.z);
        t.localRotation = localRotation * prefab.transform.localRotation;
        t.localScale = prefab.transform.localScale;
        t.SetAsLastSibling(); // draws over the wheel (UI particle renderers sort by sibling order)
        if (recolor.HasValue) EffectRecolor.Apply(fx, recolor.Value); // from its original colours, so reuse is safe
        fx.SetActive(true); // only now, placed and coloured (the pool hands it out inactive)

        fx.GetComponentsInChildren(true, particleBuffer);
        foreach (var ps in particleBuffer)
        {
            ps.Clear(false);
            ps.Play(false);
        }

        activeFx.Add(new LiveFx { instance = fx, pool = pool, until = Time.time + fxLifetime });
    }

    private ObjectPool<GameObject> FxPool(GameObject prefab, bool recolored)
    {
        var key = (prefab, recolored);
        if (!fxPools.TryGetValue(key, out var pool))
        {
            pool = new ObjectPool<GameObject>(
                () => { var fx = Instantiate(prefab, hitAreaParent, false); fx.SetActive(false); return fx; },
                null, // SpawnFx switches it on once it is placed
                fx => fx.SetActive(false),
                fx => Destroy(fx));
            fxPools[key] = pool;
        }
        return pool;
    }

    /// <summary>Effects go back to their pool after FX Lifetime (Update) - or all at once when the wheel closes.</summary>
    private void ReleaseExpiredFx()
    {
        for (int i = activeFx.Count - 1; i >= 0; i--)
        {
            if (activeFx[i].until > Time.time) continue;
            ReleaseFx(activeFx[i]);
            activeFx.RemoveAt(i);
        }
    }

    private void ClearFx()
    {
        foreach (var fx in activeFx) ReleaseFx(fx);
        activeFx.Clear();
    }

    private static void ReleaseFx(LiveFx fx)
    {
        if (fx.instance != null) fx.pool.Release(fx.instance);
    }

    /// <summary>
    /// Sets up the pools and makes the effects the wheel always uses up front, at scene load, so the first wheel
    /// doesn't pay for instantiating them mid-play. (A doll's own Activation Particles are made the first time.)
    /// </summary>
    private void CreatePools()
    {
        if (hitAreaPrefab != null && hitAreaParent != null)
            hitAreaPool = new ObjectPool<CaptureHitAreaUI>(
                () => Instantiate(hitAreaPrefab, hitAreaParent),
                a => a.gameObject.SetActive(true),
                a => a.gameObject.SetActive(false),
                a => Destroy(a.gameObject));

        if (attemptPrefab != null && attemptsParent != null)
            nailPool = new ObjectPool<GameObject>(
                () => Instantiate(attemptPrefab, attemptsParent.transform),
                n => n.SetActive(true),
                n => n.SetActive(false),
                n => Destroy(n));

        if (needleHitMark != null && needleTransform != null)
            markPool = new ObjectPool<GameObject>(
                () => Instantiate(needleHitMark, needleTransform.parent),
                m => { m.transform.DOKill(); m.transform.localScale = needleHitMark.transform.localScale; m.SetActive(true); }, // the reveal shrinks marks to 0
                m => m.SetActive(false),
                m => Destroy(m));

        if (hitAreaParent == null) return;
        Prewarm(breakParticlesPrefab, false, 2);
        Prewarm(successParticlesPrefab, false, 1);
        Prewarm(defaultActivationParticles, true, 1);
        Prewarm(sparklyBreakParticlesPrefab, true, 1);
    }

    private void Prewarm(GameObject prefab, bool recolored, int count)
    {
        if (prefab == null) return;
        var pool = FxPool(prefab, recolored);
        var made = new List<GameObject>();
        for (int i = 0; i < count; i++) made.Add(pool.Get());
        foreach (var fx in made) pool.Release(fx);
    }

    private void SetupCenterIcon()
    {
        if (centerIcon == null) return;

        centerIcon.sprite = equippedToolForThisRun != null ? equippedToolForThisRun.icon : defaultCenterIcon;
        centerIcon.enabled = centerIcon.sprite != null;
    }

    /// <summary>
    /// Places a needle mark at the doll's edge, at the given angle (where the
    /// needle hit, or is) - same clockwise-from-top convention as the needle
    /// and hit areas. Parented under needleTransform.parent (the
    /// wheel's center pivot), NOT under hitAreaParent, since marks should
    /// persist independently of hit-area lifetime.
    /// </summary>
    private void SpawnNeedleMark(float angle)
    {
        if (markPool == null) return;

        Quaternion markRotation = Quaternion.Euler(0f, 0f, -angle);
        Vector2 localOffset = markRotation * Vector3.up * needleMarkRadius;

        var mark = markPool.Get();
        mark.transform.SetAsLastSibling();
        var markRect = mark.transform as RectTransform;

        if (markRect != null)
        {
            markRect.anchoredPosition = localOffset;
            markRect.localRotation = markRotation;
        }
        else
        {
            // Fallback in case needleHitMark isn't a UI element - shouldn't
            // happen given this whole minigame is Screen Space Overlay UI.
            mark.transform.localPosition = localOffset;
            mark.transform.localRotation = markRotation;
        }

        activeNeedleMarks.Add(mark);
    }

    private void ClearNeedleMarks()
    {
        foreach (var mark in activeNeedleMarks)
            if (mark != null) markPool.Release(mark);

        activeNeedleMarks.Clear();
    }

    private void SpawnHitAreas()
    {
        ClearHitAreas();
        if (hitAreaPool == null) return;

        var usedStarts = new List<float>();

        for (int i = 0; i < hitAreaCount; i++)
        {
            if (!TryFindFreeStart(usedStarts, out float start))
            {
                // Random placement kept colliding (can happen with a lot of wide
                // areas) - fall back to even spacing so we never soft-lock.
                start = (360f / hitAreaCount) * i;
            }

            usedStarts.Add(start);

            var areaUI = hitAreaPool.Get();
            areaUI.SetArc(start, hitAreaWidthDegrees); // resets everything a previous run left on a reused arc
            activeHitAreas.Add(areaUI);
        }
    }

    /// <summary>A random start angle where a barrier doesn't touch the ones at these start angles. False if none turned up.</summary>
    private bool TryFindFreeStart(List<float> existingStarts, out float start)
    {
        const int maxTries = 50;
        for (int i = 0; i < maxTries; i++)
        {
            start = UnityEngine.Random.Range(0f, 360f);
            if (IsFarEnoughFromExisting(start, existingStarts)) return true;
        }
        start = 0f;
        return false;
    }

    private bool IsFarEnoughFromExisting(float candidateStart, List<float> existingStarts)
    {
        foreach (var existing in existingStarts)
        {
            float distance = Mathf.Abs(Mathf.DeltaAngle(candidateStart, existing));
            if (distance < hitAreaWidthDegrees + minGapBetweenAreasDegrees)
                return false;
        }
        return true;
    }

    private void ClearHitAreas()
    {
        foreach (var area in activeHitAreas)
            if (area != null) hitAreaPool.Release(area);

        activeHitAreas.Clear();
    }

    private void UpdateTimerUI()
    {
        if (timerSlider != null) timerSlider.value = Mathf.Clamp01(timeRemaining / Mathf.Max(0.01f, timeLimitForThisRun));
    }

    private void UpdateAttemptsUI()
    {
        if (attemptsRemaining >= 0 && attemptsRemaining < attemptIcons.Count)
            attemptIcons[attemptsRemaining].SetActive(false); // (a spent nail is just hidden - the pool takes it back on close)
    }

    /// <summary>
    /// Force-ends the minigame immediately, resolving with whatever hits
    /// were scored so far, rather than leaving the popup open. For cases
    /// like the expedition's overall time running out while a capture is
    /// mid-attempt (see RunSummaryUI.ShowSummary) - the wheel's own timer is
    /// separate from that, so it wouldn't otherwise close on its own. Safe
    /// to call even if no minigame is running.
    ///
    /// Also safe while the normal end is already pending (the short delay
    /// after the last attempt): that pending end is cancelled and resolved
    /// here instead - it would otherwise fire later and unfreeze the player
    /// out from under whatever popup the caller just opened. The player is
    /// left frozen; the caller decides when to release them.
    /// </summary>
    public void ForceEndMinigame()
    {
        if (!IsRunning) return;

        StopAllCoroutines(); // cancel a pending EndSequence or head-start - mid-reveal it resolves with the result already rolled
        CloseMinigame(forceEnd: true);
    }
}