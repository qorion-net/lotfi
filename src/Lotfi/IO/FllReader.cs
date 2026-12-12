using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Membership;
using Lotfi.Rules.Parsing;

namespace Lotfi.IO;

/// <summary>
/// Reads the FuzzyLite Language (FuzzyLite 6, tolerant of FuzzyLite 5 keys) into a <see cref="FuzzySystem"/>. The file
/// is parsed into sections first and then converted, so every error can name its line.
/// </summary>
internal sealed class FllReader
{
    private static readonly string[] UnsupportedActivations = ["First", "Last", "Highest", "Lowest", "Proportional", "Threshold"];

    /// <summary>Marks the Engine section as the current section.</summary>
    private static readonly object EngineSection = new();

    private readonly FllReadOptions _options;
    private readonly List<VariableSection> _inputs = [];
    private readonly List<VariableSection> _outputs = [];
    private readonly List<BlockSection> _blocks = [];
    private string _engineName = string.Empty;
    private object? _section;

    private FllReader(FllReadOptions options) => _options = options;

    private enum WeightedType
    {
        Automatic,
        TakagiSugeno,
        Tsukamoto,
    }

    public static FuzzySystem Read(string text, FllReadOptions options)
    {
        var reader = new FllReader(options);
        var lines = ModelText.Lines(text);
        for (var i = 0; i < lines.Length; i++)
        {
            reader.ParseLine(lines[i], i + 1);
        }

        return reader.Convert();
    }

    private static bool Is(string text, string keyword) => string.Equals(text, keyword, StringComparison.OrdinalIgnoreCase);

    // ----------------------------------------------------------------------------------------------------------------
    // Parsing: lines into sections.
    // ----------------------------------------------------------------------------------------------------------------

    private void ParseLine(string raw, int line)
    {
        var text = raw.Trim();
        string[]? directive = null;
        var hash = text.IndexOf('#');
        if (hash >= 0)
        {
            if (Directives.TryParse(text.Substring(hash + 1), out var words))
            {
                directive = words;
            }

            text = text.Substring(0, hash).TrimEnd();
        }

        if (text.Length > 0)
        {
            ParseEntry(text, line);
        }

        if (directive is not null)
        {
            ApplyDirective(directive, line);
        }
    }

