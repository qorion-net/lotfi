using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Internal;
using Lotfi.Membership;
using Lotfi.Rules.Parsing;

namespace Lotfi.Engine;

/// <summary>Validates a <see cref="FuzzySystemBuilder"/> definition and compiles it into a <see cref="FuzzySystem"/>.</summary>
internal static class SystemCompiler
{
    public static FuzzySystem Compile(FuzzySystemBuilder definition)
    {
        if (definition.InputBuilders.Count == 0)
        {
            throw new FuzzyDefinitionException("The system has no input variables; add one with Input(name, min, max, configure).");
        }

        if (definition.OutputBuilders.Count == 0)
        {
            throw new FuzzyDefinitionException("The system has no output variables; add one with Output(name, min, max, configure).");
        }

        if (definition.RuleEntries.Count == 0)
        {
            throw new FuzzyDefinitionException("The system has no rules; add them with Rule(...) or Rules(...).");
        }

        var hedges = CollectHedges(definition);
        var inputs = new VariableCollection<InputVariable>(
            definition.InputBuilders.Select((b, i) => new InputVariable(b.Name, b.VariableDisplayName, b.Min, b.Max, Terms(b), i, b.Policy)).ToArray(),
            "input variable");
        var outputs = new VariableCollection<OutputVariable>(
            definition.OutputBuilders.Select((b, i) => CreateOutput(definition, b, i)).ToArray(),
            "output variable");
        CheckNames(inputs, outputs, hedges);
        CheckTerms(definition.Kind, inputs, outputs);

        var resolver = new RuleResolver(inputs, outputs, hedges);
        var rules = definition.RuleEntries.Select((entry, r) => resolver.Resolve(entry, r + 1)).ToArray();

        var slots = new Dictionary<(int Input, int Term), int>();
        var slotInputs = new List<int>();
        var slotFunctions = new List<MembershipFunction>();
        AntecedentNode CompileProposition(Proposition proposition)
        {
            var input = inputs.IndexOf(proposition.VariableName);
            var term = inputs[input].Terms.IndexOf(proposition.TermName);
            if (!slots.TryGetValue((input, term), out var slot))
            {
                slot = slotInputs.Count;
                slots.Add((input, term), slot);
                slotInputs.Add(input);
                slotFunctions.Add(inputs[input].Terms[term].Function);
            }

            return new PropositionNode(slot, proposition.HedgeArray());
        }

        var antecedents = Array.ConvertAll(rules, r => r.Antecedent.Compile(CompileProposition, definition.Conjunction, definition.Disjunction));
        var pipelines = outputs.Select(o => CreatePipeline(definition, o, rules)).ToArray();
        var layout = new WorkspaceLayout(
            Inputs: inputs.Count,
            Slots: slotInputs.Count,
            Rules: rules.Length,
            MaxTerms: outputs.Max(o => o.Terms.Count),
            MaxSamples: pipelines.Max(p => p.SampleCount),
            SetCapacity: pipelines.Max(p => p.SetCapacity));
        return new FuzzySystem(definition, inputs, outputs, rules, [.. slotInputs], [.. slotFunctions], antecedents, pipelines, layout);
    }

    private static TermCollection Terms<T>(VariableBuilder<T> builder)
        where T : VariableBuilder<T> =>
        new(builder.TermEntries.Select((t, i) => new Term(t.Key, builder.TermDisplayNameOf(t.Key), t.Value, i)).ToArray(), builder.Name);

    private static OutputVariable CreateOutput(FuzzySystemBuilder definition, OutputVariableBuilder builder, int index) =>
        new(
            builder.Name,
            builder.VariableDisplayName,
            builder.Min,
            builder.Max,
            Terms(builder),
            index,
            builder.DefaultOverride ?? (0.5 * (builder.Min + builder.Max)),
            builder.ClampOutput,
            builder.AggregationOverride ?? definition.AggregationNorm,
            builder.DefuzzifierOverride ?? definition.DefaultDefuzzifier);

    /// <summary>Built-in hedges, registered hedges and the hedges used by typed rules, by name.</summary>
    private static Dictionary<string, Hedge> CollectHedges(FuzzySystemBuilder definition)
    {
        var hedges = Hedge.BuiltIn.Concat(definition.CustomHedges).ToDictionary(h => h.Name, StringComparer.Ordinal);
        for (var r = 0; r < definition.RuleEntries.Count; r++)
        {
            if (definition.RuleEntries[r].Typed is not { } typed)
            {
                continue;
            }

            foreach (var hedge in typed.Antecedent.Propositions().SelectMany(p => p.Hedges))
            {
                if (!hedges.TryGetValue(hedge.Name, out var known))
                {
                    hedges.Add(hedge.Name, hedge);
                }
                else if (!ReferenceEquals(known, hedge))
                {
                    throw new FuzzyDefinitionException($"Rule {r + 1} ('{typed}') uses a hedge named '{hedge.Name}' that differs from the hedge already registered under that name.");
                }
            }
        }

        return hedges;
    }

