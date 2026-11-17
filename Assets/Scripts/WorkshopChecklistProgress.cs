using System;
using System.Collections.Generic;

/// <summary>
/// Checklist state derived only from successful workflow events. Guide text is
/// deliberately excluded so edited instructions cannot mark actions complete.
/// </summary>
public sealed class WorkshopChecklistProgress
{
    private readonly Dictionary<WorkshopProcess, int> nextSteps = new();
    private readonly HashSet<WorkshopProcess> completedModules = new();

    public static readonly WorkshopProcess[] ProductionStages =
    {
        WorkshopProcess.PatternMaking, WorkshopProcess.Cutting,
        WorkshopProcess.BondingAndGluing, WorkshopProcess.Stitching,
        WorkshopProcess.Lasting, WorkshopProcess.FinishingAndBoxing
    };

    private static readonly Dictionary<WorkshopProcess, IReadOnlyList<string>> labels = new();

    public static IReadOnlyList<string> GetSteps(WorkshopProcess process)
    {
        if (!labels.TryGetValue(process, out IReadOnlyList<string> steps))
        {
            steps = Array.AsReadOnly(BuildSteps(process));
            labels.Add(process, steps);
        }
        return steps;
    }

    private static string[] BuildSteps(WorkshopProcess process) => process switch
    {
        WorkshopProcess.ShoeSelection => new[] { "Choose a shoe model" },
        WorkshopProcess.PatternMaking => new[]
        {
            "Place the leather", "Get the chalk", "Trace all patterns"
        },
        WorkshopProcess.Cutting => new[]
        {
            "Get the scissors", "Cut all pattern outlines", "Review the cutting score",
            "Collect all cut pieces", "Deliver the tray to the gluing table"
        },
        WorkshopProcess.BondingAndGluing => new[]
        {
            "Place the pattern pieces in order", "Apply Rugby to all required glue zones",
            "Assemble the glued upper"
        },
        WorkshopProcess.Stitching => new[]
        {
            "Place the upper at the sewing station", "Install the thread spool",
            "Pass the first seam", "Pass the second seam", "Pass the vertical seam",
            "Release the completed stitched upper"
        },
        WorkshopProcess.Lasting => new[]
        {
            "Fit the upper and place it on the stand", "Place the midsole", "Apply lasting adhesive",
            "Stretch all upper points", "Place and hammer all nails", "Dry the lasted shoe",
            "Remove all holding nails", "Remove the shoe from the last",
            "Apply outsole adhesive", "Attach the outsole"
        },
        WorkshopProcess.FinishingAndBoxing => new[]
        {
            "Place the shoe at the finishing station", "Clean every shoe section",
            "Open the polish container", "Apply and buff every polish section",
            "Attach the insole", "Park the finished shoes", "Place tissue paper in the box",
            "Place the required shoes in the box", "Fold the paper over the shoes", "Close the box lid"
        },
        WorkshopProcess.Completed => new[]
        {
            "Pattern Making / Tracing", "Cutting", "Bonding & Gluing", "Stitching", "Lasting", "Finishing & Boxing"
        },
        _ => Array.Empty<string>()
    };

    public int NextStep(WorkshopProcess process) => nextSteps.TryGetValue(process, out int step) ? step : 0;
    public bool IsModuleComplete(WorkshopProcess process) => completedModules.Contains(process);

