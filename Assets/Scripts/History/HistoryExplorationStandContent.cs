using System;
using UnityEngine;

internal static class HistoryExplorationStandContent
{
    [Serializable]
    private sealed class SubtitleCatalog
    {
        public SubtitleTrack[] tracks = Array.Empty<SubtitleTrack>();
    }

    [Serializable]
    private sealed class SubtitleTrack
    {
        public string clipName = string.Empty;
        public SubtitleCue[] cues = Array.Empty<SubtitleCue>();
    }

    [Serializable]
    public sealed class SubtitleCue
    {
        public float start;
        public float end;
        public string text;
    }

    private static SubtitleCatalog subtitleCatalog;

    public static SubtitleCue[] GetSubtitles(AudioClip clip)
    {
        if (clip == null)
            return Array.Empty<SubtitleCue>();

        if (subtitleCatalog == null)
        {
            TextAsset file = Resources.Load<TextAsset>("Audio/HistoryStandSubtitles");
            subtitleCatalog = file != null
                ? JsonUtility.FromJson<SubtitleCatalog>(file.text)
                : new SubtitleCatalog();
        }

        foreach (SubtitleTrack track in subtitleCatalog.tracks)
        {
            if (track.clipName == clip.name)
                return track.cues;
        }

        return Array.Empty<SubtitleCue>();
    }

    public static (string Title, string Description) Get(HistoryTourStop stand)
    {
        // The sign mounted under WELL shares display number 1 with the house sign.
        if (stand.DisplayNumber == 1 && stand.transform.parent?.name == "WELL")
            return Well;

        return stand.DisplayNumber switch
        {
            1 => ("Kapitan Moy’s House", "Explore the house of Laureano Guevara, known as Kapitan Moy. The exhibits inside trace Marikina’s shoemaking heritage."),
            2 => ("Tiburcio Eustaquio", "Tiburcio Eustaquio developed precise measurements and patterns for the shoe upper, the part of the shoe that covers the foot."),
            3 => ("Laureano “Kapitan Moy” Guevara", "Kapitan Moy established Marikina’s first shoe workshop in 1887. His portrait is part of the museum’s display of shoemaking pioneers."),
            4 => ("Ambrocio Sta. Ines", "Ambrocio Sta. Ines is one of the shoemaking pioneers honored in the portrait exhibit. His portrait helps tell the story of the people who built Marikina’s shoemaking industry."),
            5 => ("Gervacio Carlos", "Gervacio Carlos is one of the pioneers honored in the portrait exhibit, which traces the people behind Marikina’s shoemaking heritage."),
            6 => Well,
            7 => ("Marikina Shoe Racks", "Browse examples of Marikina footwear and notice how the shoes differ in shape and construction."),
            8 => ("Fit and Craftsmanship", "Marikina footwear is known for durability, comfort, and custom fit. Compare the shoes on display to see how their shapes and finishes differ."),
            9 => ("The Marcoses and Footwear", "This display connects the Marcoses with footwear. Look at the exhibit while exploring the museum’s story of shoe design and craftsmanship."),
            10 => ("Shoe Last", "A shoe last is a foot-shaped mold that gives the shoe its form while it is being made."),
            11 => ("Tailor’s Chalk and Leather Scissors", "Tailor’s chalk marks the pattern on the leather. Heavy-duty scissors cut along those marks to form the pieces of the shoe upper."),
            12 => ("Hammer and Nails", "A shoemaking hammer can drive small nails to hold materials in place during assembly."),
            13 => ("Rugby Adhesive and Brush", "A brush helps spread Rugby adhesive across shoe materials so the surfaces can be bonded together."),
            14 => ("Marikina Giant Shoes", "Recognized by Guinness World Records in 2002, the Giant Shoes showcase Marikina’s craftsmanship and the city’s pride in shoemaking."),
            _ => ("Museum Information Stand", "Explore this display to learn more about Marikina’s shoemaking heritage.")
        };
    }

    private static readonly (string Title, string Description) Well = (
        "The Well",
        "The well is part of the house exhibit. It offers a glimpse of everyday life alongside the museum’s shoemaking displays.");
}
