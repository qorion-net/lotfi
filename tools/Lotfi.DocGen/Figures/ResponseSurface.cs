namespace Lotfi.DocGen;

/// <summary>The tipper's output over the whole input square, sampled on a regular grid, plus point evaluation.</summary>
internal sealed class ResponseSurface
{
    private readonly FuzzySystem _system;
    private readonly FuzzyWorkspace _workspace;
    private readonly double[] _inputs = new double[2];
    private readonly double[] _outputs = new double[1];

    private ResponseSurface(int cells)
    {
        _system = TipperModel.Build();
        _workspace = _system.CreateWorkspace();
        Cells = cells;
        Values = new double[cells + 1, cells + 1];
        Min = double.MaxValue;
        Max = double.MinValue;
        for (var i = 0; i <= cells; i++)
        {
            for (var j = 0; j <= cells; j++)
            {
                var v = At(10.0 * i / cells, 10.0 * j / cells);
                Values[i, j] = v;
                Min = Math.Min(Min, v);
                Max = Math.Max(Max, v);
            }
        }
    }

    /// <summary>Cells per side; there are <c>Cells + 1</c> grid nodes per side.</summary>
    public int Cells { get; }

    /// <summary>Tip at node (i, j): service = 10 i / Cells, food = 10 j / Cells.</summary>
    public double[,] Values { get; }

    public double Min { get; }

    public double Max { get; }

    /// <summary>The output range of the tip variable (the scale of the colour bar).</summary>
    public OutputVariable Tip => _system.Outputs["tip"];

    public static ResponseSurface Compute(int cells) => new(cells);

    /// <summary>The tip for one input pair, evaluated by the library.</summary>
    public double At(double service, double food)
    {
        _inputs[0] = service;
        _inputs[1] = food;
        _system.Evaluate(_inputs, _outputs, _workspace);
        return _outputs[0];
    }
}
