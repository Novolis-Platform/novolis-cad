<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-cad/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-cad/) · [Source](https://github.com/Novolis-Platform/novolis-cad)
<!-- novolis-pkg-brand:end -->

# Novolis.Cad.Primitives

Avalonia-free CAD interchange types for Novolis `.cadjson` / `.cadphys` documents.

- Document / entity / layer DTOs (`CadDocument`, `CadEntity`, …). `CadJson.Options` writes LF, omits numeric defaults, and stores number arrays on one line. Named working sets live on `CadDocument.Selections`; `CadSelections.Read` also accepts `properties.selections`.
- Named still cameras (`CadCamerasFile`, `CadNamedCamera`, `CadCameraOptics`) live in `<model-name>.cameras.json`. Render tasks load that sibling. Blueprints and drawings do not.
- Classification query over layers, spaces, and tags (`CadClassificationQuery`)
- Document tree from `properties.semanticRegistry`, `parentId`, spaces, and layers (`CadDocumentHierarchy`)
- Working-set isolate and commit with local versus document space (`CadWorkFrame`)
- Workspace and selection enums (`CadWorkspace`, `CadSelectionMode`, …)
- Vec / elevation / bounds helpers (`CadVec`, `CadBoxGeometry`). `Level` is optional stacking; generic documents use layers and world Y.
- Opening wall-split helper (`OpeningDerivation`)
- Door assemblies (`CadDoors`, `CadLeaf`, `CadLeafSwing`, `CadLeafPose`): classic door, French door, bottom-hinged ramp, and single or double sliders
- Elevator travel (`CadElevators`, `CadTravel`): car position as a percent of limited stops
- Document states (`CadStates`, `CadStateKind`, `CadStateUnit`): discover limited channels for door open percent, slide, elevator travel, light intensity, dimming, and RGB, space fill, visibility, layers, and mannequin pose; clamp writes; capture and apply named configurations
- Painter mannequin (`CadMannequin*`): 1.80 m reference figure, pose enums, simplified body parts, and human joint limits
- Unit inserts (`CadInsert`, `CadDocumentMerge`, `CadDocumentXform`, `CadDocumentResolve`): place a relative `.cadjson` unit, then flatten it into one self-contained document
- Phys mesh / collider DTOs (`CadPhysDocument`)

Contextual companion **`CadBlueprint`** (walls / interiors / exteriors / openings + smart sheets) lives in [`Novolis.Cad.Blueprint`](../Novolis.Cad.Blueprint/README.md). Drawing-set companion **`CadAtlas`** (PNG and SVG sheet pairs) lives in [`Novolis.Cad.Atlas`](../Novolis.Cad.Atlas/README.md).

Schemas and docs live in [novolis-governance](https://github.com/Novolis-Platform/novolis-governance) (`schemas/cad`, `docs/cadjson.md`, `docs/smart-blueprint.md`). UI stays in `Novolis.Avalonia.Cad`.

## Install

```bash
dotnet add package Novolis.Cad.Primitives
```

**Prerequisites:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`net11.0`). References `Novolis.Math.Geometry` (NURBS tessellation helpers).

## Quick start

```csharp
using System.Text.Json;
using Novolis.Cad.Primitives;

var doc = new CadDocument { Name = "Demo" };
doc.Entities.Add(new CadEntity
{
    Kind = "box",
    Center = [0f, 0.5f, 0f],
    HalfExtents = [1f, 0.5f, 1f],
});

var json = JsonSerializer.Serialize(doc, CadJson.Options);
var workspace = CadWorkspaceMapping.Parse("modeling");
```

## API

| API | Purpose |
|-----|---------|
| `CadDocument` | Root `.cadjson`: `Format`, `Entities`, `Layers`, `Camera`, `UnitScaleMeters` |
| `CadEntity` | Polymorphic entity by `Kind`; geometry fields (`A`/`B`, `Center`, `Points`, `MeshVertices`/`MeshIndices`) |
| `CadLayer`, `CadCamera`, `CadGenerator`, `CadTransform` | Document metadata |
| `CadClassificationQuery` | Include/exclude by layer, space, and tag |
| `CadPhysDocument` | `.cadphys`: `Meshes`, `Colliders`, `BaseDocument` |
| `CadWorkspace` | Cad, Modeling, Preview |
| `CadWorkspaceMapping` | `Parse`, `ToStorage`, `ToDisplay`, `FromViewMode`, `ToViewMode` |
| `CadVec` | `Xz`, `Xyz`, `Plan`, elevation and level helpers, `EnumerateWorldPoints`, `TranslateEntity` |
| `CadBoxGeometry.TryGetBox` | Extract box center/half-extents from entity |
| `CadStates` | Discover, clamp, capture, and apply limited document state |
| `CadInsert` | Create an `insert` placement with a relative unit path |
| `CadDocumentMerge.Merge` | Copy a unit document in as ordinary entities |
| `CadDocumentResolve.Resolve` | Flatten nested inserts; published file needs no siblings |
| `OpeningDerivation.Apply` | Split walls at opening footprints |

## Related / dogfood

| Package / app | Notes |
|---------------|-------|
| [`Novolis.Cad.SceneBridge`](../Novolis.Cad.SceneBridge/README.md) | Tessellate `CadDocument` → `.nov3djson` |
| [`Novolis.Avalonia.Cad`](../../novolis-avalonia/src/Novolis.Avalonia.Cad/README.md) | CAD editor UI |
| [novolis-governance](https://github.com/Novolis-Platform/novolis-governance) | `schemas/cad`, `docs/cadjson.md` |

