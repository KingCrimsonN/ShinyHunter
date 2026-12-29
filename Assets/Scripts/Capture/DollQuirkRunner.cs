using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs a doll's quirk (DollQuirk) on the capture wheel: waits, switches it on,
/// waits, switches it off, and so on. The wheel (CaptureMinigameController)
/// ticks it while playing and multiplies its speeds by OrbitMultiplier and
/// NeedleMultiplier; the barriers' look is changed from here. A plain class,
/// reused by every wheel.
/// </summary>
public class DollQuirkRunner
{
    private readonly IReadOnlyList<CaptureHitAreaUI> barriers;
    private readonly Action moveBarriers;
    private readonly Action<DollQuirk> grabNeedle;

    private DollQuirk quirk;
    private bool active;
    private float timer;

    /// <param name="barriers">The wheel's live list.</param>
    /// <param name="moveBarriers">Puts the whole barriers somewhere else.</param>
    /// <param name="grabNeedle">Shows the needle as held (with the quirk's look), or free again (null).</param>
    public DollQuirkRunner(IReadOnlyList<CaptureHitAreaUI> barriers, Action moveBarriers, Action<DollQuirk> grabNeedle)
    {
        this.barriers = barriers;
        this.moveBarriers = moveBarriers;
        this.grabNeedle = grabNeedle;
    }

    public float OrbitMultiplier
    {
        get
        {
            if (IsActive(DollQuirk.Kind.FreezeBarriers)) return 0f;
            return IsActive(DollQuirk.Kind.RushBarriers) ? quirk.rushSpeedMultiplier : 1f;
        }
    }

    public float NeedleMultiplier => IsActive(DollQuirk.Kind.GrabNeedle) ? 0f : 1f;

    /// <summary>A new wheel. Null = a doll without a quirk.</summary>
    public void Start(DollQuirk newQuirk)
    {
        Stop();
        quirk = newQuirk;
        if (quirk != null) timer = NextWait();
    }

    public void Tick(float deltaTime)
    {
        if (quirk == null) return;

        timer -= deltaTime;
        if (timer > 0f) return;

        if (active) End(finished: true);
        else Begin();
    }

    /// <summary>The sparkly barrier broke: some quirks are over for this wheel.</summary>
    public void OnSparklyBroken()
    {
        if (quirk != null && quirk.endsWithSparklyBarrier) Stop();
    }

    /// <summary>Puts the wheel back to normal and stays off until the next Start.</summary>
    public void Stop()
    {
        if (active) End(finished: false);
        quirk = null;
    }

    private void Begin()
    {
        active = true;
        timer = quirk.duration;

        switch (quirk.kind)
        {
            case DollQuirk.Kind.FreezeBarriers:
            case DollQuirk.Kind.RushBarriers:
                foreach (var barrier in barriers) barrier.SetTint(quirk.color, quirk.transition);
                break;
            case DollQuirk.Kind.GrabNeedle:
                grabNeedle(quirk);
                break;
            case DollQuirk.Kind.TeleportBarriers:
                foreach (var barrier in barriers) barrier.SetOpacity(0f, quirk.duration);
                break;
            case DollQuirk.Kind.FadeBarriers:
                foreach (var barrier in barriers) barrier.SetOpacity(quirk.fadedOpacity, quirk.transition);
                break;
        }

        if (quirk.sound != null && SoundFXManager.instance != null)
            SoundFXManager.instance.PlaySoundFX(quirk.sound, SoundFXManager.instance.transform, quirk.soundVolume);
    }

    /// <param name="finished">False when it is cut short - the barriers then don't jump.</param>
    private void End(bool finished)
    {
        active = false;
        timer = NextWait();

        switch (quirk.kind)
        {
            case DollQuirk.Kind.FreezeBarriers:
            case DollQuirk.Kind.RushBarriers:
                foreach (var barrier in barriers) barrier.SetTint(null, quirk.transition);
                break;
            case DollQuirk.Kind.GrabNeedle:
                grabNeedle(null);
                break;
            case DollQuirk.Kind.TeleportBarriers:
                if (finished) moveBarriers();
                foreach (var barrier in barriers) barrier.SetOpacity(1f, quirk.transition);
                break;
            case DollQuirk.Kind.FadeBarriers:
                foreach (var barrier in barriers) barrier.SetOpacity(1f, quirk.transition);
                break;
        }
    }

    private bool IsActive(DollQuirk.Kind kind) => active && quirk.kind == kind;

    private float NextWait() => Mathf.Max(0.05f, UnityEngine.Random.Range(quirk.interval.x, quirk.interval.y));
}
