using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Left-shoe packaging flow used after the finishing insole is installed.
/// Uses authored transform poses instead of cloth simulation.
/// </summary>
public sealed class BoxingWorkflowManager : MonoBehaviour
{
    private enum Stage
    {
        Dormant,
        PlaceTissue,
        PlaceShoe,
        FoldTissue,
        CloseLid,
        Complete
    }

    private static readonly Vector3 BoxingBoxPosition = new(-11.488f, 1.673f, -18.529f);
    private static readonly Quaternion BoxingBoxRotation = Quaternion.Euler(0f, 270f, 0f);

    private static readonly Vector3 RemovedLidLocalPosition = new(5.04f, -0.73f, -2.59f);
    private static readonly Quaternion RemovedLidLocalRotation = Quaternion.Euler(-5.307f, 19.538f, -18.802f);

    private static readonly Vector3 TissueRootOpenLocalPosition = new(0.06117022f, -0.3425305f, -0.1346563f);
    private static readonly Quaternion TissueRootOpenLocalRotation = Quaternion.Euler(0f, 0.422f, 0f);
    private static readonly Vector3 TissueBottomOpenLocalPosition = new(-0.0898f, 0.466f, 0f);
    private static readonly Quaternion TissueBottomOpenLocalRotation = Quaternion.Euler(-89.98f, 0f, 0f);
    private static readonly Vector3 TissueSideOpenLocalPosition = new(-0.085f, 1.3521f, -1.459f);
    private static readonly Quaternion TissueSideOpenLocalRotation = Quaternion.identity;
    private static readonly Vector3 TissueTopOpenLocalPosition = new(-0.07f, 3.117f, -2.8f);
    private static readonly Quaternion TissueTopOpenLocalRotation = Quaternion.Euler(-235.072f, 1.220993f, 0.4219971f);
    private static readonly Vector3 TissueTopClosedLocalPosition = new(-0.09f, 2.12f, 0.108f);
    private static readonly Quaternion TissueTopClosedLocalRotation = Quaternion.Euler(-94.779f, 179.974f, 180.026f);

    private static readonly Vector3 LeftShoeBoxLocalPosition = new(-0.277f, 0.06f, 0.616f);
    private static readonly Quaternion LeftShoeBoxLocalRotation = Quaternion.Euler(90f, 270f, 0f);

    [SerializeField] private float tissuePlacementTolerance = 0.28f;
    [SerializeField] private float shoePlacementTolerance = 0.34f;
    [SerializeField] private float foldTravelRequired = 0.20f;
    [SerializeField] private float foldSnapThreshold = 0.64f;
    [SerializeField] private float lidPlacementTolerance = 0.38f;

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel panel;
    private Stage stage;

    private Transform shoeBox;
    private Transform boxLid;
    private Transform tissueRoot;
    private Transform tissueBottom;
    private Transform tissueSide;
    private Transform tissueTop;
    private Transform tissuePickup;
    private Transform leftShoe;
    private Transform rightShoe;

    private XRGrabInteractable tissuePickupGrab;
    private XRGrabInteractable shoeGrab;
    private XRGrabInteractable tissueTopGrab;
    private XRGrabInteractable lidGrab;

    private GameObject tissuePlacementHighlight;
    private GameObject shoePlacementHighlight;
    private GameObject tissueTopHighlight;
    private GameObject lidPlacementHighlight;

    private IXRSelectInteractor foldInteractor;
    private Vector3 foldInteractorStart;
    private float foldProgress;
    private bool started;

    public void Begin(
        WorkshopSessionManager owner,
        Transform finishedLeftShoe,
        CuttingAssessmentPanel assistantPanel)
    {
        if (started)
            return;

        session = owner;
        panel = assistantPanel ?? CuttingAssessmentPanel.Create();
        leftShoe = finishedLeftShoe;
        ResolveSceneReferences();
        if (!ValidateSetup())
            return;

        started = true;
        PrepareBoxingStation();
    }

    private void Update()
    {
        switch (stage)
        {
            case Stage.PlaceTissue:
                UpdateTissuePlacement();
                break;
            case Stage.PlaceShoe:
                UpdateShoePlacement();
                break;
            case Stage.FoldTissue:
                UpdateTissueFold();
                break;
            case Stage.CloseLid:
                UpdateLidPlacement();
                break;
        }
    }

