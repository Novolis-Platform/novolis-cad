# Design

`Novolis.Cad.Primitives` is the interchange layer for CAD documents. Openings may carry `leaves[]`: each leaf has a hinge, a latch, and a swing (`swing` degrees or `slide` percent). `CadDoors.Classic`, `CadDoors.French`, `CadDoors.BradleyRearRamp`, `CadDoors.Sliding`, and `CadDoors.DoubleSliding` build those assemblies. An `elevator` car uses `travel.percent` between limited `min` and `max` stops.

- No Avalonia, Raylib, or UI chrome
- String `Kind` entity bag (compatible with governance `novolis.cad.schema.json`)
- `insert` places a relative unit `.cadjson`. `CadDocumentResolve` copies that unit into the parent so the published document stays one file.
- Light dependency on `Novolis.Math.Geometry` for NURBS tessellation in `CadVec`

`Novolis.Cad.Evaluation` owns staged `CadDocument` evaluation, phys export, mesh mass properties, and BOM (Avalonia-free). Density comes from `properties.density` or a named `material` in `CadMaterials`. Phys colliders stay primitive for intact box, sphere, and cylinder solids; cuts, stored meshes, cones, and wedges export as `triangleMesh`. `CadGeometryValidator` reuses those remaining solids as colliders and reports missing meshes, empty volume, open or inverted meshes, and pairwise intersections. Touching faces are contact. An opening may occupy its host wall.

`Novolis.Cad.SceneBridge` projects `.cadjson` into `Novolis.Modeling.Scene` (`SceneDocument` / `.nov3djson`). Mesh scene authoring lives in **novolis-avalonia** (`Novolis.Modeling.Scene`, `Novolis.Modeling.Import.Assimp`), not in this repo.

`Novolis.Cad.Query` is the typed Workplane authoring and compact query API over the same `.cadjson` documents, including STL, OBJ, STEP, PNG, SVG, walkthrough, and Cycles export. `CadSession` opens an existing document so a host or the `novolis-cad` tool can inspect, edit, and save named solids. `Novolis.Cad.Rendering` launches headless Blender 5 Cycles workers for photoreal stills.

`Novolis.Cad.Dxf` imports architectural DXF into walls, spaces, and openings, and exports a `.cadjson` document back to DXF.

`Novolis.Cad.Atlas` draws a `.cadatlas.json` companion as PNG visual plates and SVG technical drawings. Domain sheet lists stay in the host atlas file.
