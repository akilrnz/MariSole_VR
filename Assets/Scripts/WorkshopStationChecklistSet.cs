using UnityEngine;

/// <summary>Creates one persistent checklist view per authored station board.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class WorkshopStationChecklistSet : MonoBehaviour
{
    [SerializeField] private GameObject checklistTemplate;
    private const string GroupName = "Station Checklists";

    private void OnEnable() => EnsurePanels();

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
        foreach (WorkshopStationChecklistDefinition definition in WorkshopStationChecklistDefinition.Stations)
        {
            string panelName = "Checklist - " + definition.Title;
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
    }
}
