# Named-face bodies

`Novolis.Cad.Query.Bodies` builds immutable solids with named faces. Units are meters. +Y is up. Ground is `CadPlane.Xz`.

A face frame is right-handed: right × up is the outward normal. On a face, `dx` follows right and `dy` follows up.

## Faces

Each body keeps a face table. Primitives seed `top`, `bottom`, `front`, `back`, `left`, and `right`. A cylinder also seeds `wall`. A sphere or cone seeds `surface`.

An extrude names the face it grew from `start` and the outward cap `end`. `Move`, `Rotate`, and `Mirror` carry those frames with the solid.

A boolean keeps a face when its sample point still hits the result mesh. If both sides use the same name, the left face keeps the name and the right face is stored as `{bodyName}.{face}`.

`Body.Face(name)` returns a stored face. `Top` and the other axis properties read the table, then fall back to the bounds face when that stored sample misses. A sample that misses the mesh, such as the center of a through-hole, throws with the face name.

`WallAt(degrees)` places a feature around a +Y cylinder, including one that has already been cut. `Surface` finds a sphere in the solid and stays available while the +Y sample still hits.

## Primitives

```csharp
using Novolis.Cad.Query.Bodies;

var plate = Body.Box(width: 0.100f, depth: 0.060f, height: 0.010f, name: "plate");
var pin = Body.Cylinder(diameter: 0.012f, height: 0.020f);
var ball = Body.Sphere(diameter: 0.020f);
var tip = Body.Cone(diameter: 0.020f, height: 0.030f);
var ramp = Body.Wedge(width: 0.040f, depth: 0.030f, height: 0.020f);
var pipe = Body.Tube(outerDiameter: 0.024f, innerDiameter: 0.016f, height: 0.040f);
var cap = Body.Pyramid(width: 0.030f, depth: 0.030f, height: 0.020f);
```

Optional `name` and RGB `color` follow the size arguments. A cone uses `bottom` and `surface`. A pyramid stores `bottom` and four side faces.

## Sketches, holes, and place

```csharp
plate += plate.Top.Extrude(Sketch.Rect(0.030f, 0.030f), amount: 0.020f);
plate += plate.Top.Extrude(Sketch.Circle(0.012f), amount: 0.008f, at: plate.Top.Center.Move(dx: 0.030f));
plate += plate.Top.Extrude(Sketch.Polygon(
    new Vector2(-0.010f, -0.008f),
    new Vector2(0.010f, -0.008f),
    new Vector2(0f, 0.010f)), amount: 0.006f);
plate += plate.Top.Extrude(Sketch.Slot(length: 0.030f, diameter: 0.010f), amount: 0.004f);
plate += plate.Top.Extrude(Sketch.Ellipse(width: 0.024f, height: 0.012f), amount: 0.004f);
plate = plate.Face("end").Hole(diameter: 0.006f);
plate = plate.Bottom.Hole(diameter: 0.005f, depth: 0.004f);
```

`Sketch.Polygon` accepts a convex outline and throws for a concave one. `Hole` with a null depth cuts through the host. `Body.Place` sits a part on a face.

## Move, rotate, mirror, weld

```csharp
var shifted = plate.Move(0.010f, 0f, 0f);
var turned = plate.Rotate(Vector3.UnitY, 90f);
var mirrored = plate.Mirror();
var block = Body.Weld(plate, Body.Box(0.020f, 0.020f, 0.020f, "boss").Move(0.060f, 0f, 0f));
```

`Rotate` turns the solid around its bounds center. A turn that leaves an analytic solid off axis bakes a mesh.

`Weld` unions one contacting or intersecting selection. Bounds may meet within 0.2 mm. A body that touches none of the others throws with its name. `+` stays a plain union and does not require contact.

## Snapshot and scripts

```csharp
plate.Snapshot(@"D:\out\plate.png");
plate.ExportStl(@"D:\out\plate.stl");
plate.Save(@"D:\out\plate.cadjson");
```

`Snapshot` writes front, right, top, and iso tiles. A file-based script can return a `Body`:

```csharp
#:property TargetFramework=net11.0
#:property PublishAot=false
#:property PackAsTool=false
#:property ImplicitUsings=enable
#:property Nullable=enable
#:property ManagePackageVersionsCentrally=false
#:package Novolis.Cad.Query@2027.0.*
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

return CadScript.Run(args, Build);

static Body Build()
{
    var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
    plate += plate.Top.Extrude(Sketch.Rect(0.030f, 0.030f), amount: 0.020f);
    plate -= plate.Top.Extrude(Sketch.Circle(0.012f), through: true);
    foreach (var corner in plate.Bottom.Corners)
    {
        var at = corner.Inset(dx: 0.008f, dy: 0.008f);
        plate -= plate.Bottom.Extrude(Sketch.Circle(0.005f), through: true, at: at);
    }

    return plate;
}
```

```powershell
novolis-cad run D:\parts\plate.cs --out D:\parts\plate.cadjson --stl D:\parts\plate.stl --png D:\parts\plate.png --svg D:\parts\plate.svg --snapshot D:\parts\plate-sheet.png
```

`CadScript.Run` honors `--out`, `--stl`, `--png`, `--svg`, `--snapshot`, `--scene`, and `--phys`. After the script writes `.cadjson`, `novolis-cad hole`, `extrude`, `move`, and `draw` edit or export that file. See [cli.md](cli.md).
