<!-- novolis-marketing:start -->
<p align="center">
  <a href="https://github.com/Novolis-Platform">
    <img src="https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-brand-transparent.svg" width="360" alt="Novolis"/>
  </a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/banners/novolis-cad.svg" width="100%" alt="novolis-cad"/>
</p>

<p align="center">
  <strong>CAD interchange without UI</strong><br/>
  Avalonia-free CAD primitives and interchange (.cadjson / .cadphys).
</p>

<p align="center">
  <a href="https://novolis-platform.github.io/.github/novolis-cad/"><img src="https://img.shields.io/badge/docs-portfolio-0a7ea3" alt="docs"/></a>
  <a href="https://github.com/Novolis-Platform/novolis-cad/actions"><img src="https://img.shields.io/github/actions/workflow/status/Novolis-Platform/novolis-cad/merge.yml?branch=main&label=merge&logo=github" alt="merge"/></a>
  <a href="https://github.com/orgs/Novolis-Platform/packages?repo_name=novolis-cad"><img src="https://img.shields.io/badge/packages-GitHub%20Packages-0a7ea3?logo=nuget" alt="packages"/></a>
  <a href="https://github.com/Novolis-Platform"><img src="https://img.shields.io/badge/org-Novolis--Platform-111827" alt="org"/></a>
</p>

<p align="center">
  <a href="https://novolis-platform.github.io/.github/novolis-cad/">Docs</a>
  ·
  <a href="https://nuget.pkg.github.com/Novolis-Platform/index.json"><code>https://nuget.pkg.github.com/Novolis-Platform/index.json</code></a>
  ·
  <a href="https://github.com/Novolis-Platform/.github/blob/main/profile/README.md">Org landing</a>
  ·
  <a href="https://github.com/Novolis-Platform/novolis-governance">Governance</a>
</p>

---
<!-- novolis-marketing:end -->
<!-- novolis-package-index:start -->
> **GitHub Packages shows this repository README on every package page** (upstream limitation).
> Open the **package README** for install and quick start — embedded in each `.nupkg` and linked below.

## Published packages

