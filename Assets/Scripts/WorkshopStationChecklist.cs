using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A station-owned view of the shared, validated workshop progress.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class WorkshopStationChecklist : MonoBehaviour
{
    [SerializeField] private string stationTitle;
    [SerializeField] private string boardName;
    [SerializeField] private WorkshopProcess[] processes = Array.Empty<WorkshopProcess>();
    private TMP_Text heading;
    private readonly Transform[] rows = new Transform[10];
    private readonly TMP_Text[] labels = new TMP_Text[10];
    private readonly Image[] states = new Image[10];
    private WorkshopChecklistBoardMount mount;
    private Canvas stationCanvas;
    private float nextRefresh;
    private bool cached;

    public void Configure(WorkshopStationChecklistDefinition definition)
    {
        stationTitle = definition.Title;
        boardName = definition.BoardName;
        processes = new WorkshopProcess[definition.Processes.Count];
        for (int i = 0; i < processes.Length; i++) processes[i] = definition.Processes[i];
        CacheReferences();
        mount.Configure(boardName);
        RefreshContent();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (!string.IsNullOrWhiteSpace(boardName)) mount.Configure(boardName);
        RefreshContent();
    }

    private void CacheReferences()
    {
        if (cached) return;
        heading = transform.Find("Checklist Title")?.GetComponent<TMP_Text>();
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] = transform.Find($"Checklist Step {i + 1}");
            if (rows[i] == null) continue;
            labels[i] = rows[i].Find("Label")?.GetComponent<TMP_Text>();
            states[i] = rows[i].Find("State")?.GetComponent<Image>();
        }
        mount = GetComponent<WorkshopChecklistBoardMount>() ?? gameObject.AddComponent<WorkshopChecklistBoardMount>();
        stationCanvas = GetComponent<Canvas>();
        cached = true;
    }

    private void LateUpdate()
    {
        if (Time.realtimeSinceStartup < nextRefresh) return;
        nextRefresh = Time.realtimeSinceStartup + 0.15f;
        RefreshContent();
    }

    private void RefreshContent()
    {
        CacheReferences();
        WorkshopChecklistProgress progress = Application.isPlaying && WorkshopEditablePanels.Instance != null
            ? WorkshopEditablePanels.Instance.ChecklistProgress : null;
        WorkshopProcess current = Application.isPlaying && WorkshopSessionManager.Instance != null
            ? WorkshopSessionManager.Instance.CurrentProcess : WorkshopProcess.ShoeSelection;
        bool isCurrentModule = false;
        foreach (WorkshopProcess process in processes)
            if (process == current) { isCurrentModule = true; break; }
        // In Edit Mode every authored checklist stays visible so its layout,
        // wording, colors, and images can be edited directly in the scene.
        // At runtime each physical board still shows only the current module.
        if (stationCanvas != null)
            stationCanvas.enabled = Application.isPlaying
                ? isCurrentModule && WorkshopGuidanceMode.IsGuided
                : true;
        int rowIndex = 0, completedCount = 0;
        bool changed = false;
        foreach (WorkshopProcess process in processes)
        {
            var steps = WorkshopChecklistProgress.GetSteps(process, Application.isPlaying &&
                WorkshopChecklistProgress.UsesDerbyLastingChecklist(WorkshopSessionManager.Instance));
            int next = progress != null ? progress.NextStep(process) : 0;
            bool moduleDone = progress != null && progress.IsModuleComplete(process);
            for (int step = 0; step < steps.Count && rowIndex < rows.Length; step++, rowIndex++)
            {
                bool completed = moduleDone || step < next;
                bool active = !completed && current == process && step == next;
                if (completed) completedCount++;
                if (rows[rowIndex] == null) continue;
                if (!rows[rowIndex].gameObject.activeSelf) { rows[rowIndex].gameObject.SetActive(true); changed = true; }
                string section = processes.Length > 1 ? (process == WorkshopProcess.PatternMaking ? "Tracing: " : "Cutting: ") : "";
                string text = (completed ? "[x]  " : active ? ">  " : "[ ]  ") + section + steps[step];
                if (labels[rowIndex] != null && labels[rowIndex].text != text) { labels[rowIndex].text = text; changed = true; }
                Color color = completed ? new Color(0.18f, 0.84f, 0.43f, 1f)
                    : active ? new Color(1f, 0.76f, 0.16f, 1f) : new Color(0.35f, 0.40f, 0.42f, 1f);
                if (states[rowIndex] != null && states[rowIndex].color != color) { states[rowIndex].color = color; changed = true; }
            }
        }
        string title = stationTitle + "\nCHECKLIST  " + completedCount + " / " + rowIndex;
        if (heading != null && heading.text != title) { heading.text = title; changed = true; }
        for (int i = rowIndex; i < rows.Length; i++)
            if (rows[i] != null && rows[i].gameObject.activeSelf) { rows[i].gameObject.SetActive(false); changed = true; }
        if (changed)
        {
            GetComponent<WorkshopFlexiblePanel>()?.RefreshLayout();
            mount.RefreshPlacement();
        }
    }
}
