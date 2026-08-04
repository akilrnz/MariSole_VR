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
            patternGroups[0].SetActive(true);
        }
    }

    public void PatternCompleted()
{
    Debug.Log("PATTERN MANAGER RECEIVED COMPLETION");

    patternGroups[currentPattern].SetActive(false);

    currentPattern++;

    if (currentPattern < patternGroups.Length)
    {
        patternGroups[currentPattern].SetActive(true);

        Debug.Log("Next Pattern Unlocked!");
    }
    else
    {
        Debug.Log("TRACING COMPLETE!");
    }
}
}