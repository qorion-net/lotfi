using System;
using System.Collections.Generic;
using Lotfi.Engine;
using Lotfi.Internal;
using Lotfi.Rules.Parsing;

namespace Lotfi;

/// <summary>
/// Fluent, mutable definition of a fuzzy system. Start with <see cref="FuzzySystem.Mamdani"/>,
/// <see cref="FuzzySystem.Sugeno"/> or <see cref="FuzzySystem.Tsukamoto"/>, add variables and rules, then call
/// <see cref="Build"/> to obtain an immutable, validated <see cref="FuzzySystem"/>.
/// </summary>
/// <remarks>
/// Local problems (an invalid name, range or term parameter, a rule syntax error) throw immediately; everything that
/// depends on the whole model (rule references, operator and defuzzifier compatibility) is checked by <see cref="Build"/>.
/// </remarks>
public sealed class FuzzySystemBuilder
{
    private readonly List<InputVariableBuilder> _inputs = [];
    private readonly List<OutputVariableBuilder> _outputs = [];
    private readonly List<Hedge> _hedges = [];
    private readonly List<RuleEntry> _rules = [];

    internal FuzzySystemBuilder(SystemKind kind)
    {
        Kind = kind;
        Inputs = _inputs.AsReadOnly();
        Outputs = _outputs.AsReadOnly();
        RuleTexts = new ReadOnlyProjection<RuleEntry, string>(_rules, entry => entry.Syntax is { } syntax ? syntax.Source.Text : entry.Typed!.ToString());
        switch (kind)
        {
            case SystemKind.Sugeno:
                Conjunction = TNorm.AlgebraicProduct;
                Disjunction = SNorm.AlgebraicSum;
                ImplicationNorm = TNorm.AlgebraicProduct;
                AggregationNorm = SNorm.UnboundedSum;
                DefaultDefuzzifier = Lotfi.Defuzzifier.WeightedAverage;
                break;
            case SystemKind.Tsukamoto:
                Conjunction = TNorm.Minimum;
                Disjunction = SNorm.Maximum;
                ImplicationNorm = TNorm.Minimum;
                AggregationNorm = SNorm.Maximum;
                DefaultDefuzzifier = Lotfi.Defuzzifier.WeightedAverage;
                break;
            default:
                Conjunction = TNorm.Minimum;
                Disjunction = SNorm.Maximum;
                ImplicationNorm = TNorm.Minimum;
                AggregationNorm = SNorm.Maximum;
                DefaultDefuzzifier = Lotfi.Defuzzifier.Centroid();
                break;
        }
    }

    /// <summary>The inference method.</summary>
    public SystemKind Kind { get; }

    /// <summary>The system name (empty unless set with <see cref="Named"/>).</summary>
    public string Name => SystemName;

    /// <summary>The T-norm for <c>and</c> (set with <see cref="And"/>).</summary>
    public TNorm Conjunction { get; private set; }

    /// <summary>The S-norm for <c>or</c> (set with <see cref="Or"/>).</summary>
    public SNorm Disjunction { get; private set; }

    /// <summary>The implication T-norm (set with <see cref="Implication"/>).</summary>
    public TNorm ImplicationNorm { get; private set; }

    /// <summary>The default aggregation of the outputs (set with <see cref="Aggregation"/>; outputs may override it).</summary>
    public SNorm AggregationNorm { get; private set; }

    /// <summary>The default defuzzifier of the outputs (set with <see cref="Defuzzifier(Lotfi.Defuzzifier)"/>; outputs may override it).</summary>
    public Defuzzifier DefaultDefuzzifier { get; private set; }

    /// <summary>The input variables added so far, in order (a read-only view; edit them with <see cref="Input(string, Action{InputVariableBuilder})"/>).</summary>
    public IReadOnlyList<InputVariableBuilder> Inputs { get; }

    /// <summary>The output variables added so far, in order (a read-only view; edit them with <see cref="Output(string, Action{OutputVariableBuilder})"/>).</summary>
    public IReadOnlyList<OutputVariableBuilder> Outputs { get; }

    /// <summary>
    /// The rules added so far, in order (a read-only view): the text of a rule written in the rule language (without
    /// comments), the canonical text of a typed rule. Names are only resolved by <see cref="Build"/>.
    /// </summary>
    public IReadOnlyList<string> RuleTexts { get; }

    internal string SystemName { get; private set; } = string.Empty;

