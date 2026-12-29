using UnityEngine;

/// <summary>
/// What a family doll does to the capture wheel from time to time: every
/// Interval seconds it happens for Duration seconds, then the wheel is normal
/// again. One asset per family, assigned to the doll (ToolData.quirk).
///
/// Data only - a shared asset, like every ScriptableObject here. The timing and
/// the state of the running wheel live in DollQuirkRunner.
/// </summary>
[CreateAssetMenu(fileName = "NewDollQuirk", menuName = "ShinyHunt/Doll Quirk")]
public class DollQuirk : ScriptableObject
{
    public enum Kind
    {
        /// <summary>The barriers stop moving (cold).</summary>
        FreezeBarriers,
        /// <summary>The barriers speed up (warm).</summary>
        RushBarriers,
        /// <summary>The spinning nail is held in place (plant).</summary>
        GrabNeedle,
        /// <summary>The barriers fade away and come back somewhere else (freaky).</summary>
        TeleportBarriers,
        /// <summary>The barriers become almost invisible (bug).</summary>
        FadeBarriers,
    }

    public Kind kind;

    [Header("Timing")]
    [Tooltip("Seconds between one time and the next (random in this range). Also the wait before the first one. The family dolls' wheel only lasts about 5 seconds, so keep it short.")]
    public Vector2 interval = new Vector2(0.8f, 1.6f);
    [Tooltip("Seconds it lasts. For Teleport Barriers: how long they take to fade away before they come back elsewhere (they can still be hit meanwhile).")]
    [Min(0.05f)] public float duration = 0.6f;
    [Tooltip("Seconds the colour or transparency takes to change.")]
    [Min(0f)] public float transition = 0.12f;
    [Tooltip("Breaking the sparkly barrier stops it for the rest of the wheel. Without a sparkly barrier (the doll used on another family) it goes on until the end.")]
    public bool endsWithSparklyBarrier;

    [Header("Look and sound")]
    [Tooltip("The barriers' colour while it lasts (the nail's, for Grab Needle). Not used by Teleport and Fade. A sparkly barrier keeps its own colours, so it can still be told apart.")]
    public Color color = Color.white;
    [Tooltip("Optional: played each time it happens.")]
    public AudioClip sound;
    [Range(0f, 1f)] public float soundVolume = 0.5f;

    [Header("Only for some kinds")]
    [Tooltip("Rush Barriers: how many times faster the barriers move.")]
    [Min(1f)] public float rushSpeedMultiplier = 4f;
    [Tooltip("Fade Barriers: how visible they stay (0.12 = 12%).")]
    [Range(0f, 1f)] public float fadedOpacity = 0.12f;
}
