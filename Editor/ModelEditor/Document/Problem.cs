using System;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>What part of a document a problem or a selection refers to.</summary>
    internal enum TargetKind
    {
        /// <summary>The model as a whole.</summary>
        Model,

        /// <summary>The Settings page (with <see cref="Field"/> naming the setting).</summary>
        Settings,

        /// <summary>The list of inputs.</summary>
        Inputs,

        /// <summary>The list of outputs.</summary>
        Outputs,

        /// <summary>The Rules page.</summary>
        Rules,

        /// <summary>A variable.</summary>
        Variable,

        /// <summary>A term of a variable.</summary>
        Term,

        /// <summary>A rule.</summary>
        Rule,
    }

    /// <summary>The field of a target.</summary>
    internal enum Field
    {
        None,
        Name,
        Range,
        OutOfRange,
        LockRange,
        Defuzzifier,
        Default,
        Aggregation,
        Integration,
        Conjunction,
        Disjunction,
        Implication,
        Type,
        Parameters,
        Text,
        Weight,
    }

    /// <summary>A place in a document: a page, an item, or a field of an item.</summary>
    internal readonly struct Target : IEquatable<Target>
    {
        public Target(TargetKind kind, int id = 0, int termId = 0, Field field = Field.None)
        {
            Kind = kind;
            Id = id;
            TermId = termId;
            Field = field;
        }

        /// <summary>What the target is.</summary>
        public TargetKind Kind { get; }

        /// <summary>The variable id (variables and terms) or rule id.</summary>
        public int Id { get; }

        /// <summary>The term id of a term target.</summary>
        public int TermId { get; }

        /// <summary>The field, or <see cref="Field.None"/> for the whole item.</summary>
        public Field Field { get; }

        public static Target Model => new Target(TargetKind.Model);

        public static Target Setting(Field field) => new Target(TargetKind.Settings, field: field);

        public static Target Variable(int id, Field field = Field.None) => new Target(TargetKind.Variable, id, field: field);

        public static Target Term(int variableId, int termId, Field field = Field.None) => new Target(TargetKind.Term, variableId, termId, field);

        public static Target Rule(int id, Field field = Field.Text) => new Target(TargetKind.Rule, id, field: field);

        public bool Equals(Target other) => Kind == other.Kind && Id == other.Id && TermId == other.TermId && Field == other.Field;

        public override bool Equals(object obj) => obj is Target other && Equals(other);

        public override int GetHashCode() => ((((int)Kind * 397) ^ Id) * 397 ^ TermId) * 31 ^ (int)Field;

        public override string ToString() => $"{Kind} {Id}/{TermId} {Field}";
    }

    /// <summary>A problem the library found, at the item and field that caused it, in the library's own words.</summary>
    internal sealed class Problem
    {
        public Problem(Target target, string message, int column = 0)
        {
            Target = target;
            Message = message;
            Column = column;
        }

        /// <summary>Where the problem is.</summary>
        public Target Target { get; }

        /// <summary>The library's message (for a rule, with the parser's caret display).</summary>
        public string Message { get; }

        /// <summary>For a rule, the 1-based column in its text that the parser points at; otherwise 0.</summary>
        public int Column { get; }

        /// <summary>The first line of the message.</summary>
        public string Summary
        {
            get
            {
                var newline = Message.IndexOf('\n');
                return newline < 0 ? Message : Message.Substring(0, newline).TrimEnd('\r');
            }
        }

        public override string ToString() => $"{Target}: {Message}";
    }
}
