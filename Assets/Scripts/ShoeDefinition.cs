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

public enum ShoeAssemblyOutputType
{
    IntermediateGluedPart,
    GluedUpper
}

[Serializable]
public class ShoeGlueRequirement
{
    [Tooltip("Pattern ID used by this step, or 'previous_result'.")]
    [SerializeField] private string targetInputId;
    [Tooltip("Name/ID of the GlueZone under that input.")]
    [SerializeField] private string glueZoneId;
    [SerializeField, Range(0.25f, 1f)]
    private float requiredCoverage = 0.75f;

    public string TargetInputId => targetInputId;
    public string GlueZoneId => glueZoneId;
    public float RequiredCoverage => requiredCoverage;
}

[Serializable]
public class ShoeAssemblyStepDefinition
{
    public const string PreviousResultInputId = "previous_result";

    [SerializeField] private string stepId;
    [SerializeField] private string displayName;
    [Tooltip("Stable pattern ID, or 'previous_result' after the first gluing step.")]
    [SerializeField] private string primaryInputId;
    [Tooltip("Optional second pattern ID. Leave empty for finishing glue.")]
    [SerializeField] private string secondaryInputId;
    [SerializeField] private List<ShoeGlueRequirement> glueRequirements = new();
    [SerializeField] private GameObject outputPrefab;
    [SerializeField] private ShoeAssemblyOutputType outputType;
    [Tooltip("Optional display reference scale in world units. Leave at zero to auto-fit the assembly.")]
    [SerializeField] private Vector3 bondingDisplayScale;
    [SerializeField] private float bondingDisplayYaw;

    public string StepId => stepId;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName)
        ? stepId
        : displayName;
    public string PrimaryInputId => primaryInputId;
    public string SecondaryInputId => secondaryInputId;
    public IReadOnlyList<ShoeGlueRequirement> GlueRequirements => glueRequirements;
    public GameObject OutputPrefab => outputPrefab;
    public ShoeAssemblyOutputType OutputType => outputType;
    public Vector3 BondingDisplayScale => bondingDisplayScale;
    public float BondingDisplayYaw => bondingDisplayYaw;
    public bool ProducesGluedUpper =>
        outputType == ShoeAssemblyOutputType.GluedUpper;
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

    [Header("Bonding / Gluing Assembly")]
    [Tooltip("Ordered gluing steps for this shoe. The final step should " +
             "produce the Glued Upper, not the Finished Shoe.")]
    [SerializeField] private List<ShoeAssemblyStepDefinition> assemblySteps = new();
    [Tooltip("Optional custom art for the flat bonding reference. With no override, the page uses the actual models from the recipe.")]
    [SerializeField] private Sprite bondingBlueprintArtwork;

    [Header("Materials and Later Process Assets")]
    [SerializeField] private GameObject leatherPrefab;
    [SerializeField] private Material leatherMaterial;
    [Tooltip("Upper used during Stitching. Child objects named Cube, Cube.001, etc. are the ordered needle targets.")]
    [SerializeField] private GameObject stitchedUpperPrefab;
    [Tooltip("Final shoe after all processes. This is not the Glued Upper.")]
    [SerializeField] private GameObject finishedShoePrefab;

    public string ShoeId => shoeId;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName)
        ? name
        : displayName;
    public string Description => description;
    public Sprite Thumbnail => thumbnail;
    public IReadOnlyList<ShoePatternDefinition> Patterns => patterns;
    public IReadOnlyList<ShoeAssemblyStepDefinition> AssemblySteps => assemblySteps;
    public Sprite BondingBlueprintArtwork => bondingBlueprintArtwork;
    public GameObject LeatherPrefab => leatherPrefab;
    public Material LeatherMaterial => leatherMaterial;
    public GameObject StitchedUpperPrefab => stitchedUpperPrefab;
    public GameObject FinishedShoePrefab => finishedShoePrefab;
    public GameObject GluedUpperPrefab
    {
        get
        {
            if (assemblySteps == null)
                return null;
            for (int i = assemblySteps.Count - 1; i >= 0; i--)
            {
                ShoeAssemblyStepDefinition step = assemblySteps[i];
                if (step != null && step.ProducesGluedUpper)
                    return step.OutputPrefab;
            }
            return null;
        }
    }

    public bool HasAssemblyRecipe => assemblySteps != null &&
        assemblySteps.Count > 0;

    public bool IsAssemblyRecipeValid(out string reason)
    {
        if (!HasAssemblyRecipe)
        {
            reason = $"{DisplayName} has no Bonding/Gluing assembly steps.";
            return false;
        }

        HashSet<string> stepIds = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < assemblySteps.Count; i++)
        {
            ShoeAssemblyStepDefinition step = assemblySteps[i];
            if (step == null || string.IsNullOrWhiteSpace(step.StepId))
            {
                reason = $"{DisplayName} assembly step {i + 1} has no Step ID.";
                return false;
            }
            if (!stepIds.Add(step.StepId))
            {
                reason = $"{DisplayName} has duplicate assembly Step ID '{step.StepId}'.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(step.PrimaryInputId))
            {
                reason = $"{step.DisplayName} has no primary input ID.";
                return false;
            }
            if (step.OutputPrefab == null)
            {
                reason = $"{step.DisplayName} has no output prefab.";
                return false;
            }
        }

        if (GluedUpperPrefab == null)
        {
            reason = $"{DisplayName}'s assembly recipe has no Glued Upper output.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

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