    private void ParseEntry(string text, int line)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0)
        {
            throw ModelText.Error(line, $"expected 'key: value', but found '{text}'.");
        }

        var key = text.Substring(0, colon).Trim();
        var value = text.Substring(colon + 1).Trim();
        if (Is(key, "Engine"))
        {
            _engineName = value;
            _section = EngineSection;
        }
        else if (Is(key, "InputVariable") || Is(key, "OutputVariable"))
        {
            var isInput = Is(key, "InputVariable");
            if (value.Length == 0)
            {
                throw ModelText.Error(line, $"{(isInput ? "InputVariable" : "OutputVariable")} needs a name.");
            }

            var variable = new VariableSection(isInput, value, line);
            (isInput ? _inputs : _outputs).Add(variable);
            _section = variable;
        }
        else if (Is(key, "RuleBlock"))
        {
            var block = new BlockSection(value, line);
            _blocks.Add(block);
            _section = block;
        }
        else
        {
            switch (_section)
            {
                case VariableSection variable:
                    ParseVariableKey(variable, key, value, line);
                    break;
                case BlockSection block:
                    ParseBlockKey(block, key, value, line);
                    break;
                case null:
                    throw ModelText.Error(line, $"'{key}:' must follow an 'Engine:', 'InputVariable:', 'OutputVariable:' or 'RuleBlock:' line.");
                default:
                    if (!Is(key, "description"))
                    {
                        throw ModelText.Error(line, $"unknown key '{key}' in the Engine section (expected 'description').");
                    }

                    break;
            }
        }
    }

    private static void ParseVariableKey(VariableSection variable, string key, string value, int line)
    {
        switch (key.ToLowerInvariant())
        {
            case "description":
                return;
            case "enabled":
                if (!ParseBoolean(value, key, line))
                {
                    throw ModelText.Error(line, $"{variable.Label} is disabled ('enabled: false'); disabled variables are not supported.");
                }

                return;
            case "range":
                var bounds = ParseNumbers(ModelText.Words(value), line, "range");
                if (bounds.Length != 2)
                {
                    throw ModelText.Error(line, $"'range' needs two numbers (min and max), but has {bounds.Length}.");
                }

                variable.Range = (bounds[0], bounds[1], line);
                return;
            case "lock-range":
                variable.LockRange = ParseBoolean(value, key, line);
                return;
            case "term":
                variable.Terms.Add(ParseTerm(value, line));
                return;
        }

        if (variable.IsInput)
        {
            var outputKeys = new[] { "aggregation", "accumulation", "defuzzifier", "default", "lock-previous", "lock-valid" };
            throw outputKeys.Contains(key.ToLowerInvariant())
                ? ModelText.Error(line, $"'{key}' applies to output variables, not to {variable.Label}.")
                : ModelText.Error(line, $"unknown key '{key}' in {variable.Label}.");
        }

        switch (key.ToLowerInvariant())
        {
            case "aggregation":
            case "accumulation": // FuzzyLite 5
                variable.Aggregation = Is(value, "none")
                    ? (null, line)
                    : (BuiltIns.FindSNorm(value) ?? throw ModelText.Error(line, $"unknown S-norm '{value}' for '{key}'; expected none or {ModelText.Alternatives(BuiltIns.SNormNames)}."), line);
                return;
            case "defuzzifier":
                variable.Defuzzifier = ParseDefuzzifier(value, line);
                return;
            case "default":
                variable.DefaultValue = ModelText.TryParseNumber(value, out var number)
                    ? number
                    : throw ModelText.Error(line, $"'default' needs a number (or nan), but is '{value}'.");
                return;
            case "lock-previous":
            case "lock-valid": // FuzzyLite 5
                if (ParseBoolean(value, key, line))
                {
                    throw ModelText.Error(line, $"'{key}: true' (keep the previous output when no rule fires) is not supported; Lotfi systems are stateless, use 'default:' instead.");
                }

                return;
            default:
                throw ModelText.Error(line, $"unknown key '{key}' in {variable.Label}.");
        }
    }

    private static void ParseBlockKey(BlockSection block, string key, string value, int line)
    {
        switch (key.ToLowerInvariant())
        {
            case "description":
                return;
            case "enabled":
                block.Enabled = ParseBoolean(value, key, line);
                return;
            case "conjunction":
                block.Conjunction = (ParseTNorm(value, key, line), line);
                return;
            case "disjunction":
                block.Disjunction = (Is(value, "none")
                    ? null
                    : BuiltIns.FindSNorm(value) ?? throw ModelText.Error(line, $"unknown S-norm '{value}' for 'disjunction'; expected none or {ModelText.Alternatives(BuiltIns.SNormNames)}."), line);
                return;
            case "implication":
                block.Implication = (ParseTNorm(value, key, line), line);
                return;
            case "activation":
                ParseActivation(block, value, line);
                return;
            case "rule":
                block.Rules.Add((value, line));
                return;
            default:
                throw ModelText.Error(line, $"unknown key '{key}' in rule block '{block.Name}'.");
        }
    }

    private static void ParseActivation(BlockSection block, string value, int line)
    {
        var method = ModelText.Words(value).FirstOrDefault() ?? string.Empty;
        if (Is(method, "General") || Is(method, "none") || method.Length == 0)
        {
            return;
        }

        // FuzzyLite 5 used 'activation' for the implication T-norm.
        if (BuiltIns.FindTNorm(value) is { } legacyImplication)
        {
            block.Implication = (legacyImplication, line);
            return;
        }

        if (UnsupportedActivations.Any(a => Is(a, method)))
        {
            // Only an error when the block is enabled (checked when the blocks are merged).
            block.UnsupportedActivation = (value, line);
            return;
        }

        throw ModelText.Error(line, $"unknown activation '{value}'; expected General (or a T-norm, FuzzyLite 5).");
    }

    private static TNorm? ParseTNorm(string value, string key, int line) =>
        Is(value, "none")
            ? null
            : BuiltIns.FindTNorm(value) ?? throw ModelText.Error(line, $"unknown T-norm '{value}' for '{key}'; expected none or {ModelText.Alternatives(BuiltIns.TNormNames)}.");

    private static TermLine ParseTerm(string value, int line)
    {
        var words = ModelText.Words(value);
        if (words.Length < 2)
        {
            throw ModelText.Error(line, "expected 'term: <name> <type> <parameters>'.");
        }

        var unsupported = FllTerms.Unsupported(words[1]);
        if (unsupported is not null)
        {
            throw ModelText.Error(line, $"term '{words[0]}': {unsupported}.");
        }

        var type = FllTerms.Canonical(words[1])
            ?? throw ModelText.Error(line, $"term '{words[0]}': unknown term type '{words[1]}'; expected {ModelText.Alternatives(FllTerms.Names)}.");
        return new TermLine(words[0], type, ParseNumbers(words.Skip(2), line, $"term '{words[0]}'"), line);
    }

    private static DefuzzifierLine ParseDefuzzifier(string value, int line)
    {
        var words = ModelText.Words(value);
        if (words.Length == 0)
        {
            throw ModelText.Error(line, "'defuzzifier' needs a name, e.g. 'Centroid 100' or 'WeightedAverage'.");
        }

        var name = words[0];
        if (Is(name, "none") && words.Length == 1)
        {
            return new DefuzzifierLine(line, null, null, null);
        }

        var integral = new[]
        {
            ("Centroid", DefuzzifierKind.Centroid), ("Bisector", DefuzzifierKind.Bisector), ("MeanOfMaximum", DefuzzifierKind.MeanOfMaxima),
            ("SmallestOfMaximum", DefuzzifierKind.SmallestOfMaxima), ("LargestOfMaximum", DefuzzifierKind.LargestOfMaxima),
        };
        foreach (var (text, kind) in integral)
        {
            if (!Is(name, text))
            {
                continue;
            }

            if (words.Length > 2)
            {
                throw ModelText.Error(line, $"'defuzzifier: {text}' takes one optional resolution, but found '{value}'.");
            }

            int? resolution = null;
            if (words.Length == 2)
            {
                // Checked here (not by the factory later), so the error names this line; the limit keeps a tiny file
                // from forcing a huge sample table.
                if (!ModelText.TryParseNumber(words[1], out var number) || !Integration.IsValidResolution(number))
                {
                    throw ModelText.Error(line, $"the resolution of {text} must be an integer from {Integration.MinResolution} to {Integration.MaxResolution}, but is '{words[1]}'.");
                }

                resolution = (int)number;
            }

            return new DefuzzifierLine(line, kind, resolution, null);
        }

        if (Is(name, "WeightedAverage") || Is(name, "WeightedSum"))
        {
            var kind = Is(name, "WeightedAverage") ? DefuzzifierKind.WeightedAverage : DefuzzifierKind.WeightedSum;
            WeightedType? type = words.Length == 1 ? WeightedType.Automatic : null;
            foreach (var candidate in new[] { WeightedType.Automatic, WeightedType.TakagiSugeno, WeightedType.Tsukamoto })
            {
                if (words.Length == 2 && Is(words[1], candidate.ToString()))
                {
                    type = candidate;
                }
            }

            return type is null
                ? throw ModelText.Error(line, $"'defuzzifier: {name}' takes an optional type (Automatic, TakagiSugeno or Tsukamoto), but found '{value}'.")
                : new DefuzzifierLine(line, kind, null, type);
        }

        if (Is(name, "WeightedAverageCustom") || Is(name, "WeightedSumCustom"))
        {
            throw ModelText.Error(line, $"the defuzzifier '{name}' is not supported; use WeightedAverage or WeightedSum.");
        }

        throw ModelText.Error(line, $"unknown defuzzifier '{name}'; expected Centroid, Bisector, MeanOfMaximum, SmallestOfMaximum, LargestOfMaximum, WeightedAverage or WeightedSum.");
    }

    private void ApplyDirective(string[] words, int line)
    {
        if (_section is not VariableSection variable)
        {
            throw ModelText.Error(line, "Lotfi directives must appear inside an InputVariable or OutputVariable section.");
        }

        var key = words.Length > 0 ? words[0] : string.Empty;
        if (variable.IsInput && Is(key, Directives.OutOfRange))
        {
            variable.PolicyDirective = Directives.ParsePolicy(words, line);
        }
        else if (!variable.IsInput && Is(key, Directives.Integration))
        {
            variable.IntegrationDirective = (Directives.ParseIntegration(words, line), line);
        }
        else
        {
            throw Directives.Unexpected(words, line, $"in {variable.Label} (an input accepts 'out-of-range', an output 'integration')");
        }
    }

    private static bool ParseBoolean(string value, string key, int line) =>
        ModelText.TryParseBoolean(value, out var result)
            ? result
            : throw ModelText.Error(line, $"'{key}' must be true or false, but is '{value}'.");

    private static double[] ParseNumbers(IEnumerable<string> words, int line, string what) =>
        words.Select(w => ModelText.TryParseNumber(w, out var number)
            ? number
            : throw ModelText.Error(line, $"{what}: '{w}' is not a number (use '.' as the decimal separator).")).ToArray();

    // ----------------------------------------------------------------------------------------------------------------
    // Conversion: sections into a builder.
    // ----------------------------------------------------------------------------------------------------------------

    private FuzzySystem Convert()
    {
        foreach (var variable in _inputs.Concat(_outputs))
        {
            foreach (var term in variable.Terms)
            {
                term.Function = FllTerms.Create(term.Type, term.Parameters, _inputs.Count, term.Line, term.Name);
                if (variable.IsInput && term.Function is Constant or Linear)
                {
                    throw ModelText.Error(term.Line, $"term '{term.Name}': {term.Type} terms are Takagi-Sugeno consequents and cannot describe {variable.Label}.");
                }
            }
        }

        var kind = InferKind();
        var builder = kind switch
        {
            SystemKind.Mamdani => FuzzySystem.Mamdani(),
            SystemKind.Sugeno => FuzzySystem.Sugeno(),
            _ => FuzzySystem.Tsukamoto(),
        };
        builder.Named(_engineName);
        var rules = MergeRuleBlocks(builder, kind);
        ConfigureOutputs(builder, kind, out var aggregations, out var defuzzifiers);

        foreach (var input in _inputs)
        {
            var (min, max) = CheckRange(input);
            var policy = input.PolicyDirective ?? (input.LockRange ? OutOfRangePolicy.Clamp : OutOfRangePolicy.Allow);
            AddVariable(input, () => builder.Input(input.Name, min, max, v => AddTerms(v.OutOfRange(policy), input)));
        }

        for (var i = 0; i < _outputs.Count; i++)
        {
            var output = _outputs[i];
            var (min, max) = CheckRange(output);
            var (aggregation, defuzzifier) = (aggregations[i], defuzzifiers[i]);
            AddVariable(output, () => builder.Output(output.Name, min, max, v =>
            {
                v.Default(output.DefaultValue).ClampToRange(output.LockRange);
                if (aggregation is not null)
                {
                    v.Aggregation(aggregation);
                }

                if (defuzzifier is not null)
                {
                    v.Defuzzifier(defuzzifier);
                }

                AddTerms(v, output);
            }));
        }

        foreach (var (text, _) in rules)
        {
            builder.Rule(text);
        }

        try
        {
            return builder.Build();
        }
        catch (RuleSyntaxException exception)
        {
            var index = rules.FindIndex(r => string.Equals(RuleSource.StripComment(r.Text).Trim(), exception.RuleText, StringComparison.Ordinal));
            throw index >= 0 ? ModelText.Error(rules[index].Line, exception.Message, exception) : ModelText.Error(exception.Message, exception);
        }
        catch (FuzzyDefinitionException exception)
        {
            throw ModelText.Error($"The model is invalid: {exception.Message}", exception);
        }
    }

    private static void AddVariable(VariableSection variable, Action add)
    {
        try
        {
            add();
        }
        catch (FuzzyDefinitionException exception)
        {
            throw ModelText.Error(variable.Line, exception.Message, exception);
        }
    }

    private static void AddTerms<T>(VariableBuilder<T> builder, VariableSection variable)
        where T : VariableBuilder<T>
    {
        foreach (var term in variable.Terms)
        {
            try
            {
                builder.Term(term.Name, term.Function!);
            }
            catch (FuzzyDefinitionException exception)
            {
                throw ModelText.Error(term.Line, exception.Message, exception);
            }
        }
    }

    private static (double Min, double Max) CheckRange(VariableSection variable)
    {
        if (variable.Range is not { } range)
        {
            throw ModelText.Error(variable.Line, $"{variable.Label} has no range; add 'range: <min> <max>'.");
        }

        if (!double.IsFinite(range.Min) || !double.IsFinite(range.Max) || !(range.Min < range.Max))
        {
            throw ModelText.Error(range.Line, $"the range of {variable.Label} must be finite with min < max, but is [{ModelText.Number(range.Min)}, {ModelText.Number(range.Max)}].");
        }

        return (range.Min, range.Max);
    }

    /// <summary>
    /// The system kind: an integral defuzzifier makes an output Mamdani; a weighted one makes it Takagi-Sugeno with
    /// Constant/Linear terms and Tsukamoto with monotonic terms (or as its explicit FuzzyLite type says).
    /// </summary>
    private SystemKind InferKind()
    {
        SystemKind? kind = null;
        VariableSection? first = null;
        foreach (var output in _outputs)
        {
            var outputKind = OutputKind(output);
            if (outputKind is null)
            {
                continue;
            }

            if (kind is null)
            {
                (kind, first) = (outputKind, output);
            }
            else if (outputKind != kind)
            {
                throw ModelText.Error(output.Line, $"{output.Label} is {Describe(outputKind.Value)}, but {first!.Label} (line {ModelText.Integer(first.Line)}) is {Describe(kind.Value)}; a Lotfi system has a single kind, so Mamdani, Takagi-Sugeno and Tsukamoto outputs cannot be mixed.");
            }
        }

        return kind ?? SystemKind.Sugeno;

        static string Describe(SystemKind kind) => kind switch
        {
            SystemKind.Mamdani => "Mamdani (integral defuzzifier)",
            SystemKind.Sugeno => "Takagi-Sugeno (Constant/Linear terms with a weighted defuzzifier)",
            _ => "Tsukamoto (monotonic terms with a weighted defuzzifier)",
        };
    }

    private static SystemKind? OutputKind(VariableSection output)
    {
        var defuzzifier = output.Defuzzifier
            ?? throw ModelText.Error(output.Line, $"{output.Label} has no defuzzifier; add for example 'defuzzifier: Centroid 100' or 'defuzzifier: WeightedAverage'.");
        if (defuzzifier.Kind is not { } defuzzifierKind)
        {
            throw ModelText.Error(defuzzifier.Line, $"{output.Label} has 'defuzzifier: none'; every output needs a defuzzifier.");
        }

        var sugenoTerms = output.Terms.Where(t => t.Function is Constant or Linear).ToList();
        var otherTerms = output.Terms.Where(t => t.Function is not (Constant or Linear)).ToList();
        if (defuzzifierKind is not (DefuzzifierKind.WeightedAverage or DefuzzifierKind.WeightedSum))
        {
            foreach (var term in sugenoTerms)
            {
                throw ModelText.Error(term.Line, $"term '{term.Name}' is a {term.Type} term (a Takagi-Sugeno consequent), but {output.Label} uses the integral defuzzifier {DefuzzifierName(defuzzifierKind)}; use WeightedAverage or WeightedSum.");
            }

            return SystemKind.Mamdani;
        }

        var name = DefuzzifierName(defuzzifierKind);
        var sugeno = defuzzifier.Type switch
        {
            WeightedType.TakagiSugeno => true,
            WeightedType.Tsukamoto => false,
            _ when output.Terms.Count == 0 => (bool?)null,
            _ when sugenoTerms.Count > 0 && otherTerms.Count > 0 => throw ModelText.Error(
                otherTerms[0].Line,
                $"{output.Label} mixes Takagi-Sugeno terms ('{sugenoTerms[0].Name}' is {sugenoTerms[0].Type}) with other terms ('{otherTerms[0].Name}' is {otherTerms[0].Type}); {name} needs either Constant/Linear terms (Takagi-Sugeno) or monotonic terms (Tsukamoto)."),
            _ => sugenoTerms.Count > 0,
        };
        if (sugeno is null)
        {
            return null;
        }

        foreach (var term in sugeno.Value ? otherTerms : output.Terms)
        {
            if (sugeno.Value)
            {
                throw ModelText.Error(term.Line, $"term '{term.Name}' ({term.Type}) is not a Takagi-Sugeno consequent, but {output.Label} uses '{name} TakagiSugeno'; use Constant or Linear terms.");
            }

            if (!term.Function!.IsMonotonic)
            {
                throw ModelText.Error(term.Line, $"term '{term.Name}' ({term.Type}) is not monotonic, but {output.Label} uses {name}; weighted defuzzifiers need Constant/Linear terms (Takagi-Sugeno) or monotonic terms (Tsukamoto: Ramp, Sigmoid, SShape, ZShape or Concave).");
            }
        }

        return sugeno.Value ? SystemKind.Sugeno : SystemKind.Tsukamoto;
    }

    private static string DefuzzifierName(DefuzzifierKind kind) => kind switch
    {
        DefuzzifierKind.MeanOfMaxima => "MeanOfMaximum",
        DefuzzifierKind.SmallestOfMaxima => "SmallestOfMaximum",
        DefuzzifierKind.LargestOfMaxima => "LargestOfMaximum",
        _ => kind.ToString(),
    };

    /// <summary>
    /// Sets the aggregation and defuzzifier of every output: as system defaults when all outputs agree, otherwise as
    /// per-output overrides (the arrays hold the overrides, <c>null</c> where the system default applies).
    /// </summary>
    private void ConfigureOutputs(FuzzySystemBuilder builder, SystemKind kind, out SNorm?[] aggregations, out Defuzzifier?[] defuzzifiers)
    {
        var effectiveAggregations = new SNorm[_outputs.Count];
        var effectiveDefuzzifiers = new Defuzzifier[_outputs.Count];
        for (var i = 0; i < _outputs.Count; i++)
        {
            var output = _outputs[i];
            var declared = output.Aggregation?.Norm;
            if (kind == SystemKind.Mamdani && declared is null)
            {
                throw ModelText.Error(
                    output.Aggregation?.Line ?? output.Line,
                    $"{output.Label} has no aggregation operator ('aggregation: none' or missing), which a Mamdani output needs; add for example 'aggregation: Maximum'.");
            }

            effectiveAggregations[i] = declared ?? builder.AggregationNorm;
            effectiveDefuzzifiers[i] = OutputDefuzzifier(output, kind);
        }

        aggregations = new SNorm?[_outputs.Count];
        defuzzifiers = new Defuzzifier?[_outputs.Count];
        if (_outputs.Count == 0)
        {
            return;
        }

        if (effectiveAggregations.All(a => ReferenceEquals(a, effectiveAggregations[0])))
        {
            builder.Aggregation(effectiveAggregations[0]);
        }
        else
        {
            aggregations = effectiveAggregations;
        }

        if (effectiveDefuzzifiers.All(d => d.Equals(effectiveDefuzzifiers[0])))
        {
            builder.Defuzzifier(effectiveDefuzzifiers[0]);
        }
        else
        {
            defuzzifiers = effectiveDefuzzifiers;
        }
    }

    private Defuzzifier OutputDefuzzifier(VariableSection output, SystemKind kind)
    {
        var line = output.Defuzzifier!;
        var defuzzifierKind = line.Kind!.Value;
        if (defuzzifierKind is DefuzzifierKind.WeightedAverage or DefuzzifierKind.WeightedSum)
        {
            if (kind == SystemKind.Mamdani)
            {
                throw ModelText.Error(line.Line, $"{output.Label} uses {DefuzzifierName(defuzzifierKind)} in a Mamdani system; Mamdani outputs need Centroid, Bisector, MeanOfMaximum, SmallestOfMaximum or LargestOfMaximum.");
            }

            if (output.IntegrationDirective is { } directive)
            {
                throw ModelText.Error(directive.Line, $"the Lotfi directive 'integration' applies to integral defuzzifiers, but {output.Label} uses {DefuzzifierName(defuzzifierKind)}.");
            }

            return defuzzifierKind == DefuzzifierKind.WeightedAverage ? Defuzzifier.WeightedAverage : Defuzzifier.WeightedSum;
        }

        var integration = _options.Integration
            ?? output.IntegrationDirective?.Integration
            ?? Integration.Midpoint(line.Resolution ?? _options.DefaultResolution);
        return defuzzifierKind switch
        {
            DefuzzifierKind.Centroid => Defuzzifier.Centroid(integration),
            DefuzzifierKind.Bisector => Defuzzifier.Bisector(integration),
            DefuzzifierKind.MeanOfMaxima => Defuzzifier.MeanOfMaxima(integration),
            DefuzzifierKind.SmallestOfMaxima => Defuzzifier.SmallestOfMaxima(integration),
            _ => Defuzzifier.LargestOfMaxima(integration),
        };
    }

    /// <summary>
    /// Validates the rules of the enabled rule blocks and merges the blocks' operators. Operators must agree where the
    /// rules use them (conjunction for 'and', disjunction for 'or', implication for Mamdani rules).
    /// </summary>
    private List<(string Text, int Line)> MergeRuleBlocks(FuzzySystemBuilder builder, SystemKind kind)
    {
        var rules = new List<(string Text, int Line)>();
        var conjunction = new OperatorMerge<TNorm>("conjunction");
        var disjunction = new OperatorMerge<SNorm>("disjunction");
        var implication = new OperatorMerge<TNorm>("implication");
        foreach (var block in _blocks.Where(b => b.Enabled))
        {
            if (block.UnsupportedActivation is { } activation)
            {
                throw ModelText.Error(activation.Line, $"the activation method '{activation.Method}' is not supported; Lotfi evaluates every rule (activation: General).");
            }

            bool usesAnd = false, usesOr = false;
            foreach (var (text, line) in block.Rules)
            {
                var antecedent = ParseRule(text, line, rules.Count + 1).Antecedent;
                RejectAny(antecedent, line);
                if (UsesConnective(antecedent, isAnd: true))
                {
                    usesAnd = true;
                    if (block.Conjunction?.Norm is null)
                    {
                        throw ModelText.Error(line, $"the rule uses 'and', but rule block '{block.Name}' has no conjunction ('conjunction: none' or missing).");
                    }
                }

                if (UsesConnective(antecedent, isAnd: false))
                {
                    usesOr = true;
                    if (block.Disjunction?.Norm is null)
                    {
                        throw ModelText.Error(line, $"the rule uses 'or', but rule block '{block.Name}' has no disjunction ('disjunction: none' or missing).");
                    }
                }

                rules.Add((text, line));
            }

            var hasRules = block.Rules.Count > 0;
            if (kind == SystemKind.Mamdani && hasRules && block.Implication?.Norm is null)
            {
                throw ModelText.Error(block.Implication?.Line ?? block.Line, $"rule block '{block.Name}' has no implication operator ('implication: none' or missing), which Mamdani rules need; add for example 'implication: Minimum'.");
            }

            conjunction.Add(block, block.Conjunction, usesAnd);
            disjunction.Add(block, block.Disjunction, usesOr);
            implication.Add(block, block.Implication, used: kind == SystemKind.Mamdani && hasRules);
        }

        if (conjunction.Result is { } and)
        {
            builder.And(and);
        }

        if (disjunction.Result is { } or)
        {
            builder.Or(or);
        }

        if (implication.Result is { } then)
        {
            builder.Implication(then);
        }

        return rules;
    }

    private static RuleSyntax ParseRule(string text, int line, int number)
    {
        try
        {
            return RuleParser.ParseSingle(text, number);
        }
        catch (FuzzyDefinitionException exception)
        {
            throw ModelText.Error(line, exception.Message, exception);
        }
    }

    /// <summary>Rejects the FuzzyLite hedge 'any', which Lotfi does not support.</summary>
    private static void RejectAny(SyntaxNode antecedent, int line)
    {
        foreach (var node in ChainSyntax.Walk(antecedent))
        {
            if (node is PropositionSyntax proposition && proposition.Hedges.Append(proposition.Term).Any(t => t.Text == "any"))
            {
                throw ModelText.Error(line, $"the FuzzyLite hedge 'any' ('{proposition.Variable.Text} is any') is not supported.");
            }
        }
    }

    private static bool UsesConnective(SyntaxNode antecedent, bool isAnd) =>
        ChainSyntax.Walk(antecedent).Any(node => node is ChainSyntax chain && chain.IsAnd == isAnd);

    private sealed class VariableSection(bool isInput, string name, int line)
    {
        public bool IsInput { get; } = isInput;

        public string Name { get; } = name;

        public int Line { get; } = line;

        public string Label => $"{(IsInput ? "input" : "output")} variable '{Name}'";

        public (double Min, double Max, int Line)? Range { get; set; }

        public bool LockRange { get; set; }

        public List<TermLine> Terms { get; } = [];

        public (SNorm? Norm, int Line)? Aggregation { get; set; }

        public DefuzzifierLine? Defuzzifier { get; set; }

        public double DefaultValue { get; set; } = double.NaN; // FuzzyLite's default

        public OutOfRangePolicy? PolicyDirective { get; set; }

        public (Integration Integration, int Line)? IntegrationDirective { get; set; }
    }

    private sealed class TermLine(string name, string type, double[] parameters, int line)
    {
        public string Name { get; } = name;

        public string Type { get; } = type;

        public double[] Parameters { get; } = parameters;

        public int Line { get; } = line;

        public MembershipFunction? Function { get; set; }
    }

    /// <summary>A parsed <c>defuzzifier:</c> line; <see cref="Kind"/> is <c>null</c> for <c>none</c>.</summary>
    private sealed class DefuzzifierLine(int line, DefuzzifierKind? kind, int? resolution, WeightedType? type)
    {
        public int Line { get; } = line;

        public DefuzzifierKind? Kind { get; } = kind;

        public int? Resolution { get; } = resolution;

        public WeightedType? Type { get; } = type;
    }

    private sealed class BlockSection(string name, int line)
    {
        public string Name { get; } = name;

        public int Line { get; } = line;

        public bool Enabled { get; set; } = true;

        public (TNorm? Norm, int Line)? Conjunction { get; set; }

        public (SNorm? Norm, int Line)? Disjunction { get; set; }

        public (TNorm? Norm, int Line)? Implication { get; set; }

        public (string Method, int Line)? UnsupportedActivation { get; set; }

        public List<(string Text, int Line)> Rules { get; } = [];
    }

    /// <summary>Merges one operator across rule blocks: blocks whose rules use it must agree.</summary>
    private sealed class OperatorMerge<T>(string role)
        where T : class
    {
        private (T Norm, BlockSection Block, int Line)? _used;
        private T? _declared;

        /// <summary>The operator used by the rules, else the first one declared, else <c>null</c> (kind default).</summary>
        public T? Result => _used?.Norm ?? _declared;

        public void Add(BlockSection block, (T? Norm, int Line)? setting, bool used)
        {
            if (setting is not { Norm: { } norm, Line: var line })
            {
                return;
            }

            _declared ??= norm;
            if (!used)
            {
                return;
            }

            if (_used is { } previous && !ReferenceEquals(previous.Norm, norm))
            {
                throw ModelText.Error(line, $"rule blocks '{previous.Block.Name}' (line {ModelText.Integer(previous.Line)}) and '{block.Name}' use different {role} operators ({previous.Norm} and {norm}); Lotfi merges rule blocks into one system, so the operators their rules use must be identical.");
            }

            _used ??= (norm, block, line);
        }
    }
}