    private void ResolveSceneReferences()
    {
        shoeBox = FindTransform("Shoe Box");
        boxLid = FindDescendant(shoeBox, "Lid");
        tissueRoot = FindDescendant(shoeBox, "TissuePaperIN") ?? FindDescendant(shoeBox, "TissuePaper");
        tissueBottom = FindDescendant(tissueRoot, "TissueBottom");
        tissueSide = FindDescendant(tissueRoot, "TissueSide");
        tissueTop = FindDescendant(tissueRoot, "TissueTop");
        tissuePickup = FindRootTransform("TissuePaperMaterials");
        rightShoe = FindTransform("OxfordFinishingShoeRight");
    }

    private bool ValidateSetup()
    {
        Transform missing = shoeBox == null ? shoeBox :
            boxLid == null ? boxLid :
            tissueRoot == null ? tissueRoot :
            tissueBottom == null ? tissueBottom :
            tissueSide == null ? tissueSide :
            tissueTop == null ? tissueTop :
            tissuePickup == null ? tissuePickup :
            leftShoe;

        if (shoeBox != null && boxLid != null && tissueRoot != null &&
            tissueBottom != null && tissueSide != null && tissueTop != null &&
            tissuePickup != null && leftShoe != null)
            return true;

        string missingName = shoeBox == null ? "Shoe Box" :
            boxLid == null ? "Shoe Box/Lid" :
            tissueRoot == null ? "Shoe Box/TissuePaperIN" :
            tissueBottom == null ? "TissueBottom" :
            tissueSide == null ? "TissueSide" :
            tissueTop == null ? "TissueTop" :
            tissuePickup == null ? "TissuePaperMaterials" :
            "OxfordFinishingShoeLeft";
        Debug.LogError("Boxing workflow is missing " + missingName + ".", this);
        panel?.ShowHandoff("BOXING SETUP INCOMPLETE", "Missing object: " + missingName, "Check the saved Workshop Module hierarchy.");
        return false;
    }

    private void PrepareBoxingStation()
    {
        shoeBox.SetPositionAndRotation(BoxingBoxPosition, BoxingBoxRotation);

        boxLid.localPosition = RemovedLidLocalPosition;
        boxLid.localRotation = RemovedLidLocalRotation;
        lidGrab = ConfigureGrab(boxLid.gameObject);
        lidGrab.enabled = false;

        ApplyOpenTissuePose();
        tissueRoot.gameObject.SetActive(false);
        if (rightShoe != null)
            rightShoe.gameObject.SetActive(false);

        tissuePickup.gameObject.SetActive(true);
        tissuePickupGrab = ConfigureGrab(tissuePickup.gameObject);
        tissuePickupGrab.selectExited.RemoveListener(OnTissuePickupReleased);
        tissuePickupGrab.selectExited.AddListener(OnTissuePickupReleased);

        CreateTissuePlacementHighlight();
        SetHighlight(tissuePlacementHighlight, true);
        stage = Stage.PlaceTissue;
        Show(
            "BOXING: PREPARE PAPER",
            "The shoebox is open and ready.",
            "Grab TissuePaperMaterials and release it over the green paper guide inside the box.");
    }

    private void ApplyOpenTissuePose()
    {
        tissueRoot.localPosition = TissueRootOpenLocalPosition;
        tissueRoot.localRotation = TissueRootOpenLocalRotation;
        tissueBottom.localPosition = TissueBottomOpenLocalPosition;
        tissueBottom.localRotation = TissueBottomOpenLocalRotation;
        tissueSide.localPosition = TissueSideOpenLocalPosition;
        tissueSide.localRotation = TissueSideOpenLocalRotation;
        tissueTop.localPosition = TissueTopOpenLocalPosition;
        tissueTop.localRotation = TissueTopOpenLocalRotation;
    }

    private void UpdateTissuePlacement()
    {
        if (tissuePickup == null || IsHeld(tissuePickup))
            return;
        TryAcceptTissuePickup();
    }