| Package | Install | Package README |
|---------|---------|----------------|
| `Novolis.Cad.Atlas` | `dotnet add package Novolis.Cad.Atlas` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Atlas/README.md) |
| `Novolis.Cad.Blueprint` | `dotnet add package Novolis.Cad.Blueprint` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Blueprint/README.md) |
| `Novolis.Cad.Drawing` | `dotnet add package Novolis.Cad.Drawing` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Drawing/README.md) |
| `Novolis.Cad.Dxf` | `dotnet add package Novolis.Cad.Dxf` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Dxf/README.md) |
| `Novolis.Cad.Evaluation` | `dotnet add package Novolis.Cad.Evaluation` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Evaluation/README.md) |
| `Novolis.Cad.Generation` | `dotnet add package Novolis.Cad.Generation` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Generation/README.md) |
| `Novolis.Cad.Hierarchy` | `dotnet add package Novolis.Cad.Hierarchy` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Hierarchy/README.md) |
| `Novolis.Cad.Primitives` | `dotnet add package Novolis.Cad.Primitives` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Primitives/README.md) |
| `Novolis.Cad.Query` | `dotnet add package Novolis.Cad.Query` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Query/README.md) |
| `Novolis.Cad.Raylib` | `dotnet add package Novolis.Cad.Raylib` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Raylib/README.md) |
| `Novolis.Cad.Rendering` | `dotnet add package Novolis.Cad.Rendering` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Rendering/README.md) |
| `Novolis.Cad.SceneBridge` | `dotnet add package Novolis.Cad.SceneBridge` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.SceneBridge/README.md) |
| `Novolis.Cad.Visibility` | `dotnet add package Novolis.Cad.Visibility` | [README](https://github.com/Novolis-Platform/novolis-cad/blob/main/src/Novolis.Cad.Visibility/README.md) |

For NuGet.org and Visual Studio, the **embedded** `README.md` inside each package is authoritative.

<!-- novolis-package-index:end -->

# novolis-cad

Avalonia-free CAD interchange packages for Novolis. Mesh scene graphs (`.nov3djson`) live in [`Novolis.Modeling.Scene`](https://github.com/Novolis-Platform/novolis-modeling/tree/main/src/Novolis.Modeling.Scene) / [`Novolis.Modeling.Import.Assimp`](https://github.com/Novolis-Platform/novolis-modeling/tree/main/src/Novolis.Modeling.Import.Assimp).

## Packages

| Package | Role |
|---------|------|
| [`Novolis.Cad.Primitives`](src/Novolis.Cad.Primitives/README.md) | `.cadjson` / `.cadphys` DTOs, workspace enums, vec helpers |
| [`Novolis.Cad.Atlas`](src/Novolis.Cad.Atlas/README.md) | Drawing-set PNG and SVG pairs from a `.cadatlas.json` companion |
| [`Novolis.Cad.Blueprint`](src/Novolis.Cad.Blueprint/README.md) | `CadBlueprint` companion — walls, interiors, exteriors, openings + smart sheets |
| [`Novolis.Cad.Evaluation`](src/Novolis.Cad.Evaluation/README.md) | Staged CadDocument eval + phys export |
| [`Novolis.Cad.SceneBridge`](src/Novolis.Cad.SceneBridge/README.md) | `CadDocument` → `SceneDocument` tessellation bridge |
| [`Novolis.Cad.Query`](src/Novolis.Cad.Query/README.md) | Fluent Workplane authoring, `CadSession` edits, compact `.cadjson` query, walkthrough, and Cycles stills |
| [`Novolis.Cad.Raylib`](src/Novolis.Cad.Raylib/README.md) | GPU stills and offline camera playback for prepared CAD scenes |
| [`Novolis.Cad.Rendering`](src/Novolis.Cad.Rendering/README.md) | Headless Blender 5 Cycles workers for CAD stills and sequences |

Schemas: [novolis-governance](https://github.com/Novolis-Platform/novolis-governance) (`schemas/cad`), including `.cadspec` bounds files. UI editor: [Novolis.Avalonia.Cad](https://github.com/Novolis-Platform/novolis-avalonia/tree/main/src/Novolis.Avalonia.Cad).

## Install

```bash
dotnet add package Novolis.Cad.Primitives
dotnet add package Novolis.Cad.Atlas
dotnet add package Novolis.Cad.Blueprint
dotnet add package Novolis.Cad.Evaluation
dotnet add package Novolis.Cad.SceneBridge
dotnet add package Novolis.Cad.Query
dotnet add package Novolis.Cad.Raylib
dotnet add package Novolis.Cad.Rendering
```

**Prerequisites:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`net11.0`); `Novolis.*` packages from GitHub Packages at `2027.0.*`.

## Quick start

```csharp
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;

var cad = JsonSerializer.Deserialize<CadDocument>(File.ReadAllText("room.cadjson"))!;
var scene = CadSceneBridge.ToSceneDocument(cad, new CadSceneBridgeOptions { EnsureStudioLights = true });
SceneSerializer.Save(scene, "room.nov3djson");
```

## Build

```powershell
dotnet build d:\novolis\novolis-cad\Novolis.Cad.slnx
dotnet test d:\novolis\novolis-cad\Novolis.Cad.slnx
```

Cross-repo local iteration: open `d:\novolis\Novolis.Platform.slnx` (ProjectReference mode). Do not use local NuGet folder feeds.

## Dogfood

| App | Notes |
|-----|-------|
| [Novolis.Avalonia.Cad](../novolis-avalonia/src/Novolis.Avalonia.Cad) | Draft Studio / CAD Studio 3D editor |
| [SceneLab](../novolis-dogfooding/apps/avalonia/SceneLab) | `.nov3djson` preview and import |
| [CorellianFreighterBuilder](../novolis-dogfooding/apps/avalonia/SceneLab/tools/CorellianFreighterBuilder) | CLI `--import` mesh pipeline |
