using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Uses the project's existing Fredoka assets for authored and runtime UI.</summary>
public static class MariSoleTypography
{
    private static TMP_FontAsset semiBold;

    public static void Apply(TMP_Text text)
    {
        if (text == null) return;
        TMP_FontAsset regular = TMP_Settings.defaultFontAsset;
        if (regular == null || !regular.name.Contains("Fredoka", StringComparison.OrdinalIgnoreCase)) return;
        bool heading = text.name.Contains("Title", StringComparison.OrdinalIgnoreCase) ||
            text.name.Contains("Header", StringComparison.OrdinalIgnoreCase) ||
            text.name.Contains("Heading", StringComparison.OrdinalIgnoreCase) ||
            (text.fontStyle & FontStyles.Bold) != 0 ||
            (text.font != null && text.font.name.Contains("SemiBold", StringComparison.OrdinalIgnoreCase)) ||
            text.GetComponentInParent<Button>(true) != null;
        if (heading && semiBold == null)
            foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                if (font != null && font.name.Contains("Fredoka-SemiBold", StringComparison.OrdinalIgnoreCase))
                {
                    semiBold = font;
                    break;
                }
        TMP_FontAsset target = heading && semiBold != null ? semiBold : regular;
        if (text.font != target) text.font = target;
    }

    public static void Apply(Canvas canvas)
    {
        if (canvas == null) return;
        foreach (TMP_Text label in canvas.GetComponentsInChildren<TMP_Text>(true)) Apply(label);
    }
}
