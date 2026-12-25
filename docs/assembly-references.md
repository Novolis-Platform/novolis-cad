# Reusable geometry and scene preparation

Create a CadDefinition with inline Entities or call CadAssembly.Import(definitionId, path) for a sibling .cadjson. The latter stores the filename and SHA-256 of the exact file bytes. Keep line endings stable. Distribute the sibling alongside its owner. Both documents must agree on format, schema and units.

Each CadInstance refers to one DefinitionId. Give each placement a unique ID and map every definition entity ID to a stable, unique document member ID in Members. Supply Translation in parent coordinates. Keep local geometry in the definition and use instance metadata and Finishes for placement differences. Use QuarterTurns for multiples of 90 degrees around local Y, applied before Translation. Nested sibling definitions expand from the inside out. Each parent maps the child document's resolved member IDs. Import paths stay in the same directory. The loader rejects cycles, changed pins, mixed coordinate systems and paths deeper than 16 documents.

Use CadDocumentFile.Open and Save for the parent. Opening resolves members so existing spatial, selection and rendering APIs can use them. Saving removes resolved copies and rejects direct edits to those copies. Edit the source definition or placement records instead. For a revision, open the parent before changing the sibling, review the new geometry, replace the definition using Import with its existing ID, update member maps for any membership changes, save and reopen. Keep source and pin changes together.

## Welded solids

Use `CadWeldment.Build(entity, stock)` for a single fabricated part. Each `WeldStock` provides the feature name, base material grade and opposite corners in metres. Use the entity material for the visible finish. Choose stock explicitly at the intended joints. Identical finishes alone do not establish material compatibility.

The orthogonal union removes interior faces, preserves open slots and writes a closed mesh plus its `weldStock` construction features. It rejects disconnected boundaries, edge-only joints, isolated point contacts and mixed grades. Conversion from half extents can introduce up to 5 micrometres of noise at mating faces. Use separate bodies for independently moving parts, sealed internal cavities and mixed materials. Rebuild after changing the recipe. Geometry authored as curves or oblique profiles needs a different solid operation.

`CadWeldment.Grating` returns two webs and equally spaced crossbars in either horizontal direction. The run length determines the number of bars and the remaining clearance is divided between the ends.

## Rendering and publication

CadScene prepares solids for application-defined poses. CadTargets resolves a member in that posed scene. CadFrameCache is for direct preview rendering. Supply all image-affecting settings and overlay dependencies. Off-camera changes can affect reflections and indirect lighting, so use whole-scene dependencies for path tracing.

Use CadPublication to stage a directory update, record product dependencies and swap the completed tree. Callers own validation, approval, product selection and the policy for retaining previous outputs. A valid receipt checks provenance and does not certify the geometry.
