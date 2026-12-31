# novolis-cad CLI

`novolis-cad` is the conversational host for `Novolis.Cad.Query`. Scripts still create the first model. After that, the CLI opens the saved `.cadjson`, inspects it, edits named solids, imports other formats, and exports drawings, blueprints, and stills. Saves use `CadJson.Options`: LF, omitted numeric defaults, and compact number arrays.

Install and the full command reference: [Novolis.Cad.Cli README](https://github.com/Novolis-Platform/novolis-tools/blob/main/src/Novolis.Cad.Cli/README.md) and [novolis-tools cad-cli.md](https://github.com/Novolis-Platform/novolis-tools/blob/main/docs/cad-cli.md).

## Frames

- Units: meters
- Up: +Y
- Ground: XZ
- Face `dx`: face-right
- Face `dy`: face-up
- Preview default: orbit 45°, elevation 45°

## Session API

`CadSession` is the library form of the same loop. Open an existing document, edit named solids, then save. `Hole`, `Fillet`, and `Chamfer` write history features so a later size edit rebuilds the solid.

```csharp
var session = CadSession.Open(@"D:\parts\plate.cadjson");
session.Hole("plate", "top", 0.008f);
session.Save(@"D:\parts\plate.cadjson");

var ship = CadSession.Open(@"D:\ship\vessel.cadjson");
ship.Tag(new CadPick { NameContains = "captain-chair" }, "bridge", "captain-chair");
ship.AssignSpace(new CadPick { NameContains = "captain-chair" }, "BRIDGE");
var plinth = ship.Isolate(CadPick.Named("captain-chair-base"));
plinth.Hole("captain-chair-base", "top", 0.020f, depth: 0.020f);
ship.Commit(plinth);
ship.Save(@"D:\ship\vessel.cadjson");
```

| API | Purpose |
| --- | --- |
| `CadSession.Create` / `Open` / `FromDocument` | Start or load a document |
| `CadSession.Insert` / `MergeFrom` / `ResolveInserts` | Place a relative unit file, copy it in raw, or flatten inserts into one cadjson |
| `RootNames` / `Solid` / `RequireRoot` | Select a root solid |
| `Add` / `Replace` / `Remove` / `Rename` / `Color` | Edit named solids |
| `AddMesh` / `ImportStl` / `ImportObj` / `ImportStep` | Store a welded triangle mesh |
| `Faces` / `Report` | Named-face samples and a compact report |
| `Save` | Write `.cadjson` |
| `ExportStl` / `ExportObj` / `ExportStep` / `ExportPng` / `ExportSvg` / `Snapshot` | Mesh and preview export; optional layer/space/tag classification |
| `ExportScene` / `ExportPhys` | `.nov3djson` and `.cadphys.json`; phys writes primitive colliders for intact box/sphere/cylinder and `triangleMesh` colliders for cuts, cones, wedges, and stored meshes |
| `CadQuery.Select` | Include/exclude by layer, space, and tag |
| `CadQuery.Pick` / `CadSession.Isolate` / `Commit` | Select a named working set, edit it as a small document, write it back by ID |
| `CadSession.Tag` / `AssignSpace` | Add tags and space membership so `select --tag` and `select --space` can isolate a part |
| `insert` / `resolve` / `import --merge` | Place a unit file, flatten inserts, or copy a unit in raw |
| `CadSession.Measure` / `CadQuery.Measure` | Volume, area, mass, weight, centroid, and buoyancy |
| `CadSession.Gap` / `CadQuery.Gap` / `CadQuery.Joint` | Mesh-to-mesh clearance between live solids |
| `CadSession.ContactPath` / `CadQuery.ContactPath` | Sampled contact path, open gap after squeeze, and leak-path area |
| `CadQuery.Plate` | Simply supported plate screening: deflection and bending stress |
| `CadQuery.Cantilever` | Cantilever beam screening from a measured free span |
| `CadSession.PlanArea` / `CadQuery.PlanArea` | Projected silhouette area of a live solid |
| `CadSession.ExposedPlan` / `CadQuery.ExposedPlan` | Stacked plan union and facing-side exposed areas |
| `CadSession.ExportBom` / `CadQuery.Bom` | Bill of materials as JSON or CSV |
| `CadSession.Material` | Named material for density (`steel`, `aluminum`, `oak`, …) |
| `CadSession.Paint` / `Decal` / `Looks` | Face coating and layered decals. Default decal order is 0. Same-order footprints cannot overlap. |
| `CadCyclesResources.Translate` | CAD catalog materials and lamp intensity to Cycles finishes and area lights |
| `CadSession.Validate` / `CadQuery.Validate` | Post-model collider checks: mesh health, volume, and pairwise intersections |

`Body.Open(document, name)` reseeds named faces from the current bounds. Features that need `end` or another stored extrude face should run before the first save, or the CLI should select `top` / `front` and the other bounds faces.

`Replace` keeps the original root name. Operand solids that still share that name are renamed with a `Stock` suffix so later commands can still select the root.

## Formats

| Direction | Formats |
| --- | --- |
| Document | `.cadjson` |
| Import | `.cadjson`, `.dxf`, `.stl`, `.obj`, `.step`, `.stp` |
| Export | `.stl`, `.obj`, `.step`, `.dxf`, BOM `.json` / `.csv`, `.nov3djson`, `.cadphys.json`, `.png`, `.svg`, contact-sheet `.png`, drawing `.svg`, Raylib / Cycles / software stills |
| Convert | any import format to `.cadjson`, `.stl`, `.obj`, `.step`, or `.dxf` |
| Blueprint | companion JSON plus HTML / SVG / PDF sheets for wall documents |

An STL, OBJ, or STEP import into an existing `.cadjson` adds the mesh as a named solid. A DXF import builds walls, spaces, and openings. STEP import reads tessellated and faceted solids. STEP export tessellates the document first.

`insert` stores a relative unit path and a placement. `resolve` copies that unit into the parent as ordinary entities, remaps ids, and prefixes names. `import --merge` does the same copy immediately. After resolve, the published file is one `.cadjson`. Scale stays 1.

## LLM contract

Prefer `--json`. The report names the roots, bounds, and faces for the next command. `apply` accepts a JSON array when several edits are already known. `commands --json` is the catalog.

Do not invent face names. Read `faces --name <solid> --json` after each save.

A typical loop:

1. Create, import, or open
2. `describe --json` and `faces --json`
3. One edit, or `apply`
4. `export --png`, `render`, and `draw`
5. `validate` to catch intersecting or empty colliders
6. `cadspec` when a bounds file states the allowed envelope
7. Repeat

Use a script when the first model is easier as code, or when the same generator must run again from parameters. Use CLI commands for later adjustments.

## Limits

- Mesh booleans are approximate. Prefer analytic primitives when the part can be built from them.
- `draw` is an orthographic feature-edge sheet, not a hidden-line or section engine.
- `blueprint` expects walls, spaces, and openings. A solids-only document fails with `BP070` and does not write an empty sheet.
- STEP import reads tessellated and faceted solids. Analytic NURBS B-rep without loops or tessellation is rejected.
- DXF export maps CAD +Y up to DXF +Z up, matching the DXF importer.
