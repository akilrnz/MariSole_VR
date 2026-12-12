using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed partial class FinishingBoxingWorkflowManager
{
    private enum LacePullPhase { None, AwaitEndPickup, Feeding, AwaitRegrab, Pulling }
    private const float LacePullDistance = 0.038f;
    private Transform laceContainer, installedLaceRow, laceEyeletA, laceEyeletB, looseLaceTip;
    private Transform laceCarryAnchor;
    private readonly List<(Transform Mesh, Transform EyeletA, Transform EyeletB)> laceRows = new();
    // The route is interleaved so each visible bar is finished bottom-to-top.
    // A pass takes one end under the tongue from Entry to Exit. Between passes
    // that end travels over the shoe from its previous exit to the next entry.
    private static readonly (int End, string Entry, string Exit, int RevealBar)[] DerbySixRowLaceRoute =
    {
        (0, "A1", "B3", 0), (1, "B1", "B2", 1), (1, "A2", "A4", 2),
        (0, "A3", "A5", 3), (1, "B4", "A6", 4), (0, "B5", "B6", 5)
    };
    private static readonly (int End, string Entry, string Exit, int RevealBar)[] OxfordSixRowLaceRoute =
    {
        (0, "B1", "B3", 0), (1, "A1", "A2", 1), (1, "B2", "B4", 2),
        (0, "A3", "A5", 3), (1, "A4", "A6", 4), (0, "B5", "B6", 5)
    };
    private readonly (XRGrabInteractable Grab, MeshFilter Mesh, BoxCollider Collider, Transform Tip)[] routedEnds = new (XRGrabInteractable, MeshFilter, BoxCollider, Transform)[2];
    private readonly Transform[] routedEndExits = new Transform[2];
    private (int End, string Entry, string Exit, int RevealBar)[] activeLaceRoute;
    private int laceRouteIndex = -1;
    private bool laceRouteSidesFlipped;
    private bool HasSixRowRoute => laceRouteIndex >= 0;
    private int laceRowIndex;
    private XRSimpleInteractable laceDispenser;
    private XRGrabInteractable looseLaceGrab;
    private Collider lacePickupCollider;
    private XRBaseInputInteractor[] laceHands;
    private readonly HashSet<XRBaseInputInteractor> heldLaceIndexInputs = new();
    private XRBaseInputInteractor indexLaceHand;
    private Vector3 indexLaceOffset;
    private Quaternion indexLaceRotation;
    private GameObject laceGuide;
    private GameObject lacingBlueprint;
    private LineRenderer laceBridge;
    private Mesh dispensedLaceMesh;
    private Mesh dispensedAgletMesh;
    private MeshFilter looseLaceMeshFilter;
    private BoxCollider looseLaceCollider;
    private Material dispensedLaceMaterial;
    private FinishingLooseLaceStyle looseLaceStyle;
    private float AgletLength => looseLaceStyle != null ? looseLaceStyle.AgletLength : FinishingLooseLaceStyle.DefaultAgletLength;
    private float LaceTipExposure => Mathf.Min(0.012f, AgletLength * 0.9f);
    private Color LaceTipColor(int tip) => looseLaceStyle != null ? looseLaceStyle.TipColor(tip) : FinishingLooseLaceStyle.DefaultTipColor(tip);
    private LacePullPhase lacePullPhase;
    private float laceFeedElapsed;
    private Vector3 lacePullHandStart;
    private Vector3 laceFeedTailStart;
    private XRBaseInputInteractor laceGripToRelease;
    private Vector3 previousLaceTip;
    private bool laceDispensing, firstEyeletThreaded, hasLaceTipSample, laceArmed;

    private bool TryResolveLaceCheckpoint(Transform laceSegments)
    {
        laceContainer ??= FindTransform("ShoelaceContainer");
        Transform firstRow = FindDirectOrNested(laceSegments, "LACE1");
        return laceContainer != null && firstRow != null &&
            FinishingLaceEyelets.TryResolveSegment(firstRow, out _, out _);
    }

    private bool BeginShoeLacing()
    {
        if (laces == null) return false;
        laceContainer ??= FindTransform("ShoelaceContainer");
        if (laceContainer == null)
        {
            Debug.LogWarning("Finishing lacing: ShoelaceContainer was not found.", this);
            return false;
        }
        laceRows.Clear();
        foreach (Transform segment in laces)
        {
            if (FinishingLaceEyelets.GetRowNumber(segment) == 0) continue;
            if (FinishingLaceEyelets.TryResolveSegment(segment, out Transform a, out Transform b))
                laceRows.Add((segment, a, b));
            else
                Debug.LogWarning($"Finishing lacing: {finishingShoe.name}/{segment.name} is missing usable eyelet targets.", segment);
        }
        if (laceRows.Count == 0) return false;
        laceRows.Sort((a, b) => FinishingLaceEyelets.GetRowNumber(a.Mesh).CompareTo(FinishingLaceEyelets.GetRowNumber(b.Mesh)));
        laceRowIndex = 0;
        // Oxford and Derby share finishing meshes; the selected shoe, not the
        // mesh name, determines which route we teach.
        activeLaceRoute = HasSixAuthoredRows()
            ? (string.Equals(session.SelectedShoe.ShoeId, "oxford", System.StringComparison.OrdinalIgnoreCase)
                ? OxfordSixRowLaceRoute : DerbySixRowLaceRoute)
            : null;
        laceRouteIndex = activeLaceRoute != null ? 0 : -1;
        looseLaceStyle = FindFirstObjectByType<FinishingLooseLaceStyle>(FindObjectsInactive.Include);
        if (HasSixRowRoute)
        {
            OrientLaceRouteOnShoe();
            SelectRoutedPass();
            if (!WorkshopGuidanceMode.IsGuided)
                lacingBlueprint = FinishingLacingBlueprint.Create(finishingTable, leftWorkTarget, rightWorkTarget,
                    session.SelectedShoe.DisplayName, activeLaceRoute, LaceTipColor(0), LaceTipColor(1),
                    activeLaceRoute == OxfordSixRowLaceRoute);
        }
        else SelectLaceRow();

        foreach (Transform segment in laces) segment.gameObject.SetActive(false);
        laces.gameObject.SetActive(true);
        lacePickupCollider = laceContainer.GetComponent<Collider>() ?? AddBoundsCollider(laceContainer.gameObject);
        laceDispenser = laceContainer.GetComponent<XRSimpleInteractable>() ??
            laceContainer.gameObject.AddComponent<XRSimpleInteractable>();
        laceDispenser.colliders.Clear();
        if (lacePickupCollider != null) laceDispenser.colliders.Add(lacePickupCollider);
        laceDispenser.selectEntered.RemoveListener(OnLaceContainerSelected);
        laceDispenser.selectEntered.AddListener(OnLaceContainerSelected);
        laceDispenser.enabled = true;
        laceHands = FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (XRBaseInputInteractor hand in laceHands)
            if (hand != null && IsLaceIndexHeld(hand)) heldLaceIndexInputs.Add(hand);
        stage = Stage.Lacing;
        GuidedToolCue.Show(laceContainer, false);
        Show("SHOELACE CONTAINER", $"The {activeFinishingSide.ToString().ToLowerInvariant()} shoe is ready for lacing.",
            HasSixRowRoute ? "Take one shoelace with Grip or index trigger. You will thread both ends." :
                "Use Grip or hold the index trigger near the Shoelace Container to take a lace.");
        return true;
    }

    private bool HasSixAuthoredRows()
    {
        if (session?.UsesPairedShoeHandoff != true || laceRows.Count != 6) return false;
        for (int i = 0; i < 6; i++)
            if (FinishingLaceEyelets.GetRowNumber(laceRows[i].Mesh) != i + 1) return false;
        return true;
    }

    private Transform RoutedEyelet(string name)
    {
        var bottom = laceRows[0];
        var row = laceRows[name[1] - '1'];
        bool reversed = Vector3.Dot(bottom.EyeletB.position - bottom.EyeletA.position,
            row.EyeletB.position - row.EyeletA.position) < 0f;
        bool wantsAuthoredA = ((name[0] == 'A') != laceRouteSidesFlipped) != reversed;
        return wantsAuthoredA ? row.EyeletA : row.EyeletB;
    }

    private void OrientLaceRouteOnShoe()
    {
        // Route numbers are toe-to-ankle even if an imported model was named in
        // reverse. A/B follow the diagram when viewed from the toe.
        Vector3 first = (laceRows[0].EyeletA.position + laceRows[0].EyeletB.position) * 0.5f;
        Vector3 last = (laceRows[5].EyeletA.position + laceRows[5].EyeletB.position) * 0.5f;
        Transform heel = FindDirectOrNested(finishingShoe, "Heel");
        if (heel != null && TryGetRendererBounds(heel, out Bounds heelBounds) &&
            (first - heelBounds.center).sqrMagnitude < (last - heelBounds.center).sqrMagnitude)
        {
            laceRows.Reverse();
            (first, last) = (last, first);
        }
        Vector3 rightFromToe = Vector3.Cross(Vector3.up, last - first);
        laceRouteSidesFlipped = Vector3.Dot(rightFromToe, laceRows[0].EyeletB.position - laceRows[0].EyeletA.position) < 0f;
        // The latest Oxford photo labels B on the left and A on the right.
        if (activeLaceRoute == OxfordSixRowLaceRoute) laceRouteSidesFlipped = !laceRouteSidesFlipped;
    }

    private void SelectRoutedPass()
    {
        var pass = activeLaceRoute[laceRouteIndex];
        installedLaceRow = laceRows[pass.Entry[1] - '1'].Mesh;
        laceEyeletA = RoutedEyelet(pass.Entry);
        laceEyeletB = RoutedEyelet(pass.Exit);
        firstEyeletThreaded = hasLaceTipSample = laceArmed = false;
        ClearLaceBridge();
    }

    private string CurrentLaceLabel => HasSixRowRoute
        ? $"{activeFinishingSide} shoe · Tip {activeLaceRoute[laceRouteIndex].End + 1}"
        : $"{activeFinishingSide} shoe · {installedLaceRow.name}";

    private void SelectLaceRow()
    {
        (installedLaceRow, laceEyeletA, laceEyeletB) = laceRows[laceRowIndex];
        firstEyeletThreaded = hasLaceTipSample = laceArmed = false;
        ClearLaceBridge();
    }

    private bool UsesPullPrototype => activeFinishingSide == WorkshopShoeSide.Left &&
        installedLaceRow != null && FinishingLaceEyelets.GetRowNumber(installedLaceRow) <= 2;

    private void OnLaceContainerSelected(SelectEnterEventArgs args)
        => QueueLacePickup(args.interactorObject);

    private void QueueLacePickup(IXRSelectInteractor hand, XRBaseInputInteractor indexHand = null)
    {
        if (stage != Stage.Lacing || hand == null || laceDispensing || IsLooseLaceHeld() ||
            (HasSixRowRoute && looseLaceGrab != null) ||
            lacePullPhase != LacePullPhase.None || laceCarryAnchor != null) return;
        laceDispensing = true;
        StartCoroutine(DispenseLaceToHand(hand, indexHand));
    }

    private IEnumerator DispenseLaceToHand(IXRSelectInteractor hand, XRBaseInputInteractor indexHand)
    {
        yield return null;
        laceDispensing = false;
        if (stage != Stage.Lacing || hand == null || laceDispenser == null || IsLooseLaceHeld()) yield break;
        if (indexHand != null && (!indexHand.isActiveAndEnabled || !IsLaceIndexHeld(indexHand))) yield break;
        var manager = laceDispenser.interactionManager;
        if (manager == null) yield break;
        if (hand.IsSelecting(laceDispenser)) manager.SelectExit(hand, laceDispenser);
        else if (hand.hasSelection) yield break;
        RemoveDispensedLace();
        GameObject lace = CreateDispensedLace(hand.transform);
        looseLaceGrab = ConfigureGrab(lace, false);
        looseLaceGrab.selectMode = InteractableSelectMode.Single;
        looseLaceGrab.retainTransformParent = false;
        if (HasSixRowRoute) CreateSecondRoutedEnd();
        if (indexHand != null) BeginIndexLaceHold(indexHand);
        else manager.SelectEnter(hand, looseLaceGrab);
        hasLaceTipSample = laceArmed = false;
        ShowLaceEyelet();
    }

    private GameObject CreateDispensedLace(Transform hand)
    {
        var lace = new GameObject("Shoelace (Dispensed Cord)");
        lace.transform.SetPositionAndRotation(hand.position, hand.rotation);

        FinishingLooseLaceStyle.Build(looseLaceStyle, out dispensedLaceMesh, out dispensedAgletMesh, out Vector3 tip);
        looseLaceMeshFilter = lace.AddComponent<MeshFilter>();

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ??
            installedLaceRow.GetComponentInChildren<Renderer>(true)?.sharedMaterial?.shader ?? Shader.Find("Standard");
        dispensedLaceMaterial = new Material(shader) { name = "Dispensed Shoelace Surface" };
        ConfigureLaceRenderSurface(lace, 0);

        looseLaceCollider = lace.AddComponent<BoxCollider>();
        looseLaceTip = new GameObject("LaceTip").transform;
        looseLaceTip.SetParent(lace.transform, false);
        looseLaceTip.localPosition = tip;
        SetLaceAgletOnly(false);
        return lace;
    }

    private void ConfigureLaceRenderSurface(GameObject lace, int tip)
    {
        var renderer = lace.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { dispensedLaceMaterial, dispensedLaceMaterial };
        SetLaceSurface(renderer, 0, looseLaceStyle != null ? looseLaceStyle.CordColor : FinishingLooseLaceStyle.DefaultCordColor, 0.14f);
        SetLaceSurface(renderer, 1, LaceTipColor(tip), 0.32f);
    }

    private void CreateSecondRoutedEnd()
    {
        looseLaceGrab.name = "Shoelace Tip 1";
        routedEnds[0] = (looseLaceGrab, looseLaceMeshFilter, looseLaceCollider, looseLaceTip);
        var other = new GameObject("Shoelace Tip 2");
        looseLaceMeshFilter = other.AddComponent<MeshFilter>();
        ConfigureLaceRenderSurface(other, 1);
        looseLaceCollider = other.AddComponent<BoxCollider>();
        looseLaceTip = new GameObject("LaceTip").transform;
        looseLaceTip.SetParent(other.transform, false);
        looseLaceTip.localPosition = routedEnds[0].Tip.localPosition;
        SetLaceAgletOnly(false);
        looseLaceGrab = ConfigureGrab(other, false);
        looseLaceGrab.selectMode = InteractableSelectMode.Single;
        looseLaceGrab.retainTransformParent = false;
        routedEnds[1] = (looseLaceGrab, looseLaceMeshFilter, looseLaceCollider, looseLaceTip);
        string otherEntry = activeLaceRoute[1].Entry;
        Vector3 entry = RoutedEyelet(otherEntry).position;
        Vector3 side = (entry - laceEyeletA.position).normalized;
        SetLaceTipPose(entry + side * 0.035f + Vector3.up * 0.03f, -side);
        looseLaceCollider.enabled = false;
        looseLaceGrab.enabled = false;
        BindRoutedEnd(0);
    }

    private void BindRoutedEnd(int end) =>
        (looseLaceGrab, looseLaceMeshFilter, looseLaceCollider, looseLaceTip) = routedEnds[end];

    private void ParkRoutedEnd(Vector3 exit)
    {
        SetLaceTipPose(exit + Vector3.up * LaceTipExposure, Vector3.up);
        looseLaceCollider.enabled = false;
        looseLaceGrab.enabled = false;
    }

    private void SetLaceAgletOnly(bool agletOnly)
    {
        looseLaceMeshFilter.sharedMesh = agletOnly ? dispensedAgletMesh : dispensedLaceMesh;
        Bounds bounds = dispensedLaceMesh.bounds;
        looseLaceCollider.center = agletOnly ? looseLaceTip.localPosition - Vector3.forward * (AgletLength * 0.5f) : bounds.center;
        looseLaceCollider.size = agletOnly ? new Vector3(0.024f, 0.024f, Mathf.Max(0.024f, AgletLength)) :
            bounds.size + Vector3.one * 0.012f;
    }

    private static void SetLaceSurface(Renderer renderer, int slot, Color color, float smoothness)
    {
        var properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", color);
        properties.SetColor("_Color", color);
        properties.SetFloat("_Smoothness", smoothness);
        renderer.SetPropertyBlock(properties, slot);
    }

    private void RemoveDispensedLace()
    {
        for (int i = 0; i < routedEnds.Length; i++)
        {
            XRGrabInteractable end = routedEnds[i].Grab;
            if (end != null && end != looseLaceGrab)
            {
                end.enabled = false;
                end.gameObject.SetActive(false);
                Destroy(end.gameObject);
            }
            routedEnds[i] = default;
            routedEndExits[i] = null;
        }
        if (looseLaceGrab != null)
        {
            looseLaceGrab.enabled = false;
            looseLaceGrab.gameObject.SetActive(false);
            Destroy(looseLaceGrab.gameObject);
        }
        if (dispensedLaceMesh != null) Destroy(dispensedLaceMesh);
        if (dispensedAgletMesh != null) Destroy(dispensedAgletMesh);
        if (dispensedLaceMaterial != null) Destroy(dispensedLaceMaterial);
        looseLaceGrab = null;
        looseLaceTip = null;
        dispensedLaceMesh = null;
        dispensedAgletMesh = null;
        looseLaceMeshFilter = null;
        looseLaceCollider = null;
        dispensedLaceMaterial = null;
    }

    private void ShowLaceEyelet()
    {
        GuidedToolCue.Hide();
        Transform target = firstEyeletThreaded ? laceEyeletB : laceEyeletA;
        ShowLaceGuide(target.position);
        if (HasSixRowRoute)
        {
            Show($"THREAD EYELET {activeLaceRoute[laceRouteIndex].Entry}", CurrentLaceLabel,
                "Insert this tip into the highlighted eyelet. It will emerge at the next eyelet in the route.");
            return;
        }
        Show(firstEyeletThreaded ? "LACE SECOND EYELET" : "LACE FIRST EYELET",
            $"{activeFinishingSide} shoe · Row {laceRowIndex + 1}/{laceRows.Count}",
            firstEyeletThreaded ? "Cross the row and push the tip into the opposite hole." :
                "Bring the tip near the first eyelet and push it into the hole.");
    }

    private void ShowLaceGuide(Vector3 position)
    {
        if (laceGuide == null)
        {
            laceGuide = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            laceGuide.name = "Active Lace Eyelet Hint";
            Collider collider = laceGuide.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            laceGuide.transform.localScale = Vector3.one * 0.018f;
        }
        Color tint = LaceTipColor(HasSixRowRoute ? activeLaceRoute[laceRouteIndex].End : 0);
        tint.a = 0.58f;
        GluingPatternSlot.SetGuideColor(laceGuide.GetComponent<Renderer>(), tint);
        laceGuide.transform.position = position;
        WorkshopUnguidedAssist.SetGuide(laceGuide, true);
        // Own the second-press target even if a tool cue from earlier is still registered.
        WorkshopUnguidedAssist.Suggest(laceGuide.transform);
    }

    private void HideLaceGuide()
    {
        if (laceGuide == null) return;
        WorkshopUnguidedAssist.ClearSuggestion(laceGuide.transform);
        WorkshopUnguidedAssist.SetGuide(laceGuide, false);
    }

    private void UpdateShoeLacing()
    {
        ClearFinishingEyeletFlash(dispose: false);
        UpdateLaceHoldInputs();
        if (lacePullPhase != LacePullPhase.None)
        {
            UpdateLacePull();
            return;
        }
        if (laceCarryAnchor != null && looseLaceTip != null)
            DrawPullCord(laceCarryAnchor.position);
        else if (laceRouteIndex == 0 && looseLaceTip != null && routedEnds[1].Tip != null)
            DrawPullCord(LaceCordAttachment(routedEnds[1].Mesh, routedEnds[1].Tip));
        if (looseLaceGrab == null || looseLaceTip == null || !IsLooseLaceHeld())
        {
            hasLaceTipSample = laceArmed = false;
            return;
        }
        Vector3 tip = looseLaceTip.position;
        Transform target = firstEyeletThreaded ? laceEyeletB : laceEyeletA;
        float radius = Mathf.Clamp(Vector3.Distance(laceEyeletA.position, laceEyeletB.position) * 0.34f, 0.007f, 0.023f);
        float distance = Vector3.Distance(tip, target.position);
        if (firstEyeletThreaded)
            DrawPullCord(laceEyeletA.position);
        if (distance > radius + 0.005f)
            laceArmed = true;
        bool inserted = hasLaceTipSample && laceArmed && distance <= radius &&
            Vector3.Distance(previousLaceTip, target.position) - distance >= 0.001f;
        if (!inserted) CheckFinishingWrongEyelet(tip, previousLaceTip, distance, radius);
        previousLaceTip = tip;
        hasLaceTipSample = true;
        if (!inserted) return;

        PulseLaceHand();
        if (HasSixRowRoute || UsesPullPrototype)
        {
            BeginFeedThroughEyelets();
            return;
        }
        if (!firstEyeletThreaded)
        {
            installedLaceRow.gameObject.SetActive(true);
            firstEyeletThreaded = true;
            hasLaceTipSample = laceArmed = false;
            ShowLaceEyelet();
            session?.RecordEvent("FinishingLaceFirstEyelet", $"{activeFinishingSide} {installedLaceRow.name}: first end anchored.");
            return;
        }
        CompleteLaceRow(false);
    }

    private void CompleteLaceRow(bool pulled)
    {
        if (HasSixRowRoute)
        {
            CompleteRoutedPass();
            return;
        }
        string action = pulled ? "lace pulled through both eyelets" : "both eyelets threaded";
        RecordFinishingLacePass();
        session?.RecordEvent("FinishingLaceRowComplete", $"{activeFinishingSide} {installedLaceRow.name}: {action}.");
        Transform exit = laceEyeletB;
        if (++laceRowIndex < laceRows.Count)
        {
            SelectLaceRow();
            laceCarryAnchor = pulled && UsesPullPrototype ? exit : null;
            if (pulled && laceCarryAnchor == null)
            {
                SetLaceAgletOnly(false);
                laceDispenser.enabled = true;
            }
            ShowLaceEyelet();
            return;
        }
        FinishLacingForCurrentShoe();
    }

    private void CompleteRoutedPass()
    {
        var pass = activeLaceRoute[laceRouteIndex];
        routedEndExits[pass.End] = laceEyeletB;
        RecordFinishingLacePass();
        session?.RecordEvent("FinishingLacePassComplete", $"{CurrentLaceLabel}: {pass.Entry} in, {pass.Exit} out.");
        if (++laceRouteIndex == activeLaceRoute.Length)
        {
            FinishRoutedLaceVisuals();
            FinishLacingForCurrentShoe();
            return;
        }

        int nextEnd = activeLaceRoute[laceRouteIndex].End;
        SelectRoutedPass();
        laceCarryAnchor = routedEndExits[nextEnd];
        if (nextEnd == pass.End)
        {
            ShowLaceEyelet();
            return;
        }

        ReleaseCurrentLaceEnd();
        ParkRoutedEnd(routedEndExits[pass.End].position);
        BindRoutedEnd(nextEnd);
        looseLaceCollider.enabled = true;
        looseLaceGrab.enabled = laceGripToRelease == null;
        lacePullPhase = LacePullPhase.AwaitEndPickup;
        ShowLaceGuide(looseLaceTip.position + Vector3.up * 0.022f);
        Show("TAKE THE OTHER LACE END", CurrentLaceLabel, "Use Grip or index trigger to pick up this end of the same shoelace.");
    }

    private void FinishRoutedLaceVisuals()
    {
        Material material = laceRows[0].Mesh.GetComponentInChildren<Renderer>(true)?.sharedMaterial;
        if (material == null) return;
        for (int end = 0; end < routedEndExits.Length; end++)
        {
            Transform exit = routedEndExits[end];
            if (exit == null) continue;
            Vector3 side = (exit.position - routedEndExits[1 - end].position).normalized;
            var tail = new GameObject($"Finished Lace End {(end == 0 ? 'A' : 'B')}").AddComponent<LineRenderer>();
            tail.transform.SetParent(laces, false);
            tail.sharedMaterial = material;
            tail.useWorldSpace = false;
            tail.startWidth = tail.endWidth = 0.0035f;
            tail.numCapVertices = 3;
            tail.positionCount = 3;
            tail.SetPosition(0, laces.InverseTransformPoint(exit.position));
            tail.SetPosition(1, laces.InverseTransformPoint(exit.position + Vector3.up * 0.010f + side * 0.016f));
            tail.SetPosition(2, laces.InverseTransformPoint(exit.position + Vector3.up * 0.004f + side * 0.035f));
        }
    }

    private Vector3 LaceExitDirection => (Vector3.up + (laceEyeletB.position - laceEyeletA.position).normalized * 0.25f).normalized;

    private void BeginFeedThroughEyelets()
    {
        // Reveal the surface bar on insertion; progression still needs a re-grab and pull.
        if (HasSixRowRoute)
        {
            int bar = laceRouteIndex == 0 ? 1 : activeLaceRoute[laceRouteIndex].RevealBar;
            if (bar > 0) laceRows[bar - 1].Mesh.gameObject.SetActive(true);
        }
        else installedLaceRow.gameObject.SetActive(true);

        // Keep the same interactable, but take it out of the player's hand so
        // the exposed end must be deliberately grabbed at the opposite hole.
        laceFeedTailStart = laceCarryAnchor != null ? laceCarryAnchor.position :
            LaceCordAttachment(looseLaceMeshFilter, looseLaceTip);
        ReleaseCurrentLaceEnd();
        looseLaceGrab.enabled = false;
        looseLaceCollider.enabled = false;
        laceDispenser.enabled = false;
        laceCarryAnchor = null;
        ClearLaceBridge();
        HideLaceGuide();
        SetLaceAgletOnly(true);
        laceFeedElapsed = 0f;
        lacePullPhase = LacePullPhase.Feeding;
        string exit = HasSixRowRoute ? activeLaceRoute[laceRouteIndex].Exit : "B";
        Show("THREADING THE LACE", CurrentLaceLabel, $"Watch for the lace tip at eyelet {exit}.");
        session?.RecordEvent("FinishingLaceFirstEyelet", $"{CurrentLaceLabel}: feeding lace to eyelet {exit}.");
    }

    private void ReleaseCurrentLaceEnd()
    {
        if (looseLaceGrab.isSelected)
        {
            IXRSelectInteractor grip = looseLaceGrab.interactorsSelecting[0];
            laceGripToRelease = grip as XRBaseInputInteractor;
            looseLaceGrab.interactionManager?.SelectExit(grip, looseLaceGrab);
        }
        indexLaceHand = null;
    }

    private void UpdateLacePull()
    {
        switch (lacePullPhase)
        {
            case LacePullPhase.Feeding:
            {
                const float entryTime = 0.16f;
                const float insideTime = 0.10f;
                const float exitTime = 0.22f;
                laceFeedElapsed += Time.unscaledDeltaTime;
                MeshRenderer surface = looseLaceMeshFilter.GetComponent<MeshRenderer>();
                if (laceFeedElapsed < entryTime)
                {
                    float t = Mathf.SmoothStep(0f, 1f, laceFeedElapsed / entryTime);
                    SetLaceTipPose(laceEyeletA.position + Vector3.up * Mathf.Lerp(0.01f, -0.016f, t), Vector3.down);
                    DrawPullCord(Vector3.Lerp(laceFeedTailStart, laceEyeletA.position, t));
                }
                else if (laceFeedElapsed < entryTime + insideTime)
                {
                    ClearLaceBridge();
                    surface.enabled = false;
                }
                else
                {
                    ClearLaceBridge();
                    float t = Mathf.SmoothStep(0f, 1f, (laceFeedElapsed - entryTime - insideTime) / exitTime);
                    surface.enabled = true;
                    SetLaceTipPose(laceEyeletB.position + LaceExitDirection * Mathf.Lerp(-0.014f, LaceTipExposure, t),
                        LaceExitDirection);
                    if (t >= 1f) ParkLaceAtExit();
                }
                break;
            }
            case LacePullPhase.AwaitEndPickup:
            case LacePullPhase.AwaitRegrab:
            {
                if (laceGripToRelease != null && (!laceGripToRelease.isActiveAndEnabled ||
                    !laceGripToRelease.selectInput.ReadIsPerformed())) laceGripToRelease = null;
                if (!IsLooseLaceHeld() && laceGripToRelease == null) looseLaceGrab.enabled = true;
                IXRSelectInteractor hand = GetLaceHoldingHand();
                if (hand == null) break;
                if (lacePullPhase == LacePullPhase.AwaitEndPickup)
                {
                    lacePullPhase = LacePullPhase.None;
                    ShowLaceEyelet();
                    break;
                }
                lacePullHandStart = hand.transform.position;
                lacePullPhase = LacePullPhase.Pulling;
                HideLaceGuide();
                Show("PULL THE LACE", CurrentLaceLabel, "Hold the tip and pull up and away to draw the lace through.");
                break;
            }
            case LacePullPhase.Pulling:
            {
                IXRSelectInteractor hand = GetLaceHoldingHand();
                if (hand == null)
                {
                    ParkLaceAtExit();
                    break;
                }
                DrawPullCord(laceEyeletB.position);
                Vector3 pull = hand.transform.position - lacePullHandStart;
                if (pull.sqrMagnitude >= LacePullDistance * LacePullDistance &&
                    Vector3.Dot(pull, LaceExitDirection) >= 0.022f &&
                    Vector3.Dot(looseLaceTip.position - laceEyeletB.position, LaceExitDirection) >= 0.025f)
                {
                    PulseLaceHand();
                    laceGripToRelease = null;
                    lacePullPhase = LacePullPhase.None;
                    CompleteLaceRow(true);
                }
                break;
            }
        }
    }

    private void ParkLaceAtExit()
    {
        ClearLaceBridge();
        SetLaceTipPose(laceEyeletB.position + LaceExitDirection * LaceTipExposure, LaceExitDirection);
        looseLaceCollider.enabled = true;
        looseLaceGrab.enabled = laceGripToRelease == null;
        lacePullPhase = LacePullPhase.AwaitRegrab;
        // Highlight just above the tip so the marker does not cover the aglet.
        ShowLaceGuide(looseLaceTip.position + LaceExitDirection * 0.022f);
        string exit = HasSixRowRoute ? activeLaceRoute[laceRouteIndex].Exit : "B";
        Show($"GRAB THE TIP AT {exit}", CurrentLaceLabel,
            "Release your previous grip, then use Grip or index trigger on the exposed tip.");
    }

    private void SetLaceTipPose(Vector3 tipPosition, Vector3 direction)
    {
        Vector3 upReference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
        Quaternion rotation = Quaternion.LookRotation(direction, upReference);
        looseLaceGrab.transform.SetPositionAndRotation(tipPosition - rotation * looseLaceTip.localPosition, rotation);
    }

    private bool IsLooseLaceHeld() => indexLaceHand != null || looseLaceGrab?.isSelected == true;

    private static bool IsLaceIndexHeld(XRBaseInputInteractor hand)
    {
        if (hand.handedness != InteractorHandedness.None)
        {
            XRNode side = hand.handedness == InteractorHandedness.Left ? XRNode.LeftHand : XRNode.RightHand;
            InputDevice controller = InputDevices.GetDeviceAtXRNode(side);
            if (controller.TryGetFeatureValue(CommonUsages.triggerButton, out bool pressed)) return pressed;
            if (controller.TryGetFeatureValue(CommonUsages.trigger, out float amount)) return amount >= 0.55f;
        }
        return hand.activateInput.ReadIsPerformed();
    }

    private void UpdateLaceHoldInputs()
    {
        if (indexLaceHand != null)
        {
            if (looseLaceGrab != null && indexLaceHand.isActiveAndEnabled &&
                !indexLaceHand.hasSelection && IsLaceIndexHeld(indexLaceHand))
            {
                Transform hand = indexLaceHand.transform;
                looseLaceGrab.transform.SetPositionAndRotation(hand.TransformPoint(indexLaceOffset),
                    hand.rotation * indexLaceRotation);
            }
            else
            {
                indexLaceHand = null;
                if (looseLaceGrab != null && lacePullPhase != LacePullPhase.Feeding && laceGripToRelease == null)
                    looseLaceGrab.enabled = true;
                hasLaceTipSample = laceArmed = false;
            }
        }

        if (laceHands == null) return;
        foreach (XRBaseInputInteractor hand in laceHands)
        {
            if (hand == null) continue;
            bool pressed = hand.isActiveAndEnabled && IsLaceIndexHeld(hand);
            bool indexDown = pressed && heldLaceIndexInputs.Add(hand);
            if (!pressed) heldLaceIndexInputs.Remove(hand);
            if (!hand.isActiveAndEnabled || hand.hasSelection || laceDispensing || IsLooseLaceHeld()) continue;

            float reach = lacePullPhase == LacePullPhase.AwaitRegrab ? 0.04f : 0.08f;
            if (indexDown && lacePullPhase != LacePullPhase.Feeding && looseLaceGrab != null &&
                IsNearLaceCollider(looseLaceCollider, hand.transform.position, reach))
            {
                BeginIndexLaceHold(hand);
                continue;
            }

            bool nearContainer = IsNearLaceCollider(lacePickupCollider, hand.transform.position);
            if (nearContainer && hand.selectInput.ReadWasPerformedThisFrame()) QueueLacePickup(hand);
            else if (indexDown && (nearContainer || hand.IsHovering(laceDispenser))) QueueLacePickup(hand, hand);
        }
    }

    private static bool IsNearLaceCollider(Collider collider, Vector3 point, float reach = 0.08f) =>
        collider != null && collider.enabled && collider.bounds.SqrDistance(point) <= reach * reach;

    private void BeginIndexLaceHold(XRBaseInputInteractor hand)
    {
        // The rig's XRI Select remains on Grip. Index owns only this lace while held.
        Transform lace = looseLaceGrab.transform;
        indexLaceHand = hand;
        indexLaceOffset = hand.transform.InverseTransformPoint(lace.position);
        indexLaceRotation = Quaternion.Inverse(hand.transform.rotation) * lace.rotation;
        looseLaceGrab.enabled = false;
        hasLaceTipSample = laceArmed = false;
    }

    private Vector3 LaceCordAttachment(MeshFilter endMesh, Transform threadingTip)
    {
        // Join the back of the visible piece, not the point that enters the eyelet.
        // After feeding, only the aglet is visible, so join its base instead.
        if (endMesh.sharedMesh == dispensedAgletMesh)
            return threadingTip.position - threadingTip.forward * AgletLength;
        Vector3 tail = looseLaceStyle != null ? looseLaceStyle.TailPosition : FinishingLooseLaceStyle.DefaultTailPosition;
        return endMesh.transform.TransformPoint(tail);
    }

    private void DrawPullCord(Vector3 exit)
    {
        EnsureLaceBridge();
        Vector3 end = LaceCordAttachment(looseLaceMeshFilter, looseLaceTip);
        float sag = Mathf.Min(Vector3.Distance(exit, end) * 0.20f, 0.022f);
        laceBridge.SetPosition(0, exit);
        laceBridge.SetPosition(1, (exit + end) * 0.5f - Vector3.up * sag);
        laceBridge.SetPosition(2, end);
    }

    private void EnsureLaceBridge()
    {
        if (laceBridge == null)
        {
            laceBridge = new GameObject("Anchored Lace").AddComponent<LineRenderer>();
            laceBridge.transform.SetParent(transform, false);
            laceBridge.positionCount = 3;
            laceBridge.useWorldSpace = true;
            laceBridge.startWidth = laceBridge.endWidth = 0.004f;
            laceBridge.numCapVertices = 3;
            Renderer installed = installedLaceRow.GetComponentInChildren<Renderer>(true);
            if (installed != null) laceBridge.sharedMaterial = installed.sharedMaterial;
        }
    }

    private void ClearLaceBridge()
    {
        if (laceBridge == null) return;
        laceBridge.gameObject.SetActive(false);
        Destroy(laceBridge.gameObject);
        laceBridge = null;
    }

    private IXRSelectInteractor GetLaceHoldingHand()
    {
        if (indexLaceHand != null) return indexLaceHand;
        if (looseLaceGrab != null && looseLaceGrab.interactorsSelecting.Count > 0)
            return looseLaceGrab.interactorsSelecting[0];
        return null;
    }

    private void PulseLaceHand()
    {
        IXRSelectInteractor hand = GetLaceHoldingHand();
        if (hand == null) return;
        if (hand is XRBaseInputInteractor input && input.SendHapticImpulse(0.32f, 0.06f))
            return;
        if (hand.handedness == InteractorHandedness.None) return;
        var node = hand.handedness == InteractorHandedness.Left ? XRNode.LeftHand : XRNode.RightHand;
        InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0u, 0.32f, 0.06f);
    }

    private void StopShoeLacing()
    {
        ClearFinishingEyeletFlash(dispose: true);
        latchedWrongEyelet = null;
        if (laceDispenser != null)
        {
            laceDispenser.selectEntered.RemoveListener(OnLaceContainerSelected);
            laceDispenser.enabled = false;
        }
        if (laceGuide != null)
        {
            WorkshopUnguidedAssist.SetGuide(laceGuide, false);
            WorkshopUnguidedAssist.ClearSuggestion(laceGuide.transform);
            Destroy(laceGuide.GetComponent<Renderer>().sharedMaterial);
            Destroy(laceGuide);
        }
        ClearLaceBridge();
        RemoveDispensedLace();
        if (lacingBlueprint != null)
        {
            lacingBlueprint.SetActive(false);
            Destroy(lacingBlueprint);
            lacingBlueprint = null;
        }
        laceDispenser = null;
        laceGuide = null;
        laceBridge = null;
        indexLaceHand = null;
        laceGripToRelease = null;
        laceCarryAnchor = null;
        lacePullPhase = LacePullPhase.None;
        laceRouteIndex = -1;
        activeLaceRoute = null;
        laceRows.Clear();
        installedLaceRow = laceEyeletA = laceEyeletB = null;
        heldLaceIndexInputs.Clear();
        laceDispensing = firstEyeletThreaded = hasLaceTipSample = laceArmed = false;
    }

    private void FinishLacingForCurrentShoe()
    {
        MarkFinishingMilestone(FinishingMilestone.Lacing);
        StopShoeLacing();
        CompleteCurrentFinishingShoe();
    }
}
