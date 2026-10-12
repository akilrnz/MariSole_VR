using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

[DisallowMultipleComponent]
public sealed class HistoryTourCompletionChoices : MonoBehaviour
{
    private HistoryTourSystem tourSystem;
    private GameObject completionPanel;
    private bool built;

    public void Configure(HistoryTourSystem system, GameObject panel)
    {
        tourSystem = system;
        completionPanel = panel;
        BuildInterface();
    }

    private void BuildInterface()
    {
        if (built || completionPanel == null)
            return;

        built = true;
        HistoryVrUiFactory.EnsureXrEventSystem();
        if (completionPanel.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
            completionPanel.AddComponent<TrackedDeviceGraphicRaycaster>();

        RectTransform panelRect = completionPanel.GetComponent<RectTransform>();
        if (panelRect != null)
            panelRect.sizeDelta = new Vector2(820f, 520f);

        TMP_Text message = completionPanel.GetComponentInChildren<TMP_Text>(true);
        if (message != null)
        {
            RectTransform messageRect = message.rectTransform;
            messageRect.anchoredPosition = new Vector2(0f, 115f);
            messageRect.sizeDelta = new Vector2(720f, 150f);
        }

        HistoryVrUiFactory.CreateButton(
            completionPanel.transform,
            "Explore Museum Button",
            "EXPLORE MUSEUM",
            new Vector2(0f, -25f),
            new Vector2(580f, 76f),
            () => tourSystem?.ExploreMuseum());
        HistoryVrUiFactory.CreateButton(
            completionPanel.transform,
            "Go To Simulation Button",
            "GO TO SIMULATION",
            new Vector2(0f, -120f),
            new Vector2(580f, 76f),
            () => tourSystem?.StartSimulationJourney());
        HistoryVrUiFactory.CreateText(
            completionPanel.transform,
            "Choice Hint",
            "You can continue exploring or ask Marisole for help later.",
            22f,
            new Vector2(0f, -205f),
            new Vector2(700f, 50f));
    }
}