    internal IReadOnlyList<InputVariableBuilder> InputBuilders => _inputs;

    internal IReadOnlyList<OutputVariableBuilder> OutputBuilders => _outputs;

    internal IReadOnlyList<Hedge> CustomHedges => _hedges;

    internal IReadOnlyList<RuleEntry> RuleEntries => _rules;

    /// <summary>Sets the system name.</summary>
    /// <param name="name">Any text; used by file exports.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Named(string name)
    {
        SystemName = Guard.NotNull(name);
        return this;
    }

    /// <summary>Adds an input variable.</summary>
    /// <param name="name">The variable name (letters, digits and <c>_</c>; unique among all variables).</param>
    /// <param name="min">The lower end of the range.</param>
    /// <param name="max">The upper end of the range.</param>
    /// <param name="configure">Adds the terms and options.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Input(string name, double min, double max, Action<InputVariableBuilder> configure)
    {
        Guard.NotNull(configure);
        CheckNewVariableName(name, "Input");
        var variable = new InputVariableBuilder(name, min, max);
        configure(variable);
        _inputs.Add(variable);
        return this;
    }

    /// <summary>Changes an existing input variable (for example after <see cref="FuzzySystem.ToBuilder"/>).</summary>
    /// <param name="name">The name of an input added earlier.</param>
    /// <param name="configure">Changes its range, terms or options.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Input(string name, Action<InputVariableBuilder> configure)
    {
        Guard.NotNull(configure);
        configure(Find(_inputs, name, "input"));
        return this;
    }

    /// <summary>Adds an output variable.</summary>
    /// <param name="name">The variable name (letters, digits and <c>_</c>; unique among all variables).</param>
    /// <param name="min">The lower end of the range.</param>
    /// <param name="max">The upper end of the range.</param>
    /// <param name="configure">Adds the terms and options.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Output(string name, double min, double max, Action<OutputVariableBuilder> configure)
    {
        Guard.NotNull(configure);
        CheckNewVariableName(name, "Output");
        var variable = new OutputVariableBuilder(name, min, max);
        configure(variable);
        _outputs.Add(variable);
        return this;
    }

    /// <summary>Changes an existing output variable (for example after <see cref="FuzzySystem.ToBuilder"/>).</summary>
    /// <param name="name">The name of an output added earlier.</param>
    /// <param name="configure">Changes its range, terms or options.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Output(string name, Action<OutputVariableBuilder> configure)
    {
        Guard.NotNull(configure);
        configure(Find(_outputs, name, "output"));
        return this;
    }

    /// <summary>Sets the T-norm for <c>and</c>.</summary>
    /// <param name="conjunction">The operator.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder And(TNorm conjunction)
    {
        Conjunction = Guard.NotNull(conjunction);
        return this;
    }

    /// <summary>Sets the S-norm for <c>or</c>.</summary>
    /// <param name="disjunction">The operator.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Or(SNorm disjunction)
    {
        Disjunction = Guard.NotNull(disjunction);
        return this;
    }

    /// <summary>Sets the implication T-norm (Mamdani; informational for Sugeno and Tsukamoto).</summary>
    /// <param name="implication">The operator that shapes each consequent by its rule's activation.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Implication(TNorm implication)
    {
        ImplicationNorm = Guard.NotNull(implication);
        return this;
    }

    /// <summary>Sets the default aggregation S-norm of the outputs (each output may override it).</summary>
    /// <param name="aggregation">The operator that combines the implied sets of an output.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Aggregation(SNorm aggregation)
    {
        AggregationNorm = Guard.NotNull(aggregation);
        return this;
    }

    /// <summary>Sets the default defuzzifier of the outputs (each output may override it).</summary>
    /// <param name="defuzzifier">The defuzzifier.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Defuzzifier(Defuzzifier defuzzifier)
    {
        DefaultDefuzzifier = Guard.NotNull(defuzzifier);
        return this;
    }

    /// <summary>Registers a custom hedge so rules can use its name.</summary>
    /// <param name="hedge">The hedge, e.g. <c>Hedge.Create("slightly", x =&gt; …)</c>.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Hedge(Hedge hedge)
    {
        Guard.NotNull(hedge);
        if (Lotfi.Hedge.TryFromName(hedge.Name, out var builtIn) && !ReferenceEquals(builtIn, hedge))
        {
            throw new FuzzyDefinitionException($"The hedge name '{hedge.Name}' is taken by a built-in hedge.");
        }

        var existing = _hedges.Find(h => h.Name == hedge.Name);
        if (existing is not null && !ReferenceEquals(existing, hedge))
        {
            throw new FuzzyDefinitionException($"A different hedge named '{hedge.Name}' is already registered.");
        }

        if (existing is null && builtIn is null)
        {
            _hedges.Add(hedge);
        }

        return this;
    }

