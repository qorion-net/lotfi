using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Lotfi.IO;

/// <summary>Reads the MATLAB Fuzzy Logic Toolbox text format (<c>.fis</c>, Mamdani and Sugeno) into a <see cref="FuzzySystem"/>.</summary>
internal sealed class FisReader
{
    /// <summary>MATLAB's default number of points for integrating Mamdani outputs (<c>evalfis</c>).</summary>
    public const int MatlabSamples = 101;

    /// <summary>
    /// What MATLAB's <c>evalfis</c> does with an input outside its range: it evaluates the membership functions (and
    /// linear Sugeno terms) at the given value, so the policy of every input read from <c>.fis</c> without a directive.
    /// </summary>
    public const OutOfRangePolicy MatlabOutOfRange = OutOfRangePolicy.Allow;

    private static readonly (string Name, TNorm Norm)[] TNorms =
    [
        ("min", TNorm.Minimum), ("prod", TNorm.AlgebraicProduct), ("algebraic_product", TNorm.AlgebraicProduct),
        ("bounded_difference", TNorm.BoundedDifference), ("drastic_product", TNorm.DrasticProduct),
        ("einstein_product", TNorm.EinsteinProduct), ("hamacher_product", TNorm.HamacherProduct),
        ("nilpotent_minimum", TNorm.NilpotentMinimum),
    ];

    private static readonly (string Name, SNorm Norm)[] SNorms =
    [
        ("max", SNorm.Maximum), ("probor", SNorm.AlgebraicSum), ("algebraic_sum", SNorm.AlgebraicSum), ("sum", SNorm.UnboundedSum),
        ("bounded_sum", SNorm.BoundedSum), ("drastic_sum", SNorm.DrasticSum), ("einstein_sum", SNorm.EinsteinSum),
        ("hamacher_sum", SNorm.HamacherSum), ("nilpotent_maximum", SNorm.NilpotentMaximum), ("normalized_sum", SNorm.NormalizedSum),
    ];

    private static readonly (string Name, DefuzzifierKind Kind)[] Defuzzifiers =
    [
        ("centroid", DefuzzifierKind.Centroid), ("bisector", DefuzzifierKind.Bisector), ("mom", DefuzzifierKind.MeanOfMaxima),
        ("som", DefuzzifierKind.SmallestOfMaxima), ("lom", DefuzzifierKind.LargestOfMaxima),
        ("wtaver", DefuzzifierKind.WeightedAverage), ("wtsum", DefuzzifierKind.WeightedSum),
    ];

    private readonly FisReadOptions _options;
    private readonly Dictionary<string, Section> _sections = new(StringComparer.OrdinalIgnoreCase);
    private Section? _section;

    private FisReader(FisReadOptions options) => _options = options;

    /// <summary>The MATLAB name of a built-in T-norm (as written by <see cref="FisWriter"/>).</summary>
    public static string MatlabName(TNorm norm) => TNorms.First(t => ReferenceEquals(t.Norm, norm)).Name;

    /// <summary>The MATLAB name of a built-in S-norm.</summary>
    public static string MatlabName(SNorm norm) => SNorms.First(s => ReferenceEquals(s.Norm, norm)).Name;

    /// <summary>The MATLAB name of a defuzzification method.</summary>
    public static string MatlabName(DefuzzifierKind kind) => Defuzzifiers.First(d => d.Kind == kind).Name;

    public static FuzzySystem Read(string text, FisReadOptions options)
    {
        var reader = new FisReader(options);
        var lines = ModelText.Lines(text);
        for (var i = 0; i < lines.Length; i++)
        {
            reader.ParseLine(lines[i], i + 1);
        }

        return reader.Convert();
    }

    // ----------------------------------------------------------------------------------------------------------------
    // Parsing: lines into sections.
    // ----------------------------------------------------------------------------------------------------------------

    private void ParseLine(string raw, int line)
    {
        var text = StripComment(raw, out var comment).Trim();
        if (text.Length > 0)
        {
            ParseContent(text, line);
        }

        if (comment is not null && Directives.TryParse(comment, out var words))
        {
            if (_section is null || _section.Kind is not (SectionKind.Input or SectionKind.Output))
            {
                throw ModelText.Error(line, "Lotfi directives must appear inside an [Input] or [Output] section.");
            }

            _section.Directives.Add((words, line));
        }
    }

