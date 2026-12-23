# Novolis.Cad.Dxf

DXF ↔ `CadDocument` interchange powered by [ACadSharp](https://github.com/DomCR/ACadSharp).

Layer-name heuristics lift architectural floor plans into walls, spaces, and openings
for `Novolis.Cad.Blueprint` sheet export (HTML / SVG / PDF). Export writes those plan
entities back to DXF and tessellates remaining solids as 3D faces. CAD +Y up maps to DXF +Z up.

```csharp
var result = DxfCadImporter.ImportFile(@"plan.dxf");
var bp = CadBlueprintProjector.FromCadDocument(result.Document, CadBlueprintContexts.House);
DxfCadExporter.Write(result.Document, @"plan-roundtrip.dxf");
```
