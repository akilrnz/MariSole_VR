using System;
using System.Collections.Generic;

/// <summary>
/// Immutable question data for the four assessed History Module stations.
/// Trigger stop numbers match the existing ordered 14-stop tour.
/// </summary>
public static class HistoryQuizCatalog
{
    public sealed class Question
    {
        public Question(string prompt, string[] answers, int correctAnswerIndex, string explanation)
        {
            Prompt = prompt;
            Answers = answers;
            CorrectAnswerIndex = correctAnswerIndex;
            Explanation = explanation;
        }

        public string Prompt { get; }
        public string[] Answers { get; }
        public int CorrectAnswerIndex { get; }
        public string Explanation { get; }
    }

    public sealed class StationQuiz
    {
        public StationQuiz(string id, string title, int triggerAfterTourStopNumber, params Question[] questions)
        {
            Id = id;
            Title = title;
            TriggerAfterTourStopNumber = triggerAfterTourStopNumber;
            Questions = questions;
        }

        public string Id { get; }
        public string Title { get; }
        public int TriggerAfterTourStopNumber { get; }
        public Question[] Questions { get; }
    }

    private static readonly StationQuiz[] Stations =
    {
        new(
            "altar-of-portraits",
            "Altar of Portraits",
            5,
            new Question(
                "Who established the first shoe workshop in Marikina in 1887?",
                new[]
                {
                    "A. Tiburcio Eustaquio",
                    "B. Don Laureano \"Kapitan Moy\" Guevara",
                    "C. Gervacio Carlos",
                    "D. Ambrocio Sta. Ines"
                },
                1,
                "Don Laureano \"Kapitan Moy\" Guevara established Marikina's first shoe workshop in 1887."),
            new Question(
                "What was Tiburcio Eustaquio's main contribution?",
                new[]
                {
                    "A. Developed precise measurements and patterns for the shoe upper",
                    "B. Built the Giant Shoes",
                    "C. Promoted shoes during international state visits",
                    "D. Established the House of Kapitan Moy"
                },
                0,
                "Tiburcio Eustaquio developed precise measurements and patterns for making the shoe upper.")),
        new(
            "shoe-racks",
            "Shoe Racks",
            8,
            new Question(
                "What makes Marikina footwear stand out?",
                new[]
                {
                    "A. Fast production and low prices",
                    "B. Imported designs and materials",
                    "C. Durability, custom fit, and comfort",
                    "D. Machine-only production"
                },
                2,
                "Marikina footwear is known for durable construction, a custom fit, and lasting comfort.")),
        new(
            "tools",
            "Tools",
            13,
            new Question(
                "What is the main purpose of a shoe last?",
                new[]
                {
                    "A. Cut leather",
                    "B. Spread adhesive",
                    "C. Flatten leather seams",
                    "D. Provide a foot-shaped mold for shaping shoes"
                },
                3,
                "A shoe last is a foot-shaped mold used to give a shoe its form while it is being made."),
            new Question(
                "Which tools mark patterns and cut shoe upper pieces?",
                new[]
                {
                    "A. Hammer and nails",
                    "B. Rugby and brush",
                    "C. Tailor's chalk and heavy-duty scissors",
                    "D. Shoe last and hammer"
                },
                2,
                "Tailor's chalk marks the pattern, while heavy-duty scissors cut the shoe upper pieces.")),
        new(
            "marikina-giant-shoe",
            "Marikina Giant Shoe",
            14,
            new Question(
                "In what year were the Giant Shoes recognized by Guinness World Records?",
                new[]
                {
                    "A. 1887",
                    "B. 1998",
                    "C. 2002",
                    "D. 2010"
                },
                2,
                "The Marikina Giant Shoes were recognized by Guinness World Records in 2002."))
    };

    public static IReadOnlyList<StationQuiz> AllStations => Stations;

    public static bool TryGetQuizAfterStop(int tourStopNumber, out StationQuiz quiz)
    {
        foreach (StationQuiz candidate in Stations)
        {
            if (candidate.TriggerAfterTourStopNumber == tourStopNumber)
            {
                quiz = candidate;
                return true;
            }
        }

        quiz = null;
        return false;
    }
}
