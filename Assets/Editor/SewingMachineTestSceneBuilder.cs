using System;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;

public static class SewingMachineTestSceneBuilder
{
    public const string SourceScenePath = "Assets/Scenes/Workshop Module.unity";
    public const string TestScenePath = "Assets/Scenes/Sewing Machine Testing.unity";

    [MenuItem("MariSole/Workshop/Build Sewing Machine Test Scene")]
    public static void BuildScene()
    {
        Scene originalActiveScene = SceneManager.GetActiveScene();
        Scene sourceScene = EditorSceneManager.OpenScene(
            SourceScenePath,
            OpenSceneMode.Additive);

        try
        {
            Transform[] sourceTransforms = sourceScene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .ToArray();

            Transform sourceMachine = FindExact(sourceTransforms, "sewingmachineModule");
            Transform sourceWorkpiece = FindNormalized(sourceTransforms, "FinishedStitchforTesting");
            XROrigin sourceOrigin = sourceScene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<XROrigin>(true))
                .FirstOrDefault();
            XRInteractionManager sourceInteractionManager = sourceScene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<XRInteractionManager>(true))
                .FirstOrDefault();

            if (sourceMachine == null || sourceWorkpiece == null || sourceOrigin == null)
            {
                throw new InvalidOperationException(
                    "Workshop Module must contain sewingmachineModule, " +
                    "FinishedStitchforTesting, and an XROrigin.");
            }

