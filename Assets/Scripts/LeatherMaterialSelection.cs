using System;
using UnityEngine;

/// <summary>Keeps the player's leather choice consistent across workshop stages.</summary>
public static class LeatherMaterialSelection
{
    public static event Action<Material, string> Changed;

    public static Material CurrentMaterial { get; private set; }
    public static string CurrentChoiceId { get; private set; }
    public static bool HasSelection => CurrentMaterial != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ResetBeforeSceneLoad()
    {
        CurrentMaterial = null;
        CurrentChoiceId = string.Empty;
    }

    public static void Select(Material material, string choiceId)
    {
        CurrentMaterial = material;
        CurrentChoiceId = choiceId ?? string.Empty;
        Changed?.Invoke(CurrentMaterial, CurrentChoiceId);
    }

    public static void Clear()
    {
        CurrentMaterial = null;
        CurrentChoiceId = string.Empty;
        Changed?.Invoke(null, CurrentChoiceId);
    }
}