    /// <summary>Variable and term names must not collide with custom hedge names (keywords and built-in hedges are checked by the builders).</summary>
    private static void CheckNames(VariableCollection<InputVariable> inputs, VariableCollection<OutputVariable> outputs, Dictionary<string, Hedge> hedges)
    {
        foreach (var variable in inputs.Cast<Variable>().Concat(outputs))
        {
            var role = variable is InputVariable ? "Input" : "Output";
            if (hedges.ContainsKey(variable.Name))
            {
                throw new FuzzyDefinitionException($"{role} '{variable.Name}': the name is reserved by the hedge '{variable.Name}'.");
            }

            foreach (var term in variable.Terms.Where(t => hedges.ContainsKey(t.Name)))
            {
                throw new FuzzyDefinitionException($"{role} '{variable.Name}', term '{term.Name}': the name is reserved by the hedge '{term.Name}'.");
            }
        }
    }

    /// <summary>Checks that every term and defuzzifier suits the system kind.</summary>
    private static void CheckTerms(SystemKind kind, VariableCollection<InputVariable> inputs, VariableCollection<OutputVariable> outputs)
    {
        foreach (var input in inputs)
        {
            foreach (var term in input.Terms.Where(t => t.Function is Constant or Linear))
            {
                throw new FuzzyDefinitionException($"Input '{input.Name}', term '{term.Name}': {term.Function.TypeName} terms are Sugeno consequents and cannot describe an input.");
            }
        }

        foreach (var output in outputs)
        {
            var label = $"Output '{output.Name}'";
            if (kind == SystemKind.Mamdani && output.Defuzzifier.IsWeighted)
            {
                throw new FuzzyDefinitionException($"{label}: {output.Defuzzifier.Name} needs a Sugeno or Tsukamoto system; Mamdani outputs use Centroid, Bisector, MeanOfMaxima, SmallestOfMaxima or LargestOfMaxima.");
            }

            if (kind != SystemKind.Mamdani && !output.Defuzzifier.IsWeighted)
            {
                throw new FuzzyDefinitionException($"{label}: {kind} outputs need Defuzzifier.WeightedAverage or Defuzzifier.WeightedSum, not {output.Defuzzifier.Name}.");
            }

            foreach (var term in output.Terms)
            {
                var problem = TermProblem(kind, term.Function, inputs.Count);
                if (problem is not null)
                {
                    throw new FuzzyDefinitionException($"{label}, term '{term.Name}': {problem}");
                }
            }
        }
    }

    private static string? TermProblem(SystemKind kind, MembershipFunction function, int inputCount) => kind switch
    {
        SystemKind.Sugeno when function is Linear linear && linear.Coefficients.Count != inputCount =>
            $"Linear has {linear.Coefficients.Count} coefficient(s), but the system has {inputCount} input(s); give one coefficient per input, in declared order.",
        SystemKind.Sugeno when function is not (Constant or Linear) =>
            $"Sugeno outputs need Constant or Linear terms, but this is a {function.TypeName}.",
        SystemKind.Tsukamoto when !function.IsMonotonic =>
            $"Tsukamoto outputs need strictly monotonic terms (Ramp, Sigmoid, SShape, ZShape or Concave with a positive height), but this {function.TypeName} is not.",
        SystemKind.Mamdani when function is Constant or Linear =>
            $"{function.TypeName} terms are Sugeno consequents; Mamdani outputs need fuzzy sets such as Triangle or Gaussian.",
        _ => null,
    };