    private void ParseContent(string text, int line)
    {
        if (text[0] == '[')
        {
            if (text[^1] != ']')
            {
                throw ModelText.Error(line, $"expected a section header such as '[System]', but found '{text}'.");
            }

            var name = text.Substring(1, text.Length - 2).Trim();
            var section = new Section(name, line);
            if (!_sections.TryAdd(name, section))
            {
                throw ModelText.Error(line, $"the section [{name}] appears twice (first on line {ModelText.Integer(_sections[name].Line)}).");
            }

            _section = section;
            return;
        }

        if (_section is null)
        {
            throw ModelText.Error(line, $"expected the [System] section, but found '{text}'.");
        }

        if (_section.Kind == SectionKind.Rules)
        {
            _section.Rules.Add((text, line));
            return;
        }

        var equals = text.IndexOf('=');
        if (equals <= 0)
        {
            throw ModelText.Error(line, $"expected 'Key=value' in [{_section.Name}], but found '{text}'.");
        }

        _section.Entries[text.Substring(0, equals).Trim()] = (text.Substring(equals + 1).Trim(), line);
    }

    /// <summary>Removes a comment (<c>%</c>, <c>#</c> or <c>//</c> outside quotes) and returns its text.</summary>
    private static string StripComment(string line, out string? comment)
    {
        var quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '\'' or '"')
            {
                quote = c;
            }
            else if (c is '%' or '#' || (c == '/' && i + 1 < line.Length && line[i + 1] == '/'))
            {
                comment = line.Substring(i + (c == '/' ? 2 : 1));
                return line.Substring(0, i);
            }
        }

        comment = null;
        return line;
    }

    // ----------------------------------------------------------------------------------------------------------------
    // Conversion: sections into a builder.
    // ----------------------------------------------------------------------------------------------------------------

    private FuzzySystem Convert()
    {
        if (!_sections.TryGetValue("System", out var system))
        {
            throw ModelText.Error("The file has no [System] section; is it a MATLAB .fis file?");
        }

        string? name = null, type = null, andMethod = null, orMethod = null, impMethod = null, aggMethod = null, defuzzMethod = null;
        int? inputCount = null, outputCount = null, ruleCount = null;
        var lines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        (string Key, int Line)? unknown = null;
        (string Value, int Line)? typeReduction = null;
        foreach (var (key, (value, line)) in system.Entries)
        {
            lines[key] = line;
            switch (key.ToLowerInvariant())
            {
                case "name": name = ParseString(value, line); break;
                case "type": type = ParseString(value, line); break;
                case "version": break;
                case "numinputs": inputCount = ParseCount(value, line, key); break;
                case "numoutputs": outputCount = ParseCount(value, line, key); break;
                case "numrules": ruleCount = ParseCount(value, line, key); break;
                case "andmethod": andMethod = ParseString(value, line); break;
                case "ormethod": orMethod = ParseString(value, line); break;
                case "impmethod": impMethod = ParseString(value, line); break;
                case "aggmethod": aggMethod = ParseString(value, line); break;
                case "defuzzmethod": defuzzMethod = ParseString(value, line); break;
                case "typereductionmethod": typeReduction = (value, line); break;
                default: unknown ??= (key, line); break;
            }
        }

        // The type is checked first: type-2 systems have extra keys, and their type is the clearer message. MATLAB
        // writes a type-2 system with Type='mamdani' or 'sugeno' and a TypeReductionMethod key.
        var kind = type switch
        {
            null => SystemKind.Mamdani,
            _ when string.Equals(type, "mamdani", StringComparison.OrdinalIgnoreCase) => SystemKind.Mamdani,
            _ when string.Equals(type, "sugeno", StringComparison.OrdinalIgnoreCase) => SystemKind.Sugeno,
            _ => throw ModelText.Error(lines["Type"], $"the FIS type '{type}' is not supported; Lotfi reads 'mamdani' and 'sugeno' (type-1) systems."),
        };
        if (typeReduction is { } reduction)
        {
            throw ModelText.Error(reduction.Line, $"this is a type-2 fuzzy system (TypeReductionMethod={reduction.Value}); Lotfi reads type-1 'mamdani' and 'sugeno' systems only.");
        }

        if (unknown is { } entry)
        {
            throw ModelText.Error(entry.Line, $"unknown key '{entry.Key}' in [System].");
        }

        var mamdani = kind == SystemKind.Mamdani;
        var builder = mamdani ? FuzzySystem.Mamdani() : FuzzySystem.Sugeno();
        builder.Named(name ?? string.Empty);

        // MATLAB defaults (mamfis / sugfis) for methods that are not written.
        builder.And(FindTNorm(andMethod ?? (mamdani ? "min" : "prod"), "AndMethod", lines));
        builder.Or(FindSNorm(orMethod ?? (mamdani ? "max" : "probor"), "OrMethod", lines));
        builder.Implication(FindTNorm(impMethod ?? (mamdani ? "min" : "prod"), "ImpMethod", lines));
        builder.Aggregation(FindSNorm(aggMethod ?? (mamdani ? "max" : "sum"), "AggMethod", lines));
        var defuzzifierKind = FindDefuzzifier(defuzzMethod ?? (mamdani ? "centroid" : "wtaver"), mamdani, lines);

        var inputs = Variables("Input", inputCount, system.Line);
        var outputs = Variables("Output", outputCount, system.Line);
        var variableNames = new HashSet<string>(StringComparer.Ordinal);
        var parsedInputs = inputs.Select(s => ParseVariable(s, variableNames)).ToList();
        var parsedOutputs = outputs.Select(s => ParseVariable(s, variableNames)).ToList();

        foreach (var output in parsedOutputs.Where(o => !mamdani && o.Integration is not null))
        {
            throw ModelText.Error(output.Integration!.Value.Line, $"the Lotfi directive 'integration' applies to Mamdani outputs, but [{output.Section.Name}] belongs to a Sugeno system.");
        }

        var integrations = parsedOutputs.Select(o => _options.Integration ?? o.Integration?.Integration ?? Integration.Riemann(MatlabSamples)).ToList();
        var common = integrations.Count > 0 && integrations.All(i => i.Equals(integrations[0])) ? integrations[0] : Integration.Riemann(MatlabSamples);
        builder.Defuzzifier(CreateDefuzzifier(defuzzifierKind, common));

        foreach (var input in parsedInputs)
        {
            AddVariable(input, () => builder.Input(input.Name, input.Min, input.Max, v =>
            {
                // MATLAB's evalfis evaluates the membership functions at an input outside the range (with a warning).
                v.OutOfRange(input.Policy ?? MatlabOutOfRange).DisplayName(input.DisplayName);
                AddTerms(v, input, inputs.Count, role: "input", mamdani);
            }));
        }

        for (var i = 0; i < parsedOutputs.Count; i++)
        {
            var output = parsedOutputs[i];
            var integration = integrations[i];
            AddVariable(output, () => builder.Output(output.Name, output.Min, output.Max, v =>
            {
                v.DisplayName(output.DisplayName).ClampToRange(output.ClampToRange);
                if (output.DefaultValue is { } defaultValue)
                {
                    v.Default(defaultValue);
                }

                if (!integration.Equals(common))
                {
                    v.Defuzzifier(CreateDefuzzifier(defuzzifierKind, integration));
                }

                AddTerms(v, output, inputs.Count, role: "output", mamdani);
            }));
        }

        var rules = _sections.TryGetValue("Rules", out var rulesSection) ? rulesSection.Rules : [];
        if (ruleCount is { } expected && expected != rules.Count)
        {
            throw ModelText.Error(lines["NumRules"], $"NumRules is {ModelText.Integer(expected)}, but the [Rules] section has {ModelText.Integer(rules.Count)} rule(s).");
        }

        for (var r = 0; r < rules.Count; r++)
        {
            builder.Rule(ParseRule(rules[r].Text, rules[r].Line, parsedInputs, parsedOutputs));
        }

        try
        {
            return builder.Build();
        }
        catch (FuzzyDefinitionException exception)
        {
            throw ModelText.Error($"The model is invalid: {exception.Message}", exception);
        }
    }

    private List<Section> Variables(string prefix, int? declared, int systemLine)
    {
        var found = _sections.Values.Where(s => s.Kind == (prefix == "Input" ? SectionKind.Input : SectionKind.Output)).ToList();
        var count = declared ?? found.Count;

        // Never sized from the declared count: a tiny file may declare 2·10⁹ inputs (the first missing section fails).
        var result = new List<Section>();
        for (var i = 1; i <= count; i++)
        {
            result.Add(_sections.TryGetValue($"{prefix}{ModelText.Integer(i)}", out var section)
                ? section
                : throw ModelText.Error(systemLine, $"the [{prefix}{ModelText.Integer(i)}] section is missing (the system declares {ModelText.Integer(count)} {prefix.ToLowerInvariant()}s)."));
        }

        foreach (var extra in found.Where(s => !result.Contains(s)))
        {
            throw ModelText.Error(extra.Line, $"unexpected section [{extra.Name}]: the system declares {ModelText.Integer(count)} {prefix.ToLowerInvariant()}s (Num{prefix}s).");
        }

        return result;
    }

    private static VariableDefinition ParseVariable(Section section, HashSet<string> variableNames)
    {
        string? original = null;
        double[]? range = null;
        int? termCount = null;
        var functions = new SortedDictionary<int, (string Value, int Line)>();
        var rangeLine = section.Line;
        foreach (var (key, (value, line)) in section.Entries)
        {
            if (string.Equals(key, "Name", StringComparison.OrdinalIgnoreCase))
            {
                original = ParseString(value, line);
            }
            else if (string.Equals(key, "Range", StringComparison.OrdinalIgnoreCase))
            {
                (range, rangeLine) = (ParseVector(value, line, "Range"), line);
            }
            else if (string.Equals(key, "NumMFs", StringComparison.OrdinalIgnoreCase))
            {
                termCount = ParseCount(value, line, key);
            }
            else if (key.StartsWith("MF", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(key.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index >= 1)
            {
                functions[index] = (value, line);
            }
            else
            {
                throw ModelText.Error(line, $"unknown key '{key}' in [{section.Name}].");
            }
        }

        if (original is null)
        {
            throw ModelText.Error(section.Line, $"[{section.Name}] has no Name.");
        }

        if (range is null || range.Length != 2)
        {
            throw ModelText.Error(rangeLine, $"[{section.Name}] needs 'Range=[min max]'.");
        }

        if (!double.IsFinite(range[0]) || !double.IsFinite(range[1]) || !(range[0] < range[1]))
        {
            throw ModelText.Error(rangeLine, $"the range of [{section.Name}] must be finite with min < max, but is [{ModelText.Number(range[0])} {ModelText.Number(range[1])}].");
        }

        var count = termCount ?? functions.Count;
        for (var i = 1; i <= count; i++)
        {
            if (!functions.ContainsKey(i))
            {
                throw ModelText.Error(section.Line, $"[{section.Name}] declares NumMFs={ModelText.Integer(count)} but has no MF{ModelText.Integer(i)}.");
            }
        }

        foreach (var extra in functions.Where(f => f.Key > count))
        {
            throw ModelText.Error(extra.Value.Line, $"MF{ModelText.Integer(extra.Key)} exceeds NumMFs={ModelText.Integer(count)} in [{section.Name}].");
        }

        var termNames = new HashSet<string>(StringComparer.Ordinal);
        var terms = functions.Select(f => ParseFunction(f.Key, f.Value.Value, f.Value.Line, termNames)).ToList();
        var definition = new VariableDefinition(section, FisNames.Unique(original, variableNames), original, range[0], range[1], terms);
        foreach (var (words, line) in section.Directives)
        {
            ApplyDirective(definition, words, line);
        }

        return definition;
    }

    private static TermDefinition ParseFunction(int index, string value, int line, HashSet<string> termNames)
    {
        var label = $"MF{ModelText.Integer(index)}";
        var cursor = new Cursor(value, line, label);
        var original = cursor.String();
        cursor.Expect(':');
        var type = cursor.String();
        cursor.Skip(',');
        var rest = cursor.Rest();

        // MATLAB writes a type-2 membership function as the upper function's vector followed by the lower function's
        // scale and lag: 'a':'trimf',[0 0.5 1],[1],[0.2 0.2].
        var close = rest.IndexOf(']');
        if (rest.Length > 0 && rest[0] == '[' && close >= 0 && close < rest.Length - 1)
        {
            throw ModelText.Error(line, $"{label} '{original}': unexpected '{rest.Substring(close + 1).Trim()}' after the parameter vector; type-2 membership functions (lower scale and lag) are not supported.");
        }

        var parameters = ParseVector(rest, line, label);
        return new TermDefinition(FisNames.Unique(original, termNames), original, type, parameters, line, $"{label} '{original}'");
    }

    private static void ApplyDirective(VariableDefinition variable, string[] words, int line)
    {
        var key = words.Length > 0 ? words[0] : string.Empty;
        var isInput = variable.Section.Kind == SectionKind.Input;
        if (isInput && string.Equals(key, Directives.OutOfRange, StringComparison.OrdinalIgnoreCase))
        {
            variable.Policy = Directives.ParsePolicy(words, line);
        }
        else if (!isInput && string.Equals(key, Directives.Integration, StringComparison.OrdinalIgnoreCase))
        {
            variable.Integration = (Directives.ParseIntegration(words, line), line);
        }
        else if (!isInput && string.Equals(key, Directives.Default, StringComparison.OrdinalIgnoreCase))
        {
            variable.DefaultValue = Directives.ParseNumber(words, line);
        }
        else if (!isInput && string.Equals(key, Directives.ClampToRange, StringComparison.OrdinalIgnoreCase))
        {
            variable.ClampToRange = Directives.ParseBoolean(words, line);
        }
        else
        {
            throw Directives.Unexpected(words, line, $"in [{variable.Section.Name}] (an input accepts 'out-of-range'; an output 'integration', 'default' and 'clamp-to-range')");
        }
    }

    private static void AddVariable(VariableDefinition variable, Action add)
    {
        try
        {
            add();
        }
        catch (FuzzyDefinitionException exception)
        {
            throw ModelText.Error(variable.Section.Line, exception.Message, exception);
        }
    }

    private static void AddTerms<T>(VariableBuilder<T> builder, VariableDefinition variable, int inputCount, string role, bool mamdani)
        where T : VariableBuilder<T>
    {
        foreach (var term in variable.Terms)
        {
            var type = FisTerms.Canonical(term.Type)
                ?? throw ModelText.Error(term.Line, $"{term.Label}: unknown membership function type '{term.Type}' (custom MATLAB functions cannot be imported); expected {FisTerms.Names}.");
            var consequent = type is FisTerms.ConstantType or FisTerms.LinearType;
            if (consequent && (role == "input" || mamdani))
            {
                throw ModelText.Error(term.Line, $"{term.Label}: '{type}' membership functions are Sugeno consequents and cannot be used in {(role == "input" ? "an input" : "a Mamdani output")}.");
            }

            if (!consequent && role == "output" && !mamdani)
            {
                throw ModelText.Error(term.Line, $"{term.Label}: Sugeno outputs need 'constant' or 'linear' membership functions, but this is '{type}'.");
            }

            try
            {
                builder.Term(term.Name, FisTerms.Create(type, term.Parameters, inputCount, term.Line, term.Label))
                    .TermDisplayName(term.Name, term.Original == term.Name ? null : term.Original);
            }
            catch (FuzzyDefinitionException exception)
            {
                throw ModelText.Error(term.Line, exception.Message, exception);
            }
        }
    }

    /// <summary>Parses <c>a1 a2 …, c1 c2 … (weight) : connective</c> with 1-based term indices (0 = unused, negative = not).</summary>
    private static RuleBuilder ParseRule(string text, int line, List<VariableDefinition> inputs, List<VariableDefinition> outputs)
    {
        var open = text.IndexOf('(');
        var close = open < 0 ? -1 : text.IndexOf(')', open);
        var colon = close < 0 ? -1 : text.IndexOf(':', close);
        if (open < 0 || close < 0 || colon < 0 || text.Substring(close + 1, colon - close - 1).Trim().Length > 0)
        {
            throw ModelText.Error(line, $"expected a rule such as '1 2, 1 (1) : 1' (antecedent indices, consequent indices, (weight) : connective), but found '{text}'.");
        }

        var indexText = text.Substring(0, open);
        var comma = indexText.IndexOf(',');
        var tokens = ModelText.Words(indexText.Replace(',', ' '));
        if (tokens.Length != inputs.Count + outputs.Count
            || (comma >= 0 && ModelText.Words(indexText.Substring(0, comma)).Length != inputs.Count))
        {
            throw ModelText.Error(line, $"expected {ModelText.Integer(inputs.Count)} antecedent and {ModelText.Integer(outputs.Count)} consequent indices, but found '{indexText.Trim()}'.");
        }

        var indices = tokens.Select(t => ParseIndex(t, line)).ToArray();
        if (!ModelText.TryParseNumber(text.Substring(open + 1, close - open - 1), out var weight) || !(weight >= 0 && weight <= 1))
        {
            throw ModelText.Error(line, $"the rule weight must be a number in [0, 1], but is '{text.Substring(open + 1, close - open - 1).Trim()}'.");
        }

        var connective = text.Substring(colon + 1).Trim();
        var isAnd = connective switch
        {
            "1" => true,
            "2" => false,
            _ => throw ModelText.Error(line, $"the rule connective must be 1 (and) or 2 (or), but is '{connective}'."),
        };

        Expression? antecedent = null;
        for (var i = 0; i < inputs.Count; i++)
        {
            if (indices[i] == 0)
            {
                continue;
            }

            var proposition = RuleBuilder.Is(inputs[i].Name, Term(inputs[i], indices[i], line).Name);
            Expression expression = indices[i] < 0 ? proposition.Not() : proposition;
            antecedent = antecedent is null ? expression : isAnd ? antecedent & expression : antecedent | expression;
        }

        var rule = RuleBuilder.When(antecedent ?? throw ModelText.Error(line, "the rule has no antecedent (every input index is 0)."));
        for (var o = 0; o < outputs.Count; o++)
        {
            var index = indices[inputs.Count + o];
            if (index < 0)
            {
                throw ModelText.Error(line, $"negated consequents ({ModelText.Integer(index)} for output '{outputs[o].Original}') are not supported.");
            }

            if (index > 0)
            {
                rule = rule.Then(outputs[o].Name, Term(outputs[o], index, line).Name);
            }
        }

        if (rule.Consequents.Count == 0)
        {
            throw ModelText.Error(line, "the rule has no consequent (every output index is 0).");
        }

        return rule.WithWeight(weight);
    }

    private static int ParseIndex(string token, int line)
    {
        if (!ModelText.TryParseNumber(token, out var value) || !double.IsFinite(value))
        {
            throw ModelText.Error(line, $"'{token}' is not a membership function index.");
        }

        if (Math.Floor(value) != value || Math.Abs(value) > int.MaxValue)
        {
            throw ModelText.Error(line, $"the index '{token}' has a fractional part, which encodes a hedge in some tools; hedges in .fis rules are not supported (only negation with a negative index).");
        }

        return (int)value;
    }

    private static TermDefinition Term(VariableDefinition variable, int index, int line)
    {
        var position = Math.Abs(index);
        return position <= variable.Terms.Count
            ? variable.Terms[position - 1]
            : throw ModelText.Error(line, $"the index {ModelText.Integer(index)} refers to MF{ModelText.Integer(position)}, but '{variable.Original}' has {ModelText.Integer(variable.Terms.Count)} membership function(s).");
    }

    // The defaults used for missing keys are always known, so a failed lookup has a line in the file.
    private static TNorm FindTNorm(string name, string key, Dictionary<string, int> lines) =>
        TNorms.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).Norm
        ?? throw ModelText.Error(lines[key], $"{key} '{name}' is not supported (custom MATLAB functions cannot be imported); expected {ModelText.Alternatives(TNorms.Select(t => t.Name))}.");

    private static SNorm FindSNorm(string name, string key, Dictionary<string, int> lines) =>
        SNorms.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)).Norm
        ?? throw ModelText.Error(lines[key], $"{key} '{name}' is not supported (custom MATLAB functions cannot be imported); expected {ModelText.Alternatives(SNorms.Select(s => s.Name))}.");

    private static DefuzzifierKind FindDefuzzifier(string name, bool mamdani, Dictionary<string, int> lines)
    {
        foreach (var (text, kind) in Defuzzifiers)
        {
            if (!string.Equals(text, name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var weighted = kind is DefuzzifierKind.WeightedAverage or DefuzzifierKind.WeightedSum;
            return weighted == !mamdani
                ? kind
                : throw ModelText.Error(lines["DefuzzMethod"], mamdani
                    ? $"DefuzzMethod '{name}' is for Sugeno systems; Mamdani systems use centroid, bisector, mom, som or lom."
                    : $"DefuzzMethod '{name}' is for Mamdani systems; Sugeno systems use wtaver or wtsum.");
        }

        throw ModelText.Error(lines["DefuzzMethod"], $"DefuzzMethod '{name}' is not supported (custom MATLAB functions cannot be imported); expected centroid, bisector, mom, som, lom, wtaver or wtsum.");
    }

    private static Defuzzifier CreateDefuzzifier(DefuzzifierKind kind, Integration integration) => kind switch
    {
        DefuzzifierKind.Centroid => Defuzzifier.Centroid(integration),
        DefuzzifierKind.Bisector => Defuzzifier.Bisector(integration),
        DefuzzifierKind.MeanOfMaxima => Defuzzifier.MeanOfMaxima(integration),
        DefuzzifierKind.SmallestOfMaxima => Defuzzifier.SmallestOfMaxima(integration),
        DefuzzifierKind.LargestOfMaxima => Defuzzifier.LargestOfMaxima(integration),
        DefuzzifierKind.WeightedAverage => Defuzzifier.WeightedAverage,
        _ => Defuzzifier.WeightedSum,
    };

    private static string ParseString(string value, int line)
    {
        var cursor = new Cursor(value, line, "value");
        var text = cursor.String();
        return cursor.Rest().Length == 0 ? text : throw ModelText.Error(line, $"unexpected text '{cursor.Rest()}' after the value in '{value}'.");
    }

    private static int ParseCount(string value, int line, string key) =>
        int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : throw ModelText.Error(line, $"{key} must be a non-negative integer, but is '{value}'.");

    /// <summary>Parses <c>[a b c]</c> or <c>[a, b, c]</c>.</summary>
    private static double[] ParseVector(string value, int line, string what)
    {
        var text = value.Trim();
        if (text.Length < 2 || text[0] != '[' || text[^1] != ']')
        {
            throw ModelText.Error(line, $"{what}: expected a vector such as [0 10], but found '{value}'.");
        }

        return ModelText.Words(text.Substring(1, text.Length - 2).Replace(',', ' ').Replace(';', ' '))
            .Select(w => ModelText.TryParseNumber(w, out var number)
                ? number
                : throw ModelText.Error(line, $"{what}: '{w}' is not a number (use '.' as the decimal separator).")).ToArray();
    }

    private enum SectionKind
    {
        System,
        Input,
        Output,
        Rules,
        Other,
    }

    private sealed class Section
    {
        public Section(string name, int line)
        {
            Name = name;
            Line = line;
            Kind = string.Equals(name, "System", StringComparison.OrdinalIgnoreCase) ? SectionKind.System
                : string.Equals(name, "Rules", StringComparison.OrdinalIgnoreCase) ? SectionKind.Rules
                : IsNumbered(name, "Input") ? SectionKind.Input
                : IsNumbered(name, "Output") ? SectionKind.Output
                : throw ModelText.Error(line, $"unknown section [{name}]; expected [System], [Input<n>], [Output<n>] or [Rules].");
        }

        public string Name { get; }

        public int Line { get; }

        public SectionKind Kind { get; }

        /// <summary>Key/value entries in file order (a repeated key keeps its last value, as MATLAB does).</summary>
        public OrderedEntries Entries { get; } = new();

        public List<(string Text, int Line)> Rules { get; } = [];

        public List<(string[] Words, int Line)> Directives { get; } = [];

        private static bool IsNumbered(string name, string prefix) =>
            name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1
            && name.Substring(prefix.Length) == ModelText.Integer(n);
    }

    /// <summary>Entries keyed case-insensitively, enumerated in the order they first appeared.</summary>
    private sealed class OrderedEntries : IEnumerable<KeyValuePair<string, (string Value, int Line)>>
    {
        private readonly List<string> _order = [];
        private readonly Dictionary<string, (string Value, int Line)> _values = new(StringComparer.OrdinalIgnoreCase);

        public (string Value, int Line) this[string key]
        {
            set
            {
                if (!_values.ContainsKey(key))
                {
                    _order.Add(key);
                }

                _values[key] = value;
            }
        }

        public IEnumerator<KeyValuePair<string, (string Value, int Line)>> GetEnumerator() =>
            _order.Select(k => new KeyValuePair<string, (string Value, int Line)>(k, _values[k])).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class VariableDefinition(Section section, string name, string original, double min, double max, List<TermDefinition> terms)
    {
        public Section Section { get; } = section;

        public string Name { get; } = name;

        public string Original { get; } = original;

        /// <summary>The original name when it differs from the identifier, else <c>null</c>.</summary>
        public string? DisplayName => Original == Name ? null : Original;

        public double Min { get; } = min;

        public double Max { get; } = max;

        public List<TermDefinition> Terms { get; } = terms;

        public OutOfRangePolicy? Policy { get; set; }

        public (Integration Integration, int Line)? Integration { get; set; }

        public double? DefaultValue { get; set; }

        public bool ClampToRange { get; set; }
    }

    private sealed class TermDefinition(string name, string original, string type, double[] parameters, int line, string label)
    {
        public string Name { get; } = name;

        public string Original { get; } = original;

        public string Type { get; } = type;

        public double[] Parameters { get; } = parameters;

        public int Line { get; } = line;

        public string Label { get; } = label;
    }

    /// <summary>Reads the parts of an MF value: <c>'name':'type',[params]</c> (quotes optional, MATLAB <c>''</c> escapes).</summary>
    private sealed class Cursor(string text, int line, string what)
    {
        private int _position;

        public string String()
        {
            SkipSpaces();
            if (_position < text.Length && text[_position] is '\'' or '"')
            {
                var quote = text[_position++];
                var value = new StringBuilder();
                while (true)
                {
                    if (_position >= text.Length)
                    {
                        throw ModelText.Error(line, $"{what}: unterminated string in '{text}'.");
                    }

                    var c = text[_position++];
                    if (c != quote)
                    {
                        value.Append(c);
                    }
                    else if (_position < text.Length && text[_position] == quote)
                    {
                        value.Append(quote);
                        _position++;
                    }
                    else
                    {
                        return value.ToString();
                    }
                }
            }

            var start = _position;
            while (_position < text.Length && text[_position] is not (':' or ',' or '['))
            {
                _position++;
            }

            return text.Substring(start, _position - start).Trim();
        }

        public void Expect(char c)
        {
            SkipSpaces();
            if (_position >= text.Length || text[_position] != c)
            {
                throw ModelText.Error(line, $"{what}: expected '{c}' in '{text}' (format 'name':'type',[parameters]).");
            }

            _position++;
        }

        public void Skip(char c)
        {
            SkipSpaces();
            if (_position < text.Length && text[_position] == c)
            {
                _position++;
            }
        }

        public string Rest() => text.Substring(_position).Trim();

        private void SkipSpaces()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
            {
                _position++;
            }
        }
    }
}
