using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// !!! CURRENTLY NOT USED !!!
/// Stops drawing the 3D world while a popup covers the whole screen, and brings it back - drawing the level is most
/// of a frame's cost, and nobody sees it behind the popup. The main camera stays ENABLED (Camera.main must keep
/// finding it: billboards, MovesWhenUnseen, the doll throw...) but draws only the UI layer over a black clear.
///
/// Post-processing is deliberately left ON: switching it off and back made URP rebuild its render targets, a ~15 ms
/// hitch on every close (profiled - see decision log), while running it over a black frame costs ~0.3 ms.
///
/// Counted, so two popups can overlap: the world comes back on the last Resume. A Single scene load resets it (that
/// scene's camera is a new one anyway).
/// </summary>
public static class WorldRenderPause
{
    private static int pauses;
    private static Camera pausedCamera;
    private static int savedCullingMask;
    private static CameraClearFlags savedClearFlags;
    private static Color savedBackground;

    public static bool IsPaused => pauses > 0;

    public static void Pause()
    {
        if (pauses++ > 0) return;

        pausedCamera = Camera.main;
        if (pausedCamera == null) return;

        savedCullingMask = pausedCamera.cullingMask;
        savedClearFlags = pausedCamera.clearFlags;
        savedBackground = pausedCamera.backgroundColor;
        pausedCamera.cullingMask = LayerMask.GetMask("UI");
        pausedCamera.clearFlags = CameraClearFlags.SolidColor;
        pausedCamera.backgroundColor = Color.black;
    }

    public static void Resume()
    {
        if (pauses == 0 || --pauses > 0) return;
        Restore();
    }

    private static void Restore()
    {
        if (pausedCamera != null)
        {
            pausedCamera.cullingMask = savedCullingMask;
            pausedCamera.clearFlags = savedClearFlags;
            pausedCamera.backgroundColor = savedBackground;
        }
        pausedCamera = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        pauses = 0;
        pausedCamera = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        pauses = 0;
        Restore(); // only does anything if the paused camera survived the load
    }
}
