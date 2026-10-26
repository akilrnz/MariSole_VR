using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Installs the four core post-tour clickable exhibits.</summary>
public static class HistoryExhibitFactSetup
{
    private const string HistoryScenePath = "Assets/Scenes/History Module.unity";

    private readonly struct ExhibitDefinition
    {
        public ExhibitDefinition(string objectName, string title, string fact)
        {
            ObjectName = objectName;
            Title = title;
            Fact = fact;
        }

        public string ObjectName { get; }
        public string Title { get; }
        public string Fact { get; }
    }

    private static readonly ExhibitDefinition[] Exhibits =
    {
        new(
            "ALTAR OF PORTRAITS",
            "Altar of Portraits",
            "This display honors pioneers of Marikina's shoemaking industry. Don Laureano “Kapitan Moy” Guevara established the first shoe workshop in Marikina in 1887, while skilled makers such as Tiburcio Eustaquio helped improve shoe patterns and measurements."),
        new(
            "SHOE RACKS",
            "Marikina Shoe Racks",
            "Marikina footwear became known for durable construction, careful craftsmanship, comfortable fit, and designs made for individual customers. These qualities helped establish Marikina as the Shoe Capital of the Philippines."),
        new(
            "TOOLS",
            "Traditional Shoemaking Tools",
            "Shoemakers use specialized tools at every stage: tailor's chalk marks patterns, heavy-duty scissors cut upper pieces, the shoe last provides the foot-shaped form, and hammers help shape and assemble the shoe."),
        new(
            "Marikina Giant Shoe",
            "Marikina Giant Shoe",
            "The Marikina Giant Shoes showcase the city's shoemaking skill and were recognized by Guinness World Records in 2002. Their enormous scale celebrates Marikina's identity as the Shoe Capital of the Philippines.")
    };

    [InitializeOnLoadMethod]
    private static void ScheduleSetup() => EditorApplication.delayCall += SetupIfNeeded;

    [MenuItem("MariSole/History/Setup Clickable Exhibit Facts")]
    public static void SetupIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene scene = SceneManager.GetSceneByPath(HistoryScenePath);
        bool openedTemporarily = !scene.IsValid() || !scene.isLoaded;
        if (openedTemporarily)
            scene = EditorSceneManager.OpenScene(HistoryScenePath, OpenSceneMode.Additive);

        bool changed = false;
        try
        {
            foreach (ExhibitDefinition definition in Exhibits)
            {
                GameObject exhibit = FindByName(scene, definition.ObjectName);
                if (exhibit == null)
                {
                    Debug.LogWarning($"Clickable exhibit setup could not find '{definition.ObjectName}'.");
                    continue;
                }

                EnsureCollider(exhibit, ref changed);
                HistoryExhibitFact fact = exhibit.GetComponent<HistoryExhibitFact>();
                if (fact == null)
                {
                    fact = Undo.AddComponent<HistoryExhibitFact>(exhibit);
                    changed = true;
                }

                SerializedObject serializedFact = new(fact);
                SerializedProperty title = serializedFact.FindProperty("factTitle");
                SerializedProperty body = serializedFact.FindProperty("factText");
                if (title.stringValue != definition.Title || body.stringValue != definition.Fact)
                {
                    title.stringValue = definition.Title;
                    body.stringValue = definition.Fact;
                    serializedFact.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(fact);
                    changed = true;
                }
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("Configured four post-tour clickable History exhibits.");
            }
        }
        finally
        {
            if (openedTemporarily && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static GameObject FindByName(Scene scene, string objectName)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name.Equals(objectName, StringComparison.OrdinalIgnoreCase))
                    return candidate.gameObject;
            }
        }
        return null;
    }

    private static void EnsureCollider(GameObject exhibit, ref bool changed)
    {
        if (exhibit.GetComponentInChildren<Collider>(true) != null)
            return;

        Renderer[] renderers = exhibit.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            Debug.LogWarning($"Clickable exhibit '{exhibit.name}' has no renderer for automatic collider sizing.");
            return;
        }

        Bounds localBounds = CalculateLocalBounds(exhibit.transform, renderers);
        BoxCollider collider = Undo.AddComponent<BoxCollider>(exhibit);
        collider.center = localBounds.center;
        collider.size = localBounds.size;
        changed = true;
    }

    private static Bounds CalculateLocalBounds(Transform root, Renderer[] renderers)
    {
        bool initialized = false;
        Bounds result = default;
        foreach (Renderer modelRenderer in renderers)
        {
            Bounds bounds = modelRenderer.bounds;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                Vector3 worldCorner = new(
                    x == 0 ? min.x : max.x,
                    y == 0 ? min.y : max.y,
                    z == 0 ? min.z : max.z);
                Vector3 localCorner = root.InverseTransformPoint(worldCorner);
                if (!initialized)
                {
                    result = new Bounds(localCorner, Vector3.zero);
                    initialized = true;
                }
                else
                {
                    result.Encapsulate(localCorner);
                }
            }
        }
        return result;
    }
}
