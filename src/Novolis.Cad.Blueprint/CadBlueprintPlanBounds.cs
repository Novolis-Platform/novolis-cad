namespace Novolis.Cad.Blueprint;

internal static class CadBlueprintPlanBounds
{
    public static (double MinX, double MaxX, double MinZ, double MaxZ) Collect(
        CadBlueprint blueprint,
        CadBlueprintSheet sheet)
    {
        var acc = new Accumulator();
        var views = sheet.Views;
        var strokeOnly = views.Count > 0
            && views.All(v => v.Kind is "section" or "elevation" or "profile" or "detail");

        if (!strokeOnly)
            acc.AddBlueprintGeometry(blueprint);

        acc.AddViewStrokes(views);
        return acc.ToExtentsOrDefault();
    }

    private sealed class Accumulator
    {
        private double _minX = double.PositiveInfinity;
        private double _maxX = double.NegativeInfinity;
        private double _minZ = double.PositiveInfinity;
        private double _maxZ = double.NegativeInfinity;
        private bool _any;

        public void Acc(float x, float z)
        {
            _any = true;
            _minX = System.Math.Min(_minX, x);
            _maxX = System.Math.Max(_maxX, x);
            _minZ = System.Math.Min(_minZ, z);
            _maxZ = System.Math.Max(_maxZ, z);
        }

        public void AddBlueprintGeometry(CadBlueprint blueprint)
        {
            AddShellRings(blueprint.Shells);
            AddFootprintList(blueprint.Spaces.Select(s => s.Footprint));
            AddWallEndpoints(blueprint.Walls);
            foreach (var opening in blueprint.Openings)
                AddFootprint(opening.Footprint);
        }

        private void AddShellRings(IEnumerable<CadBlueprintShell> shells)
        {
            foreach (var shell in shells)
            {
                if (shell.PlanRing is null) continue;
                foreach (var p in shell.PlanRing)
                {
                    CadBlueprintSheetLayout.PlanXZ(p, out var x, out var z);
                    Acc(x, z);
                }
            }
        }

        private void AddWallEndpoints(IEnumerable<CadBlueprintWall> walls)
        {
            foreach (var wall in walls)
            {
                if (wall.A is not null) { CadBlueprintSheetLayout.PlanXZ(wall.A, out var x, out var z); Acc(x, z); }
                if (wall.B is not null) { CadBlueprintSheetLayout.PlanXZ(wall.B, out var x, out var z); Acc(x, z); }
            }
        }

        private void AddFootprintList(IEnumerable<IReadOnlyList<float[]>?> footprints)
        {
            foreach (var fp in footprints)
                AddFootprint(fp);
        }

        private void AddFootprint(IReadOnlyList<float[]>? footprint)
        {
            if (footprint is null) return;
            foreach (var p in footprint)
            {
                CadBlueprintSheetLayout.PlanXZ(p, out var x, out var z);
                Acc(x, z);
            }
        }

        public void AddViewStrokes(IReadOnlyList<CadBlueprintView> views)
        {
            foreach (var view in views)
            {
                foreach (var stroke in view.Strokes)
                {
                    foreach (var p in stroke.Points)
                    {
                        CadBlueprintSheetLayout.PlanXZ(p, out var x, out var z);
                        Acc(x, z);
                    }
                }

                foreach (var text in view.Texts)
                {
                    CadBlueprintSheetLayout.PlanXZ(text.Position, out var x, out var z);
                    Acc(x, z);
                }
            }
        }

        public (double MinX, double MaxX, double MinZ, double MaxZ) ToExtentsOrDefault() =>
            _any ? (_minX, _maxX, _minZ, _maxZ) : (0, 10, 0, 10);
    }
}