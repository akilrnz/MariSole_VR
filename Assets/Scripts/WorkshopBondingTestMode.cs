using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Editor-only shortcut for testing bonding without replaying selection,
/// tracing, and cutting. Disable Start At Bonding to restore the full flow.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkshopBondingTestMode : MonoBehaviour
{
    [Header("Play Mode Test Start")]
    [SerializeField] private bool startAtBonding = true;
    [SerializeField] private string shoeId = "oxford";
    [SerializeField] private PatternTray patternTray;
    [SerializeField] private GluingTableTrayZone gluingTableTrayZone;

    public bool StartAtBonding => startAtBonding;

#if UNITY_EDITOR
    public bool TryBegin(WorkshopSessionManager session)
    {
        if (!startAtBonding || session == null)
            return false;

        ShoeDefinition shoe = FindShoe(session);
        PatternManager patternManager = FindFirstObjectByType<PatternManager>(
            FindObjectsInactive.Include);
        patternTray ??= FindFirstObjectByType<PatternTray>(FindObjectsInactive.Include);
        gluingTableTrayZone ??= FindFirstObjectByType<GluingTableTrayZone>(
            FindObjectsInactive.Include);

        if (shoe == null || patternManager == null || patternTray == null ||
            gluingTableTrayZone == null)
        {
            Debug.LogError(
                "Bonding Test Mode needs a shoe, PatternManager, PatternTray, and GluingTableTrayZone.",
                this);
            return false;
        }

        if (!patternManager.ConfigureForShoe(shoe))
        {
            Debug.LogError("Bonding Test Mode could not load the selected shoe patterns.", this);
            return false;
        }

        patternManager.PrepareCutPiecesForHandoff();
        List<CutPatternPiece> pieces = FindPreparedPieces(shoe);
        bool isDerby = string.Equals(shoe.ShoeId, "derby", StringComparison.OrdinalIgnoreCase);
        if (isDerby && !TrySelectDerbyPair(shoe, pieces, out pieces))
        {
            patternManager.HideAllShoeContent();
            return false;
        }
        if (pieces.Count == 0)
        {
            Debug.LogError("Bonding Test Mode found no prepared cut pattern pieces.", this);
            return false;
        }

        patternTray.Configure(pieces.Count);
        foreach (CutPatternPiece piece in pieces)
            patternTray.AcceptPiece(piece);

        if (!gluingTableTrayZone.SnapPreparedTestTray(patternTray))
        {
            Debug.LogError("Bonding Test Mode could not snap the prepared tray into the Gluing Table zone.", this);
            return false;
        }

        session.BeginBondingTestMode(shoe);
        StartCoroutine(PositionPlayerAtStation());
        Debug.Log(
            $"Bonding Test Mode prepared {pieces.Count} cut piece(s) on the gluing table. " +
            "Disable Start At Bonding on Workshop Bonding Test Mode to restore the full workflow.",
            this);
        return true;
    }
#endif

    private ShoeDefinition FindShoe(WorkshopSessionManager session)
    {
        foreach (ShoeDefinition candidate in session.AvailableShoes)
        {
            if (candidate != null && string.Equals(
                    candidate.ShoeId,
                    shoeId,
                    StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return null;
    }

    private bool TrySelectDerbyPair(
        ShoeDefinition shoe, List<CutPatternPiece> prepared, out List<CutPatternPiece> pair)
    {
        List<CutPatternPiece> selected = new(8);
        pair = selected;
        foreach (ShoePatternDefinition pattern in shoe.Patterns)
        {
            string stableId = $"{shoe.ShoeId}_{pattern.PatternId}";
            foreach (WorkshopShoeSide side in new[] { WorkshopShoeSide.Left, WorkshopShoeSide.Right })
            {
                CutPatternPiece piece = prepared.Find(candidate =>
                    candidate != null && candidate.gameObject.activeInHierarchy && !selected.Contains(candidate) &&
                    string.Equals(candidate.PatternId, stableId, StringComparison.OrdinalIgnoreCase) &&
                    candidate.TryGetComponent(out WorkshopTrayItemIdentity identity) && identity.ShoeSide == side);
                if (piece == null)
                {
                    Debug.LogError($"Derby bonding test is missing '{stableId}' for the {side} shoe.", this);
                    return false;
                }
                pair.Add(piece);
            }
        }

        if (pair.Count != 8)
        {
            Debug.LogError($"Derby bonding test needs 8 cutouts, found {pair.Count}.", this);
            return false;
        }

        // Keep extra authored copies intact. Hide them only in this Play Mode run.
        foreach (CutPatternPiece piece in prepared)
            if (!pair.Contains(piece))
                piece.gameObject.SetActive(false);
        return true;
    }

    private static List<CutPatternPiece> FindPreparedPieces(ShoeDefinition shoe)
    {
        List<CutPatternPiece> result = new();
        string prefix = shoe.ShoeId + "_";
        foreach (CutPatternPiece piece in FindObjectsByType<CutPatternPiece>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (piece == null || string.IsNullOrWhiteSpace(piece.PatternId) ||
                !piece.PatternId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            result.Add(piece);
        }
        return result;
    }

    private IEnumerator PositionPlayerAtStation()
    {
        yield return null;
        if (gluingTableTrayZone == null)
            yield break;

        XROrigin origin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (origin == null)
            yield break;

        Camera camera = origin.Camera != null
            ? origin.Camera
            : origin.GetComponentInChildren<Camera>(true);
        if (camera == null)
            yield break;

        Transform surface = GameObject.Find("Gluing Work Surface")?.transform;
        Transform reference = surface != null ? surface : gluingTableTrayZone.transform;
        Vector3 tableCenter = surface != null
            ? surface.TransformPoint(new Vector3(0.20f, 0f, 0.20f))
            : gluingTableTrayZone.transform.position;
        Vector3 approach = Vector3.ProjectOnPlane(reference.right, Vector3.up).normalized;
        if (approach.sqrMagnitude < 0.001f) approach = Vector3.right;
        Vector3 station = tableCenter + approach * 1.0f;
        // Start beside the table (not inside it) and look at the workspace.
        // Repeat after the initial XR origin/tracking update in the first frames.
        for (int i = 0; i < 2; i++)
        {
            station.y = camera.transform.position.y;
            origin.MatchOriginUpCameraForward(Vector3.up, -approach);
            origin.MoveCameraToWorldLocation(station);
            yield return null;
        }
    }
}
