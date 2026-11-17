using System;

/// <summary>Edge-triggered wrist visibility, independent of incoming instructions.</summary>
public sealed class WristGuideState
{
    private bool hasSample;
    private bool previousPressed;
    public bool Visible { get; private set; }

    public bool Sample(bool pressed, bool canToggle)
    {
        if (!hasSample)
        {
            previousPressed = pressed;
            hasSample = true;
            return false;
        }
        bool justPressed = pressed && !previousPressed;
        previousPressed = pressed;
        if (!justPressed || !canToggle) return false;
        Visible = !Visible;
        return true;
    }

    public void Hide() => Visible = false;
    public void ResetInput() { hasSample = false; previousPressed = false; }
}

public static class WristPanelSizing
{
    public static float FitScale(float canvasWidth, float canvasHeight, float maximumWidth, float maximumHeight) =>
        Math.Min(Math.Max(0.05f, maximumWidth) / Math.Max(1f, canvasWidth),
            Math.Max(0.05f, maximumHeight) / Math.Max(1f, canvasHeight));
}
