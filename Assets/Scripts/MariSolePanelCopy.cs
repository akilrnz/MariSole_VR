using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>Player-facing copy only. Does not rename objects, workflow states, or assessment data.</summary>
public static class MariSolePanelCopy
{
    private static readonly Dictionary<string, string> Copy = new(StringComparer.Ordinal)
    {
        { "KAMI ANG MARI SOLE SHOE TRADITIONAL SHOE MAKING , TBH NAPAKA HIRAP NG PROJECT NATOH HUHUHUHU....", "MariSole VR introduces Marikina's shoemaking history and the steps used to make a shoe.\n\nChoose Tutorial, History, or Workshop from the module menu." },
        { "A little guidance, whenever you need it.", "" },
        { "The people and resources behind MariSole.", "" },
        { "YOUR PREFERENCES\nSaved automatically", "" },
        { "Changes apply to Tutorial and Workshop.", "Saved for Tutorial and Workshop." },
        { "Choose a shoe style to start your shoemaking experience.", "Choose a shoe style." },
        { "Point at a shoe card and press the index trigger. Oxford is available for the current simulation.", "Point at an available shoe and press Trigger." },
        { "Overall score • measured stages", "Overall score" },
        { "Current step status", "" },
        { "Short tutorial instruction appears here.", "" },
        { "Feedback appears here.", "" },
        { "Stage scoring details", "" },
        { "Simulation completion message", "" },
        { "Tracing: 100%\nCutting: 90%\nBonding & Gluing: 80%", "" },
        { "○  Checklist step", "" },
        { "Option A", "" },
        { "PHOTO", "" },
        { "✓ Step completed", "Step complete" },
        { "PUMASOK SA MENU  →", "PUMASOK SA MENU" },
        { "Welcome, shoemaker!", "VR Tutorial" },
        { "You're ready!", "Tutorial Complete" },
        { "NICE WORK!", "STEP COMPLETE" },
        { "WELL DONE!", "STEP COMPLETE" },
        { "NICE!", "TOOL PICKED UP" },
        { "GREAT WORK!", "GRABBING COMPLETE" },
        { "Before exploring the virtual workshop, let's learn how to move and use your VR controllers.", "Learn to move, turn, select buttons, and grab tools." },
        { "Before moving to the next highlighted area, let's practice looking around using the right thumbstick.", "Use the right thumbstick to turn." },
        { "You can now move around and explore the environment using the thumbsticks.", "Use the left thumbstick to reach the next marker." },
        { "You now know how to move and look around using the thumbsticks.", "Move to the next marker." },
        { "You now know how to pick up objects using your VR controllers.", "You have picked up two tools." },
        { "Learn the basic VR controls through guided activities: moving, turning, clicking buttons, and grabbing workshop tools.", "Learn to move, turn, select buttons, and grab tools." },
        { "Explore Kapitan Moy and discover the history and heritage of Marikina's shoemaking industry.", "Learn about Kapitan Moy and Marikina's shoemaking history." },
        { "Enter the virtual workshop, select a shoe, and experience the shoemaking process in Guided or Unguided mode.", "Make a shoe in Guided or Unguided mode." },
        { "Guided or Unguided?", "Choose a Workshop Mode" },
        { "LASTING TEST MODE", "START LASTING" },
        { "START LASTING - TEST MODE", "START LASTING" },
        { "FINISHING TEST START", "START FINISHING" },
        { "FinishedStitchforTesting was picked up. Earlier workshop processes are bypassed for this Play Mode run.", "The stitched upper is ready for lasting." },
        { "OxfordFinal is ready at the end of the lasting station.", "The shoe is ready for finishing." },
        { "The shoe returned to its unbent form: Upper Mesh, Midsole, and finished stretch sections are visible.", "The shoe is ready for outsole gluing." },
        { "Cleaning, polishing, and insole attachment are complete. Shoelacing is deferred.", "Cleaning, polishing, and insole attachment are complete." },
        { "Stage complete. Continue when you are ready to proceed to the next station.", "Stage complete. Select Continue." },
        { "Align it and release Grip. Walk and teleport are paused, but you may lean and look around naturally.", "Align the upper and release Grip. Movement is paused at this station." },
        { "Grip the highlighted heel once. It will bend smoothly into its pulled position.", "Grip the highlighted heel to loosen it." },
        { "The upper is now being pulled smoothly away from the Shoe Last.", "Removing the upper from the shoe last." },
        { "Grip/select the InsoleContainer to receive one insole automatically.", "Select the insole container to take an insole." },
        { "Movement is unlocked. Proceed to Lasting.", "Proceed to the lasting station." }
    };

