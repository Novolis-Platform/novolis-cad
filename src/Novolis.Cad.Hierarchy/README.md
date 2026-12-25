# Novolis.Cad.Hierarchy

Semantic ownership for CAD documents: nested assemblies, parts, reference objects, and entity representation maps.

`CadHierarchyRegistry.FromDocument` reads `properties.semanticRegistry`, then spaces, `parentId` links, and layers.

Domain-specific labels (ship frames, bulkheads, …) belong in consumer metadata — not in this package’s public API.
