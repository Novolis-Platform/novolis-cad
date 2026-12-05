using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfCollinearGapMergeApply
{
    internal static int MergeAcrossGapsWithOpenings(
        CadDocument doc,
        Guid layerId,
        DxfImportOptions options,
        List<string> notes)
    {
        var merges = 0;
        var openings = 0;
        for (var guard = 0; guard < 256; guard++)
        {
            var walls = doc.Entities
                .Where(e => e.Kind == "wall" && e.A is { Length: >= 3 } && e.B is { Length: >= 3 })
                .ToList();
            if (!TryFindNextMerge(walls, options, out var survivor, out var victim, out var g0, out var g1, out var union0, out var union1))
                break;

            openings += Apply(doc, layerId, survivor, victim, g0, g1, union0, union1, options);
            merges++;
        }

        RenumberWalls(doc);
        if (merges > 0)
            notes.Add($"Merged {merges} collinear wall stub(s) across openings → {openings} cut(s).");
        return openings;
    }

    private static void RenumberWalls(CadDocument doc)
    {
        var n = 0;
        foreach (var w in doc.Entities.Where(e => e.Kind == "wall"))
            w.Name = $"W-{++n}";
    }

    private static bool TryFindNextMerge(
        IReadOnlyList<CadEntity> walls,
        DxfImportOptions options,
        out CadEntity survivor,
        out CadEntity victim,
        out float g0,
        out float g1,
        out float union0,
        out float union1)
    {
        survivor = null!;
        victim = null!;
        g0 = g1 = union0 = union1 = 0;

        for (var i = 0; i < walls.Count; i++)
        {
            for (var j = i + 1; j < walls.Count; j++)
            {
                if (!DxfWallCollinearOpeningGap.TryGap(walls[i], walls[j], options, out g0, out g1, out union0, out union1))
                    continue;

                survivor = walls[i];
                victim = walls[j];
                return true;
            }
        }

        return false;
    }

    internal static int Apply(
        CadDocument doc,
        Guid layerId,
        CadEntity survivor,
        CadEntity victim,
        float g0,
        float g1,
        float union0,
        float union1,
        DxfImportOptions options)
    {
        if (!TryReadPreMergeAxis(survivor, victim, options, out var ax, out var az, out var atx, out var atz, out var anx, out var anz, out var thick))
            return 0;

        ApplySurvivorUnion(survivor, ax, az, atx, atz, thick, union0, union1);
        var mergedLen = union1 - union0;
        var ng0 = g0 - union0;
        var ng1 = g1 - union0;

        RewireVictimOpenings(doc, survivor, victim);
        doc.Entities.Remove(victim);

        var kind = DxfOpeningKinds.Classify(ng1 - ng0, layerHint: null);
        return DxfOpeningFaceGaps.TryEmit(
            doc, layerId, survivor,
            survivor.A![0], survivor.A[2], atx, atz, anx, anz, thick, mergedLen,
            ng0, ng1, options, kind, allowNearEnd: true);
    }

    private static bool TryReadPreMergeAxis(
        CadEntity survivor,
        CadEntity victim,
        DxfImportOptions options,
        out float ax,
        out float az,
        out float atx,
        out float atz,
        out float anx,
        out float anz,
        out float thick)
    {
        atx = atz = anx = anz = thick = 0;
        ax = survivor.A![0];
        az = survivor.A[2];
        var bx = survivor.B![0];
        var bz = survivor.B[2];
        var adx = bx - ax;
        var adz = bz - az;
        var alen = (float)System.Math.Sqrt(adx * adx + adz * adz);
        if (alen < 1e-4f)
            return false;

        atx = adx / alen;
        atz = adz / alen;
        anx = -atz;
        anz = atx;
        thick = System.Math.Max(
            survivor.Thickness > 1e-4f ? survivor.Thickness : options.WallThicknessMeters,
            victim.Thickness > 1e-4f ? victim.Thickness : options.WallThicknessMeters);
        return true;
    }

    private static void ApplySurvivorUnion(
        CadEntity survivor,
        float ax,
        float az,
        float atx,
        float atz,
        float thick,
        float union0,
        float union1)
    {
        survivor.A = [ax + atx * union0, 0f, az + atz * union0];
        survivor.B = [ax + atx * union1, 0f, az + atz * union1];
        survivor.Thickness = thick;
    }

    private static void RewireVictimOpenings(CadDocument doc, CadEntity survivor, CadEntity victim)
    {
        var victimId = victim.Id;
        foreach (var op in doc.Entities.Where(e => e.Kind == "opening" && e.HostWallId == victimId))
            op.HostWallId = survivor.Id;
    }
}