    private static readonly KeyValuePair<string, string>[] Terms =
    {
        new("OxfordFinishingShoeLeft Placement", "finishing guide"),
        new("FinishedStitchforTesting", "stitched upper"),
        new("OxfordFinishingShoeLeft", "shoe"),
        new("OxfordFinishingShoeRight", "shoe"),
        new("OxfordLastingLeft", "shoe last"),
        new("OxfordLastingRight", "shoe last"),
        new("Oxford_StitchUpper", "stitched upper"),
        new("OxfordFinalLeft", "finished shoe"),
        new("OxfordFinalRight", "finished shoe"),
        new("OxfordFinal", "finished shoe"),
        new("OutsoleGluingZone", "outsole gluing area"),
        new("StitchingSnapZone", "sewing guide"),
        new("SewingMarkplane", "sewing marker"),
        new("StretchPointsFinished", "stretched leather"),
        new("UnstretchPoint1", "highlighted leather point"),
        new("TissuePaperMaterials", "tissue paper"),
        new("SpoolContainer", "spool holder"),
        new("InsoleContainer", "insole container"),
        new("PullFromLasting", "shoe grip"),
        new("NeedlePoint", "needle"),
        new("StitchPoints", "stitch points"),
        new("StitchPoint", "stitch point"),
        new("GluePoints", "glue points"),
        new("GluePoint", "glue point"),
        new("LastingPlier", "lasting pliers"),
        new("PatternTray", "tray"),
        new("BondingZone", "bonding area"),
        new("DryingZone", "drying area"),
        new("DryingRack", "drying rack"),
        new("SewingMat", "sewing mat"),
        new("SpoolPin", "spool pin"),
        new("ThreadString", "thread"),
        new("ShoePolish", "polish container"),
        new("TissueTop", "tissue paper"),
        new("JawPoint", "plier tips"),
        new("Pull asset", "highlighted grip area"),
        new("Matte", "mat")
    };
    private static readonly Regex[] TermPatterns = BuildPatterns();

    public static bool IsTemplate(string value) => !string.IsNullOrEmpty(value) &&
        (value.StartsWith(WorkshopPanelContentEntry.RuntimeValueMarker, StringComparison.Ordinal) ||
         value.Contains("{") || value.Contains("}") || value.Contains("$\"") || value.Contains("\" +"));

    public static bool IsSetupIssue(string title) => !string.IsNullOrEmpty(title) &&
        (title.Contains("SETUP INCOMPLETE", StringComparison.OrdinalIgnoreCase) ||
         title.Contains("PATH ERROR", StringComparison.OrdinalIgnoreCase) ||
         title.Contains("RECIPE INCOMPLETE", StringComparison.OrdinalIgnoreCase) ||
         title.Contains("FLOW STOPPED", StringComparison.OrdinalIgnoreCase) ||
         title.Contains("MISSING", StringComparison.OrdinalIgnoreCase) ||
         title.Contains("NOT FOUND", StringComparison.OrdinalIgnoreCase) ||
         title.Contains("SETUP REQUIRED", StringComparison.OrdinalIgnoreCase));

    public static void CleanGuide(string sourceTitle, ref string title, ref string status, ref string instruction)
    {
        if (IsSetupIssue(sourceTitle))
        {
            title = "STATION UNAVAILABLE";
            status = "This station could not be prepared.";
            instruction = "Open Settings, select Help, then restart the Workshop.";
            return;
        }
        title = Clean(title);
        status = Clean(status);
        instruction = Clean(instruction);
    }

    public static string Clean(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        if (IsTemplate(value)) return string.Empty;
        if (Copy.TryGetValue(value, out string replacement)) return replacement;
        value = value.Replace("Created by the MariSole Development Team.\n", "");
        bool uppercase = value == value.ToUpperInvariant();
        for (int i = 0; i < Terms.Length; i++)
            if (value.IndexOf(Terms[i].Key, StringComparison.OrdinalIgnoreCase) >= 0)
                value = TermPatterns[i].Replace(value, uppercase ? Terms[i].Value.ToUpperInvariant() : Terms[i].Value);
        return value;
    }

    private static Regex[] BuildPatterns()
    {
        var patterns = new Regex[Terms.Length];
        for (int i = 0; i < Terms.Length; i++)
            patterns[i] = new Regex(@"\b" + Regex.Escape(Terms[i].Key) + @"\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return patterns;
    }
}
