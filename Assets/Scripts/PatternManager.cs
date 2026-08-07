using UnityEngine;

public class PatternManager : MonoBehaviour
{
    public GameObject[] patternGroups;

    private int currentPattern = 0;

    private void Start()
    {
        for (int i = 0; i < patternGroups.Length; i++)
        {
            patternGroups[i].SetActive(false);
        }

        if (patternGroups.Length > 0)
        {
            ActivateCurrentPattern();
        }
    }

    public void PatternCompleted()
    {
        Debug.Log("PATTERN MANAGER RECEIVED COMPLETION");

        if (currentPattern < patternGroups.Length)
        {
            patternGroups[currentPattern].SetActive(false);
        }

        currentPattern++;

        if (currentPattern < patternGroups.Length)
        {
            ActivateCurrentPattern();

            Debug.Log("Next Pattern Unlocked!");
        }
        else
        {
            Debug.Log("TRACING COMPLETE!");
        }
    }

    private void ActivateCurrentPattern()
    {
        GameObject pattern = patternGroups[currentPattern];
        pattern.SetActive(true);

        // The patternGroups array contains the TracePointsParent objects in the
        // current scene, while PatternCompletionManager lives on their parent
        // pattern mesh (FrontVamp, SideQuart, Sockliner, etc.).
        PatternCompletionManager completionManager =
            pattern.GetComponentInParent<PatternCompletionManager>(true);

        if (completionManager != null)
        {
            completionManager.PreparePattern();
        }
        else
        {
            Debug.LogError(
                $"{pattern.name} has no PatternCompletionManager on itself or its parents."
            );
        }
    }
}
