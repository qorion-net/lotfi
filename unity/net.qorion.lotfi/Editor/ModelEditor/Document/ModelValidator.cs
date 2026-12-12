using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lotfi.IO;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>The outcome of validating a document.</summary>
    internal sealed class ValidationResult
    {
        public ValidationResult(IReadOnlyList<Problem> problems, FuzzySystem system, string text, IReadOnlyList<int> ruleIds)
        {
            Problems = problems;
            System = system;
            Text = text;
            RuleIds = ruleIds;
        }

        /// <summary>The problems, in the order of the document (empty when the model is valid).</summary>
        public IReadOnlyList<Problem> Problems { get; }

        /// <summary>Whether the model has no problems and can be saved.</summary>
        public bool IsValid => Problems.Count == 0;

        /// <summary>The system the library built, when valid.</summary>
        public FuzzySystem System { get; }

        /// <summary>The <c>.fll</c> text the library's writer produces for the system, when valid: what Save writes.</summary>
        public string Text { get; }

        /// <summary>The ids of the document's rules in the order of <see cref="FuzzySystem.Rules"/>, when valid.</summary>
        public IReadOnlyList<int> RuleIds { get; }

    }

    /// <summary>
    /// Validates a document by doing what loading its file would do: the document is written as <c>.fll</c> text, read
    /// by the library's reader and compiled by its builder, and every error is mapped back to the item and field it came
    /// from, in the library's message. To find more than the first problem, a reported item is replaced by a valid
    /// placeholder and the text is read again; problems that cannot be isolated that way end the search.
    /// </summary>
    internal static class ModelValidator
    {
        private const string PlaceholderPrefix = "__lotfi_";

        /// <summary>Validates <paramref name="document"/>; the saved text uses <paramref name="newLine"/>.</summary>
        public static ValidationResult Validate(ModelDocument document, string newLine = "\n")
        {
            var problems = new List<Problem>();
            var plan = new DraftPlan();
            CheckNames(document, plan, problems);

            FuzzySystem system = null;
            var attempts = new Dictionary<Target, int>();
            var limit = 8 + document.rules.Count + document.AllVariables().Sum(v => 2 + v.terms.Count);
            for (var iteration = 0; iteration < limit; iteration++)
            {
                var draft = DraftWriter.Write(document, plan);
                try
                {
                    system = FuzzySystem.FromFll(draft.Text);
                    break;
                }
                catch (FuzzyFormatException exception)
                {
                    var problem = WithoutWeight(document, plan, Locate(document, draft, exception));
                    if (problems.Exists(p => p.Target.Equals(problem.Target) && p.Message == problem.Message))
                    {
                        break;
                    }

                    problems.Add(problem);
                    attempts.TryGetValue(problem.Target, out var count);
                    attempts[problem.Target] = count + 1;
                    if (count > 0 || !Neutralize(document, plan, problem.Target))
                    {
                        break;
                    }
                }
            }

            string text = null;
            if (problems.Count == 0 && system != null)
            {
                try
                {
                    text = system.ToFll(new FllWriteOptions { NewLine = newLine });
                }
                catch (FuzzyFormatException exception)
                {
                    problems.Add(new Problem(Target.Model, exception.Message));
                }
            }
            else if (problems.Count == 0)
            {
                // Not expected: the search stopped without a successful read and without a problem.
                problems.Add(new Problem(Target.Model, "The model could not be checked."));
            }

            var ordered = Order(document, problems);
            return ordered.Count == 0
                ? new ValidationResult(ordered, system, text, document.rules.Select(r => r.id).ToArray())
                : new ValidationResult(ordered, null, null, Array.Empty<int>());
        }

        /// <summary>
        /// The library's message for a name, or <c>null</c> when it is a valid identifier: the builder's own check, so
        /// that keywords, hedges and invalid characters are judged exactly as when the file is read.
        /// </summary>
        public static string NameProblem(string name)
        {
            try
            {
                FuzzySystem.Mamdani().Input(name ?? string.Empty, 0, 1, _ => { });
                return null;
            }
            catch (FuzzyDefinitionException exception)
            {
                return exception.Message;
            }
        }

        /// <summary>The library's message for an engine name it could not write and read back, or <c>null</c>.</summary>
        public static string SystemNameProblem(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            try
            {
                FuzzySystem.Mamdani().Named(name)
                    .Input("x", 0, 1, v => v.Triangle("a", 0, 0.5, 1))
                    .Output("y", 0, 1, v => v.Triangle("b", 0, 0.5, 1))
                    .Rule("if x is a then y is b")
                    .Build()
                    .ToFll();
                return null;
            }
            catch (FuzzyFormatException exception)
            {
                return exception.Message;
            }
        }

        /// <summary>
        /// Checks the names with the library's builder, the way its reader adds them (variables to one builder, terms to
        /// their variable), and gives each rejected name a substitute in the text: a name that is not an identifier would
        /// not even split into the right words in a <c>.fll</c> line. Names the rules already use are added first, so a
        /// clash is reported at the item being renamed; its substitute is the name the rules know it by, so a name that
        /// is still being typed does not turn every rule that uses the item into a problem as well.
        /// </summary>
        private static void CheckNames(ModelDocument document, DraftPlan plan, List<Problem> problems)
        {
            var nameProblem = SystemNameProblem(document.name);
            if (nameProblem != null)
            {
                problems.Add(new Problem(Target.Setting(Field.Name), nameProblem));
                plan.OmitName = true;
            }

            var used = new HashSet<string>(document.AllVariables().Select(v => v.name).Concat(document.AllVariables().SelectMany(v => v.terms.Select(t => t.name))), StringComparer.Ordinal);
            string Substitute(int id, string ruleName, IEnumerable<string> taken)
            {
                if (ruleName.Length > 0 && NameProblem(ruleName) == null && !taken.Contains(ruleName, StringComparer.Ordinal))
                {
                    return ruleName;
                }

                var candidate = PlaceholderPrefix + id.ToString(CultureInfo.InvariantCulture);
                while (used.Contains(candidate))
                {
                    candidate += "_";
                }

                used.Add(candidate);
                return candidate;
            }

            var builder = FuzzySystem.Mamdani();
            var variables = document.AllVariables().ToList();
            foreach (var variable in variables.Where(v => v.name == v.ruleName).Concat(variables.Where(v => v.name != v.ruleName)))
            {
                var isInput = document.IsInput(variable.id);
                try
                {
                    if (isInput)
                    {
                        builder.Input(variable.name, 0, 1, _ => { });
                    }
                    else
                    {
                        builder.Output(variable.name, 0, 1, _ => { });
                    }
                }
                catch (FuzzyDefinitionException exception)
                {
                    problems.Add(new Problem(Target.Variable(variable.id, Field.Name), exception.Message));
                    var others = variables.Where(v => v != variable).Select(plan.NameOf);
                    plan.VariableNames[variable.id] = Substitute(variable.id, variable.ruleName, others);
                }
            }

            foreach (var variable in variables)
            {
                void AddTerms<T>(VariableBuilder<T> terms)
                    where T : VariableBuilder<T>
                {
                    foreach (var term in variable.terms.Where(t => t.name == t.ruleName).Concat(variable.terms.Where(t => t.name != t.ruleName)))
                    {
                        try
                        {
                            terms.Term(term.name, MembershipFunction.Constant(0));
                        }
                        catch (FuzzyDefinitionException exception)
                        {
                            problems.Add(new Problem(Target.Term(variable.id, term.id, Field.Name), exception.Message));
                            var others = variable.terms.Where(t => t != term).Select(plan.NameOf);
                            plan.TermNames[term.id] = Substitute(term.id, term.ruleName, others);
                        }
                    }
                }

                var label = plan.NameOf(variable);
                if (document.IsInput(variable.id))
                {
                    FuzzySystem.Mamdani().Input(label, 0, 1, v => AddTerms(v));
                }
                else
                {
                    FuzzySystem.Mamdani().Output(label, 0, 1, v => AddTerms(v));
                }
            }
        }

        /// <summary>The problem an error of the reader describes, at the item and field that caused it.</summary>
        private static Problem Locate(ModelDocument document, DraftWriter draft, FuzzyFormatException exception)
        {
            var message = exception.Message;
            if (exception.Line > 0)
            {
                var prefix = $"Line {exception.Line.ToString(CultureInfo.InvariantCulture)}: ";
                if (message.StartsWith(prefix, StringComparison.Ordinal))
                {
                    message = message.Substring(prefix.Length);
                }

                var target = draft.TargetOf(exception.Line);
                return target.Kind == TargetKind.Rule && exception.InnerException is RuleSyntaxException syntax
                    ? new Problem(target, message, syntax.Column)
                    : new Problem(target, message);
            }

            return new Problem(TargetOfMessage(document, exception), message);
        }

        /// <summary>
        /// For a rule with a weight, the problem of its text alone: the weight is part of the <c>.fll</c> line, so a
        /// parser error in the text can point at the <c>with</c> that the rule's text field does not show. Reading the
        /// line once more without the weight gives the message the text itself deserves; if that reads, the weight was
        /// the problem.
        /// </summary>
        private static Problem WithoutWeight(ModelDocument document, DraftPlan plan, Problem problem)
        {
            var rule = problem.Target.Kind == TargetKind.Rule ? document.FindRule(problem.Target.Id) : null;
            if (rule == null || rule.weight == 1.0)
            {
                return problem;
            }

            var bare = plan.Clone();
            bare.Rules[rule.id] = RuleText.SingleLine(rule.text);
            var draft = DraftWriter.Write(document, bare);
            try
            {
                FuzzySystem.FromFll(draft.Text);
            }
            catch (FuzzyFormatException exception)
            {
                var text = Locate(document, draft, exception);
                if (text.Target.Kind == TargetKind.Rule && text.Target.Id == rule.id)
                {
                    return new Problem(Target.Rule(rule.id), text.Message, text.Column);
                }
            }

            return new Problem(Target.Rule(rule.id, Field.Weight), problem.Message, problem.Column);
        }

        /// <summary>
        /// The target of an error that the reader could not tie to a line (the builder's whole-model checks): the
        /// variable or rule its message starts with, or the list that is empty.
        /// </summary>
        private static Target TargetOfMessage(ModelDocument document, FuzzyFormatException exception)
        {
            var message = exception.InnerException?.Message ?? exception.Message;
            if (exception.InnerException is RuleSyntaxException syntax)
            {
                var index = document.rules.FindIndex(r => DraftWriter.RuleLine(r) == syntax.RuleText);
                if (index >= 0)
                {
                    return Target.Rule(document.rules[index].id);
                }
            }

            foreach (var variable in document.AllVariables())
            {
                var role = document.IsInput(variable.id) ? "Input" : "Output";
                if (message.StartsWith($"{role} '{variable.name}'", StringComparison.Ordinal))
                {
                    return Target.Variable(variable.id);
                }
            }

            if (message.Contains("no input variables", StringComparison.Ordinal))
            {
                return new Target(TargetKind.Inputs);
            }

            if (message.Contains("no output variables", StringComparison.Ordinal))
            {
                return new Target(TargetKind.Outputs);
            }

            return message.Contains("no rules", StringComparison.Ordinal) ? new Target(TargetKind.Rules) : Target.Model;
        }

        /// <summary>
        /// Replaces the reported item by a valid placeholder so the next read can find the next problem. Only problems of
        /// one item are replaced; a problem that involves several (the system kind, operators) ends the search.
        /// </summary>
        private static bool Neutralize(ModelDocument document, DraftPlan plan, Target target)
        {
            switch (target.Kind)
            {
                case TargetKind.Term:
                    var variable = document.FindVariable(target.Id);
                    var term = variable?.FindTerm(target.TermId);
                    if (term == null)
                    {
                        return false;
                    }

                    var inputCount = document.inputs.Count;
                    var valid = TermCatalog.TryCreate(term.type, term.parameters, inputCount) != null;
                    var misplaced = document.IsInput(variable.id) && TermCatalog.IsSugeno(term.type);
                    if (valid && !misplaced)
                    {
                        return false;
                    }

                    // A placeholder of the same family keeps the system kind the reader infers from the terms.
                    plan.Terms[term.id] = misplaced || !(TermCatalog.IsSugeno(term.type) || TermCatalog.IsMonotonicType(term.type))
                        ? "Triangle 0 0.5 1"
                        : term.type == "Constant" ? "Constant 0.5"
                        : term.type == "Linear" ? "Linear " + string.Join(" ", Enumerable.Repeat("0", inputCount + 1))
                        : "Ramp 0 1";
                    return true;
                case TargetKind.Variable when target.Field == Field.Range:
                    var ranged = document.FindVariable(target.Id);
                    if (ranged == null || plan.Ranges.Contains(ranged.id))
                    {
                        return false;
                    }

                    plan.Ranges.Add(ranged.id);
                    return true;
                case TargetKind.Rule:
                    var input = document.inputs.FirstOrDefault(v => v.terms.Count > 0);
                    var output = document.outputs.FirstOrDefault(v => v.terms.Count > 0);
                    if (input == null || output == null || !document.rules.Exists(r => r.id == target.Id))
                    {
                        return false;
                    }

                    plan.Rules[target.Id] = $"if {plan.NameOf(input)} is {plan.NameOf(input.terms[0])} then {plan.NameOf(output)} is {plan.NameOf(output.terms[0])}";
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Sorts problems in the order the document shows them: settings, inputs, outputs (with their terms), rules.</summary>
        private static List<Problem> Order(ModelDocument document, List<Problem> problems)
        {
            var order = new Dictionary<int, int>();
            var position = 0;
            foreach (var variable in document.AllVariables())
            {
                order[variable.id] = position++;
                foreach (var term in variable.terms)
                {
                    order[term.id] = position++;
                }
            }

            foreach (var rule in document.rules)
            {
                order[rule.id] = position++;
            }

            int Rank(Problem problem)
            {
                var target = problem.Target;
                switch (target.Kind)
                {
                    case TargetKind.Model:
                    case TargetKind.Settings:
                        return -3;
                    case TargetKind.Inputs:
                        return -2;
                    case TargetKind.Outputs:
                        return -1;
                    case TargetKind.Rules:
                        return position;
                    case TargetKind.Term:
                        return order.TryGetValue(target.TermId, out var termRank) ? termRank : position;
                    default:
                        return order.TryGetValue(target.Id, out var rank) ? rank : position;
                }
            }

            return problems.Select((p, i) => (p, i)).OrderBy(x => Rank(x.p)).ThenBy(x => x.i).Select(x => x.p).ToList();
        }
    }
}
