using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class BondingBlueprintAnchorEditor
{
    private const string Menu = "MariSole/Workshop/Create or Select Bonding Blueprint Anchor";
    private const string PrepareMenu = "MariSole/Prepare Derby Bonding Test";
    private const string DerbyAsset = "Assets/Resources/ShoeDefinitions/Derby Shoe.asset";

    static BondingBlueprintAnchorEditor()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (change != PlayModeStateChange.ExitingEditMode && change != PlayModeStateChange.EnteredEditMode)
                return;
            foreach (var author in Object.FindObjectsByType<BondingBlueprintAuthoring>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (change == PlayModeStateChange.ExitingEditMode) author.ClearEditorPreview();
                else author.QueuePreview();
        };
    }

    [MenuItem(Menu, true)]
    [MenuItem(PrepareMenu, true)]
    private static bool CanCreate() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        SceneManager.GetActiveScene().name == "Workshop Module";

    [MenuItem(Menu)]
    private static void CreateOrSelect()
    {
        BondingBlueprintAuthoring author = EnsureAuthoring();
        if (author == null) return;
        Selection.activeGameObject = author.gameObject;
        EditorGUIUtility.PingObject(author.gameObject);
    }

    [MenuItem(PrepareMenu)]
    private static void PrepareDerbyBondingTest()
    {
        BondingBlueprintAuthoring author = EnsureAuthoring();
        if (author == null) return;
        var scene = author.gameObject.scene;
        WorkshopBondingTestMode test = Object.FindObjectsByType<WorkshopBondingTestMode>(
                FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.gameObject.scene == scene && t.isActiveAndEnabled);
        if (test == null)
        {
            Debug.LogWarning("No active Workshop Bonding Test Mode object was found in the scene.");
            return;
        }
        var settings = new SerializedObject(test);
        settings.FindProperty("startAtBonding").boolValue = true;
        settings.FindProperty("shoeId").stringValue = "derby";
        if (settings.ApplyModifiedProperties()) EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = author.gameObject;
        EditorGUIUtility.PingObject(author.gameObject);
        Debug.Log("[Bonding Blueprint] Editable sheet ready. Direct Workshop Play starts Derby Bonding at the snapped GluingTable tray zone. Save the scene to keep these authoring changes.", author);
    }

    private static BondingBlueprintAuthoring EnsureAuthoring()
    {
        Scene scene = SceneManager.GetActiveScene();
        Transform surface = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.gameObject.scene == scene && t.name == "Gluing Work Surface");
        if (surface == null)
        {
            Debug.LogWarning("No Gluing Work Surface was found in the Workshop scene.");
            return null;
        }
        Transform anchor = surface.Find(BondingBlueprintSheet.AnchorName);
        if (anchor == null)
        {
            GameObject created = new(BondingBlueprintSheet.AnchorName);
            Undo.RegisterCreatedObjectUndo(created, "Add bonding blueprint anchor");
            Undo.SetTransformParent(created.transform, surface, "Parent bonding blueprint anchor");
            created.transform.SetLocalPositionAndRotation(
                BondingBlueprintSheet.DefaultOffset, BondingBlueprintSheet.FlatRotation);
            Physics.SyncTransforms();
            BondingBlueprintSheet.RestOnTabletop(surface, created.transform);
            EditorSceneManager.MarkSceneDirty(scene);
            anchor = created.transform;
        }
        BondingBlueprintAuthoring author = anchor.GetComponent<BondingBlueprintAuthoring>();
        if (author == null) author = Undo.AddComponent<BondingBlueprintAuthoring>(anchor.gameObject);
        var settings = new SerializedObject(author);
        SerializedProperty shoe = settings.FindProperty("previewShoe");
        if (shoe.objectReferenceValue == null)
            shoe.objectReferenceValue = AssetDatabase.LoadAssetAtPath<ShoeDefinition>(DerbyAsset);
        if (settings.ApplyModifiedProperties()) EditorSceneManager.MarkSceneDirty(scene);
        author.QueuePreview();
        return author;
    }
}
