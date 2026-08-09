using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class WorkshopEventRecord
{
    public float elapsedSeconds;
    public string eventType;
    public string details;
    public WorkshopProcess process;
}

public class WorkshopEventLogger : MonoBehaviour
{
    [SerializeField] private List<WorkshopEventRecord> records = new();

    public IReadOnlyList<WorkshopEventRecord> Records => records;
    public event Action<WorkshopEventRecord> EventRecorded;

    public void Record(
        string eventType,
        string details,
        WorkshopProcess process
    )
    {
        WorkshopEventRecord record = new()
        {
            elapsedSeconds = Time.timeSinceLevelLoad,
            eventType = eventType,
            details = details,
            process = process
        };

        records.Add(record);
        EventRecorded?.Invoke(record);
        Debug.Log(
            $"[Workshop:{record.elapsedSeconds:0.0}s] " +
            $"[{process}] {eventType}: {details}"
        );
    }
}
