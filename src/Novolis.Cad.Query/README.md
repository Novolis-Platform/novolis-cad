<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-cad/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-cad/) · [Source](https://github.com/Novolis-Platform/novolis-cad)
<!-- novolis-pkg-brand:end -->

# Novolis.Cad.Query

Typed fluent CAD authoring and compact `.cadjson` query. Scripts build a `CadDocument` with a workplane API, then save, evaluate, or export STL, PNG, and SVG.

Novolis frame is **+Y up**. Ground is `CadPlane.Xz`.

## Install

```bash
dotnet add package Novolis.Cad.Query
```

**Prerequisites:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`net11.0`). References `Novolis.Cad.Primitives`, `Novolis.Cad.Evaluation`, and `Novolis.Cad.SceneBridge`.

## Quick start

```csharp
using Novolis.Cad.Query;

var plate = CadModel.Workplane(CadPlane.Xz)
    .Box(0.080f, 0.010f, 0.060f)
    .Faces(CadFace.PlusY)
    .Workplane()
    .Hole(0.008f);

plate.Save("plate.cadjson");
plate.ExportStl("plate.stl");
plate.ExportPng("plate.png");
plate.ExportSvg("plate.svg", view => view.Orbit(45).Elevation(45).AimAt(0, 0, 0));
```

`Hole` takes a diameter in meters. Preview cameras default to 45° orbit, 45° elevation, aimed at workspace origin, with distance fitted to the model.

## Query

```csharp
var doc = CadQuery.Load("plate.cadjson");
Console.WriteLine(CadQuery.Describe(doc));
var hits = CadQuery.Find(doc, CadEntityKind.Boolean);
var bounds = CadQuery.Bounds(doc);
```

## API

| API | Purpose |
|-----|---------|
| `CadModel.Workplane(CadPlane)` | Start a fluent model on Xz/Yz/Yx |
| `Workplane.Box` / `Cylinder` / `Sphere` | Solids on the workplane |
| `Workplane.Rect` / `Circle` / `Extrude` | Sketch then extrude |
| `Workplane.Faces(CadFace)` / `Hole` / `Cut` / `Union` | Face workplane, diameter hole, booleans |
| `CadQuery.Describe` / `Find` / `Bounds` | Compact document summaries |
| `ExportPng` / `ExportSvg` | Preview with optional `CadView` expression |
| `CadScript.Run` | File-based script entry used by `novolis-cad run` |

## Related / dogfood

| Package / app | Notes |
|---------------|-------|
| [`Novolis.Cad.Primitives`](../Novolis.Cad.Primitives/README.md) | `.cadjson` DTOs |
| [`Novolis.Cad.Evaluation`](../Novolis.Cad.Evaluation/README.md) | Mesh evaluation + phys |
| `novolis-cad` tool (`Novolis.Cad.Cli`) | `dotnet tool` host: run / describe / export |
