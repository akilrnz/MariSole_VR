using System;

internal static class Program
{
    private static int assertions;

    private static void Check(bool condition, string reason)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(reason);
    }

    private static void TestWristButton()
    {
        var guide = new WristGuideState();
        Check(!guide.Visible, "Wrist guide starts hidden.");
        Check(!guide.Sample(false, true), "An idle frame does not toggle the guide.");
        Check(guide.Sample(true, true) && guide.Visible, "First X press opens the wrist guide.");
        int heldToggles = 0;
        for (int i = 0; i < 120; i++) if (guide.Sample(true, true)) heldToggles++;
        Check(heldToggles == 0 && guide.Visible, "Holding X must not repeatedly toggle.");
        Check(!guide.Sample(false, true) && guide.Visible, "Releasing X preserves visibility.");
        Check(guide.Sample(true, true) && !guide.Visible, "Second X press hides the wrist guide.");
        guide.Sample(false, true);
        Check(guide.Sample(true, true) && guide.Visible, "A later X press reopens it.");
        guide.Hide();
        Check(!guide.Visible && !guide.Sample(true, true), "Dismissal while X is held does not reopen the guide.");
        guide.Sample(false, true);
        guide.Sample(true, true);
        guide.ResetInput();
        Check(!guide.Sample(true, true) && guide.Visible, "Re-enabling input with X held does not toggle accidentally.");

        var blocked = new WristGuideState();
        blocked.Sample(false, false);
        Check(!blocked.Sample(true, false) && !blocked.Visible, "Assessment or absent content blocks X toggling.");
        Check(!blocked.Sample(true, true) && !blocked.Visible, "A held button cannot reopen the guide when assessment closes.");
        blocked.Sample(false, true);
        Check(blocked.Sample(true, true) && blocked.Visible, "A fresh X press works after assessment closes.");
        var startup = new WristGuideState();
        Check(!startup.Sample(true, true) && !startup.Visible, "Starting with X held requires a release first.");
        startup.Sample(false, true);
        Check(startup.Sample(true, true) && startup.Visible, "Release and press works after startup.");

        float[,] sizes = { { 560f, 360f }, { 560f, 1200f }, { 1000f, 250f }, { 280f, 1800f } };
        for (int i = 0; i < sizes.GetLength(0); i++)
        {
            float width = sizes[i, 0], height = sizes[i, 1];
            float scale = WristPanelSizing.FitScale(width, height, 0.16f, 0.12f);
            Check(scale > 0f && width * scale <= 0.160001f, "Wrist content must not exceed 16 cm wide.");
            Check(height * scale <= 0.120001f, "Long wrist content must not exceed 12 cm high.");
            Check(Math.Abs((width * scale) / (height * scale) - width / height) < 0.0001f,
                "Physical sizing preserves the panel aspect ratio.");
        }
        Check(WristPanelSizing.FitScale(560f, 1200f, 0.16f, 0.12f) <
            WristPanelSizing.FitScale(560f, 360f, 0.16f, 0.12f), "Longer instructions shrink to stay clear of the hand.");
    }

    private static void TestStationBoards()
    {
        var stations = WorkshopStationChecklistDefinition.Stations;
        Check(stations.Count == 5, "There must be one checklist for each of the five workflow boards.");
        int[] expectedRows = { 8, 3, 6, 10, 10 };
        var covered = new System.Collections.Generic.HashSet<WorkshopProcess>();
        for (int i = 0; i < stations.Count; i++)
        {
            Check(stations[i].BoardName != "CHECKBOARD", "The generic CHECKBOARD must not receive a checklist.");
            int rows = 0;
            foreach (WorkshopProcess process in stations[i].Processes)
            {
                Check(covered.Add(process), "Each production stage belongs to exactly one station.");
                rows += WorkshopChecklistProgress.GetSteps(process).Count;
            }
            Check(rows == expectedRows[i] && rows <= 10, "Every station's complete workflow fits its checklist.");
        }
        Check(covered.Count == WorkshopChecklistProgress.ProductionStages.Length, "Station boards cover all production stages.");
        Check(stations[0].Processes.Count == 2 && stations[0].Processes[0] == WorkshopProcess.PatternMaking &&
            stations[0].Processes[1] == WorkshopProcess.Cutting, "Tracing and cutting share their actual station board.");
        Check(stations[4].Processes[0] == WorkshopProcess.FinishingAndBoxing, "The finishing board includes packaging.");

        var progress = new WorkshopChecklistProgress();
        progress.Apply(WorkshopProcess.PatternMaking, "ProcessCompleted");
        Check(progress.NextStep(WorkshopProcess.PatternMaking) == 3 && progress.NextStep(WorkshopProcess.Cutting) == 0,
            "Completed tracing must not check future cutting tasks on the shared board.");
        progress.Apply(WorkshopProcess.Cutting, "CuttingAssessmentCompleted");
        progress.Apply(WorkshopProcess.Cutting, "CuttingRetried");
        Check(progress.NextStep(WorkshopProcess.PatternMaking) == 3 && progress.NextStep(WorkshopProcess.Cutting) == 1,
            "Cutting retry resets its own rows and retains completed tracing on the same board.");
        progress.Apply(WorkshopProcess.BondingAndGluing, "GluingFirstPartsReady");
        Check(progress.IsModuleComplete(WorkshopProcess.PatternMaking), "Progress stays visible on an earlier station after moving on.");
    }

    private static void Main()
    {
        TestWristButton();
        TestStationBoards();
        var progress = new WorkshopChecklistProgress();
        Check(progress.NextStep(WorkshopProcess.PatternMaking) == 0, "New stage starts pending.");
        progress.Apply(WorkshopProcess.PatternMaking, "LeatherPlaced");
        Check(progress.NextStep(WorkshopProcess.PatternMaking) == 1, "Leather placement checks only the first step.");
        progress.Apply(WorkshopProcess.PatternMaking, "TracingStarted");
        Check(progress.NextStep(WorkshopProcess.PatternMaking) == 2, "Grabbing chalk leaves tracing active.");
        Check(!progress.IsModuleComplete(WorkshopProcess.PatternMaking), "Starting tracing must not complete the module.");
        progress.Apply(WorkshopProcess.PatternMaking, "ProcessCompleted");
        Check(progress.IsModuleComplete(WorkshopProcess.PatternMaking), "Validated module is completed.");

        progress.Apply(WorkshopProcess.Cutting, "CuttingStarted");
        Check(progress.NextStep(WorkshopProcess.Cutting) == 0, "Prompt to grab scissors is not a completed grab.");
        progress.Apply(WorkshopProcess.Cutting, "CuttingScissorsHeld");
        progress.Apply(WorkshopProcess.Cutting, "CuttingAssessmentCompleted");
        Check(progress.NextStep(WorkshopProcess.Cutting) == 2, "A completed attempt leaves score review active.");
        progress.Apply(WorkshopProcess.Cutting, "CuttingRetried");
        Check(progress.NextStep(WorkshopProcess.Cutting) == 1, "Retry resets cuts and score review but retains tool pickup.");
        progress.Apply(WorkshopProcess.Cutting, "CuttingAssessmentCompleted");
        progress.Apply(WorkshopProcess.Cutting, "CutPiecesReady");
        Check(progress.NextStep(WorkshopProcess.Cutting) == 3, "Pieces being ready does not complete their collection.");
        progress.Apply(WorkshopProcess.Cutting, "AllCutPiecesInTray");
        Check(progress.NextStep(WorkshopProcess.Cutting) == 4, "Collection leaves delivery active.");
        Check(!progress.IsModuleComplete(WorkshopProcess.Cutting), "Collecting is not a validated module completion.");
        progress.Apply(WorkshopProcess.Cutting, "ProcessCompleted");
        Check(progress.IsModuleComplete(WorkshopProcess.Cutting), "Delivery validation completes Cutting.");

        var sequences = new (WorkshopProcess process, string[] events)[]
        {
            (WorkshopProcess.BondingAndGluing, new[] { "GluingFirstPartsReady", "FirstGluedUpperCompleted", "BondedUpperReadyForTray", "AllBondedUppersInTray", "StitchingTrayDelivered" }),
            (WorkshopProcess.Stitching, new[] { "SewingUpperPlaced", "SewingSpoolInstalled", "StitchingFirstSeamCompleted", "StitchingSecondSeamCompleted", "StitchingVerticalSeamCompleted", "StitchingWorkflowCompleted" }),
            (WorkshopProcess.Lasting, new[] { "LastingStandSnapped", "LastingMidsolePlaced", "LastingGlueComplete", "LastingNailingStarted", "LastingNailingComplete", "LastingDryingComplete", "LastingNailRemovalComplete", "LastingOutsoleGlueStarted", "LastingOutsoleGlueComplete", "LastingCompleted" }),
            (WorkshopProcess.FinishingAndBoxing, new[] { "FinishingShoeReceived", "FinishingCleaningComplete", "FinishingPolishOpened", "FinishingPolishingComplete", "FinishingInsoleAttached", "BoxingShoesParked", "BoxingTissuePlaced", "BoxingShoesPlaced", "BoxingTissueFolded", "BoxingLidClosed" })
        };
        foreach (var sequence in sequences)
        {
            Check(WorkshopChecklistProgress.GetSteps(sequence.process).Count <= 10, "Stage must fit the existing board.");
            for (int i = 0; i < sequence.events.Length; i++)
            {
                progress.Apply(sequence.process, sequence.events[i]);
                Check(progress.NextStep(sequence.process) == i + 1, "Each accepted action advances exactly its step.");
                progress.Apply(sequence.process, sequence.events[i]);
                Check(progress.NextStep(sequence.process) == i + 1, "Repeated events must be idempotent.");
            }
            Check(!progress.IsModuleComplete(sequence.process), "Completion summary requires module validation.");
            progress.Apply(sequence.process, "ProcessCompleted");
            Check(progress.IsModuleComplete(sequence.process), "Validated stage appears in the summary.");
        }

        var unfinished = new WorkshopChecklistProgress();
        unfinished.Apply(WorkshopProcess.Stitching, "SewingSpoolInstalled");
        unfinished.Apply(WorkshopProcess.Stitching, "StitchingSeamAssessed");
        unfinished.Apply(WorkshopProcess.Stitching, "StageRetried");
        Check(unfinished.NextStep(WorkshopProcess.Stitching) == 2, "An assessed or retried seam has not necessarily passed.");
        unfinished.Apply(WorkshopProcess.FinishingAndBoxing, "BOXING: CLOSE BOX");
        Check(unfinished.NextStep(WorkshopProcess.FinishingAndBoxing) == 0, "Instruction text cannot complete actions.");
        unfinished.Apply(WorkshopProcess.FinishingAndBoxing, "BoxingTissueFolded");
        Check(unfinished.NextStep(WorkshopProcess.FinishingAndBoxing) == 9, "Fold completion leaves lid closure pending.");
        unfinished.Apply(WorkshopProcess.Completed, "ProcessStarted");
        Check(!unfinished.IsModuleComplete(WorkshopProcess.PatternMaking), "Opening final results does not invent completed modules.");

        var replay = new WorkshopChecklistProgress();
        replay.Apply(WorkshopProcess.Cutting, "CuttingScissorsHeld");
        replay.Apply(WorkshopProcess.Cutting, "CuttingAssessmentCompleted");
        replay.Apply(WorkshopProcess.Cutting, "CuttingRetried");
        Check(replay.NextStep(WorkshopProcess.Cutting) == 1, "Event replay restores the latest attempt.");
        Check(progress.IsModuleComplete(WorkshopProcess.PatternMaking), "Later stages preserve prior module completion.");
        Console.WriteLine($"PASS: {assertions} workshop and wrist-button assertions.");
    }
}
