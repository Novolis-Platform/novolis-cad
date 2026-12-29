# Novolis.Cad.Atlas

Avalonia-free drawing-set export for a `.cadjson` document and its `.cadatlas.json` companion.

Each resolved sheet writes a 1920 x 1280 PNG plate to look at, and an SVG technical drawing of the same views. Geometry stays in the cadjson. The atlas only isolates, crops, and draws.

## Install

```bash
dotnet add package Novolis.Cad.Atlas
```

## Quick start

```csharp
using Novolis.Cad.Atlas;

CadAtlasExport.WriteFile("vessel.cadatlas.json", "./out");
```

`CadAtlasJson.Load` reads the companion. `CadAtlasResolver.Resolve` expands selections, assemblies, stations, and declared sheets against the live document. `CadSelections.Read` accepts first-class `selections` or `properties.selections`.

Schema: [novolis-governance](https://github.com/Novolis-Platform/novolis-governance) `docs/cad-atlas.md`, `schemas/cad/novolis.cad.atlas.schema.json`.
