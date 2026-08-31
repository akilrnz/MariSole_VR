using UnityEngine;

public class LeatherSwitcher : MonoBehaviour
{
    public GameObject leatherStatic;
    public GameObject leatherHanging;

    private void Awake()
    {
        SetStatic();
    }

    public void SetStatic()
    {
        if (leatherStatic != null)
            leatherStatic.SetActive(true);

        if (leatherHanging != null)
            leatherHanging.SetActive(false);
    }

    public void SetHanging()
    {
        if (leatherStatic != null)
            leatherStatic.SetActive(false);

        if (leatherHanging != null)
            leatherHanging.SetActive(true);
    }

    public void HideAll()
    {
        if (leatherStatic != null)
            leatherStatic.SetActive(false);

        if (leatherHanging != null)
            leatherHanging.SetActive(false);
    }
}
