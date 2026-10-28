# Nail Placement — Fully Poked Pose Reference

Captured on 2026-10-29 before the scene Nails were changed to their unpoked poses.

Scene path: `OxfordLastingLeft/NailPlacement`

These are the final, fully hammered transforms. Preserve them as the destination poses for the three-strike Nail animation.

## Nail1

- Local position: `(0, 0, 0)`
- Local Euler rotation: `(34.8854, 294.8492, 296.0856)`
- Local scale: `(1, 0.401613832, 0.73224)`
- World position: `(-6.0904, 1.7738, -22.4653)`
- World Euler rotation: `(34.8854, 294.8492, 296.0856)`
- World lossy scale: `(1, 0.401613861, 0.73224)`

## Nail2

- Local position: `(-0.0415, 0.1017, -0.0944)`
- Local Euler rotation: `(28.8827229, 293.024963, 333.207733)`
- Local scale: `(1, 0.401613861, 0.732239962)`
- World position: `(-6.13190031, 1.8755, -22.5597)`
- World Euler rotation: `(28.8827229, 293.024963, 333.207733)`
- World lossy scale: `(1.00000012, 0.401613861, 0.7322401)`

## Nail3

- Local position: `(0.0846, 0.08990002, -0.0764)`
- Local Euler rotation: `(18.4171429, 315.681915, 318.923)`
- Local scale: `(1, 0.4016139, 0.73224)`
- World position: `(-6.00580025, 1.8637, -22.5417)`
- World Euler rotation: `(18.417141, 315.681915, 318.923)`
- World lossy scale: `(1, 0.401613832, 0.73224)`

## Nail5

- Local position: `(0.0168004036, 0.220199943, -0.272899628)`
- Local Euler rotation: `(22.11168, 316.410156, 340.751434)`
- Local scale: `(1, 0.4016138, 0.7322401)`
- World position: `(-6.0736, 1.994, -22.7382)`
- World Euler rotation: `(22.1116753, 316.410156, 340.751434)`
- World lossy scale: `(1, 0.4016138, 0.7322402)`

## Current unpoked/start poses

Captured after the visible NailPlacement objects were adjusted on 2026-10-29.

- Nail1 local position: `(0, 0.004, 0.0121)`
- Nail2 local position: `(-0.0415, 0.1214, -0.081)`
- Nail3 local position: `(0.0891, 0.1068, -0.07)`
- Nail5 local position: `(0.0168004036, 0.2399, -0.2627)`

The unpoked rotations and scales remain the same as their corresponding final poses. The manually resized NailGuide world scale is approximately `(0.03, 0.004375, 0.03)`.

The Workshop scene also contains an inactive `OxfordLastingLeft/NailPlacementPokedReference` object. Its children preserve the final destination poses independently from the editable visible NailPlacement objects.

Runtime uses an asset-swap workflow rather than moving the pickup Nail: entering a NailGuide consumes the NailBox pickup and reveals the matching unpoked NailPlacement visual. After three valid HammerHead strikes, that unpoked visual is hidden and the matching child under `NailPlacement/NailPlacementPokedVisuals` is revealed.