    public bool Apply(WorkshopProcess process, string eventType)
    {
        int previous = NextStep(process);
        bool wasComplete = IsModuleComplete(process);
        int count = GetSteps(process).Count;
        if (eventType == "ProcessCompleted")
        {
            nextSteps[process] = count;
            completedModules.Add(process);
        }
        else if (process == WorkshopProcess.ShoeSelection && eventType == "ShoeSelected")
        {
            nextSteps[process] = count;
            completedModules.Add(process);
        }
        else if (process == WorkshopProcess.Cutting && eventType == "CuttingRetried")
        {
            // Completed cutting and collection belong to the previous attempt.
            nextSteps[process] = Math.Min(previous, 1);
            completedModules.Remove(process);
        }
        else if (!wasComplete)
        {
            int step = process switch
            {
                WorkshopProcess.PatternMaking => eventType switch
                {
                    "LeatherPlaced" => 1, "TracingStarted" => 2, _ => previous
                },
                WorkshopProcess.Cutting => eventType switch
                {
                    "CuttingScissorsHeld" => 1, "CuttingAssessmentCompleted" => 2,
                    "CutPiecesReady" => 3, "AllCutPiecesInTray" => 4,
                    "PatternTrayDelivered" => 5, _ => previous
                },
                WorkshopProcess.BondingAndGluing => eventType switch
                {
                    "GlueZoneActivated" => 1, "GlueApplicationCompleted" => 2,
                    "BondingFlowCompleted" => 3, _ => previous
                },
                WorkshopProcess.Stitching => eventType switch
                {
                    "SewingUpperPlaced" => 1, "SewingSpoolInstalled" => 2,
                    "StitchingFirstSeamCompleted" => 3, "StitchingSecondSeamCompleted" => 4,
                    "StitchingVerticalSeamCompleted" => 5, "StitchingWorkflowCompleted" => 6, _ => previous
                },
                WorkshopProcess.Lasting => eventType switch
                {
                    "LastingStandSnapped" => 1, "LastingMidsolePlaced" => 2,
                    "LastingGlueComplete" => 3, "LastingNailingStarted" => 4,
                    "LastingNailingComplete" => 5, "LastingDryingComplete" => 6,
                    "LastingNailRemovalComplete" => 7, "LastingOutsoleGlueStarted" => 8,
                    "LastingOutsoleGlueComplete" => 9, "LastingCompleted" => 10, _ => previous
                },
                WorkshopProcess.FinishingAndBoxing => eventType switch
                {
                    "FinishingShoeReceived" => 1, "FinishingCleaningComplete" => 2,
                    "FinishingPolishOpened" => 3, "FinishingPolishingComplete" => 4,
                    "FinishingInsoleAttached" => 5, "BoxingShoesParked" => 6,
                    "BoxingTissuePlaced" => 7, "BoxingShoesPlaced" => 8,
                    "BoxingTissueFolded" => 9, "BoxingLidClosed" => 10, _ => previous
                },
                _ => previous
            };
            nextSteps[process] = Math.Min(count, Math.Max(previous, step));
        }
        return previous != NextStep(process) || wasComplete != IsModuleComplete(process);
    }
}

/// <summary>The authored workflow boards, excluding the generic display board.</summary>
public sealed class WorkshopStationChecklistDefinition
{
    public string BoardName { get; }
    public string Title { get; }
    public IReadOnlyList<WorkshopProcess> Processes { get; }

    private WorkshopStationChecklistDefinition(string boardName, string title, params WorkshopProcess[] processes)
    {
        BoardName = boardName;
        Title = title;
        Processes = Array.AsReadOnly(processes);
    }

    public static IReadOnlyList<WorkshopStationChecklistDefinition> Stations { get; } = Array.AsReadOnly(new[]
    {
        new WorkshopStationChecklistDefinition("PATTERN & CUTTING CHECKBOARD", "PATTERN & CUTTING",
            WorkshopProcess.PatternMaking, WorkshopProcess.Cutting),
        new WorkshopStationChecklistDefinition("BONDING AND GLUING CHECKBOARD", "BONDING & GLUING",
            WorkshopProcess.BondingAndGluing),
        new WorkshopStationChecklistDefinition("STITCHING CHECKBOARD", "STITCHING", WorkshopProcess.Stitching),
        new WorkshopStationChecklistDefinition("LASTING CHECKBOARD", "LASTING", WorkshopProcess.Lasting),
        new WorkshopStationChecklistDefinition("FINISHING CHECKBOARD", "FINISHING & BOXING", WorkshopProcess.FinishingAndBoxing)
    });
}
