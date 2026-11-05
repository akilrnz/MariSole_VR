#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class WorkshopSewingReworkSetup
{
    [MenuItem("Tools/MariSole/Setup Workshop Sewing Rework")]
    public static void Setup()
    {
        Transform station = FindTransform("StitchingTable");
        Transform mark = FindExactChild(station, "SewingMarkPlane");
        Transform matte = FindExactChild(station, "SewingMat");
        if (station == null)
        {
            Debug.LogError(
                "StitchingTable was not found. Restore your authored StitchingTable group first; " +
                "this setup will not generate or replace its 3D assets.");
            return;
        }
        Transform needle = FindExactChild(station, "Needle");
        Transform spool = FindExactChild(station, "Spool");
        Transform pin = FindExactChild(station, "SpoolPin");
        Transform container = FindExactChild(station, "SpoolThreadContainer");
        Transform spoolDesign = FindExactChild(container, "SpoolDesign");
        Transform thread = FindExactChild(station, "Thread");
        if (mark == null || matte == null || needle == null || spool == null || pin == null ||
            container == null || spoolDesign == null || thread == null)
        {
            Debug.LogError(
                "StitchingTable is incomplete. Expected authored objects: SewingMarkPlane, SpoolPin, " +
                "Spool, SpoolThreadContainer/SpoolDesign, Thread, Needle, and SewingMat. " +
                "No placeholder assets were created.", station);
            return;
        }

        Rigidbody spoolBody = spool.GetComponent<Rigidbody>();
        if (spoolBody == null) spoolBody = spool.gameObject.AddComponent<Rigidbody>();
        spoolBody.useGravity = false;
        spoolBody.isKinematic = true;
        var spoolGrab = spool.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (spoolGrab == null)
            spoolGrab = spool.gameObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        spoolGrab.movementType = UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable.MovementType.Kinematic;
        spoolGrab.throwOnDetach = false;
        spoolGrab.useDynamicAttach = true;

        SewingStationPreparation preparation = station.GetComponent<SewingStationPreparation>();
        if (preparation == null) preparation = station.gameObject.AddComponent<SewingStationPreparation>();
        preparation.Configure(container, spool, pin, thread.gameObject, needle, spoolDesign);

        GameObject testRoot = FindOrCreateRoot("Workshop Stitching Test Mode");
        WorkshopStitchingTestMode testMode = testRoot.GetComponent<WorkshopStitchingTestMode>();
        if (testMode == null) testMode = testRoot.AddComponent<WorkshopStitchingTestMode>();
        Transform spawn = GetOrCreateChild(testRoot.transform, "BondedUpperStart");
        spawn.SetPositionAndRotation(
            mark.position + mark.forward * 0.42f + mark.right * 0.28f + Vector3.up * 0.92f,
            Quaternion.Euler(0f, mark.eulerAngles.y, 0f));
        SerializedObject serialized = new(testMode);
        serialized.FindProperty("startAtStitching").boolValue = true;
        serialized.FindProperty("shoeId").stringValue = "oxford";
        serialized.FindProperty("sewingMarkplane").objectReferenceValue = mark;
        serialized.FindProperty("bondedUpperSpawnPoint").objectReferenceValue = spawn;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Selection.activeGameObject = testRoot;
        Debug.Log("Workshop sewing rework connected only to authored StitchingTable assets; SewComponents remains design-only.");
    }

    private static GameObject FindOrCreateRoot(string name)
    {
        Transform existing = FindTransform(name);
        return existing != null ? existing.gameObject : new GameObject(name);
    }

    private static Transform GetOrCreateChild(Transform parent, string name)
    {
        Transform child = parent.Find(name);
        if (child != null) return child;
        GameObject created = new(name);
        created.transform.SetParent(parent, false);
        return created.transform;
    }

    private static Transform FindTransform(string name)
    {
        foreach (Transform transform in Resources.FindObjectsOfTypeAll<Transform>())
            if (transform.gameObject.scene.IsValid() && string.Equals(transform.name, name, StringComparison.OrdinalIgnoreCase))
                return transform;
        return null;
    }

    private static Transform FindExactChild(Transform root, string childName)
    {
        if (root == null) return null;
        foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            if (string.Equals(transform.name, childName, StringComparison.OrdinalIgnoreCase)) return transform;
        return null;
    }
}
#endif
