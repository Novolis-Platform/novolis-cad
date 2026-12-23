<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-cad/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-cad/) · [Source](https://github.com/Novolis-Platform/novolis-cad)
<!-- novolis-pkg-brand:end -->

# Novolis.Cad.SceneBridge

Avalonia-free bridge from `.cadjson` (`CadDocument`) to `.nov3djson` (`SceneDocument`). Tessellates solids, walls, openings, and space floor plates; maps materials and copies camera/light entities. `CadSceneBridgeOptions.Classification` include/excludes by layer, space, and tag.

## Install

```bash
dotnet add package Novolis.Cad.SceneBridge
```

**Prerequisites:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`net11.0`). References `Novolis.Cad.Primitives`, `Novolis.Modeling.Scene`, `Novolis.Math.Geometry`.

## Quick start

```csharp
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;

var cad = JsonSerializer.Deserialize<CadDocument>(File.ReadAllText("room.cadjson"))!;

var scene = CadSceneBridge.ToSceneDocument(cad, new CadSceneBridgeOptions
{
    EnsureStudioLights = true,
    IncludeSpaceCeilings = false,
    Classification = new CadClassificationFilter { IncludeSpaceNames = ["CABIN"] },
});

SceneSerializer.Save(scene, "room.nov3djson");

// Or one-shot:
CadSceneBridge.SaveNov3dJson(cad, "room.nov3djson", options);
```

## API

| API | Purpose |
|-----|---------|
| `CadSceneBridge.ToSceneDocument(cad, options?)` | Tessellate entities → `SceneDocument` |
| `CadSceneBridge.SaveNov3dJson(cad, path, options?)` | `ToSceneDocument` + `SceneSerializer.Save` |
| `CadSceneBridgeOptions.EnsureStudioLights` | Add Key/Fill/Rim when scene has no lights |
| `CadSceneBridgeOptions.IncludeSpaceCeilings` | Ceiling plates when tessellating `space` entities |
| `CadSceneBridgeOptions.Classification` | Keep only entities that match layers, spaces, and tags |
| `CadEntityTessellator.TryTessellate(CadEntity)` | Route entity to wall/space/opening/solid tessellator |
| `CadSolidTessellator.TryTessellate` / `Box` / `Sphere` / `Cylinder` | Solid mesh generation |
| `CadWallTessellator.TryTessellate(CadEntity)` | Wall slab tessellation (A–B or polyline) |
| `CadSpaceTessellator.TryTessellate(space, includeCeiling)` | Space floor plate tessellation |

**Conversion behavior:** skips `camera`, `light`, `material` entities for meshing (handled separately); maps `entity.Material` or wall side `ShapeId` → `MaterialNode` + `MeshNode.MaterialId`.

## Related / dogfood

| Package / app | Notes |
|---------------|-------|
| [`Novolis.Cad.Primitives`](../Novolis.Cad.Primitives/README.md) | Input `CadDocument` DTOs |
| [`Novolis.Modeling.Scene`](https://github.com/Novolis-Platform/novolis-modeling/tree/main/src/Novolis.Modeling.Scene) | Output `SceneDocument` / `.nov3djson` |
| [`Novolis.Avalonia.Cad`](../../novolis-avalonia/src/Novolis.Avalonia.Cad/README.md) | `exportscene` / `bridgescene` session commands |

