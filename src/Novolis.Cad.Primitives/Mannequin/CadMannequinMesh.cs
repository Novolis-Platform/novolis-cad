using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Primitives;

/// <summary>Capsule painter hull for a solved mannequin.</summary>
public static class CadMannequinMesh
{
    private static readonly (CadMannequinPart A, CadMannequinPart B)[] Bones =
    [
        (CadMannequinPart.Hips, CadMannequinPart.Spine),
        (CadMannequinPart.Spine, CadMannequinPart.Chest),
        (CadMannequinPart.Chest, CadMannequinPart.Neck),
        (CadMannequinPart.Neck, CadMannequinPart.Head),
        (CadMannequinPart.Hips, CadMannequinPart.LeftThigh),
        (CadMannequinPart.LeftThigh, CadMannequinPart.LeftShin),
        (CadMannequinPart.LeftShin, CadMannequinPart.LeftFoot),
        (CadMannequinPart.Hips, CadMannequinPart.RightThigh),
        (CadMannequinPart.RightThigh, CadMannequinPart.RightShin),
        (CadMannequinPart.RightShin, CadMannequinPart.RightFoot),
        (CadMannequinPart.Chest, CadMannequinPart.LeftShoulder),
        (CadMannequinPart.LeftShoulder, CadMannequinPart.LeftUpperArm),
        (CadMannequinPart.LeftUpperArm, CadMannequinPart.LeftForearm),
        (CadMannequinPart.LeftForearm, CadMannequinPart.LeftHand),
        (CadMannequinPart.Chest, CadMannequinPart.RightShoulder),
        (CadMannequinPart.RightShoulder, CadMannequinPart.RightUpperArm),
        (CadMannequinPart.RightUpperArm, CadMannequinPart.RightForearm),
        (CadMannequinPart.RightForearm, CadMannequinPart.RightHand),
    ];

    public static EditableMesh Tessellate(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var height = CadMannequin.HeightOf(entity);
        var world = CadMannequinSolver.Solve(entity);
        var bind = CadMannequinBind.Create(height);
        var handles = new AdaptiveMeshHandle[(int)CadMannequinPart.Count];
        var posed = new Vector3[(int)CadMannequinPart.Count];
        for (var i = 0; i < handles.Length; i++)
        {
            var part = (CadMannequinPart)i;
            handles[i] = new AdaptiveMeshHandle(bind[i], CadMannequinBind.Radius(part, height));
            posed[i] = world.Position(part);
        }

        var edges = new (int A, int B)[Bones.Length];
        for (var i = 0; i < Bones.Length; i++)
            edges[i] = ((int)Bones[i].A, (int)Bones[i].B);

        var adaptive = AdaptiveMeshFactory.FromCapsuleGraph(handles, edges, radialSegments: 6, ringsPerEdge: 2);
        var triangle = adaptive.AdaptToMesh(posed);
        return EditableMesh.FromTriangleMesh(triangle);
    }

    public static bool TryBounds(CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = default;
        max = default;
        if (!CadMannequin.Is(entity))
            return false;
        var mesh = Tessellate(entity);
        if (mesh.VertexCount == 0)
            return false;
        min = mesh.Vertices[0];
        max = min;
        foreach (var vertex in mesh.Vertices)
        {
            min = Vector3.Min(min, vertex);
            max = Vector3.Max(max, vertex);
        }

        return true;
    }
}
