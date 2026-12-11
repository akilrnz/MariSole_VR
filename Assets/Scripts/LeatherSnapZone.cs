using UnityEngine;

public class LeatherSnapZone : MonoBehaviour
{
    public Transform snapPoint;
    public GameObject greenGuide;

    public void SetGuideVisible(bool isVisible)
    {
        if (greenGuide != null)
        {
            greenGuide.SetActive(isVisible);
            WorkshopUnguidedAssist.SetGuide(greenGuide, isVisible);
        }
    }

    private void OnTriggerStay(Collider other)
    {
        LeatherRespawn leather = other.GetComponentInParent<LeatherRespawn>();

        if (leather == null || !leather.CompareTag("Leather"))
            return;

        leather.TrySnapTo(snapPoint);
    }
}
