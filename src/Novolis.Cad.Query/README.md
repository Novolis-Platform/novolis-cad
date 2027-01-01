<!-- novolis-pkg-brand:start -->
[![Novolis](https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-icon.png)](https://novolis-platform.github.io/.github/novolis-cad/)

[Novolis](https://github.com/Novolis-Platform) · [Docs](https://novolis-platform.github.io/.github/novolis-cad/) · [Source](https://github.com/Novolis-Platform/novolis-cad)
<!-- novolis-pkg-brand:end -->

# Novolis.Cad.Query

Typed fluent CAD authoring and compact `.cadjson` query. `CadQuery.Save` and `CadSession.Save` write `CadJson.Options`: LF, omitted numeric defaults, and compact number arrays, including recipe bags. `CadSession.States`, `SetState`, `CaptureState`, and `ApplyState` drive limited door, slide, elevator, light, space-fill, and mannequin channels through `CadStateKind`, `CadColorChannel`, `CadMannequinPose`, and `CadMannequinJoint`. Scripts build a `CadDocument` with a workplane API, then save, evaluate, or export STL, OBJ, STEP, PNG, SVG, walkthrough frames, and Cycles stills.

Novolis frame is **+Y up**. Ground is `CadPlane.Xz`.

## Install

```bash
dotnet add package Novolis.Cad.Query
```

**Prerequisites:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`net11.0`). References `Novolis.Cad.Primitives`, `Novolis.Cad.Evaluation`, `Novolis.Cad.SceneBridge`, and `Novolis.Cad.Rendering`. Cycles stills need Blender 5 (`BLENDER_PATH` optional).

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
plate.ExportObj("plate.obj");
plate.ExportStep("plate.step");
plate.ExportPng("plate.png");
plate.ExportSvg("plate.svg", view => view.Orbit(45).Elevation(45).AimAt(0, 0, 0));
```

`Hole` takes a diameter in meters. Preview cameras default to 45° orbit, 45° elevation, aimed at the drawn bounds center, with distance fitted to the model.

## Query

```csharp
using Novolis.Cad.Primitives;

var doc = CadQuery.Load("plate.cadjson");
Console.WriteLine(CadQuery.Describe(doc));
var hits = CadQuery.Find(doc, CadEntityKind.Boolean);
var tagged = CadQuery.Select(doc, new CadClassificationFilter
{
    IncludeSpaceNames = ["STAIR"],
    IncludeTags = ["opening"],
    IncludeLayerNames = ["L0"],
});
var tree = CadQuery.Hierarchy(doc);
var chair = CadQuery.Members(doc, "captain-chair");
var plinth = CadQuery.Pick(doc, CadPick.Named("plinth"));
var isolated = CadQuery.Isolate(doc, CadPick.Named("plinth"));
var local = CadQuery.Isolate(doc, CadPick.Named("plinth").WithRelated(), local: true);
CadQuery.Commit(doc, isolated);
CadQuery.Commit(doc, local);
var session = CadSession.FromDocument(doc);
session.Tag(CadPick.Named("plinth"), "bridge", "captain-chair", "plinth");
session.AssignSpace(CadPick.Named("plinth"), "BRIDGE");
var bounds = CadQuery.Bounds(doc);
var mass = CadQuery.Measure(doc, "plate");
var gap = CadQuery.Gap(doc, "leaf", "seat");
var path = CadQuery.ContactPath(
    doc,
    "leaf",
    "seat",
    Novolis.Cad.Evaluation.CadMeshClearance.LineStations(new(0, 0, 0), new(1, 0, 0), 24),
    squeezeM: 0.0015f);
var plate = CadQuery.Plate(1.08f, 1.98f, 0.052f, 101_300f);
var cantilever = CadQuery.Cantilever(1.46f, 0.26f, 0.0125f, 100_000f);
var plan = CadQuery.PlanArea(doc, "leaf");
var exposed = CadQuery.ExposedPlan(doc, ["leaf-a", "leaf-b"], new(0, 0, 1));
CadQuery.Bom(doc);
var check = CadQuery.Validate(doc);
var spec = CadSpec.Emit(doc, "plate.cadjson");
var boundsCheck = CadSpec.Check(spec, doc);
```

### Geometry and scope

`Bounds(doc)` measures the document, including profiles and cutting tools. Use
`Bounds(doc, name)` for a particular solid. `Faces` selects the center and normal of an
axis-aligned bounding plane. A gap, hole or curved surface can leave that point off the material.
`Hole` uses the projected envelope span for its default depth and starts at the current workplane.
Check the starting plane and axis before using a through cut.

For world-space workplane geometry, union encloses both operand boxes and is tight when
both are tight. Subtraction keeps the target envelope. Schema intersections use the overlapping
box or report no bounds for separated boxes. Overlap alone cannot establish contact or volume.
Stored meshes use their vertex extents. Mesh evaluation and preview are approximate.

Cross-model `Cut` and `Union` copy reachable solid operands onto the destination default
layer, preserving shared IDs within the copy and disambiguating names. Use matching
units and axes.

`CadSession.Insert` places a relative unit `.cadjson`. `CadSession.ResolveInserts` copies
that unit into the parent as ordinary entities. `CadSession.MergeFrom` does the copy
immediately. After resolve, the document is one self-contained `.cadjson`. Scale stays 1.
`Translate` mutates each reachable entity once per call. Another root referencing
that same entity will see the move.

## Mannequin

```csharp
var session = CadSession.Create("crew");
session.Mannequin("Pilot")
    .Sit()
    .Knee(CadMannequinSide.Left, 95f)
    .Elbow(CadMannequinSide.Right, 40f)
    .NeckYaw(-15f);
session.Save("crew.cadjson");
```

The figure is a non-solid 1.80 m reference. Pose presets are `CadMannequinPose.Stand`, `Sit`, `Crouch`, and `Reach`. Joint writes use `CadMannequinSide`, `CadMannequinPart`, and `CadMannequinJoint`, and snap to the nearest human extreme.

## Named faces

Immutable bodies use meters and +Y up. A face frame is right-handed: right × up is the outward normal. `dx` is right and `dy` is up on that face.

| Face | Normal | Right | Up |
|------|--------|-------|----|
| `Top` / `Bottom` | +Y / −Y | +X / +X | −Z / +Z |
| `Right` / `Left` | +X / −X | −Z / +Z | +Y / +Y |
| `Back` / `Front` | +Z / −Z | +X / −X | +Y / +Y |

```csharp
using Novolis.Cad.Query.Bodies;

var plate = Body.Box(width: 0.100f, depth: 0.060f, height: 0.010f, name: "plate");
plate += plate.Top.Extrude(Sketch.Rect(0.030f, 0.030f), amount: 0.020f);
plate -= plate.Top.Extrude(Sketch.Circle(diameter: 0.012f), through: true);
foreach (var corner in plate.Bottom.Corners)
{
    var at = corner.Inset(dx: 0.008f, dy: 0.008f);
    plate -= plate.Bottom.Extrude(Sketch.Circle(0.005f), through: true, at: at);
}

plate.Snapshot(@"D:\out\plate.png");
plate.ExportStl(@"D:\out\plate.stl");
plate.Save(@"D:\out\plate.cadjson");
```

`+`, `-`, and `&` return a new body. `FaceRef.Hole` cuts the host. `Body.Place` sits a part on the face. `Move`, `Rotate`, and `Mirror` return new bodies. Named faces stay on the body through those operations and through a boolean when the sample still hits. `Body.Face("end")` is the outward cap of an extrude. `Cone`, `Wedge`, `Tube`, and `Pyramid` add primitives. `Sketch.Polygon`, `Slot`, and `Ellipse` add profiles. `Body.Weld` unions a contacting selection and rejects a gap. A face sample that misses the mesh, such as the center of a through-hole, throws with the face name. `Snapshot` writes front, right, top, and iso tiles. `CadScript.Run` accepts a `Body` builder and `--snapshot`. `WallAt(degrees)` places a feature around a cylinder, including one that has already been cut. Full notes: [named-faces.md](../../docs/named-faces.md).

## API

| API | Purpose |
|-----|---------|
| `CadModel.Workplane(CadPlane)` | Start a fluent model on Xz/Yz/Yx |
| `Workplane.Box` / `Cylinder` / `Sphere` | Solids on the workplane |
| `Workplane.Rect` / `Circle` / `Extrude` | Sketch then extrude |
| `Workplane.Faces(CadFace)` / `Hole` / `Cut` / `Union` | Face workplane, diameter hole, booleans |
| `CadQuery.Describe` / `Find` / `Select` / `Bounds` / `Live` / `Joint` / `GraphIds` / `TranslateGraph` / `Measure` / `Bom` / `Validate` | Compact document summaries, classification, live remaining solids, joint gaps, solid-graph moves, mass properties, BOM, and collider validation |
| `CadLook.Paint` / `AddDecal` / `Resolve` / `Validate` | Face coatings and layered decals. Catalog coatings keep stock density. Artwork may be built-in, a catalog name, or a file beside the document. Default decal order is 0. Same-order footprints cannot overlap. |
| `CadSpec.Check` / `Emit` / `CheckFile` | Check a `.cadjson` against a `.cadspec` bounds file, or emit measured envelopes, levels, spaces, and openings |
| `ExportPng` / `ExportSvg` | Preview with optional `CadView` expression |
| `CadScript.Run` | File-based script entry used by `novolis-cad run` |
| `CadSession` | Open an existing `.cadjson`, edit named solids, import/export STL, OBJ, and STEP, save |
| `CadSession.Mannequin` / `Rig` / `Pose` | Insert a painter figure; typed pose, body-part, and joint enums with human clamps |
| `Body` / `FaceRef` / `Sketch` | Named faces, face-local extrude, immutable booleans |
| `CadWalkthrough.Scene` / `Preview` / `Check` / `Gif` | Collider scene, software preview, camera clearance, GIF encode |
| `CadTourSolids.Remaining` | Tessellate remaining roots, including booleans, holes, and fillets |
| `CadStillRig.DefaultViews` / `DefaultLights` | Bounds-scaled cameras and area lights for generic stills |
| `CadCameras.Resolve` / `CadCamerasFile` | Named still cameras from `<model-name>.cameras.json`. A render loads the scene once and writes one still per camera. |
| `CadCycles.Render` / `RenderDocument` / `Benchmark` | Blender 5 Cycles stills and worker benchmarks |
| `CadRenderCull.ForView` | Per-camera frustum, occlusion, and bounce-halo keep lists |

## Related / dogfood

| Package / app | Notes |
|---------------|-------|
| [`Novolis.Cad.Primitives`](../Novolis.Cad.Primitives/README.md) | `.cadjson` DTOs |
| [`Novolis.Cad.Evaluation`](../Novolis.Cad.Evaluation/README.md) | Mesh evaluation + phys |
| [`Novolis.Cad.Rendering`](../Novolis.Cad.Rendering/README.md) | Headless Blender 5 Cycles workers |
| [`Novolis.Cad.Raylib`](../Novolis.Cad.Raylib/README.md) | GPU publication stills and movies for any remaining-root document |
| `novolis-cad` tool (`Novolis.Cad.Cli`) | Conversational host: inspect, model, import, export, drawings, stills |

## Walkthrough and Cycles

`CadWalkthrough.Scene` extracts static colliders. Documents that are mostly boxes and hull meshes can use it. Machined Query parts must use `CadTourSolids.Remaining`, which tessellates remaining roots and drops operand cutters. `CadWalkthrough.Preview` rasterizes a software still. Publication stills use `Novolis.Cad.Raylib` `CadRaylib.Render` for a file path, or `CadRaylib.RenderDocument` after the document is loaded. `CadCycles.Render` is the same file path for Cycles. `CadCycles.RenderDocument` writes comparison PNGs through `Novolis.Cad.Rendering`. Y-up CAD is converted to Blender Z-up. Blender 5 is required; override the executable with `BLENDER_PATH`. Do not invoke the embedded worker from agent shells. An empty sibling camera list writes nothing.

```csharp
using Novolis.Cad.Query;
using Novolis.Cad.Rendering;

CadCycles.Render(@"D:\parts\plate.cadjson", RenderOptions.For(RenderPreset.Standard), @"D:\parts\plate-stills");
CadCycles.RenderDocument(@"D:\out\cycles", doc, RenderPreset.Preview);
```

## Static mesh and joint checks

Create one `MeshProbe` per evaluated `CadMesh`, or use `MeshProbe.Box(lo, hi)` for an axis-aligned solid. Supply vertices in a common frame. Recreate the snapshots after edits. `a.Compare(b, tolerance)` uses model units and defaults to 0.00001. `MeshProbe.CheckJoint` tests the finding against an explicit bearing, seam, clearance or interference requirement.

- Convex solids use separating axes from both sets of faces and edge cross products. For penetration, translate the second solid by `Axis * Depth` to reach contact. `Location` is a witness in the original intersection.
- `GapLowerBound` is a proven lower bound. An insufficient bound leaves the requested minimum clearance unverified.
- Coincident closed meshes are detected by their triangles regardless of vertex indexing or winding. Convex solids also allow different diagonals with identical vertices.
- Nonconvex boundaries use separating planes, supporting triangle patches and triangle separation with containment checks. A positive `Chord` is a measured interval of shared interior centred on `Location` along `Axis`. A missed line sample cannot establish clearance.
- Supply simple solid boundaries. The probe checks edge incidence after exact vertex welding and rejects degenerate triangles. It does not repair seams or certify freedom from self-intersection. Open boundaries, ambiguous contacts and inconclusive measurements stay unresolved. Face contact alone does not certify load capacity or joint intent.
