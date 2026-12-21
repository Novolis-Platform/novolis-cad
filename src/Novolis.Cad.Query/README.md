<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-cad/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-cad/) · [Source](https://github.com/Novolis-Platform/novolis-cad)
<!-- novolis-pkg-brand:end -->

# Novolis.Cad.Query

Avalonia-free fluent CAD authoring and compact `.cadjson` query. Scripts build a `CadDocument` with a CadQuery-like `Workplane` API, then save, evaluate, or export.

Novolis frame is **+Y up**. `"XY"` is accepted as an alias for the XZ ground plane.

## Install

```bash
dotnet add package Novolis.Cad.Query
```

**Prerequisites:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`net11.0`). References `Novolis.Cad.Primitives`, `Novolis.Cad.Evaluation`, and `Novolis.Cad.SceneBridge`.

## Quick start

```csharp
using Novolis.Cad.Query;

var plate = CadModel.Workplane("XZ")
    .Box(0.080f, 0.010f, 0.060f)
    .Faces(">Y")
    .Workplane()
    .Hole(0.008f);

plate.Save("plate.cadjson");
plate.ExportStl("plate.stl");
```

`Hole` takes a diameter in meters. Booleans use the existing mesh evaluator (AABB triangle filter).

## Query

```csharp
var doc = CadQuery.Load("plate.cadjson");
Console.WriteLine(CadQuery.Describe(doc));
var hits = CadQuery.Find(doc, kind: "boolean");
var bounds = CadQuery.Bounds(doc);
```

## API

| API | Purpose |
|-----|---------|
| `CadModel.Workplane` | Start a fluent model on XY/XZ/YZ |
| `Workplane.Box` / `Cylinder` / `Sphere` | Analytic solids centered on the workplane |
| `Workplane.Rect` / `Circle` / `Extrude` | Sketch then extrude to box/cylinder |
| `Workplane.Faces` / `Hole` / `Cut` / `Union` | Face workplane, diameter hole, booleans |
| `CadQuery.Describe` / `Find` / `Bounds` | Compact document summaries |
| `CadScript.Run` | File-based script entry used by `novolis-cad run` |

## Related / dogfood

| Package / app | Notes |
|---------------|-------|
| [`Novolis.Cad.Primitives`](../Novolis.Cad.Primitives/README.md) | `.cadjson` DTOs |
| [`Novolis.Cad.Evaluation`](../Novolis.Cad.Evaluation/README.md) | Mesh evaluation + phys |
| `novolis-cad` tool (`Novolis.Cad.Cli`) | `dotnet tool` host: run / describe / export |