    /// <summary>Adds exactly one rule written in the rule language (it may span several lines).</summary>
    /// <param name="text">For example <c>if service is poor or food is rancid then tip is cheap</c>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="RuleSyntaxException">The text is not a single valid rule.</exception>
    public FuzzySystemBuilder Rule(string text)
    {
        Guard.NotNull(text);
        _rules.Add(new RuleEntry(RuleParser.ParseSingle(text, _rules.Count + 1)));
        return this;
    }

    /// <summary>Adds one rule per line; blank lines and <c>#</c> or <c>//</c> comments are ignored.</summary>
    /// <param name="text">The rules, one per line.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="RuleSyntaxException">A line is not a valid rule (nothing is added then).</exception>
    public FuzzySystemBuilder Rules(string text)
    {
        Guard.NotNull(text);
        foreach (var syntax in RuleParser.ParseBlock(text, _rules.Count + 1))
        {
            _rules.Add(new RuleEntry(syntax));
        }

        return this;
    }

    /// <summary>Adds a rule built with the typed API (<see cref="RuleBuilder"/>).</summary>
    /// <param name="rule">For example <c>When(Is("service", "poor")).Then("tip", "cheap")</c>.</param>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder Rule(RuleBuilder rule)
    {
        Guard.NotNull(rule);
        if (rule.Consequents.Count == 0)
        {
            throw new FuzzyDefinitionException($"Rule {_rules.Count + 1} ('{rule.Antecedent}') has no consequent; add one with Then(variable, term).");
        }

        _rules.Add(new RuleEntry(rule));
        return this;
    }

    /// <summary>Removes all rules.</summary>
    /// <returns>This builder.</returns>
    public FuzzySystemBuilder ClearRules()
    {
        _rules.Clear();
        return this;
    }

    /// <summary>Validates the definition and compiles it into an immutable, thread-safe system.</summary>
    /// <returns>The system.</returns>
    /// <exception cref="FuzzyDefinitionException">The definition is invalid; the message names the offending element.</exception>
    public FuzzySystem Build() => SystemCompiler.Compile(Clone());

    internal FuzzySystemBuilder Clone()
    {
        var copy = new FuzzySystemBuilder(Kind)
        {
            SystemName = SystemName,
            Conjunction = Conjunction,
            Disjunction = Disjunction,
            ImplicationNorm = ImplicationNorm,
            AggregationNorm = AggregationNorm,
            DefaultDefuzzifier = DefaultDefuzzifier,
        };
        copy._inputs.AddRange(_inputs.ConvertAll(v => v.Clone()));
        copy._outputs.AddRange(_outputs.ConvertAll(v => v.Clone()));
        copy._hedges.AddRange(_hedges);
        copy._rules.AddRange(_rules);
        return copy;
    }

    private void CheckNewVariableName(string name, string role)
    {
        var problem = Identifier.Problem(name);
        if (problem is not null)
        {
            throw new FuzzyDefinitionException($"{role} variable name is invalid: {problem}.");
        }

        if (_inputs.Exists(v => v.Name == name) || _outputs.Exists(v => v.Name == name))
        {
            throw new FuzzyDefinitionException($"{role} '{name}': a variable with this name already exists (names must be unique across inputs and outputs).");
        }
    }

    private static T Find<T>(List<T> variables, string name, string role)
        where T : VariableBuilder<T>
    {
        var variable = variables.Find(v => v.Name == name);
        if (variable is null)
        {
            throw new FuzzyDefinitionException($"There is no {role} variable named '{name}'.{Suggestions.Sentence(Suggestions.Closest(name ?? string.Empty, variables.ConvertAll(v => v.Name)))}");
        }

        return variable;
    }
}

/// <summary>A rule as given to the builder: parsed text or a typed rule.</summary>
internal readonly struct RuleEntry
{
    public RuleEntry(RuleSyntax syntax) => Syntax = syntax;

    public RuleEntry(RuleBuilder typed) => Typed = typed;

    public RuleSyntax? Syntax { get; }

    public RuleBuilder? Typed { get; }
}