    private static OutputPipeline CreatePipeline(FuzzySystemBuilder definition, OutputVariable output, Rule[] rules)
    {
        var consequentRules = new List<int>();
        var consequentTerms = new List<int>();
        for (var r = 0; r < rules.Length; r++)
        {
            foreach (var consequent in rules[r].Consequents.Where(c => c.VariableName == output.Name))
            {
                consequentRules.Add(r);
                consequentTerms.Add(output.Terms.IndexOf(consequent.TermName));
            }
        }

        int[] ruleIndices = [.. consequentRules], termIndices = [.. consequentTerms];
        if (definition.Kind != SystemKind.Mamdani)
        {
            return new WeightedPipeline(output, ruleIndices, termIndices, tsukamoto: definition.Kind == SystemKind.Tsukamoto);
        }

        var used = new bool[output.Terms.Count];
        foreach (var t in termIndices)
        {
            used[t] = true;
        }

        var defuzzifier = output.Defuzzifier.Kind;
        var integration = output.Defuzzifier.Integration!;
        var implication = ExactImplicationOf(definition.ImplicationNorm);
        var aggregation = ExactAggregationOf(output.Aggregation);
        if (integration.Kind == IntegrationKind.Exact)
        {
            RequireExact(definition, output, used, implication, aggregation);
        }

        if (integration.Kind is IntegrationKind.Exact or IntegrationKind.Auto && implication is { } exactImplication && aggregation is { } exactAggregation)
        {
            var sets = new PiecewiseLinear?[output.Terms.Count];
            for (var t = 0; t < sets.Length; t++)
            {
                sets[t] = used[t] ? TermSet(output, output.Terms[t]) : null;
            }

            return new ExactMamdaniPipeline(output, ruleIndices, termIndices, sets, exactImplication, exactAggregation, defuzzifier);
        }

        var (scheme, resolution) = integration.Kind == IntegrationKind.Auto
            ? (IntegrationKind.Midpoint, Integration.AutoResolution)
            : (integration.Kind, integration.Resolution);
        return new SampledMamdaniPipeline(output, ruleIndices, termIndices, used, scheme, resolution, definition.ImplicationNorm, output.Aggregation, defuzzifier);
    }

    private static void RequireExact(FuzzySystemBuilder definition, OutputVariable output, bool[] used, ExactImplication? implication, ExactAggregation? aggregation)
    {
        var label = $"Output '{output.Name}' uses Integration.Exact, but";
        if (implication is null)
        {
            throw new FuzzyDefinitionException($"{label} the implication {definition.ImplicationNorm.Name} has no exact piecewise-linear form (exact implications: Minimum, AlgebraicProduct, BoundedDifference).");
        }

        if (aggregation is null)
        {
            throw new FuzzyDefinitionException($"{label} the aggregation {output.Aggregation.Name} has no exact piecewise-linear form (exact aggregations: Maximum, BoundedSum, UnboundedSum).");
        }

        for (var t = 0; t < used.Length; t++)
        {
            if (used[t] && !output.Terms[t].Function.IsPiecewiseLinear)
            {
                throw new FuzzyDefinitionException($"{label} term '{output.Terms[t].Name}' ({output.Terms[t].Function.TypeName}) is not piecewise-linear; use Integration.Auto to approximate it, or a piecewise-linear term.");
            }
        }
    }

    /// <summary>
    /// The term on the output range: the exact set of a piecewise-linear term (restricted to the range when a user
    /// function returns breakpoints beyond it, so outputs cannot leave the range), otherwise the adaptive interpolant.
    /// </summary>
    private static PiecewiseLinear TermSet(OutputVariable output, Term term)
    {
        try
        {
            var function = term.Function;
            if (!function.IsPiecewiseLinear)
            {
                return AdaptiveInterpolation.Interpolate(function, output.Min, output.Max);
            }

            var set = function.ToPiecewiseLinear(output.Min, output.Max, Integration.AutoResolution);
            if (set.X[0] >= output.Min && set.X[set.Count - 1] <= output.Max)
            {
                return set;
            }

            var buffer = new PwlBuffer((3 * set.Count) + 4);
            Pwl.Restrict(set.X, set.Y, output.Min, output.Max, buffer, zeroOutside: true);
            return buffer.ToPiecewiseLinear();
        }
        catch (InvalidOperationException exception)
        {
            throw new FuzzyDefinitionException($"Output '{output.Name}', term '{term.Name}': {exception.Message}", exception);
        }
    }

    private static ExactImplication? ExactImplicationOf(TNorm implication) =>
        ReferenceEquals(implication, TNorm.Minimum) ? ExactImplication.Clip
        : ReferenceEquals(implication, TNorm.AlgebraicProduct) ? ExactImplication.Scale
        : ReferenceEquals(implication, TNorm.BoundedDifference) ? ExactImplication.Lukasiewicz
        : null;

    private static ExactAggregation? ExactAggregationOf(SNorm aggregation) =>
        ReferenceEquals(aggregation, SNorm.Maximum) ? ExactAggregation.Maximum
        : ReferenceEquals(aggregation, SNorm.BoundedSum) ? ExactAggregation.BoundedSum
        : ReferenceEquals(aggregation, SNorm.UnboundedSum) ? ExactAggregation.Sum
        : null;
}
