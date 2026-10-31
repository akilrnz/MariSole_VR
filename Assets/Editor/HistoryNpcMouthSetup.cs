using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-time, repeatable scene setup for the History guide's two existing FBX
/// mouth states. It can safely configure the History scene while another scene
/// with unsaved work remains open.
/// </summary>
public static class HistoryNpcMouthSetup
{
    private const string HistoryScenePath = "Assets/Scenes/History Module.unity";
    private const string ClosedModelPath = "Assets/Prefabs/Models/NPC/NPCMARISOLEcloseMouth.fbx";
    private const string ClosedModelName = "NPC Closed Mouth Model";
    private const string ClosedMouthMaterialPath = "Assets/Prefabs/Models/NPC/NPC Closed Mouth Black.mat";

    [MenuItem("MariSole/History/Setup NPC Mouth Animation")]
    public static void Setup()
    {
        Scene historyScene = SceneManager.GetSceneByPath(HistoryScenePath);
        bool openedTemporarily = !historyScene.IsValid() || !historyScene.isLoaded;

        if (openedTemporarily)
            historyScene = EditorSceneManager.OpenScene(HistoryScenePath, OpenSceneMode.Additive);

        try
        {
            HistoryTourNpcGuide guide = FindGuide(historyScene);
            if (guide == null)
            {
                Debug.LogError("NPC mouth setup could not find HistoryTourNpcGuide in the History scene.");
                return;
            }

            GameObject closedModelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ClosedModelPath);
            if (closedModelAsset == null)
            {
                Debug.LogError($"NPC mouth setup could not load '{ClosedModelPath}'.");
                return;
            }

            Transform closedModelTransform = guide.transform.Find(ClosedModelName);
            GameObject closedModel;
            if (closedModelTransform == null)
            {
                closedModel = (GameObject)PrefabUtility.InstantiatePrefab(closedModelAsset, historyScene);
                closedModel.name = ClosedModelName;
                Undo.SetTransformParent(closedModel.transform, guide.transform, "Parent closed-mouth NPC model");
                closedModel.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                closedModel.transform.localScale = Vector3.one;
            }
            else
            {
                closedModel = closedModelTransform.gameObject;
            }

            MatchClosedModelToOpenModel(guide.gameObject, closedModel);

            NpcMouthAnimator mouthAnimator =
                guide.GetComponent<NpcMouthAnimator>() ??
                Undo.AddComponent<NpcMouthAnimator>(guide.gameObject);

            SerializedObject serializedAnimator = new(mouthAnimator);
            serializedAnimator.FindProperty("openMouthModel").objectReferenceValue = guide.gameObject;
            serializedAnimator.FindProperty("closedMouthModel").objectReferenceValue = closedModel;
            serializedAnimator.FindProperty("mouthSwitchInterval").floatValue = 0.2f;
            serializedAnimator.ApplyModifiedPropertiesWithoutUndo();
            mouthAnimator.ResetToClosedMouth();

            EditorUtility.SetDirty(guide.gameObject);
            EditorUtility.SetDirty(mouthAnimator);
            EditorSceneManager.MarkSceneDirty(historyScene);
            EditorSceneManager.SaveScene(historyScene);

            Debug.Log("Configured the History NPC open/closed mouth animation.", mouthAnimator);
        }
        finally
        {
            if (openedTemporarily && historyScene.IsValid() && historyScene.isLoaded)
                EditorSceneManager.CloseScene(historyScene, true);
        }
    }

    private static HistoryTourNpcGuide FindGuide(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            HistoryTourNpcGuide guide = root.GetComponentInChildren<HistoryTourNpcGuide>(true);
            if (guide != null)
                return guide;
        }

        return null;
    }

    private static void MatchClosedModelToOpenModel(GameObject openModel, GameObject closedModel)
    {
        Renderer[] openRenderers = GetRenderers(openModel, closedModel);
        Renderer[] closedRenderers = GetRenderers(closedModel, null);
        if (openRenderers.Length == 0 || closedRenderers.Length == 0)
        {
            Debug.LogWarning("NPC mouth setup could not compare the two models because a renderer is missing.");
            return;
        }

        Undo.RecordObject(closedModel.transform, "Match closed-mouth NPC size");
        closedModel.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        closedModel.transform.localScale = Vector3.one;

        if (TryGetCombinedBounds(openRenderers, out Bounds openBounds) &&
            TryGetCombinedBounds(closedRenderers, out Bounds closedBounds))
        {
            float openHeight = openBounds.size.y;
            float closedHeight = closedBounds.size.y;
            if (openHeight > 0.0001f && closedHeight > 0.0001f)
            {
                float uniformScale = openHeight / closedHeight;
                closedModel.transform.localScale = Vector3.one * uniformScale;

                TryGetCombinedBounds(closedRenderers, out closedBounds);
                closedModel.transform.position += openBounds.center - closedBounds.center;
            }
        }

        CopyMatchingMaterials(openRenderers, closedRenderers);
        ApplyBlackClosedMouthMaterial(closedRenderers);
        PrefabUtility.RecordPrefabInstancePropertyModifications(closedModel.transform);
    }

    private static Renderer[] GetRenderers(GameObject model, GameObject excludedChild)
    {
        if (model == null)
            return System.Array.Empty<Renderer>();

        Renderer[] candidates = model.GetComponentsInChildren<Renderer>(true);
        if (excludedChild == null)
            return candidates;

        System.Collections.Generic.List<Renderer> result = new(candidates.Length);
        foreach (Renderer candidate in candidates)
        {
            if (candidate != null && !candidate.transform.IsChildOf(excludedChild.transform))
                result.Add(candidate);
        }
        return result.ToArray();
    }

    private static bool TryGetCombinedBounds(Renderer[] renderers, out Bounds combinedBounds)
    {
        combinedBounds = default;
        bool hasBounds = false;
        foreach (Renderer modelRenderer in renderers)
        {
            if (modelRenderer == null)
                continue;

            if (!hasBounds)
            {
                combinedBounds = modelRenderer.bounds;
                hasBounds = true;
            }
            else
            {
                combinedBounds.Encapsulate(modelRenderer.bounds);
            }
        }
        return hasBounds;
    }

    private static void CopyMatchingMaterials(Renderer[] openRenderers, Renderer[] closedRenderers)
    {
        for (int closedIndex = 0; closedIndex < closedRenderers.Length; closedIndex++)
        {
            Renderer closedRenderer = closedRenderers[closedIndex];
            if (closedRenderer == null)
                continue;

            Renderer matchingOpenRenderer = null;
            foreach (Renderer openRenderer in openRenderers)
            {
                if (openRenderer != null &&
                    openRenderer.GetType() == closedRenderer.GetType() &&
                    openRenderer.name == closedRenderer.name)
                {
                    matchingOpenRenderer = openRenderer;
                    break;
                }
            }

            if (matchingOpenRenderer == null && closedIndex < openRenderers.Length)
                matchingOpenRenderer = openRenderers[closedIndex];
            if (matchingOpenRenderer == null)
                continue;

            Undo.RecordObject(closedRenderer, "Match closed-mouth NPC materials");
            closedRenderer.sharedMaterials = matchingOpenRenderer.sharedMaterials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(closedRenderer);
        }
    }

    private static void ApplyBlackClosedMouthMaterial(Renderer[] closedRenderers)
    {
        Material blackMouthMaterial = GetOrCreateBlackMouthMaterial();
        if (blackMouthMaterial == null)
            return;

        bool applied = false;
        foreach (Renderer closedRenderer in closedRenderers)
        {
            if (closedRenderer == null)
                continue;

            Material[] materials = closedRenderer.sharedMaterials;
            bool rendererIsMouth = IsMouthName(closedRenderer.name);
            bool rendererChanged = false;

            for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                Material currentMaterial = materials[materialIndex];
                if (!rendererIsMouth &&
                    (currentMaterial == null || !IsMouthName(currentMaterial.name)))
                {
                    continue;
                }

                materials[materialIndex] = blackMouthMaterial;
                rendererChanged = true;
                applied = true;
            }

            if (!rendererChanged)
                continue;

            Undo.RecordObject(closedRenderer, "Make closed NPC mouth black");
            closedRenderer.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(closedRenderer);
        }

        if (!applied)
            Debug.LogWarning("NPC mouth setup did not find a closed-state renderer or material named lip/mouth.");
    }

    private static Material GetOrCreateBlackMouthMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(ClosedMouthMaterialPath);
        if (material != null)
            return material;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (shader == null)
        {
            Debug.LogError("NPC mouth setup could not find a compatible Lit shader.");
            return null;
        }

        material = new Material(shader)
        {
            name = "NPC Closed Mouth Black",
            color = Color.black
        };
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", Color.black);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.1f);

        AssetDatabase.CreateAsset(material, ClosedMouthMaterialPath);
        AssetDatabase.SaveAssets();
        return material;
    }

    private static bool IsMouthName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string lowerName = value.ToLowerInvariant();
        return lowerName.Contains("mouth") || lowerName.Contains("lip");
    }
}
