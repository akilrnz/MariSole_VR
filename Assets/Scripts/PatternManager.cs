using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class PatternManager : MonoBehaviour
{
    public event Action<float> OverallProgressChanged;
    public event Action<int> PatternChecklistUpdated;
    public event Action<int, string> CurrentPatternChanged;
    public event Action TracingFinished;
    public event Action TracingBegan;
    public event Action<ShoeDefinition> PatternSetConfigured;

    // Runtime-only. The selected ShoePatterns_DB root supplies these groups.
    private GameObject[] patternGroups = Array.Empty<GameObject>();

    [Header("Reusable Pattern Loading")]
    [SerializeField] private Transform runtimePatternRoot;

    private readonly List<GameObject> runtimePatterns = new();
    private readonly List<string> patternDisplayNames = new();
    private readonly List<PatternCompletionManager> configuredPatternManagers = new();
    private PatternCompletionManager activeTracingPattern;
    private ShoeDefinition configuredShoe;
    private bool tracingStarted;
    private bool tracingPaused;
    public bool HasTracingProgress => completedTracePoints > 0;
    private Transform shoePatternsDatabase;
    private GameObject activeScenePatternRoot;
    private int currentPattern = 0;
    private int totalTracePoints;
    private int completedTracePoints;
    private int completedPatternCount;

    public float OverallProgress => totalTracePoints > 0
        ? (float)completedTracePoints / totalTracePoints
        : 0f;
    public int CompletedPatternCount => completedPatternCount;
    public int TotalPatterns => patternGroups?.Length ?? 0;
    public ShoeDefinition ConfiguredShoe => configuredShoe;
    public IReadOnlyList<string> PatternDisplayNames => patternDisplayNames;
    public int CurrentPatternIndex => currentPattern;
    public string CurrentPatternDisplayName =>
        currentPattern >= 0 && currentPattern < patternDisplayNames.Count
            ? patternDisplayNames[currentPattern]
            : string.Empty;

    private void Awake()
    {
        patternGroups = Array.Empty<GameObject>();
        shoePatternsDatabase = GameObject.Find("ShoePatterns_DB")?.transform;
        SetAllDatabaseRootsActive(false);
    }

    private void Start()
    {
        OverallProgressChanged?.Invoke(0f);
    }

    public bool ConfigureForShoe(ShoeDefinition shoe)
    {
        if (shoe == null)
        {
            Debug.LogError("No Shoe Definition was provided.", this);
            return false;
        }

        if (!shoe.IsValid(out string reason))
        {
            Debug.LogError(reason, this);
            return false;
        }

        ClearRuntimePatterns();
        patternDisplayNames.Clear();
        configuredPatternManagers.Clear();

        GameObject scenePatternRoot = FindDatabaseRoot(shoe);
        if (scenePatternRoot != null)
        {
            activeScenePatternRoot = scenePatternRoot;
            EnsureDirectPatternManagers(activeScenePatternRoot.transform);
            List<PatternCompletionManager> discoveredPatterns = new();
            CollectPatternManagers(
                activeScenePatternRoot.transform,
                discoveredPatterns
            );
            PatternCompletionManager[] scenePatterns = discoveredPatterns.ToArray();
            scenePatterns = OrderScenePatterns(shoe, scenePatterns);

            List<PatternCompletionManager> configuredPatterns = new();
            TracePoint tracePointTemplate =
                shoePatternsDatabase.GetComponentInChildren<TracePoint>(true);
            foreach (PatternCompletionManager scenePattern in scenePatterns)
            {
                int tracePointCount = scenePattern
                    .GetComponentsInChildren<TracePoint>(true).Length;
                if (tracePointCount == 0 &&
                    RuntimePatternTracePointGenerator.TryGenerate(
                        scenePattern,
                        tracePointTemplate
                    ))
                {
                    tracePointCount = scenePattern
                        .GetComponentsInChildren<TracePoint>(true).Length;
                }

                if (tracePointCount == 0)
                {
                    Debug.LogWarning(
                        $"Skipping {activeScenePatternRoot.name}/" +
                        $"{scenePattern.gameObject.name}: it has no TracePoint children.",
                        scenePattern
                    );
                    continue;
                }

                // Derby is currently in its initial setup phase. Give each
                // new mesh an editable provisional glue margin so tracing and
                // bonding can already be tested while the final glue zones
                // are still being authored.
                if (Normalize(shoe.ShoeId).Contains("derby"))
                {
                    RuntimePatternTracePointGenerator
                        .EnsureProvisionalGluePoints(scenePattern);
                }

                configuredPatterns.Add(scenePattern);
            }
            scenePatterns = configuredPatterns.ToArray();
            configuredPatternManagers.AddRange(scenePatterns);

            if (scenePatterns.Length == 0)
            {
                Debug.LogError(
                    $"{activeScenePatternRoot.name} has no configured patterns.",
                    activeScenePatternRoot
                );
                return false;
            }

            patternGroups = new GameObject[scenePatterns.Length];
            for (int i = 0; i < scenePatterns.Length; i++)
            {
                patternGroups[i] = FindTracePointGroup(scenePatterns[i]);
                patternDisplayNames.Add(GetPatternDisplayName(shoe, scenePatterns[i]));
            }

            SetAllDatabaseRootsActive(false);
        }
        else if (HasCompletePrefabSet(shoe))
        {
            activeScenePatternRoot = null;
            patternGroups = InstantiatePatternPrefabs(shoe);
            foreach (ShoePatternDefinition pattern in shoe.Patterns)
                patternDisplayNames.Add(pattern.DisplayName);
        }
        else
        {
            Debug.LogError(
                $"No ShoePatterns_DB child matches Shoe ID '{shoe.ShoeId}', and " +
                $"{shoe.DisplayName} does not have a complete pattern prefab set.",
                this
            );
            return false;
        }

        configuredShoe = shoe;
        tracingStarted = false;
        ConfigureCompletionManagers(shoe);
        InitializePatternSet();
        // Keep the configured pattern set hidden until the leather is snapped.
        SetPatternMeshRenderersVisible(false);
        Debug.Log(
            $"Loaded {patternGroups.Length} tracing pattern(s) for " +
            $"{shoe.DisplayName} from " +
            $"{(activeScenePatternRoot != null ? activeScenePatternRoot.name : "prefabs")}: " +
            string.Join(", ", patternDisplayNames),
            this
        );
        PatternSetConfigured?.Invoke(shoe);
        return true;
    }

    private void InitializePatternSet()
    {
        enabled = true;
        tracingPaused = false;

        if (!HasValidPatternGroups())
        {
            enabled = false;
            return;
        }

        currentPattern = 0;
        completedTracePoints = 0;
        completedPatternCount = 0;
        totalTracePoints = 0;

        foreach (GameObject patternGroup in patternGroups)
        {
            totalTracePoints +=
                patternGroup.GetComponentsInChildren<TracePoint>(true).Length;
        }

        for (int i = 0; i < patternGroups.Length; i++)
        {
            patternGroups[i].SetActive(false);
        }

        OverallProgressChanged?.Invoke(OverallProgress);
    }

    private GameObject[] InstantiatePatternPrefabs(ShoeDefinition shoe)
    {
        if (runtimePatternRoot == null)
        {
            GameObject root = new("Runtime Shoe Patterns");
            runtimePatternRoot = root.transform;
        }

        runtimePatternRoot.gameObject.SetActive(false);

        var traceGroups = new List<GameObject>(shoe.Patterns.Count);
        TracePoint tracePointTemplate = shoePatternsDatabase != null
            ? shoePatternsDatabase.GetComponentInChildren<TracePoint>(true)
            : null;
        for (int i = 0; i < shoe.Patterns.Count; i++)
        {
            GameObject instance = Instantiate(
                shoe.Patterns[i].PatternPrefab,
                runtimePatternRoot
            );
            instance.name = $"{shoe.ShoeId}_{shoe.Patterns[i].PatternId}";
            runtimePatterns.Add(instance);

            PatternCompletionManager manager =
                instance.GetComponentInChildren<PatternCompletionManager>(true);
            manager ??= instance.AddComponent<PatternCompletionManager>();

            int tracePointCount = manager
                .GetComponentsInChildren<TracePoint>(true).Length;
            if (tracePointCount == 0)
            {
                RuntimePatternTracePointGenerator.TryGenerate(
                    manager,
                    tracePointTemplate
                );
                tracePointCount = manager
                    .GetComponentsInChildren<TracePoint>(true).Length;
            }

            if (tracePointCount == 0)
            {
                Debug.LogError(
                    $"Could not create trace points for {instance.name}.",
                    instance
                );
                continue;
            }

            if (Normalize(shoe.ShoeId).Contains("derby"))
            {
                RuntimePatternTracePointGenerator
                    .EnsureProvisionalGluePoints(manager);
            }

            configuredPatternManagers.Add(manager);
            traceGroups.Add(FindTracePointGroup(manager));
        }

        return traceGroups.ToArray();
    }

    public void HideAllShoeContent()
    {
        tracingStarted = false;

        if (runtimePatternRoot != null)
            runtimePatternRoot.gameObject.SetActive(false);

        SetAllDatabaseRootsActive(false);
    }

    public void ShowSelectedPatternVisuals()
    {
        if (configuredShoe == null)
            return;

        SetAllDatabaseRootsActive(false);
        if (activeScenePatternRoot != null)
            activeScenePatternRoot.SetActive(true);

        if (runtimePatternRoot != null)
            runtimePatternRoot.gameObject.SetActive(true);

        SetPatternMeshRenderersVisible(false);

        // Pattern meshes remain visible, but guide points wait for the chalk.
        foreach (GameObject tracePointGroup in patternGroups)
            tracePointGroup.SetActive(false);
    }

    public bool BeginTracing()
    {
        if (tracingStarted) return true;
        if (configuredShoe == null || patternGroups.Length == 0)
        {
            Debug.LogError("No selected shoe pattern set is ready for tracing.", this);
            return false;
        }

        ShowSelectedPatternVisuals();
        tracingStarted = true;
        currentPattern = 0;
        ActivateTracingPattern(currentPattern);
        TracingBegan?.Invoke();
        return true;
    }

    internal void SetTracingPaused(bool paused) => tracingPaused = paused;

    internal bool CanAcceptTracePoint(PatternCompletionManager source) =>
        tracingStarted && !tracingPaused && source == activeTracingPattern;

    internal void RestartTracing()
    {
        foreach (PatternCompletionManager manager in configuredPatternManagers)
            manager.ClearOutline();
        tracingStarted = false;
        activeTracingPattern = null;
        InitializePatternSet();
        BeginTracing();
    }

    internal bool TryBuildAssistedOutlines()
    {
        if (configuredPatternManagers.Count == 0) return false;
        var outlines = new List<TracePoint>[configuredPatternManagers.Count];
        for (int i = 0; i < outlines.Length; i++)
        {
            outlines[i] = configuredPatternManagers[i].GetAuthoredOutline();
            if (outlines[i].Count < 2) return false;
        }
        tracingStarted = false;
        tracingPaused = false;
        activeTracingPattern = null;
        PrepareVisualsForCutting();
        for (int i = 0; i < outlines.Length; i++)
            configuredPatternManagers[i].PublishAssistedOutline(outlines[i]);
        return true;
    }

    public void PrepareVisualsForCutting()
    {
        // Cutting uses only the completed traced lines. Hide the authored
        // pattern meshes and every remaining trace point so they do not cover
        // the white/yellow/green cutting guidance.
        foreach (GameObject tracePointGroup in patternGroups)
            if (tracePointGroup != null)
                tracePointGroup.SetActive(false);
        SetPatternMeshRenderersVisible(false);
    }

    public void PrepareCutPiecesForHandoff()
    {
        if (configuredShoe == null)
            return;

        if (activeScenePatternRoot != null)
            activeScenePatternRoot.SetActive(true);

        foreach (GameObject tracePointGroup in patternGroups)
        {
            if (tracePointGroup != null)
                tracePointGroup.SetActive(false);
        }

        SetPatternMeshRenderersVisible(true);
        Material cutPieceMaterial = ResolveCutPieceMaterial();

        foreach (PatternCompletionManager manager in configuredPatternManagers)
        {
            if (manager == null)
                continue;

            ShoePatternDefinition definition =
                FindPatternDefinition(configuredShoe, manager);
            string patternId = definition != null
                ? definition.PatternId
                : Normalize(manager.gameObject.name);
            CutPatternPiece piece = manager.GetComponent<CutPatternPiece>();
            if (piece == null)
                piece = manager.gameObject.AddComponent<CutPatternPiece>();

            piece.Configure(
                $"{configuredShoe.ShoeId}_{patternId}",
                cutPieceMaterial
            );

            WorkshopTrayItemIdentity identity =
                manager.GetComponent<WorkshopTrayItemIdentity>() ??
                manager.gameObject.AddComponent<WorkshopTrayItemIdentity>();
            identity.Configure(
                configuredShoe.ShoeId,
                ResolvePatternSide(configuredShoe, manager.gameObject.name),
                WorkshopTrayItemStage.CutPiece);
        }
    }

    private static bool IsDerby(ShoeDefinition shoe) =>
        string.Equals(shoe.ShoeId, "derby", StringComparison.OrdinalIgnoreCase);

    private static WorkshopShoeSide ResolvePatternSide(ShoeDefinition shoe, string objectName)
    {
        if (!string.IsNullOrWhiteSpace(objectName) &&
            (objectName.Contains("(1)", StringComparison.OrdinalIgnoreCase) ||
             (!IsDerby(shoe) &&
              objectName.Contains("right", StringComparison.OrdinalIgnoreCase))))
        {
            return WorkshopShoeSide.Right;
        }

        return WorkshopShoeSide.Left;
    }

    private Material ResolveCutPieceMaterial()
    {
        if (LeatherMaterialSelection.CurrentMaterial != null)
            return LeatherMaterialSelection.CurrentMaterial;

        if (configuredShoe.LeatherMaterial != null)
            return configuredShoe.LeatherMaterial;

        LeatherRespawn leather = FindFirstObjectByType<LeatherRespawn>(
            FindObjectsInactive.Include
        );
        LeatherSwitcher visuals = leather != null ? leather.GetComponent<LeatherSwitcher>() : null;
        Renderer leatherRenderer = visuals != null && visuals.leatherStatic != null
            ? visuals.leatherStatic.GetComponentInChildren<Renderer>(true)
            : leather != null ? leather.GetComponentInChildren<Renderer>(true) : null;
        return leatherRenderer != null ? leatherRenderer.sharedMaterial : null;
    }

    private GameObject FindDatabaseRoot(ShoeDefinition shoe)
    {
        if (shoePatternsDatabase == null)
            return null;

        string normalizedId = Normalize(shoe.ShoeId);
        string normalizedDisplayName = Normalize(shoe.DisplayName);

        for (int i = 0; i < shoePatternsDatabase.childCount; i++)
        {
            GameObject candidate = shoePatternsDatabase.GetChild(i).gameObject;
            string normalizedCandidate = Normalize(candidate.name);
            if ((!string.IsNullOrEmpty(normalizedId) &&
                 normalizedCandidate.Contains(normalizedId)) ||
                (!string.IsNullOrEmpty(normalizedDisplayName) &&
                 normalizedCandidate.Contains(normalizedDisplayName)))
            {
                return candidate;
            }
        }

        return null;
    }

    private void SetAllDatabaseRootsActive(bool isActive)
    {
        if (shoePatternsDatabase == null)
            return;

        for (int i = 0; i < shoePatternsDatabase.childCount; i++)
            shoePatternsDatabase.GetChild(i).gameObject.SetActive(isActive);
    }

    private static bool HasCompletePrefabSet(ShoeDefinition shoe)
    {
        foreach (ShoePatternDefinition pattern in shoe.Patterns)
        {
            if (pattern.PatternPrefab == null)
                return false;
        }

        return shoe.Patterns.Count > 0;
    }

    private static string GetPatternDisplayName(
        ShoeDefinition shoe,
        PatternCompletionManager manager
    )
    {
        ShoePatternDefinition definition = FindPatternDefinition(shoe, manager);
        string baseName = definition != null
            ? definition.DisplayName
            : NicifyName(manager.gameObject.name);

        // Duplicated left/right pattern meshes share one stable definition.
        // Numbering the display name makes the active part unambiguous in the
        // guide and assessment panels: Top 1, Top 2, Quarter 1, Quarter 2.
        int copyNumber = ResolvePatternSide(shoe, manager.gameObject.name) ==
                         WorkshopShoeSide.Right ? 2 : 1;
        return $"{baseName} {copyNumber}";
    }

    private static ShoePatternDefinition FindPatternDefinition(
        ShoeDefinition shoe,
        PatternCompletionManager manager
    )
    {
        string sceneName = NormalizeForMatch(manager.gameObject.name);
        foreach (ShoePatternDefinition definition in shoe.Patterns)
        {
            string patternId = NormalizeForMatch(definition.PatternId);
            string displayName = NormalizeForMatch(definition.DisplayName);
            if (sceneName.Contains(patternId) ||
                patternId.Contains(sceneName) ||
                sceneName.Contains(displayName) ||
                displayName.Contains(sceneName))
            {
                return definition;
            }
        }

        return null;
    }

    private static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        StringBuilder normalized = new();
        foreach (char character in value)
        {
            if (char.IsLetterOrDigit(character))
                normalized.Append(char.ToLowerInvariant(character));
        }

        return normalized.ToString();
    }

    private static string NormalizeForMatch(string value)
    {
        return Normalize(value).Replace("quarter", "quart").Replace("dervy", "derby");
    }

    private static string NicifyName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Pattern";

        StringBuilder result = new();
        for (int i = 0; i < value.Length; i++)
        {
            char current = value[i];
            if (i > 0 && char.IsUpper(current) && !char.IsWhiteSpace(value[i - 1]))
                result.Append(' ');

            result.Append(current);
        }

        return result.ToString();
    }

    private void ConfigureCompletionManagers(ShoeDefinition shoe)
    {
        for (int i = 0; i < patternGroups.Length; i++)
        {
            PatternCompletionManager manager =
                patternGroups[i].GetComponentInParent<PatternCompletionManager>(true);
            manager ??= patternGroups[i]
                .GetComponentInChildren<PatternCompletionManager>(true);

            if (manager == null)
            {
                Debug.LogError(
                    $"{patternGroups[i].name} has no PatternCompletionManager.",
                    patternGroups[i]
                );
                continue;
            }

            ShoePatternDefinition definition = FindPatternDefinition(shoe, manager);
            string patternId = definition != null
                ? definition.PatternId
                : Normalize(manager.gameObject.name);
            // A recipe ID is shared across sides, but each physical piece
            // owns its traced outline. Otherwise the second copy replaces
            // the first in TraceLineManager and cutting sees only one side.
            string traceId = $"{shoe.ShoeId}_{patternId}_piece{i + 1:00}";
            manager.Configure(this, traceId);
        }
    }

    private static PatternCompletionManager[] OrderScenePatterns(
        ShoeDefinition shoe,
        PatternCompletionManager[] discovered
    )
    {
        List<PatternCompletionManager> remaining = new(discovered);
        List<PatternCompletionManager> ordered = new(discovered.Length);

        foreach (ShoePatternDefinition definition in shoe.Patterns)
        {
            string patternId = NormalizeForMatch(definition.PatternId);
            string displayName = NormalizeForMatch(definition.DisplayName);
            List<PatternCompletionManager> matches = remaining.FindAll(manager =>
            {
                string sceneName = NormalizeForMatch(manager.gameObject.name);
                return sceneName.Contains(patternId) ||
                       patternId.Contains(sceneName) ||
                       sceneName.Contains(displayName) ||
                       displayName.Contains(sceneName);
            });

            matches.Sort((a, b) =>
            {
                int sideA = ResolvePatternSide(shoe, a.gameObject.name) ==
                            WorkshopShoeSide.Right ? 1 : 0;
                int sideB = ResolvePatternSide(shoe, b.gameObject.name) ==
                            WorkshopShoeSide.Right ? 1 : 0;
                int sideCompare = sideA.CompareTo(sideB);
                return sideCompare != 0
                    ? sideCompare
                    : string.Compare(a.gameObject.name, b.gameObject.name,
                        StringComparison.OrdinalIgnoreCase);
            });

            foreach (PatternCompletionManager match in matches)
            {
                ordered.Add(match);
                remaining.Remove(match);
            }
        }

        ordered.AddRange(remaining);
        return ordered.ToArray();
    }

    private static void CollectPatternManagers(
        Transform parent,
        List<PatternCompletionManager> results
    )
    {
        if (parent.TryGetComponent(out PatternCompletionManager manager))
            results.Add(manager);

        for (int i = 0; i < parent.childCount; i++)
            CollectPatternManagers(parent.GetChild(i), results);
    }

    private static void EnsureDirectPatternManagers(Transform shoeRoot)
    {
        // Each direct child of a ShoePatterns_DB shoe root represents one
        // pattern. This lets a newly added mesh join the tracing sequence even
        // before the scene author manually adds PatternCompletionManager.
        for (int i = 0; i < shoeRoot.childCount; i++)
        {
            Transform patternRoot = shoeRoot.GetChild(i);
            if (patternRoot.GetComponentInChildren<PatternCompletionManager>(true) != null ||
                patternRoot.GetComponentInChildren<MeshFilter>(true) == null)
            {
                continue;
            }

            PatternCompletionManager manager =
                patternRoot.gameObject.AddComponent<PatternCompletionManager>();
            Debug.Log(
                $"Added runtime PatternCompletionManager to " +
                $"{shoeRoot.name}/{patternRoot.name}.",
                manager
            );
        }
    }

    private static GameObject FindTracePointGroup(
        PatternCompletionManager manager
    )
    {
        TracePoint firstPoint = manager.GetComponentInChildren<TracePoint>(true);
        return firstPoint.transform.parent.gameObject;
    }

    private void SetPatternMeshRenderersVisible(bool visible)
    {
        foreach (PatternCompletionManager manager in configuredPatternManagers)
        {
            if (manager == null)
                continue;

            Renderer[] renderers = manager.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (renderer is LineRenderer ||
                    renderer.GetComponentInParent<TracePoint>(true) != null ||
                    PatternGlueZone.IsGlueMarker(renderer.transform))
                {
                    continue;
                }

                renderer.enabled = visible;
            }
        }
    }

    private void ClearRuntimePatterns()
    {
        foreach (GameObject pattern in runtimePatterns)
        {
            if (pattern != null)
                Destroy(pattern);
        }

        runtimePatterns.Clear();
    }

    public void ReportPointCompleted(PatternCompletionManager source)
    {
        if (!tracingStarted || source != activeTracingPattern) return;
        completedTracePoints = Mathf.Min(
            completedTracePoints + 1,
            totalTracePoints
        );
        OverallProgressChanged?.Invoke(OverallProgress);
    }

    public void PatternCompleted(PatternCompletionManager source)
    {
        if (!tracingStarted || source != activeTracingPattern) return;
        int completedPatternIndex = currentPattern;
        activeTracingPattern = null;
        completedPatternCount++;
        string completedPatternName = completedPatternIndex < patternDisplayNames.Count
            ? patternDisplayNames[completedPatternIndex]
            : patternGroups[completedPatternIndex].name;
        WorkshopSessionManager.Instance?.RecordEvent(
            "PatternCompleted",
            completedPatternName
        );
        PatternChecklistUpdated?.Invoke(completedPatternIndex);

        patternGroups[completedPatternIndex].SetActive(false);
        currentPattern++;
        if (currentPattern == patternGroups.Length)
        {
            tracingStarted = false;
            Debug.Log("TRACING COMPLETE!");
            TracingFinished?.Invoke();
        }
        else ActivateTracingPattern(currentPattern);
    }

    private void ActivateTracingPattern(int index)
    {
        GameObject pattern = patternGroups[index];
        pattern.SetActive(true);

        // The patternGroups array contains the TracePointsParent objects in the
        // current scene, while PatternCompletionManager lives on their parent
        // pattern mesh (FrontVamp, SideQuart, Sockliner, etc.).
        PatternCompletionManager completionManager =
            pattern.GetComponentInParent<PatternCompletionManager>(true);
        completionManager ??=
            pattern.GetComponentInChildren<PatternCompletionManager>(true);

        if (completionManager != null)
        {
            activeTracingPattern = completionManager;
            completionManager.PreparePattern();
            CurrentPatternChanged?.Invoke(index, CurrentPatternDisplayName);
        }
        else
        {
            Debug.LogError(
                $"{pattern.name} has no PatternCompletionManager on itself or its parents."
            );
        }
    }

    private bool HasValidPatternGroups()
    {
        if (patternGroups == null || patternGroups.Length == 0)
        {
            Debug.LogError(
                "PatternManager has no Pattern Groups. Assign the tracing " +
                "parent objects in sequence in the Inspector.",
                this
            );
            return false;
        }

        for (int i = 0; i < patternGroups.Length; i++)
        {
            if (patternGroups[i] == null)
            {
                Debug.LogError(
                    $"PatternManager Pattern Groups element {i} is missing. " +
                    "Reassign that tracing parent in the Inspector.",
                    this
                );
                return false;
            }
        }

        return true;
    }

}
