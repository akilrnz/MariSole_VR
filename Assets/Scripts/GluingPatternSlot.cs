using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class GluingPatternSlot : MonoBehaviour
{
    private readonly HashSet<CutPatternPiece> piecesInside = new();
    private readonly HashSet<CutPatternPiece> pending = new();
    private GluingSequenceManager owner;
    private BoxCollider trigger;
    private Renderer guide;
    private bool accepting;
    private bool completed;

    public string ExpectedPatternId { get; private set; }
    public string DisplayName { get; private set; }
    internal Renderer PlacementGuide => guide;

    public Vector3 SnapPosition
    {
        get
        {
            // The collider is deliberately tall so a released piece is easy
            // to detect in VR. It is only an interaction volume, not the
            // physical resting height. The slot transform itself sits on the
            // editable Gluing Work Surface, so place the leather there.
            Vector3 up = transform.up;
            Vector3 origin = transform.position + up * 0.75f;
            RaycastHit[] hits = Physics.RaycastAll(
                origin,
                -up,
                2f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform) ||
                    hit.transform.GetComponentInParent<CutPatternPiece>() != null ||
                    hit.transform.GetComponentInParent<PatternTray>() != null ||
                    hit.transform.GetComponentInParent<WorkshopTrayAccessory>() != null)
                {
                    continue;
                }

                return hit.point + hit.normal * 0.003f;
            }

            return transform.position;
        }
    }

    public void Configure(
        GluingSequenceManager sequenceOwner,
        string expectedPatternId,
        string displayName,
        Renderer slotGuide)
    {
        owner = sequenceOwner;
        ExpectedPatternId = expectedPatternId;
        DisplayName = displayName;
        trigger = GetComponent<BoxCollider>();
        trigger.isTrigger = true;
        guide = slotGuide;
        completed = false;
        SetAccepting(false);
    }

    public void SetAccepting(bool enabled)
    {
        accepting = enabled && !completed;
        trigger ??= GetComponent<BoxCollider>();
        trigger.enabled = accepting;
        if (guide != null && !completed)
        {
            guide.enabled = accepting;
            WorkshopUnguidedAssist.SetGuide(guide, accepting);
        }
    }

    public void MarkCompleted()
    {
        completed = true;
        accepting = false;
        if (trigger != null)
            trigger.enabled = false;
        if (guide != null)
        {
            guide.enabled = false;
            WorkshopUnguidedAssist.SetGuide(guide, false);
        }
        ClearTrackedPieces();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!accepting)
            return;

        CutPatternPiece piece = other.GetComponentInParent<CutPatternPiece>();
        if (piece == null)
            return;

        TrackPiece(piece);
        if (!piece.IsHeld)
            QueueEvaluation(piece);
    }

    private void OnTriggerStay(Collider other)
    {
        if (!accepting)
            return;

        CutPatternPiece piece = other.GetComponentInParent<CutPatternPiece>();
        if (piece == null)
            return;

        TrackPiece(piece);
        if (!piece.IsHeld)
            QueueEvaluation(piece);
    }

    private void LateUpdate()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (!accepting)
            return;

        trigger ??= GetComponent<BoxCollider>();
        if (trigger == null || !trigger.enabled)
            return;

        // XR interaction and physics callbacks can arrive in a different
        // order for kinematic objects. Check the small active-piece set
        // geometrically as a fallback so a visibly released piece always
        // snaps, even when its layer does not report OnTriggerStay.
        foreach (CutPatternPiece piece in FindObjectsByType<CutPatternPiece>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (piece == null || piece.IsHeld)
                continue;

            var grab = piece.GetComponent<
                UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            Collider pieceCollider = piece.GetComponent<Collider>();
            if (grab == null || !grab.enabled || pieceCollider == null ||
                !pieceCollider.enabled ||
                !trigger.bounds.Intersects(pieceCollider.bounds))
            {
                continue;
            }

            TrackPiece(piece);
            QueueEvaluation(piece);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        CutPatternPiece piece = other.GetComponentInParent<CutPatternPiece>();
        if (piece == null)
            return;

        piecesInside.Remove(piece);
        pending.Remove(piece);
        piece.Released -= OnPieceReleased;
    }

    private void OnPieceReleased(CutPatternPiece piece)
    {
        QueueEvaluation(piece);
    }

    private void TrackPiece(CutPatternPiece piece)
    {
        if (!piecesInside.Add(piece))
            return;

        piece.Released -= OnPieceReleased;
        piece.Released += OnPieceReleased;
    }

    private void QueueEvaluation(CutPatternPiece piece)
    {
        if (!accepting || piece == null || !piecesInside.Contains(piece) ||
            !pending.Add(piece))
            return;

        StartCoroutine(EvaluateAfterInteractionUpdate(piece));
    }

    private IEnumerator EvaluateAfterInteractionUpdate(CutPatternPiece piece)
    {
        yield return null;
        pending.Remove(piece);
        if (!accepting || piece == null || piece.IsHeld ||
            !piecesInside.Contains(piece))
        {
            yield break;
        }

        owner?.TryPlacePiece(piece, this);
    }

    private void OnDisable() => ClearTrackedPieces();

    private void ClearTrackedPieces()
    {
        foreach (CutPatternPiece piece in piecesInside)
        {
            if (piece != null)
                piece.Released -= OnPieceReleased;
        }
        piecesInside.Clear();
        pending.Clear();
    }

    public static void SetGuideColor(Renderer target, Color color)
    {
        if (target == null)
            return;

        Material material = target.material;
        // Runtime primitives receive Unity's built-in Standard material by
        // default. Standard is unsupported by URP players and renders pink on
        // Quest, so always move workshop guides to the mobile-safe URP Unlit
        // shader before applying their transparent guide colour.
        Shader guideShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (guideShader != null && material.shader != guideShader)
            material.shader = guideShader;

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        else if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);

        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend"))
            material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_SrcBlend"))
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend"))
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }
}