    private void OnTissuePickupReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceTissue)
            TryAcceptTissuePickup();
    }

    private void TryAcceptTissuePickup()
    {
        Bounds pickupBounds = GetRendererBounds(tissuePickup.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(tissuePlacementHighlight.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.12f);
        if (!forgivingTarget.Intersects(pickupBounds) &&
            Vector3.Distance(pickupBounds.center, targetBounds.center) > tissuePlacementTolerance)
            return;

        tissuePickupGrab.selectExited.RemoveListener(OnTissuePickupReleased);
        tissuePickup.gameObject.SetActive(false);
        tissueRoot.gameObject.SetActive(true);
        ApplyOpenTissuePose();
        SetHighlight(tissuePlacementHighlight, false);
        BeginShoePlacement();
    }

    private void BeginShoePlacement()
    {
        shoeGrab = ConfigureGrab(leftShoe.gameObject);
        shoeGrab.selectExited.RemoveListener(OnShoeReleased);
        shoeGrab.selectExited.AddListener(OnShoeReleased);
        CreateShoePlacementHighlight();
        SetHighlight(shoePlacementHighlight, true);
        stage = Stage.PlaceShoe;
        Show(
            "BOXING: PLACE SHOE",
            "The tissue paper is open inside the box.",
            "Grab OxfordFinishingShoeLeft and release it over the green shoe guide.");
    }

    private void UpdateShoePlacement()
    {
        if (leftShoe == null || IsHeld(leftShoe))
            return;
        TryAcceptShoe();
    }

    private void OnShoeReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceShoe)
            TryAcceptShoe();
    }

    private void TryAcceptShoe()
    {
        Bounds shoeBounds = GetRendererBounds(leftShoe.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(shoePlacementHighlight.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.14f);
        if (!forgivingTarget.Intersects(shoeBounds) &&
            Vector3.Distance(shoeBounds.center, targetBounds.center) > shoePlacementTolerance)
            return;

        Vector3 shoeWorldScale = leftShoe.lossyScale;
        shoeGrab.selectExited.RemoveListener(OnShoeReleased);
        leftShoe.SetParent(shoeBox, true);
        leftShoe.localPosition = LeftShoeBoxLocalPosition;
        leftShoe.localRotation = LeftShoeBoxLocalRotation;
        SetWorldScale(leftShoe, shoeWorldScale);
        SetBodyStationary(leftShoe.gameObject);
        shoeGrab.enabled = false;
        SetHighlight(shoePlacementHighlight, false);
        BeginTissueFold();
    }

    private void BeginTissueFold()
    {
        foldProgress = 0f;
        tissueTopGrab = ConfigureGrab(tissueTop.gameObject);
        tissueTopGrab.trackPosition = false;
        tissueTopGrab.trackRotation = false;
        tissueTopGrab.selectEntered.RemoveListener(OnTissueTopGrabbed);
        tissueTopGrab.selectExited.RemoveListener(OnTissueTopReleased);
        tissueTopGrab.selectEntered.AddListener(OnTissueTopGrabbed);
        tissueTopGrab.selectExited.AddListener(OnTissueTopReleased);
        CreateTissueTopHighlight();
        SetHighlight(tissueTopHighlight, true);
        stage = Stage.FoldTissue;
        Show(
            "BOXING: COVER SHOE",
            "OxfordFinishingShoeLeft is positioned inside the box.",
            "Grip the highlighted upright TissueTop and pull it across the shoe.");
    }

    private void OnTissueTopGrabbed(SelectEnterEventArgs args)
    {
        foldInteractor = args.interactorObject;
        foldInteractorStart = foldInteractor.transform.position;
        SetHighlight(tissueTopHighlight, false);
    }

    private void UpdateTissueFold()
    {
        if (foldInteractor == null || tissueTopGrab == null || !tissueTopGrab.isSelected)
            return;

        float travel = Vector3.Distance(foldInteractor.transform.position, foldInteractorStart);
        foldProgress = Mathf.Max(foldProgress, Mathf.Clamp01(travel / foldTravelRequired));
        tissueTop.localPosition = Vector3.Lerp(TissueTopOpenLocalPosition, TissueTopClosedLocalPosition, foldProgress);
        tissueTop.localRotation = Quaternion.Slerp(TissueTopOpenLocalRotation, TissueTopClosedLocalRotation, foldProgress);
    }

    private void OnTissueTopReleased(SelectExitEventArgs args)
    {
        foldInteractor = null;
        if (stage != Stage.FoldTissue)
            return;

        if (foldProgress >= foldSnapThreshold)
        {
            CompleteTissueFold();
            return;
        }

        SetHighlight(tissueTopHighlight, true);
        Show(
            "CONTINUE PAPER FOLD",
            $"Fold progress: <b>{foldProgress * 100f:0}%</b>",
            "Grip TissueTop again and pull it farther across the shoe.");
    }

    private void CompleteTissueFold()
    {
        tissueTop.localPosition = TissueTopClosedLocalPosition;
        tissueTop.localRotation = TissueTopClosedLocalRotation;
        tissueTopGrab.selectEntered.RemoveListener(OnTissueTopGrabbed);
        tissueTopGrab.selectExited.RemoveListener(OnTissueTopReleased);
        tissueTopGrab.enabled = false;
        SetBodyStationary(tissueTop.gameObject);
        SetHighlight(tissueTopHighlight, false);
        BeginLidPlacement();
    }

    private void BeginLidPlacement()
    {
        lidGrab.enabled = true;
        lidGrab.selectExited.RemoveListener(OnLidReleased);
        lidGrab.selectExited.AddListener(OnLidReleased);
        CreateLidPlacementHighlight();
        SetHighlight(lidPlacementHighlight, true);
        stage = Stage.CloseLid;
        Show(
            "BOXING: CLOSE BOX",
            "The tissue paper now covers the shoe.",
            "Grab the Lid and release it over the green lid guide on the box.");
    }

    private void UpdateLidPlacement()
    {
        if (boxLid == null || IsHeld(boxLid))
            return;
        TryAcceptLid();
    }

    private void OnLidReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.CloseLid)
            TryAcceptLid();
    }

    private void TryAcceptLid()
    {
        Bounds lidBounds = GetRendererBounds(boxLid.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(lidPlacementHighlight.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.14f);
        if (!forgivingTarget.Intersects(lidBounds) &&
            Vector3.Distance(lidBounds.center, targetBounds.center) > lidPlacementTolerance)
            return;

        lidGrab.selectExited.RemoveListener(OnLidReleased);
        boxLid.SetParent(shoeBox, true);
        boxLid.localPosition = Vector3.zero;
        boxLid.localRotation = Quaternion.identity;
        SetBodyStationary(boxLid.gameObject);
        lidGrab.enabled = false;
        SetHighlight(lidPlacementHighlight, false);
        stage = Stage.Complete;
        Show(
            "FINISHING & BOXING COMPLETE",
            "OxfordFinishingShoeLeft is covered and the lid is closed.",
            "Packaging is complete.");
        session?.TryCompleteCurrentProcess(true, "Left Oxford shoe was finished and boxed successfully.");
    }

    private void CreateTissuePlacementHighlight()
    {
        if (tissuePlacementHighlight != null)
            return;
        tissuePlacementHighlight = CreateGhost(tissueRoot.gameObject, "Tissue Paper Placement Highlight", tissueRoot.parent);
    }

    private void CreateShoePlacementHighlight()
    {
        if (shoePlacementHighlight != null)
            return;
        shoePlacementHighlight = CreateGhost(leftShoe.gameObject, "Boxed Shoe Placement Highlight", shoeBox);
        Transform ghost = shoePlacementHighlight.transform;
        Vector3 shoeScale = leftShoe.lossyScale;
        ghost.localPosition = LeftShoeBoxLocalPosition;
        ghost.localRotation = LeftShoeBoxLocalRotation;
        SetWorldScale(ghost, shoeScale);
    }

    private void CreateTissueTopHighlight()
    {
        if (tissueTopHighlight != null)
            return;
        tissueTopHighlight = CreateGhost(tissueTop.gameObject, "TissueTop Fold Highlight", tissueTop.parent);
        tissueTopHighlight.transform.localPosition = TissueTopOpenLocalPosition;
        tissueTopHighlight.transform.localRotation = TissueTopOpenLocalRotation;
    }

    private void CreateLidPlacementHighlight()
    {
        if (lidPlacementHighlight != null)
            return;
        lidPlacementHighlight = CreateGhost(boxLid.gameObject, "Lid Placement Highlight", shoeBox);
        lidPlacementHighlight.transform.localPosition = Vector3.zero;
        lidPlacementHighlight.transform.localRotation = Quaternion.identity;
    }

    private static GameObject CreateGhost(GameObject source, string name, Transform parent)
    {
        GameObject ghost = Instantiate(source, parent);
        ghost.name = name;
        foreach (XRGrabInteractable grab in ghost.GetComponentsInChildren<XRGrabInteractable>(true))
            grab.enabled = false;
        foreach (Collider collider in ghost.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (Rigidbody body in ghost.GetComponentsInChildren<Rigidbody>(true))
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        Material material = CreateHighlightMaterial();
        foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
                renderer.sharedMaterial = material;
            else
            {
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = material;
                renderer.sharedMaterials = materials;
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        ghost.SetActive(false);
        return ghost;
    }

    private static Material CreateHighlightMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                        Shader.Find("Unlit/Color") ??
                        Shader.Find("Standard");
        Material material = new(shader);
        Color color = new(0.10f, 1f, 0.32f, 0.38f);
        material.color = color;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        return material;
    }

    private void Show(string title, string status, string instruction)
    {
        panel ??= CuttingAssessmentPanel.Create();
        panel.ShowHandoff(title, status, instruction);
    }

    private static void SetHighlight(GameObject highlight, bool visible)
    {
        if (highlight != null)
            highlight.SetActive(visible);
    }

    private static XRGrabInteractable ConfigureGrab(GameObject target)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body == null)
            body = target.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;
        body.detectCollisions = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        Collider collider = target.GetComponent<Collider>();
        if (collider == null)
            collider = AddBoundsCollider(target);
        collider.enabled = true;
        collider.isTrigger = false;

        XRGrabInteractable grab = target.GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = target.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        grab.colliders.Add(collider);
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = false;
        grab.snapToColliderVolume = true;
        grab.reinitializeDynamicAttachEverySingleGrab = true;
        grab.attachEaseInTime = 0f;
        grab.trackPosition = true;
        grab.trackRotation = true;
        grab.enabled = true;
        return grab;
    }

    private static Collider AddBoundsCollider(GameObject target)
    {
        Bounds bounds = GetRendererBounds(target.GetComponentsInChildren<Renderer>(true));
        BoxCollider box = target.AddComponent<BoxCollider>();
        box.center = target.transform.InverseTransformPoint(bounds.center);
        Vector3 scale = target.transform.lossyScale;
        box.size = new Vector3(
            Mathf.Max(0.04f, bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x))),
            Mathf.Max(0.025f, bounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y))),
            Mathf.Max(0.04f, bounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z))));
        return box;
    }

    private static void SetBodyStationary(GameObject target)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body == null)
            return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = true;
    }

    private static bool IsHeld(Transform target)
    {
        XRGrabInteractable grab = target.GetComponentInParent<XRGrabInteractable>();
        return grab != null && grab.isSelected;
    }

    private static Bounds GetRendererBounds(Renderer[] renderers)
    {
        bool found = false;
        Bounds bounds = default;
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer.bounds.size.sqrMagnitude < 0.0000001f)
                continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
                bounds.Encapsulate(renderer.bounds);
        }
        return found ? bounds : new Bounds(Vector3.zero, Vector3.one * 0.05f);
    }

    private static Transform FindTransform(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Transform FindRootTransform(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.parent == null && string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Transform FindDescendant(Transform root, string exactName)
    {
        if (root == null)
            return null;
        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static void SetWorldScale(Transform target, Vector3 desiredWorldScale)
    {
        if (target.parent == null)
        {
            target.localScale = desiredWorldScale;
            return;
        }
        Vector3 parentScale = target.parent.lossyScale;
        target.localScale = new Vector3(
            desiredWorldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            desiredWorldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
            desiredWorldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
    }

}
