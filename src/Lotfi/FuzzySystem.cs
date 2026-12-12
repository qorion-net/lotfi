using System;
using System.Collections.Generic;
using Lotfi.Engine;

namespace Lotfi;

/// <summary>
/// An immutable, compiled fuzzy inference system. Create one with <see cref="Mamdani"/>, <see cref="Sugeno"/> or
/// <see cref="Tsukamoto"/> and <see cref="FuzzySystemBuilder.Build"/>.
/// </summary>
/// <remarks>
/// A system is deeply immutable and thread-safe. The span overloads of <c>Evaluate</c> allocate nothing at steady
/// state; the others allocate one small result.
/// </remarks>
public sealed partial class FuzzySystem
{
    private readonly FuzzySystemBuilder _definition;
    private readonly InputVariable[] _inputs;
    private readonly OutputVariable[] _outputs;
    private readonly Rule[] _rules;
    private readonly int[] _slotInputs;
    private readonly MembershipFunction[] _slotFunctions;
    private readonly AntecedentNode[] _antecedents;
    private readonly double[] _weights;
    private readonly OutputPipeline[] _pipelines;
    private readonly WorkspaceLayout _layout;
    private readonly WorkspacePool _pool;

    internal FuzzySystem(
        FuzzySystemBuilder definition,
        VariableCollection<InputVariable> inputs,
        VariableCollection<OutputVariable> outputs,
        Rule[] rules,
        int[] slotInputs,
        MembershipFunction[] slotFunctions,
        AntecedentNode[] antecedents,
        OutputPipeline[] pipelines,
        WorkspaceLayout layout)
    {
        _definition = definition;
        Inputs = inputs;
        Outputs = outputs;
        _inputs = [.. inputs];
        _outputs = [.. outputs];
        _rules = rules;
        Rules = Array.AsReadOnly(rules);
        _slotInputs = slotInputs;
        _slotFunctions = slotFunctions;
        _antecedents = antecedents;
        _weights = Array.ConvertAll(rules, r => r.Weight);
        _pipelines = pipelines;
        _layout = layout;
        _pool = new WorkspacePool(this);
    }

    /// <summary>The system name (empty unless set with <see cref="FuzzySystemBuilder.Named"/>).</summary>
    public string Name => _definition.SystemName;

    /// <summary>The inference method.</summary>
    public SystemKind Kind => _definition.Kind;

    /// <summary>The input variables, in declared order (the order of positional inputs).</summary>
    public VariableCollection<InputVariable> Inputs { get; }

    /// <summary>The output variables, in declared order (the order of positional outputs).</summary>
    public VariableCollection<OutputVariable> Outputs { get; }

    /// <summary>The rules, in the order they were added (a read-only view).</summary>
    public IReadOnlyList<Rule> Rules { get; }

    /// <summary>The T-norm for <c>and</c>.</summary>
    public TNorm Conjunction => _definition.Conjunction;

    /// <summary>The S-norm for <c>or</c>.</summary>
    public SNorm Disjunction => _definition.Disjunction;

    /// <summary>The implication T-norm (Mamdani; informational for Sugeno and Tsukamoto).</summary>
    public TNorm Implication => _definition.ImplicationNorm;

    /// <summary>The default aggregation of the outputs (see <see cref="OutputVariable.Aggregation"/> for the effective one).</summary>
    public SNorm Aggregation => _definition.AggregationNorm;

    /// <summary>The default defuzzifier of the outputs (see <see cref="OutputVariable.Defuzzifier"/> for the effective one).</summary>
    public Defuzzifier Defuzzifier => _definition.DefaultDefuzzifier;

    /// <summary>Starts a Mamdani system: and = Minimum, or = Maximum, implication = Minimum, aggregation = Maximum, defuzzifier = Centroid(Auto).</summary>
    /// <returns>A builder.</returns>
    public static FuzzySystemBuilder Mamdani() => new(SystemKind.Mamdani);

    /// <summary>Starts a Takagi–Sugeno system: and = AlgebraicProduct, or = AlgebraicSum, defuzzifier = WeightedAverage.</summary>
    /// <returns>A builder.</returns>
    public static FuzzySystemBuilder Sugeno() => new(SystemKind.Sugeno);

    /// <summary>Starts a Tsukamoto system: and = Minimum, or = Maximum, defuzzifier = WeightedAverage.</summary>
    /// <returns>A builder.</returns>
    public static FuzzySystemBuilder Tsukamoto() => new(SystemKind.Tsukamoto);

    /// <summary>Creates scratch buffers for allocation-free evaluation; use one per thread.</summary>
    /// <returns>A new workspace bound to this system.</returns>
    public FuzzyWorkspace CreateWorkspace() => new(this, _layout);

    /// <summary>A workspace for the internal pool, created already claimed by the caller.</summary>
    internal FuzzyWorkspace CreatePooledWorkspace() => new(this, _layout, claimed: true);

    /// <summary>A builder initialised with this system's definition, for tuning or editing; the system is unchanged.</summary>
    /// <returns>A new builder.</returns>
    public FuzzySystemBuilder ToBuilder() => _definition.Clone();

    /// <summary>Lists the variables and rules.</summary>
    /// <returns>A readable summary.</returns>
    public override string ToString() =>
        $"{Kind} system{(Name.Length > 0 ? $" '{Name}'" : string.Empty)}: inputs {string.Join(", ", Inputs.Names)}; outputs {string.Join(", ", Outputs.Names)}; {_rules.Length} rule(s)";
}
