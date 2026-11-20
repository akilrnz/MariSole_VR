using UnityEngine;

public class LeatherSwitcher : MonoBehaviour
{
    public GameObject leatherStatic;
    public GameObject leatherHanging;
    [SerializeField] private LeatherMaterialChoice[] leatherChoices;
    private LeatherMaterialChoice selectedChoice;

    public Material SelectedMaterial => LeatherMaterialSelection.CurrentMaterial;
    public LeatherMaterialChoice[] LeatherChoices => leatherChoices;

    private void Awake()
    {
        CacheChoices();
        SetChoices();
    }

    public void SetChoices()
    {
        if (leatherStatic != null)
            leatherStatic.SetActive(false);

        if (leatherHanging != null)
            leatherHanging.SetActive(false);

        foreach (LeatherMaterialChoice choice in leatherChoices)
            if (choice != null)
                choice.gameObject.SetActive(true);
    }

    public bool SelectMaterial(Collider hitCollider, Vector3 interactorPosition)
    {
        CacheChoices();
        LeatherMaterialChoice selected = null;

        if (hitCollider != null)
            selected = hitCollider.GetComponentInParent<LeatherMaterialChoice>();

        if (selected == null)
        {
            float closestDistance = float.PositiveInfinity;
            foreach (LeatherMaterialChoice choice in leatherChoices)
            {
                if (choice == null || !choice.gameObject.activeInHierarchy)
                    continue;
                float distance = (choice.transform.position - interactorPosition).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;
                closestDistance = distance;
                selected = choice;
            }
        }

        if (selected == null || selected.LeatherMaterial == null)
            return false;

        selectedChoice = selected;
        LeatherMaterialSelection.Select(selected.LeatherMaterial, selected.ChoiceId);
        ApplySelectedMaterial(leatherHanging);
        ApplySelectedMaterial(leatherStatic);
        return true;
    }

    public void SetHanging()
    {
        if (leatherStatic != null)
            leatherStatic.SetActive(false);

        foreach (LeatherMaterialChoice choice in leatherChoices)
            if (choice != null)
                choice.gameObject.SetActive(choice != selectedChoice);

        if (leatherHanging != null)
        {
            ApplySelectedMaterial(leatherHanging);
            leatherHanging.SetActive(true);
        }
    }

    public void SetPlaced()
    {
        foreach (LeatherMaterialChoice choice in leatherChoices)
            if (choice != null)
                choice.gameObject.SetActive(choice != selectedChoice);

        if (leatherHanging != null)
            leatherHanging.SetActive(false);

        if (leatherStatic != null)
        {
            ApplySelectedMaterial(leatherStatic);
            leatherStatic.SetActive(true);
        }
    }

    public void HideAll()
    {
        CacheChoices();
        if (leatherStatic != null)
            leatherStatic.SetActive(false);

        if (leatherHanging != null)
            leatherHanging.SetActive(false);
    }

    public void ClearSelection()
    {
        selectedChoice = null;
        LeatherMaterialSelection.Clear();
    }

    private void CacheChoices()
    {
        if (leatherChoices == null || leatherChoices.Length == 0)
            leatherChoices = GetComponentsInChildren<LeatherMaterialChoice>(true);
    }

    private void ApplySelectedMaterial(GameObject target)
    {
        Material material = SelectedMaterial;
        if (target == null || material == null)
            return;

        foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            if (slots == null || slots.Length == 0)
                slots = new Material[1];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = material;
            renderer.sharedMaterials = slots;
        }
    }
}
