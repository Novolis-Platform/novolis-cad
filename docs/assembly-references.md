# Reusable geometry and scene preparation

Create a CadDefinition with inline Entities or call CadAssembly.Import(definitionId, path) for a sibling .cadjson. The latter stores the filename and SHA-256 of the exact file bytes. Keep line endings stable. Distribute the sibling alongside its owner. Both documents must agree on format, schema and units.

Each CadInstance refers to one DefinitionId. Give each placement a unique ID and map every definition entity ID to a stable, unique document member ID in Members. Supply Translation in parent coordinates. Keep local geometry in the definition and use instance metadata and Finishes for placement differences. This version supports one level of translated boxes and meshes.

Use CadDocumentFile.Open and Save for the parent. Opening resolves members so existing spatial, selection and rendering APIs can use them. Saving removes resolved copies and rejects direct edits to those copies. Edit the source definition or placement records instead. For a revision, open the parent before changing the sibling, review the new geometry, replace the definition using Import with its existing ID, update member maps for any membership changes, save and reopen. Keep source and pin changes together.

## Rendering and publication

CadScene prepares solids for application-defined poses. CadTargets resolves a member in that posed scene. CadFrameCache is for direct preview rendering. Supply all image-affecting settings and overlay dependencies. Off-camera changes can affect reflections and indirect lighting, so use whole-scene dependencies for path tracing.

Use CadPublication to stage a directory update, record product dependencies and swap the completed tree. Callers own validation, approval, product selection and the policy for retaining previous outputs. A valid receipt checks provenance and does not certify the geometry.
