using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>Builders for the editor's standard pieces: labelled field rows, pop-ups, icon buttons, messages, fonts.</summary>
    internal static class Ui
    {
        private const string StyleSheetPath = "Packages/net.qorion.lotfi/Editor/ModelEditor/ModelEditor.uss";
        private static Font _monospace;
        private static bool _monospaceSearched;

        /// <summary>The editor's style sheet.</summary>
        public static StyleSheet StyleSheet
        {
            get
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath);
                if (sheet == null)
                {
                    // The package can also live in Assets (a copy) or under another folder name.
                    var guid = AssetDatabase.FindAssets("ModelEditor t:StyleSheet").FirstOrDefault(g => AssetDatabase.GUIDToAssetPath(g).EndsWith("/ModelEditor/ModelEditor.uss", StringComparison.Ordinal));
                    sheet = guid == null ? null : AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guid));
                }

                return sheet;
            }
        }

        /// <summary>A monospace font of the editor or the system, or <c>null</c>.</summary>
        public static Font Monospace
        {
            get
            {
                if (!_monospaceSearched)
                {
                    _monospaceSearched = true;
                    _monospace = EditorGUIUtility.Load("Fonts/RobotoMono/RobotoMono-Regular.ttf") as Font;
                    if (_monospace == null)
                    {
                        _monospace = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Menlo", "DejaVu Sans Mono", "Courier New" }, 12);
                    }
                }

                return _monospace;
            }
        }

        /// <summary>Sets the monospace font on an element and the text elements inside it.</summary>
        public static T Mono<T>(T element)
            where T : VisualElement
        {
            var font = Monospace;
            if (font == null)
            {
                return element;
            }

            void Apply(VisualElement target)
            {
                target.style.unityFont = font;
#if UNITY_2021_2_OR_NEWER
                // The editor theme sets a font definition, which takes precedence over a font.
                target.style.unityFontDefinition = FontDefinition.FromFont(font);
#endif
            }

            Apply(element);
            element.Query<TextElement>().ForEach(Apply);
            return element;
        }

        /// <summary>
        /// Text in which runs of spaces survive layout: the parser's caret display must line up under the rule text in
        /// every Unity version, so its spaces become non-breaking spaces.
        /// </summary>
        public static string KeepSpaces(string text) => text.Replace(' ', '\u00A0');

        /// <summary>A vertical scroll view without a horizontal scroller (the columns lay their content out to their width).</summary>
        public static ScrollView VerticalScroll()
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            return scroll;
        }

        /// <summary>A row with a label on the left and its fields on the right, aligned with the other rows.</summary>
        public static VisualElement FieldRow(string label, params VisualElement[] fields)
        {
            var row = new VisualElement().WithClass("lotfi-field-row");
            row.Add(new Label(label).WithClass("lotfi-field-row__label"));
            var container = new VisualElement().WithClass("lotfi-field-row__fields");
            foreach (var field in fields)
            {
                container.Add(field);
            }

            row.Add(container);
            return row;
        }

        /// <summary>A text field for names, committed on Enter or when it loses focus.</summary>
        public static TextField NameField(Action<string> committed)
        {
            var field = new TextField { isDelayed = true }.WithClass("lotfi-text");
            field.RegisterValueChangedCallback(evt =>
            {
                evt.StopPropagation();
                committed(evt.newValue);
            });
            return field;
        }

        /// <summary>A pop-up of strings; <paramref name="format"/> shows each choice.</summary>
        public static PopupField<string> Popup(IReadOnlyList<string> choices, string value, Action<string> changed, Func<string, string> format = null)
        {
            var list = choices.ToList();
            if (!list.Contains(value))
            {
                list.Add(value);
            }

            var popup = format == null
                ? new PopupField<string>(list, value)
                : new PopupField<string>(list, value, format, format);
            popup.AddToClassList("lotfi-popup");
            popup.RegisterValueChangedCallback(evt =>
            {
                evt.StopPropagation();
                changed(evt.newValue);
            });
            return popup;
        }

        /// <summary>A borderless button showing an editor icon.</summary>
        public static Button IconButton(string icon, string tooltip, Action clicked)
        {
            var button = new Button(clicked) { tooltip = tooltip }.WithClass("lotfi-icon-button");
            var texture = Icon(icon);
            if (texture != null)
            {
                button.style.backgroundImage = texture;
            }
            else
            {
                button.text = icon == "Toolbar Plus" ? "+" : "\u00D7";
            }

            return button;
        }

        /// <summary>An editor icon by name (the dark-skin variant when the editor uses it), or <c>null</c>.</summary>
        public static Texture2D Icon(string name)
        {
            if (EditorGUIUtility.isProSkin)
            {
                var dark = EditorGUIUtility.FindTexture("d_" + name);
                if (dark != null)
                {
                    return dark;
                }
            }

            return EditorGUIUtility.FindTexture(name);
        }

        /// <summary>The console's error icon, for problem marks.</summary>
        public static Texture2D ErrorIcon => Icon("console.erroricon.sml");

        /// <summary>A small error mark.</summary>
        public static VisualElement ProblemMark(string tooltip)
        {
            var mark = new VisualElement { tooltip = tooltip }.WithClass("lotfi-problem-mark");
            var icon = ErrorIcon;
            if (icon != null)
            {
                mark.style.backgroundImage = icon;
            }

            return mark;
        }

        /// <summary>A problem message under a field: the library's words, the caret display of a rule in monospace.</summary>
        public static Label Message(Problem problem)
        {
            var label = new Label().WithClass("lotfi-message");
            if (problem.Message.Contains('\n'))
            {
                label.text = KeepSpaces(problem.Message.Replace("\r", string.Empty));
                Mono(label);
            }
            else
            {
                label.text = problem.Message;
            }

            return label;
        }

        /// <summary>Shows the problems at one place: a red outline on the field and the messages below it.</summary>
        public static void ShowProblems(VisualElement field, VisualElement messages, IEnumerable<Problem> problems)
        {
            var list = problems.ToList();
            field?.EnableInClassList("lotfi-field--error", list.Count > 0);
            if (messages == null)
            {
                return;
            }

            messages.Clear();
            foreach (var problem in list)
            {
                messages.Add(Message(problem));
            }

            messages.style.display = list.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>A line swatch in a series colour and dash pattern: the colour marker of a term.</summary>
        public static VisualElement Swatch(int index)
        {
            var swatch = new VisualElement().WithClass("lotfi-swatch");
            swatch.generateVisualContent += context =>
            {
                var colors = PlotColors.Current;
                var (dash, gap) = PlotColors.Pattern(index);
                var rect = swatch.contentRect;
                var y = rect.height / 2f;
                new PlotPainter(context).Polyline(new[] { new Vector2(0f, y), new Vector2(rect.width, y) }, 2.5f, colors.Series(index), dash * 1.5f, gap * 1.5f);
            };
            return swatch;
        }

        /// <summary>Whether a text field (or anything inside one) has the keyboard focus.</summary>
        public static bool IsTyping(VisualElement root)
        {
            var focused = root.panel?.focusController?.focusedElement as VisualElement;
            for (var element = focused; element != null; element = element.parent)
            {
                if (element is TextField)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
