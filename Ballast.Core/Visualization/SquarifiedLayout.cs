namespace Ballast.Core.Visualization;

/// <summary>
/// Squarified treemap layout (Bruls, Huizing &amp; van Wijk). Pure math: given positive
/// weights and a pixel viewport, returns one rectangle per weight with areas proportional
/// to the weights, full coverage, no overlaps, and greedily bounded aspect ratios.
/// Zero-weight entries receive a zero-area rectangle and never influence the layout.
/// </summary>
public static class SquarifiedLayout
{
    private const double SpaceEpsilon = 0.01;

    /// <summary>Lays <paramref name="weights"/> out inside the given rectangle; result index matches input index.</summary>
    public static TreemapRect[] Layout(IReadOnlyList<double> weights, double x, double y, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(weights);
        var rects = new TreemapRect[weights.Count];

        double total = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            if (double.IsFinite(weights[i]) && weights[i] > 0)
            {
                total += weights[i];
            }
        }

        if (total <= 0)
        {
            return rects;
        }

        // Scale weights into pixel areas once so every quantity below is in pixels².
        var pixelScale = (width * height) / total;
        var areas = new double[weights.Count];
        for (var i = 0; i < weights.Count; i++)
        {
            areas[i] = double.IsFinite(weights[i]) && weights[i] > 0 ? weights[i] * pixelScale : 0;
        }

        var order = new List<int>(weights.Count);
        for (var i = 0; i < weights.Count; i++)
        {
            if (areas[i] > 0)
            {
                order.Add(i);
            }
        }

        // Descending by weight (stable on ties) — the squarified heuristic precondition.
        order.Sort((a, b) =>
        {
            var byWeight = areas[b].CompareTo(areas[a]);
            return byWeight != 0 ? byWeight : a.CompareTo(b);
        });

        var cx = x;
        var cy = y;
        var w = width;
        var h = height;
        var pos = 0;
        while (pos < order.Count && w > SpaceEpsilon && h > SpaceEpsilon)
        {
            var side = Math.Min(w, h);

            // Greedily grow a row while adding the next item does not worsen the worst ratio.
            var row = new List<int> { order[pos++] };
            var rowArea = areas[row[0]];
            var worst = WorstRatio(areas[row[0]], rowArea, side);
            while (pos < order.Count)
            {
                var candidate = order[pos];
                var candidateArea = rowArea + areas[candidate];
                var candidateWorst = WorstRatio(areas[candidate], candidateArea, side);
                if (candidateWorst > worst)
                {
                    break;
                }

                row.Add(candidate);
                rowArea = candidateArea;
                worst = candidateWorst;
                pos++;
            }

            // The row spans the shorter side fully; thickness runs along the longer side.
            var thickness = rowArea / side;
            if (w <= h)
            {
                // Shorter side is horizontal: the strip covers the full width, items go left to right.
                var ix = cx;
                for (var r = 0; r < row.Count; r++)
                {
                    var item = row[r];
                    var iw = r == row.Count - 1 ? cx + w - ix : areas[item] / thickness;
                    rects[item] = new TreemapRect(ix, cy, iw, thickness);
                    ix += iw;
                }

                cy += thickness;
                h -= thickness;
            }
            else
            {
                // Shorter side is vertical: the strip covers the full height, items go top to bottom.
                var iy = cy;
                for (var r = 0; r < row.Count; r++)
                {
                    var item = row[r];
                    var ih = r == row.Count - 1 ? cy + h - iy : areas[item] / thickness;
                    rects[item] = new TreemapRect(cx, iy, thickness, ih);
                    iy += ih;
                }

                cx += thickness;
                w -= thickness;
            }
        }

        // Zero weights (and anything left when the viewport ran out of space) stay empty.
        for (var i = 0; i < rects.Length; i++)
        {
            if (rects[i].IsEmpty)
            {
                rects[i] = default;
            }
        }

        return rects;
    }

    /// <summary>Worst aspect ratio within a row of total area <paramref name="rowArea"/> laid along <paramref name="side"/>.</summary>
    private static double WorstRatio(double itemArea, double rowArea, double side)
    {
        var thickness = rowArea / side;
        var t2 = thickness * thickness;
        return Math.Max(itemArea / t2, t2 / itemArea);
    }
}
