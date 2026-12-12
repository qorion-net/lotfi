namespace Lotfi.DocGen;

/// <summary>One contour line in grid coordinates, walked with the region above the level on its left (y up).</summary>
/// <param name="Points">The vertices.</param>
/// <param name="Closed">A loop inside the grid; otherwise both ends lie on the grid boundary.</param>
/// <param name="Start">Where an open line starts, as a position along the boundary (counter-clockwise from the origin).</param>
/// <param name="End">Where an open line ends, likewise.</param>
internal sealed record Contour(List<(double X, double Y)> Points, bool Closed, double Start, double End);

/// <summary>Marching squares on a regular grid <c>v[i, j]</c> (i along x, j along y), oriented so that regions can be filled.</summary>
internal static class Contours
{
    /// <summary>The contour lines of <paramref name="v"/> at <paramref name="level"/>.</summary>
    public static List<Contour> Trace(double[,] v, double level)
    {
        var n = v.GetLength(0) - 1;
        var segments = new List<(long From, (double X, double Y) A, long To, (double X, double Y) B)>();
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                double a = v[i, j], b = v[i + 1, j], c = v[i + 1, j + 1], d = v[i, j + 1];
                var index = (a > level ? 1 : 0) | (b > level ? 2 : 0) | (c > level ? 4 : 0) | (d > level ? 8 : 0);
                if (index is 0 or 15)
                {
                    continue;
                }

                // Edge crossings: bottom (a-b), right (b-c), top (d-c), left (a-d), each keyed by its edge.
                (long, (double, double)) Bottom() => (Key(i, j, horizontal: true), (i + T(a, b), j));
                (long, (double, double)) Right() => (Key(i + 1, j, horizontal: false), (i + 1, j + T(b, c)));
                (long, (double, double)) Top() => (Key(i, j + 1, horizontal: true), (i + T(d, c), j + 1));
                (long, (double, double)) Left() => (Key(i, j, horizontal: false), (i, j + T(a, d)));

                // Each segment runs with the corners above the level on its left.
                void Add((long, (double, double)) p, (long, (double, double)) q) => segments.Add((p.Item1, p.Item2, q.Item1, q.Item2));
                var centreAbove = ((a + b + c + d) / 4) > level;
                switch (index)
                {
                    case 1: Add(Bottom(), Left()); break;
                    case 14: Add(Left(), Bottom()); break;
                    case 2: Add(Right(), Bottom()); break;
                    case 13: Add(Bottom(), Right()); break;
                    case 4: Add(Top(), Right()); break;
                    case 11: Add(Right(), Top()); break;
                    case 8: Add(Left(), Top()); break;
                    case 7: Add(Top(), Left()); break;
                    case 3: Add(Right(), Left()); break;
                    case 12: Add(Left(), Right()); break;
                    case 6: Add(Top(), Bottom()); break;
                    case 9: Add(Bottom(), Top()); break;
                    case 5 when centreAbove: Add(Bottom(), Right()); Add(Top(), Left()); break;
                    case 5: Add(Bottom(), Left()); Add(Top(), Right()); break;
                    case 10 when centreAbove: Add(Left(), Bottom()); Add(Right(), Top()); break;
                    default: Add(Right(), Bottom()); Add(Left(), Top()); break;
                }

                double T(double from, double to) => (level - from) / (to - from);
            }
        }

        return Chain(segments, n);
    }

    /// <summary>
    /// The rings that bound the region above the level: the open lines joined counter-clockwise along the boundary
    /// through its corners, plus the closed loops. <paramref name="corners"/> are the boundary's corners in the same
    /// space as the contour points, counter-clockwise from the origin; <paramref name="originAbove"/> tells, when no line
    /// reaches the boundary, whether the whole boundary is inside the region. Fill the rings with the even-odd rule.
    /// </summary>
    public static List<List<(double X, double Y)>> Region(List<Contour> contours, int n, (double X, double Y)[] corners, bool originAbove)
    {
        var perimeter = 4.0 * n;
        double Ahead(double from, double to) => ((to - from) % perimeter + perimeter) % perimeter;

        var open = contours.Where(c => !c.Closed).ToList();
        var rings = new List<List<(double X, double Y)>>();
        var used = new bool[open.Count];
        for (var first = 0; first < open.Count; first++)
        {
            if (used[first])
            {
                continue;
            }

            var ring = new List<(double X, double Y)>();
            var current = first;
            for (var guard = 0; ; guard++)
            {
                if (guard > open.Count)
                {
                    throw new InvalidOperationException("Contour lines do not close into rings.");
                }

                used[current] = true;
                ring.AddRange(open[current].Points);
                var end = open[current].End;
                var next = Enumerable.Range(0, open.Count).MinBy(k => Ahead(end, open[k].Start));
                var distance = Ahead(end, open[next].Start);
                ring.AddRange(Enumerable.Range(0, 4).Where(c => Ahead(end, c * n) > 0 && Ahead(end, c * n) < distance).OrderBy(c => Ahead(end, c * n)).Select(c => corners[c]));
                current = next;
                if (current == first)
                {
                    break;
                }
            }

            rings.Add(ring);
        }

        rings.AddRange(contours.Where(c => c.Closed).Select(c => c.Points));
        if (open.Count == 0 && originAbove)
        {
            rings.Add([.. corners]);
        }

        return rings;
    }

    private static long Key(int i, int j, bool horizontal) => (((i * 4096L) + j) * 2) + (horizontal ? 0 : 1);

    private static List<Contour> Chain(List<(long From, (double X, double Y) A, long To, (double X, double Y) B)> segments, int n)
    {
        var byStart = new Dictionary<long, int>();
        var ends = new HashSet<long>();
        for (var s = 0; s < segments.Count; s++)
        {
            byStart[segments[s].From] = s;
            ends.Add(segments[s].To);
        }

        var used = new bool[segments.Count];
        var lines = new List<Contour>();

        // Open lines first: they start where no segment ends (on the boundary).
        foreach (var s in Enumerable.Range(0, segments.Count).Where(s => !ends.Contains(segments[s].From)))
        {
            var points = Follow(s);
            lines.Add(new Contour(points, false, Position(points[0], n), Position(points[^1], n)));
        }

        for (var s = 0; s < segments.Count; s++)
        {
            if (!used[s])
            {
                var points = Follow(s);
                points.Add(points[0]);
                lines.Add(new Contour(points, true, double.NaN, double.NaN));
            }
        }

        return lines;

        List<(double X, double Y)> Follow(int s)
        {
            var points = new List<(double X, double Y)> { segments[s].A };
            while (!used[s])
            {
                used[s] = true;
                points.Add(segments[s].B);
                if (!byStart.TryGetValue(segments[s].To, out s))
                {
                    break;
                }
            }

            if (points.Count > 2 && points[^1] == points[0])
            {
                points.RemoveAt(points.Count - 1);
            }

            return points;
        }
    }

    /// <summary>The position of a boundary point along the boundary, counter-clockwise from (0, 0): bottom, right, top, left.</summary>
    private static double Position((double X, double Y) p, int n) =>
        p.Y == 0 ? p.X : p.X == n ? n + p.Y : p.Y == n ? (3.0 * n) - p.X : p.X == 0 ? (4.0 * n) - p.Y : throw new InvalidOperationException($"{p} is not on the boundary.");
}
