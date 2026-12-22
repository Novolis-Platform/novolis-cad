# Design

`Novolis.Cad.Primitives` is the interchange layer for CAD documents:

- No Avalonia, Raylib, or UI chrome
- String `Kind` entity bag (compatible with governance `novolis.cad.schema.json`)
- Light dependency on `Novolis.Math.Geometry` for NURBS tessellation in `CadVec`

`Novolis.Cad.Evaluation` owns staged `CadDocument` evaluation and phys export (Avalonia-free).

`Novolis.Cad.SceneBridge` projects `.cadjson` into `Novolis.Modeling.Scene` (`SceneDocument` / `.nov3djson`). Mesh scene authoring lives in **novolis-avalonia** (`Novolis.Modeling.Scene`, `Novolis.Modeling.Import.Assimp`), not in this repo.

`Novolis.Cad.Query` is the typed Workplane authoring and compact query API over the same `.cadjson` documents, including STL, PNG, and SVG export. `CadSession` opens an existing document so a host or the `novolis-cad` tool can inspect, edit, and save named solids.
