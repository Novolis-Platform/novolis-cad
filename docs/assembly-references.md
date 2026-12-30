# Reusable geometry and scene preparation

Create a CadDefinition with inline Entities or call CadAssembly.Import(definitionId, path) for a sibling .cadjson. For other folders call CadAssembly.Import(definitionId, sourcePath, importingFile). Relative source paths resolve from the importing file. Absolute inputs are stored as portable relative paths. Keep the folder layout and line endings stable. Each import pins the SHA-256 of the exact file bytes. Both documents must agree on format, schema and units.

Each CadInstance refers to one DefinitionId. Give each placement a unique ID and map every definition entity ID to a stable, unique document member ID in Members. Supply Translation in parent coordinates. Keep local geometry in the definition and use instance metadata and Finishes for placement differences. Use QuarterTurns for multiples of 90 degrees around local Y, applied before Translation. Nested definitions expand from the inside out. Each parent maps the child document's resolved member IDs. Each nested import resolves from its own file, including parent directories. Stored paths must be relative and cannot traverse linked directories. Placement Tags extend the source tags and SpaceIds associate the members with rooms in the parent. The loader rejects cycles, changed pins, mixed coordinate systems and paths deeper than 16 documents.

Use CadDocumentFile.Open and Save for the parent. Opening resolves members so existing spatial, selection and rendering APIs can use them. Saving removes resolved copies and rejects direct edits to those copies. Edit the source definition or placement records instead. For a revision, open the parent before changing the source, review the new geometry, replace the definition using Import with its existing ID, update member maps for any membership changes, save and reopen. Keep source and pin changes together.

## Welded solids

Use `CadWeldment.Build(entity, stock)` for a single fabricated part. Each `WeldStock` provides the feature name, base material grade and opposite corners in metres. Use the entity material for the visible finish. Choose stock explicitly at the intended joints. Identical finishes alone do not establish material compatibility.

The orthogonal union removes interior faces, preserves open slots and evaluates a closed mesh from its `weldStock` construction features. It rejects disconnected boundaries, edge-only joints, isolated point contacts and mixed grades. Conversion from half extents can introduce up to 5 micrometres of noise at mating faces. Use separate bodies for independently moving parts, sealed internal cavities and mixed materials. Rebuild after changing the recipe. Geometry authored as curves or oblique profiles needs a different solid operation.

`CadWeldment.Grating` returns two webs and equally spaced crossbars in either horizontal direction. The run length determines the number of bars and the remaining clearance is divided between the ends.

## Feature storage

Use CadDocumentFile or CadQuery to open and save documents. Saves use `CadJson.Options`: LF, omitted numeric defaults, and compact number arrays. The file stores a solid with a solidKernel and one matching recipe in Properties. CadWeldment.Build creates a weldStock source. The other kernels take serialized CadGrating (grating), CadProfile (fittedProfile) or CadSection[] (sections). For a grating, only the dimensions, orientation, pitch and material persist. A section loft uses paired start and end curves for each span, with optional intermediate inner breaks. Authored meshes stay in the document. Repeated hardware stays as separate entities because hinge and grate motion edits those members directly.

After changing a recipe call CadFeatureSolid.Rebuild. The editor, scene and collider APIs see the evaluated mesh. Use CadDocumentXform for translations and assembly instances for quarter turns. Saving rejects direct changes to derived triangles. Authored mesh entities without a kernel continue to store their vertices and indices.

The disposable geometry cache defaults to Novolis/Cad/geometry under local application data. NOVOLIS_CAD_CACHE overrides the directory and CadFeatureSolid.CacheOverride scopes it to an async flow. The key includes the kernel, versioned tolerance settings and geometry inputs. Translation and finish overrides reuse local geometry. Cache entries use a keyed checksum and atomic replacement. Missing, damaged and unwritable entries fall back to evaluation. Delete the cache at any time. Bump the cache version when changing evaluation rules.

## Rendering and publication

CadScene prepares solids for application-defined poses. CadTargets resolves a member in that posed scene. CadFrameCache is for direct preview rendering. Supply all image-affecting settings and overlay dependencies. Off-camera changes can affect reflections and indirect lighting, so use whole-scene dependencies for path tracing.

Use CadPublication to stage a directory update, record product dependencies and swap the completed tree. Callers own validation, approval, product selection and the policy for retaining previous outputs. A valid receipt checks provenance and does not certify the geometry.
