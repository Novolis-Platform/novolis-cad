using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class CadMeshClearanceTests
{
    [Test]
    public async Task Gap_MeasuresSeparatedBoxes()
    {
        var session = CadSession.Create("gap");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "left"), "left");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "right").Move(0.030f, 0f, 0f), "right");

        var gap = CadQuery.Gap(session.Document, "left", "right");
        await Assert.That(gap).IsEqualTo(0.010f).Within(0.0002f);
        await Assert.That(session.Gap("left", "right")).IsEqualTo(gap).Within(1e-6f);
    }

    [Test]
    public async Task ContactPath_IntegratesOpenGapAlongALine()
    {
        var leaf = Quad(0f);
        var seat = Quad(0.004f);
        var stations = CadMeshClearance.LineStations(new Vector3(0f, 0f, 0.004f), new Vector3(0.10f, 0f, 0.004f), 5);
        var path = CadMeshClearance.ContactPath(leaf, seat, stations, squeezeM: 0.0015f);

        await Assert.That(path.MaxGapM).IsEqualTo(0.004f).Within(0.0002f);
        await Assert.That(path.OpenGapM).IsEqualTo(0.0025f).Within(0.0002f);
        await Assert.That(path.LengthM).IsEqualTo(0.10f).Within(1e-5f);
        await Assert.That(path.AreaM2).IsEqualTo(0.00025f).Within(0.00002f);
    }

    [Test]
    public async Task ContactPath_UsesFacingGapFromAMidplaneStation()
    {
        var leaf = BoxMesh(-0.010f, 0.000f);
        var seat = BoxMesh(0.000f, 0.012f);
        var midplane = CadMeshClearance.LineStations(new Vector3(0.02f, 0f, 0.006f), new Vector3(0.08f, 0f, 0.006f), 5);
        var contact = CadMeshClearance.LineStations(new Vector3(0.02f, 0f, 0.000f), new Vector3(0.08f, 0f, 0.000f), 5);
        var midPath = CadMeshClearance.ContactPath(leaf, seat, midplane);
        var contactPath = CadMeshClearance.ContactPath(leaf, seat, contact);

        await Assert.That(midPath.MaxGapM).IsLessThan(0.0002f);
        await Assert.That(contactPath.MaxGapM).IsLessThan(0.0002f);

        var overlapped = BoxMesh(-0.010f, 0.004f);
        var overlapPath = CadMeshClearance.ContactPath(
            overlapped,
            seat,
            CadMeshClearance.LineStations(new Vector3(0.02f, 0f, 0.012f), new Vector3(0.08f, 0f, 0.012f), 5));
        await Assert.That(overlapPath.MaxGapM).IsLessThan(0.0002f);
    }

    [Test]
    public async Task Plate_SimplySupportedSquareMatchesNavierOrder()
    {
        var plate = CadQuery.Plate(1.0f, 1.0f, 0.010f, 100_000f);
        await Assert.That(plate.MaxDeflectionM).IsGreaterThan(0.001f);
        await Assert.That(plate.MaxStressMPa).IsGreaterThan(10f);
        await Assert.That(plate.MaxStressMPa).IsLessThan(400f);
    }

    private static EditableMesh Quad(float z)
    {
        var mesh = new EditableMesh();
        var a = mesh.AddVertex(new Vector3(0f, -0.05f, z));
        var b = mesh.AddVertex(new Vector3(0.10f, -0.05f, z));
        var c = mesh.AddVertex(new Vector3(0.10f, 0.05f, z));
        var d = mesh.AddVertex(new Vector3(0f, 0.05f, z));
        mesh.AddTriangle(a, b, c);
        mesh.AddTriangle(a, c, d);
        return mesh;
    }

    private static EditableMesh BoxMesh(float z0, float z1)
    {
        var mesh = new EditableMesh();
        var p = new Vector3[]
        {
            new(0f, -0.02f, z0), new(0.10f, -0.02f, z0), new(0.10f, 0.02f, z0), new(0f, 0.02f, z0),
            new(0f, -0.02f, z1), new(0.10f, -0.02f, z1), new(0.10f, 0.02f, z1), new(0f, 0.02f, z1),
        };
        var i = p.Select(mesh.AddVertex).ToArray();
        mesh.AddTriangle(i[0], i[2], i[1]);
        mesh.AddTriangle(i[0], i[3], i[2]);
        mesh.AddTriangle(i[4], i[5], i[6]);
        mesh.AddTriangle(i[4], i[6], i[7]);
        mesh.AddTriangle(i[0], i[1], i[5]);
        mesh.AddTriangle(i[0], i[5], i[4]);
        mesh.AddTriangle(i[1], i[2], i[6]);
        mesh.AddTriangle(i[1], i[6], i[5]);
        mesh.AddTriangle(i[2], i[3], i[7]);
        mesh.AddTriangle(i[2], i[7], i[6]);
        mesh.AddTriangle(i[3], i[0], i[4]);
        mesh.AddTriangle(i[3], i[4], i[7]);
        return mesh;
    }
}
