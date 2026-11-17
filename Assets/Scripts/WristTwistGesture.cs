using System;

/// <summary>One deliberate controller roll toggles once; settling rearms it.</summary>
public sealed class WristTwistGesture
{
    private readonly float requiredDegrees;
    private readonly float maximumDuration;
    private readonly float minimumSpeed;
    private readonly float settleDuration;
    private float accumulatedDegrees;
    private float elapsed;
    private float quietTime;
    private bool waitingForSettle;

    public bool Visible { get; private set; }

    public WristTwistGesture(float requiredDegrees = 75f, float maximumDuration = 0.6f,
        float minimumSpeed = 100f, float settleDuration = 0.18f)
    {
        this.requiredDegrees = Math.Max(20f, requiredDegrees);
        this.maximumDuration = Math.Max(0.1f, maximumDuration);
        this.minimumSpeed = Math.Max(1f, minimumSpeed);
        this.settleDuration = Math.Max(0.05f, settleDuration);
    }

    public void ResetTracking()
    {
        accumulatedDegrees = 0f;
        elapsed = 0f;
        quietTime = 0f;
        waitingForSettle = false;
    }

    public void Hide()
    {
        Visible = false;
        ResetTracking();
    }

    public bool Sample(float signedRollDegrees, float deltaTime)
    {
        if (float.IsNaN(signedRollDegrees) || float.IsInfinity(signedRollDegrees) ||
            float.IsNaN(deltaTime) || deltaTime <= 0f || deltaTime > 0.25f || Math.Abs(signedRollDegrees) > 120f)
        {
            ResetTracking();
            return false;
        }
        float speed = Math.Abs(signedRollDegrees) / deltaTime;
        bool quiet = speed < Math.Min(30f, minimumSpeed * 0.4f);
        if (waitingForSettle)
        {
            quietTime = quiet ? quietTime + deltaTime : 0f;
            if (quietTime >= settleDuration)
                ResetTracking();
            return false;
        }
        if (Math.Abs(accumulatedDegrees) > 0f)
            elapsed += deltaTime;
        if (elapsed > maximumDuration)
        {
            accumulatedDegrees = 0f;
            elapsed = 0f;
        }
        if (speed < minimumSpeed)
        {
            quietTime = quiet ? quietTime + deltaTime : 0f;
            if (quietTime >= settleDuration)
                ResetTracking();
            return false;
        }
        quietTime = 0f;
        if (accumulatedDegrees == 0f)
            elapsed = deltaTime;
        accumulatedDegrees += signedRollDegrees;
        if (Math.Abs(accumulatedDegrees) < requiredDegrees)
            return false;

        Visible = !Visible;
        waitingForSettle = true;
        accumulatedDegrees = 0f;
        elapsed = 0f;
        return true;
    }
}
