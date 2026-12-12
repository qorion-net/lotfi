using System;
using System.Globalization;
using System.Text;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Shown for a file that does not parse: the library's message, the line and column, the lines around it with a
    /// caret, and buttons to open the text externally or read it again.
    /// </summary>
    internal sealed class ErrorPage : VisualElement
    {
        private const int Context = 2;

        public ErrorPage(ModelSession session, IModelEditorHost host)
        {
            AddToClassList("lotfi-error-page");
            Add(new Label($"{session.FileName} cannot be opened").WithClass("lotfi-page__title"));
            Add(new Label("The file is not a valid model. Fix the text and the editor reads it again when it is saved.").WithClass("lotfi-empty"));
            var line = session.LoadErrorLine;
            var column = session.LoadErrorColumn;
            if (line > 0)
            {
                var location = column > 0
                    ? $"Line {line.ToString(CultureInfo.InvariantCulture)}, column {column.ToString(CultureInfo.InvariantCulture)}"
                    : $"Line {line.ToString(CultureInfo.InvariantCulture)}";
                Add(new Label(location).WithClass("lotfi-error-page__location"));
            }

            Add(new Label(Ui.KeepSpaces(session.LoadError ?? string.Empty)).WithClass("lotfi-message"));
            Ui.Mono(this.Q<Label>(className: "lotfi-message"));
            if (line > 0)
            {
                Add(Ui.Mono(new Label(Excerpt(session.FileText, line, column)).WithClass("lotfi-error-page__source")));
            }

            var buttons = new VisualElement().WithClass("lotfi-error-page__buttons");
            buttons.Add(new Button(() => host.OpenExternally(line)) { text = "Open in External Editor" });
            buttons.Add(new Button(host.Revert) { text = "Reload" });
            Add(buttons);
        }

        /// <summary>The lines around <paramref name="line"/>, numbered, with a caret under <paramref name="column"/>.</summary>
        public static string Excerpt(string text, int line, int column)
        {
            var lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var first = Math.Max(1, line - Context);
            var last = Math.Min(lines.Length, line + Context);
            var width = last.ToString(CultureInfo.InvariantCulture).Length;
            var excerpt = new StringBuilder();
            for (var n = first; n <= last; n++)
            {
                if (excerpt.Length > 0)
                {
                    excerpt.Append('\n');
                }

                excerpt.Append(n.ToString(CultureInfo.InvariantCulture).PadLeft(width)).Append(n == line ? " > " : "   ").Append(lines[n - 1].Replace('\t', ' '));
                if (n == line && column > 0)
                {
                    excerpt.Append('\n').Append(' ', width + 3 + column - 1).Append('^');
                }
            }

            return Ui.KeepSpaces(excerpt.ToString());
        }
    }
}
