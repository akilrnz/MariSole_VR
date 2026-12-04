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

        Transform snapPoint = gluingTableTrayZone.transform.Find("Tray Snap Point");
        if (snapPoint == null)
            snapPoint = gluingTableTrayZone.transform;
        patternTray.SnapTo(snapPoint, snapPoint.position);
        gluingTableTrayZone.SetReady(false);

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
        pair = new List<CutPatternPiece>(8);
        foreach (ShoePatternDefinition pattern in shoe.Patterns)
        {
            string stableId = $"{shoe.ShoeId}_{pattern.PatternId}";
            foreach (string name in new[] { pattern.PatternId, $"{pattern.PatternId} (1)" })
            {
                CutPatternPiece piece = prepared.Find(candidate =>
                    string.Equals(candidate.name.Replace("dervy", "derby", StringComparison.OrdinalIgnoreCase),
                        name.Replace("dervy", "derby", StringComparison.OrdinalIgnoreCase),
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(candidate.PatternId, stableId, StringComparison.OrdinalIgnoreCase));
                if (piece == null)
                {
                    Debug.LogError($"Derby bonding test is missing the cutout '{name}'.", this);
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

        Vector3 station = gluingTableTrayZone.transform.position -
                          gluingTableTrayZone.transform.forward * 1.0f;
        station.y = camera.transform.position.y;
        origin.MoveCameraToWorldLocation(station);
    }
}