            Scene testScene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Additive);
            SceneManager.SetActiveScene(testScene);

            GameObject machine = CloneIntoScene(sourceMachine.gameObject, testScene);
            machine.name = "sewingmachineModule";

            GameObject workpiece = CloneIntoScene(sourceWorkpiece.gameObject, testScene);
            workpiece.name = "FinishedStitchforTesting";
            workpiece.SetActive(true);

            GameObject player = CloneIntoScene(sourceOrigin.transform.root.gameObject, testScene);
            player.name = "VR PLAYER";
            XROrigin playerOrigin = player.GetComponentInChildren<XROrigin>(true);

            if (sourceInteractionManager != null)
            {
                GameObject interactionManager = CloneIntoScene(
                    sourceInteractionManager.transform.root.gameObject,
                    testScene);
                interactionManager.name = "XR Interaction Manager";
                interactionManager.SetActive(true);
            }
            else
            {
                new GameObject(
                    "XR Interaction Manager",
                    typeof(XRInteractionManager));
            }

            Transform playerMark = machine.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(candidate =>
                    candidate.name.Equals("SewingMarkplane", StringComparison.OrdinalIgnoreCase));
            if (playerMark == null)
                throw new InvalidOperationException("The cloned sewing machine has no SewingMarkplane.");

            PositionPlayer(playerOrigin, playerMark);
            CreateTestTrayAndPositionWorkpiece(workpiece, playerMark);
            CreateFloor(machine.transform.position.y - 0.046f);
            CreateLighting();

            GameObject managerObject = new("Sewing Machine Test System");
            SewingWorkflowManager workflow = managerObject.AddComponent<SewingWorkflowManager>();
            SewingMachineTestBootstrap bootstrap =
                managerObject.AddComponent<SewingMachineTestBootstrap>();
            SerializedObject serializedBootstrap = new(bootstrap);
            serializedBootstrap.FindProperty("testWorkpiece").objectReferenceValue = workpiece;
            serializedBootstrap.FindProperty("playerOrigin").objectReferenceValue = playerOrigin;
            serializedBootstrap.FindProperty("automaticallyEnterStation").boolValue = true;
            serializedBootstrap.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(workflow);
            EditorUtility.SetDirty(bootstrap);

            EditorSceneManager.MarkSceneDirty(testScene);
            EditorSceneManager.SaveScene(testScene, TestScenePath);
            AddToBuildSettings(TestScenePath);

            EditorSceneManager.CloseScene(sourceScene, true);
            EditorSceneManager.CloseScene(originalActiveScene, true);
            SceneManager.SetActiveScene(testScene);
            Selection.activeGameObject = managerObject;
            Debug.Log($"Created standalone stitching scene at {TestScenePath}.", managerObject);
        }
        catch
        {
            if (sourceScene.IsValid() && sourceScene.isLoaded)
                EditorSceneManager.CloseScene(sourceScene, true);
            if (originalActiveScene.IsValid() && originalActiveScene.isLoaded)
                SceneManager.SetActiveScene(originalActiveScene);
            throw;
        }
    }

    private static Transform FindExact(Transform[] transforms, string name) =>
        transforms.FirstOrDefault(candidate =>
            candidate.name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static Transform FindNormalized(Transform[] transforms, string name)
    {
        string normalizedTarget = Normalize(name);
        return transforms.FirstOrDefault(candidate =>
            Normalize(candidate.name) == normalizedTarget);
    }

    private static string Normalize(string value) =>
        value.Replace(" ", string.Empty)
            .Replace("_", string.Empty)
            .Replace("-", string.Empty)
            .ToLowerInvariant();

    private static GameObject CloneIntoScene(GameObject source, Scene scene)
    {
        Vector3 worldPosition = source.transform.position;
        Quaternion worldRotation = source.transform.rotation;
        Vector3 worldScale = source.transform.lossyScale;
        GameObject clone = UnityEngine.Object.Instantiate(source);
        clone.name = source.name;
        clone.transform.SetParent(null, true);
        SceneManager.MoveGameObjectToScene(clone, scene);
        clone.transform.SetPositionAndRotation(worldPosition, worldRotation);
        clone.transform.localScale = worldScale;
        return clone;
    }

    private static void PositionPlayer(XROrigin origin, Transform playerMark)
    {
        if (origin == null)
            return;

        Transform root = origin.transform;
        root.SetPositionAndRotation(
            playerMark.position,
            Quaternion.Euler(0f, playerMark.eulerAngles.y, 0f));
    }

    private static void CreateTestTrayAndPositionWorkpiece(
        GameObject workpiece,
        Transform playerMark)
    {
        Vector3 right = Vector3.ProjectOnPlane(playerMark.right, Vector3.up).normalized;
        Vector3 forward = Vector3.ProjectOnPlane(playerMark.forward, Vector3.up).normalized;
        Vector3 trayPosition = playerMark.position + right * 0.62f + forward * 0.12f;
        trayPosition.y += 0.70f;

        GameObject tray = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tray.name = "Test Workpiece Tray";
        tray.transform.SetPositionAndRotation(
            trayPosition,
            Quaternion.Euler(0f, playerMark.eulerAngles.y, 0f));
        tray.transform.localScale = new Vector3(0.65f, 0.04f, 0.48f);
        tray.GetComponent<Renderer>().sharedMaterial = CreateRuntimeColoredMaterial(
            "Test Tray Material",
            new Color(0.16f, 0.12f, 0.08f));

        Bounds bounds = GetRendererBounds(workpiece.transform);
        workpiece.transform.rotation = Quaternion.Euler(0f, playerMark.eulerAngles.y, 0f);
        bounds = GetRendererBounds(workpiece.transform);
        workpiece.transform.position +=
            trayPosition + Vector3.up * 0.025f -
            new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }

    private static Bounds GetRendererBounds(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true)
            .Where(renderer =>
                renderer.enabled &&
                renderer.name.IndexOf("StitchPoint", StringComparison.OrdinalIgnoreCase) < 0)
            .ToArray();
        if (renderers.Length == 0)
            return new Bounds(root.position, Vector3.one * 0.2f);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static void CreateFloor(float surfaceY)
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Sewing Test Floor";
        floor.transform.position = new Vector3(3.35f, surfaceY - 0.05f, -22.1f);
        floor.transform.localScale = new Vector3(7f, 0.1f, 7f);
        floor.GetComponent<Renderer>().sharedMaterial = CreateRuntimeColoredMaterial(
            "Sewing Test Floor Material",
            new Color(0.22f, 0.20f, 0.18f));
    }

    private static void CreateLighting()
    {
        GameObject lightObject = new("Directional Light", typeof(Light));
        Light light = lightObject.GetComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        lightObject.transform.rotation = Quaternion.Euler(50f, 330f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.65f);
        RenderSettings.ambientEquatorColor = new Color(0.32f, 0.30f, 0.28f);
        RenderSettings.ambientGroundColor = new Color(0.12f, 0.11f, 0.10f);
    }

    private static Material CreateRuntimeColoredMaterial(string name, Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ??
                        Shader.Find("Standard");
        Material material = new(shader)
        {
            name = name,
            color = color
        };
        return material;
    }

    private static void AddToBuildSettings(string scenePath)
    {
        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
        if (scenes.Any(scene => scene.path == scenePath))
            return;

        EditorBuildSettings.scenes = scenes
            .Concat(new[] { new EditorBuildSettingsScene(scenePath, true) })
            .ToArray();
    }
}
