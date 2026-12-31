<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-cad/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-cad/) · [Source](https://github.com/Novolis-Platform/novolis-cad)
<!-- novolis-pkg-brand:end -->

# Novolis.Cad.Evaluation

Avalonia-free staged evaluation over `CadDocument`: solids → MeshFromSolid → modifiers → instances / preview bags, plus `.cadphys` export, document bounds, mass properties, and BOM.

## Install

```bash
dotnet add package Novolis.Cad.Evaluation
```

## API

| API | Purpose |
|-----|---------|
| `CadModelEvaluator` | Staged `Evaluate(CadDocument)` with `CadEvaluationCache` |
| `CadPhysExporter` | Remaining solids → `CadPhysDocument` / `.cadphys.json`; box/sphere/capsule primitives, otherwise `triangleMesh`; collider mass from volume × density |
| `EntityBounds.Compute` | World AABB center/radius for framing |
| `CadMassProperties.Measure` | Volume, area, mass, weight, centroid, and buoyancy |
| `CadMassProperties.Bom` / `WriteBom` | Bill of materials as JSON or CSV |
| `CadGeometryValidator.Validate` | Post-model collider health and pairwise intersection checks |
| `CadMeshClearance.Gap` / `ContactPath` | Mesh-to-mesh clearance and sampled seal-path area |
| `CadPlateStudy.Solve` / `Cantilever` | Simply supported plate and cantilever beam screening |
| `CadPlanMeasure.PlanArea` | Projected silhouette area of a triangle mesh |
| `CadPlanExposure.Measure` | Stacked plan union and facing-side exposed areas |

Tessellation kernels live in `Novolis.Cad.SceneBridge.Tessellation`.
