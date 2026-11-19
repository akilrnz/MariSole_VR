using UnityEngine;
using System.Collections.Generic;

/// <summary>Creates one persistent checklist view per authored station board.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class WorkshopStationChecklistSet : MonoBehaviour
{
    [SerializeField] private GameObject checklistTemplate;
    private const string GroupName = "Station Checklists";

    private void OnEnable() => EnsurePanels();

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    private static void ScheduleOpenWorkshopRefresh()
    {
        UnityEditor.EditorApplication.delayCall += RefreshOpenWorkshopScene;
    }

    private static void RefreshOpenWorkshopScene()
    {
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        UnityEngine.SceneManagement.Scene scene =
            UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (!scene.IsValid() ||
            !scene.name.Equals("Workshop Module", System.StringComparison.OrdinalIgnoreCase))
            return;
        WorkshopStationChecklistSet set = FindFirstObjectByType<WorkshopStationChecklistSet>(
            FindObjectsInactive.Include);
        if (set == null)
            return;
        set.EnsurePanels();
        UnityEditor.EditorUtility.SetDirty(set);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        // Leave saving to the user; script reloads must not save unrelated scene edits.
    }
#endif

    public static void EnsureIn(Transform authoringRoot)
    {
        WorkshopStationChecklistSet set = authoringRoot.GetComponent<WorkshopStationChecklistSet>() ??
            authoringRoot.gameObject.AddComponent<WorkshopStationChecklistSet>();
        set.EnsurePanels();
    }

    [ContextMenu("Create Or Refresh Station Checklists")]
    public void EnsurePanels()
    {
        if (checklistTemplate == null)
            checklistTemplate = transform.Find("Module Checklist Panel")?.gameObject;
        if (checklistTemplate == null) return;

        // Keep the former global checklist only as an invisible style template.
        // Its old CHECKBOARD mount must never remain visible or active.
        checklistTemplate.SetActive(false);
        WorkshopChecklistBoardMount oldMount = checklistTemplate.GetComponent<WorkshopChecklistBoardMount>();
        if (oldMount != null) oldMount.enabled = false;

        Transform group = transform.Find(GroupName);
        if (group == null)
        {
            group = new GameObject(GroupName).transform;
            group.SetParent(transform, false);
        }
        HashSet<string> expectedPanels = new();
        foreach (WorkshopStationChecklistDefinition definition in WorkshopStationChecklistDefinition.Stations)
        {
            string panelName = "Checklist - " + definition.Title;
            expectedPanels.Add(panelName);
            Transform existing = group.Find(panelName);
            GameObject panel;
            if (existing != null) panel = existing.gameObject;
            else
            {
                panel = WorkshopPanelCloneUtility.CloneDisplay(checklistTemplate, group, panelName);
                panel.name = panelName;
            }
            WorkshopStationChecklist display = panel.GetComponent<WorkshopStationChecklist>() ??
                panel.AddComponent<WorkshopStationChecklist>();
            display.Configure(definition);
            panel.SetActive(true);
        }

        // Older layouts used one combined Pattern & Cutting checklist. Keep
        // obsolete scene objects only as inactive recovery data so they cannot
        // overlap the new Tracing and Cutting views.
        foreach (Transform child in group)
            if (!expectedPanels.Contains(child.name))
                child.gameObject.SetActive(false);
    }
}
