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

    private static readonly IReadOnlyList<string> derbyLastingSteps = Array.AsReadOnly(new[]
    {
        "Left: Fit, snap to stand, and place midsole", "Left: Apply glue and stretch all points",
        "Left: Place and hammer all nails", "Left: Dry the assembly, then remove the nails",
        "Left: Remove the shoe from the last", "Left: Glue and attach the outsole",
        "Right: Fit the upper and snap to the stand", "Right: Place the midsole",
        "Right: Glue, stretch, nail, and dry", "Right: Remove nails and last, then attach outsole"
    });

    public static bool UsesDerbyLastingChecklist(WorkshopSessionManager session) =>
        string.Equals(session?.SelectedShoe?.ShoeId, "derby", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> GetSteps(WorkshopProcess process, bool derby = false)
    {
        if (derby && process == WorkshopProcess.Lasting) return derbyLastingSteps;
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
            "Place the first required pieces in the BondingZone", "Glue and assemble the first upper",
            "Glue and assemble the second upper",
            "Place both glued uppers in the PatternTray",
            "Deliver the tray to the stitching table"
        },
        WorkshopProcess.Stitching => new[]
        {
            "Stitch the first upper", "Place the first stitched upper in the tray",
            "Stitch the second upper", "Place the second stitched upper in the tray",
            "Deliver the tray to the lasting table"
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

    public bool Apply(WorkshopProcess process, string eventType, bool derby = false)
    {
        int previous = NextStep(process);
        bool wasComplete = IsModuleComplete(process);
        int count = GetSteps(process, derby).Count;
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
        else if (process == WorkshopProcess.BondingAndGluing && eventType == "BondingAttemptReset")
        {
            nextSteps[process] = 0;
            completedModules.Remove(process);
        }
        else if (process == WorkshopProcess.Stitching && eventType == "StitchingAttemptReset")
        {
            nextSteps[process] = 0;
            completedModules.Remove(process);
        }
        else if (process == WorkshopProcess.Lasting && eventType == "LastingAttemptReset")
        {
            nextSteps[process] = 0;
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
                    "GluingFirstPartsReady" or "GluingPlacementCompleted" => 1,
                    "FirstGluedUpperCompleted" => 2,
                    "BondedUpperReadyForTray" => 3,
                    "AllBondedUppersInTray" => 4,
                    "StitchingTrayDelivered" => 5, _ => previous
                },
                WorkshopProcess.Stitching => eventType switch
                {
                    "FirstStitchedUpperReady" => 1,
                    "FirstStitchedUpperPlacedInTray" => 2,
                    "SecondStitchedUpperReady" => 3,
                    "SecondStitchedUpperPlacedInTray" => 4,
                    "LastingTrayDelivered" => 5, _ => previous
                },
                WorkshopProcess.Lasting when derby => eventType switch
                {
                    "LastingMidsolePlaced" => 1, "LastingNailingStarted" => 2,
                    "LastingNailingComplete" => 3, "LastingNailRemovalComplete" => 4,
                    "LastingOutsoleGlueStarted" => 5, "LastingCompleted" => 6,
                    "RightLastingStandSnapped" => 7, "RightLastingMidsolePlaced" => 8,
                    "RightLastingDryingComplete" => 9, "RightLastingCompleted" => 10, _ => previous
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
        // Both views use the existing physical board, but they are separate
        // canvases. WorkshopStationChecklist displays only the current module.
        new WorkshopStationChecklistDefinition("PATTERN & CUTTING CHECKBOARD", "TRACING",
            WorkshopProcess.PatternMaking),
        new WorkshopStationChecklistDefinition("PATTERN & CUTTING CHECKBOARD", "CUTTING",
            WorkshopProcess.Cutting),
        new WorkshopStationChecklistDefinition("BONDING AND GLUING CHECKBOARD", "BONDING & GLUING",
            WorkshopProcess.BondingAndGluing),
        new WorkshopStationChecklistDefinition("STITCHING CHECKBOARD", "STITCHING", WorkshopProcess.Stitching),
        new WorkshopStationChecklistDefinition("LASTING CHECKBOARD", "LASTING", WorkshopProcess.Lasting),
        new WorkshopStationChecklistDefinition("FINISHING CHECKBOARD", "FINISHING & BOXING", WorkshopProcess.FinishingAndBoxing)
    });
}
