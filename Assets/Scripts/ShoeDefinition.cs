using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class ShoePatternDefinition
{
    [SerializeField] private string patternId;
    [SerializeField] private string displayName;
    [SerializeField] private GameObject patternPrefab;

    public string PatternId => patternId;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName)
        ? patternId
        : displayName;
    public GameObject PatternPrefab => patternPrefab;
}

[CreateAssetMenu(
    fileName = "Shoe Definition",
    menuName = "MariSole/Workshop/Shoe Definition"
)]
public class ShoeDefinition : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string shoeId;
    [SerializeField] private string displayName;
    [SerializeField, TextArea] private string description;
    [SerializeField] private Sprite thumbnail;

    [Header("Pattern Making")]
    [SerializeField] private List<ShoePatternDefinition> patterns = new();

    [Header("Optional Shoe Assets")]
    [SerializeField] private GameObject leatherPrefab;
    [SerializeField] private Material leatherMaterial;
    [SerializeField] private GameObject finishedShoePrefab;

    public string ShoeId => shoeId;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName)
        ? name
        : displayName;
    public string Description => description;
    public Sprite Thumbnail => thumbnail;
    public IReadOnlyList<ShoePatternDefinition> Patterns => patterns;
    public GameObject LeatherPrefab => leatherPrefab;
    public Material LeatherMaterial => leatherMaterial;
    public GameObject FinishedShoePrefab => finishedShoePrefab;

    public bool IsValid(out string reason)
    {
        if (string.IsNullOrWhiteSpace(shoeId))
        {
            reason = $"{name} has no Shoe ID.";
            return false;
        }

        if (patterns == null || patterns.Count == 0)
        {
            reason = $"{DisplayName} has no Pattern Making patterns.";
            return false;
        }

        for (int i = 0; i < patterns.Count; i++)
        {
            if (patterns[i] == null ||
                string.IsNullOrWhiteSpace(patterns[i].PatternId))
            {
                reason = $"{DisplayName} pattern {i + 1} has no stable ID.";
                return false;
            }
        }

        reason = string.Empty;
        return true;
    }
}
