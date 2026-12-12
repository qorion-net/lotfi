using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Lotfi.Unity.Editor.ModelEditor;
using Lotfi.Unity.Tests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.TestTools;
using UnityEngine.UIElements.TestFramework;

namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>
    /// The model editor's view in an off-screen editor panel (no window): opening a model, selecting a variable, adding
    /// a term, dragging a handle, typing a broken rule and fixing it, saving, the keyboard, the error page, a new model
    /// and a read-only MATLAB model. The files live in <c>Assets/LotfiModelEditorTests</c> while a test runs.
    /// </summary>
    public sealed class ModelEditorUITests : UITestFixture
    {
        private const string Folder = "Assets/LotfiModelEditorTests";
        private ModelSession _session;
        private ModelEditorView _view;
        private Host _host;

        [SetUp]
        public void CreateFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets", "LotfiModelEditorTests");
            }
        }

        [TearDown]
        public void Clean()
        {
            _view?.RemoveFromHierarchy();
            _session?.Close();
            _session = null;
            _view = null;
            AssetDatabase.DeleteAsset(Folder);
        }

        [Test]
        public void TheEditorShowsTheModelAndTriesIt()
        {
            Open("tipper.fll", TestModels.TipperFll);
            var document = _view.Document;

            Assert.That(document.AllVariables().Select(v => _view.Outline.RowOf(v.id)), Has.All.Not.Null);
            Assert.That(_view.Outline.RulesRow.Q<Label>().text, Is.EqualTo("Rules (3)"));
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));
            Assert.That(_view.SaveButton.enabledSelf, Is.False, "nothing to save");
            var expected = FuzzySystem.FromFll(TestModels.TipperFll).Evaluate(5.0, 5.0)[0];
            Assert.That(_view.TryIt.OutputValue(0).text, Is.EqualTo("= " + OutputPlot.Short(expected)), "Try it starts in the middle of the ranges");
        }

        [Test]
        public void SelectingAVariableShowsItsPage()
        {
            Open("tipper.fll", TestModels.TipperFll);
            var tip = _view.Document.outputs[0];

            simulate.Click(_view.Outline.RowOf(tip.id));
            Update();

            Assert.That(_view.Selection.kind, Is.EqualTo(SelectionKind.Variable));
            Assert.That(_view.Selection.variableId, Is.EqualTo(tip.id));
            Assert.That(_view.VariablePage.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(_view.VariablePage.NameField.value, Is.EqualTo("tip"));
        }

        [Test]
        public void AddTermPutsATriangleInTheWidestGapAndSelectsIt()
        {
            Open("tipper.fll", TestModels.TipperFll);
            var tip = _view.Document.outputs[0];
            simulate.Click(_view.Outline.RowOf(tip.id));
            Update();

            simulate.Click(_view.VariablePage.AddTermButton);
            Update();

            var added = tip.terms.Last();
            Assert.That(tip.terms, Has.Count.EqualTo(4));
            Assert.That(added.type, Is.EqualTo("Triangle"));
            Assert.That(added.parameters, Is.EqualTo(new[] { 5.0, 10, 15 }));
            Assert.That(_view.Selection.termId, Is.EqualTo(added.id));
            Assert.That(_view.VariablePage.TermNameField(added.id).value, Is.EqualTo(added.name));
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));
            Assert.That(_view.SaveButton.enabledSelf, Is.True);
        }

        [Test]
        public void DraggingAHandleMovesTheParameterAndUndoesInOneStep()
        {
            Open("tipper.fll", TestModels.TipperFll);
            var tip = _view.Document.outputs[0];
            var cheap = tip.terms[0];
            _view.Select(ModelSelection.Variable(tip.id, cheap.id));
            Update();
            var plot = _view.VariablePage.Plot;

            simulate.DragAndDrop(plot.LocalToWorld(plot.PositionOf(5, 1)), plot.LocalToWorld(plot.PositionOf(8, 1)));
            Update();

            cheap = _view.Document.outputs[0].terms[0];
            Assert.That(cheap.parameters[1], Is.EqualTo(8.0).Within(0.1), "b follows the pointer");
            Assert.That(cheap.parameters[0], Is.EqualTo(0.0));
            Assert.That(cheap.parameters[2], Is.EqualTo(10.0));
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));

            Undo.PerformUndo();
            _session.OnUndoRedo();
            Update();

            Assert.That(_view.Document.outputs[0].terms[0].parameters, Is.EqualTo(new[] { 0.0, 5, 10 }), "the whole drag is one undo step");
        }

        [Test]
        public void ABrokenRuleShowsTheParsersMessageAndSavingWaitsForTheFix()
        {
            var path = Open("tipper.fll", TestModels.TipperFll);
            var rules = _view.Document.rules;
            simulate.Click(_view.Outline.RulesRow);
            Update();
            _view.RulesPage.TextField(rules[1].id).value = "if service is good then tip is average with 0.5";
            Update();

            var third = _view.RulesPage.TextField(rules[2].id);
            third.value = "if service is excelent or food is delicious then tip is generous";
            Update();

            var message = _view.RulesPage.MessagesOf(rules[2].id).Q<Label>();
            Assert.That(message, Is.Not.Null);
            Assert.That(message.text.Replace('\u00A0', ' '), Does.StartWith("Rule 3, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?"));
            Assert.That(_view.Status.text, Is.EqualTo("1 problem"));
            Assert.That(_view.SaveButton.enabledSelf, Is.False, "a model with a problem cannot be saved");
            Assert.That(_host.Save(), Is.False);

            third.value = "if service is excellent or food is delicious then tip is generous";
            Update();
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));
            Assert.That(_view.SaveButton.enabledSelf, Is.True);

            simulate.Click(_view.SaveButton);
            Update();

            var saved = File.ReadAllText(path);
            var expected = FuzzySystem.FromFll(TestModels.TipperFll.Replace("then tip is average\n", "then tip is average with 0.5\n")).ToFll();
            Assert.That(saved, Is.EqualTo(expected), "the library's text of the edited model");
            Assert.That(_session.IsDirty, Is.False);
            Assert.That(_view.SaveButton.enabledSelf, Is.False);
            Assert.That(AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path).System.Rules[1].Weight, Is.EqualTo(0.5), "the asset was reimported");
        }

        [Test]
        public void DeleteRemovesTheSelectedTermAndRule()
        {
            Open("tipper.fll", TestModels.TipperFll);
            var tip = _view.Document.outputs[0];
            _view.Select(ModelSelection.Variable(tip.id, tip.terms[1].id));
            Update();

            _view.Focus();
            simulate.KeyPress(KeyCode.Delete);
            Update();

            Assert.That(_view.Document.outputs[0].terms.Select(t => t.name), Is.EqualTo(new[] { "cheap", "generous" }));
            Assert.That(_view.Status.text, Is.EqualTo("1 problem"), "the rule that used the term reports it");

            var rule = _view.Document.rules[1];
            _view.Select(ModelSelection.Rules(rule.id));
            Update();
            _view.Focus();
            simulate.KeyPress(KeyCode.Delete);
            Update();

            Assert.That(_view.Document.rules, Has.Count.EqualTo(2));
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));
        }

        [Test]
        public void EnterInTheLastRuleAddsARow()
        {
            Open("tipper.fll", TestModels.TipperFll);
            _view.Select(ModelSelection.Rules());
            Update();
            var last = _view.RulesPage.TextField(_view.Document.rules[2].id);

            last.Focus();
            simulate.ReturnKeyPress();
            Update();

            Assert.That(_view.Document.rules, Has.Count.EqualTo(4));
            Assert.That(_view.Document.rules[3].text, Is.Empty);
            Assert.That(_view.Selection.ruleId, Is.EqualTo(_view.Document.rules[3].id));
        }

        [Test]
        public void F2RenamesAVariableInTheOutlineAndTheRulesFollow()
        {
            Open("tipper.fll", TestModels.TipperFll);
            var service = _view.Document.inputs[0];
            simulate.Click(_view.Outline.RowOf(service.id));
            Update();

            simulate.KeyPress(KeyCode.F2);
            Update();
            var field = _view.Outline.RowOf(service.id).Q<TextField>();
            Assert.That(field, Is.Not.Null, "the row turned into a text field");
            field.value = "staff";
            simulate.ReturnKeyPress();
            Update();

            Assert.That(_view.Document.inputs[0].name, Is.EqualTo("staff"));
            Assert.That(_view.Document.rules.Select(r => r.text), Has.All.Contains("staff is"));
            Assert.That(_view.Outline.RowOf(service.id).Q<TextField>(), Is.Null, "back to a label");
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));
        }

        [Test]
        public void SettingsSetTheOperatorsOfTheModel()
        {
            Open("tipper.fll", TestModels.TipperFll);
            simulate.Click(_view.Outline.SettingsRow);
            Update();

            var popups = _view.SettingsPage.Query<PopupField<string>>().ToList();
            popups[3].value = "AlgebraicSum";
            Update();

            Assert.That(_view.Document.outputs.Select(o => o.aggregation), Has.All.EqualTo("AlgebraicSum"));
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));
        }

        [Test]
        public void AFileThatDoesNotParseOpensAsAnErrorPage()
        {
            // The importer reports the file in the Console too.
            LogAssert.Expect(LogType.Error, new Regex(@"Lotfi could not compile the fuzzy model .*typo\.fll"));
            Open("typo.fll", TestModels.TipperFllWithTypo);

            var labels = _view.Query<Label>().ToList().Select(l => l.text.Replace('\u00A0', ' ')).ToList();
            Assert.That(labels, Has.Some.StartsWith("Line 34, column "));
            Assert.That(labels, Has.Some.Contains("unknown term"));
            Assert.That(_view.Status.text, Is.EqualTo("Does not parse"));
            Assert.That(_view.Outline.parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "the page replaces the columns");
        }

        [Test]
        public void ANewModelOpensValid()
        {
            var path = Folder + "/Guard.fll";
            ModelEditorWindow.CreateModelFile(path);

            OpenPath(path);

            Assert.That(_view.Status.text, Is.EqualTo("Valid"));
            Assert.That(_view.Document.name, Is.EqualTo("Guard"));
            Assert.That(_view.Document.AllVariables().Select(v => v.name), Is.EqualTo(new[] { "input", "output" }));
            Assert.That(AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(path).IsValid, Is.True);
        }

        [Test]
        public void AMatlabModelOpensReadOnly()
        {
            Open("tipper.fis", TestModels.TipperFis);
            _view.Select(ModelSelection.Variable(_view.Document.inputs[0].id));
            Update();

            Assert.That(_view.SaveButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(_view.VariablePage.NameField.enabledSelf, Is.False);
            Assert.That(_view.Query<HelpBox>().ToList().Select(h => h.text), Has.Some.Contains("read-only"));
            Assert.That(_view.Status.text, Is.EqualTo("Valid"));

            _view.Edit("Rename", d => ModelEdits.RenameVariable(d, d.inputs[0].id, "quality"));
            Assert.That(_view.Document.inputs[0].name, Is.EqualTo("service"), "edits are ignored");
        }

        [Test]
        public void PointerMovesDoNoWorkBeyondTheHoveredHandle()
        {
            var sample = Path.Combine(UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(ModelEditorView).Assembly).resolvedPath, "Samples~", "NpcBrain", "Resources", "npc-brain.fll");
            Open("npc-brain.fll", File.ReadAllText(sample));
            simulate.needsRendering = true;
            var aggression = _view.Document.outputs[0];
            var cautious = aggression.terms[1];
            _view.Select(ModelSelection.Variable(aggression.id, cautious.id));
            Update();

            var plot = _view.VariablePage.Plot;
            var outputs = _view.TryIt.Query<OutputPlot>().ToList();
            var plotDraws = 0;
            var outputDraws = 0;
            plot.generateVisualContent += _ => plotDraws++;
            foreach (var output in outputs)
            {
                output.generateVisualContent += _ => outputDraws++;
            }

            plot.MarkDirtyRepaint();
            simulate.FrameUpdate();
            Assume.That(plotDraws, Is.EqualTo(1), "the panel draws, so the counts below mean something");

            var validations = 0;
            var changes = 0;
            _session.Validated += () => validations++;
            _session.DocumentChanged += () => changes++;
            var (refreshes, evaluations) = (_view.RefreshCount, _view.EvaluationCount);
            plotDraws = 0;

            // 200 moves with no button: over the outline, across the plot at membership 0.5 (no handle there), over the
            // terms table, over Try it.
            var left = plot.LocalToWorld(plot.PositionOf(0, 0.5));
            var right = plot.LocalToWorld(plot.PositionOf(100, 0.5));
            var points = Sweep(_view.Outline.worldBound, 50)
                .Concat(Sweep(Rect.MinMaxRect(left.x, left.y, right.x, right.y), 50))
                .Concat(Sweep(_view.VariablePage.TermNameField(cautious.id).parent.worldBound, 50))
                .Concat(Sweep(_view.TryIt.worldBound, 50))
                .ToList();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var point in points)
            {
                simulate.MouseMove(point);
                simulate.FrameUpdate();
            }

            clock.Stop();
            TestContext.WriteLine($"{points.Count} pointer moves: {clock.Elapsed.TotalMilliseconds / points.Count:0.000} ms each with the panel's update; plot drawn {plotDraws}×, output plots {outputDraws}×, validations {validations}, document changes {changes}, refreshes {_view.RefreshCount - refreshes}, evaluations {_view.EvaluationCount - evaluations}");
            Assert.That((validations, changes, _view.RefreshCount - refreshes, _view.EvaluationCount - evaluations), Is.EqualTo((0, 0, 0, 0)), "no validation, change, refresh or evaluation");
            Assert.That(plotDraws, Is.Zero, "no handle was hovered, so the plot is not drawn again");
            Assert.That(outputDraws, Is.Zero, "Try it's plots do not react to the pointer");

            // Over the centre handle of 'cautious' (50, 1) and away again: the plot is drawn once for each change.
            simulate.MouseMove(plot.LocalToWorld(plot.PositionOf(48, 0.9)));
            simulate.FrameUpdate();
            simulate.MouseMove(plot.LocalToWorld(plot.PositionOf(50, 1)));
            simulate.FrameUpdate();
            simulate.MouseMove(plot.LocalToWorld(plot.PositionOf(50.2, 1)));
            simulate.FrameUpdate();
            simulate.MouseMove(plot.LocalToWorld(plot.PositionOf(60, 0.5)));
            simulate.FrameUpdate();
            Assert.That(plotDraws, Is.EqualTo(2), "entering and leaving the handle");
        }

        private static Vector2[] Sweep(Rect area, int count) =>
            Enumerable.Range(0, count).Select(i => new Vector2(area.xMin + 2f + ((area.width - 4f) * i / (count - 1)), area.center.y + ((i % 7) - 3))).ToArray();

        private string Open(string fileName, string text)
        {
            var path = Folder + "/" + fileName;
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            OpenPath(path);
            return path;
        }

        private void OpenPath(string path)
        {
            _session = ModelSession.Open(path);
            _session.ConfirmLosses = (file, losses) => true;
            _host = new Host(this);
            _view = new ModelEditorView(_host);
            panelSize = new Vector2(1400, 800);
            rootVisualElement.Add(_view);
            _view.SetSession(_session);
            Update();
        }

        private void Update()
        {
            simulate.FrameUpdate();
            _view.ValidateNow();
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }

        /// <summary>The window's part, without a window.</summary>
        private sealed class Host : IModelEditorHost
        {
            private readonly ModelEditorUITests _test;

            public Host(ModelEditorUITests test) => _test = test;

            public ModelSelection Selection { get; set; }

            public bool Save()
            {
                _test._view.ValidateNow();
                return _test._session.Save();
            }

            public void Revert() => _test._session.Revert();

            public void SaveAsFll()
            {
            }

            public void OpenExternally(int line)
            {
            }

            public void ShowInProject()
            {
            }

            public void DocumentStateChanged()
            {
            }

            public void OpenModel(string assetPath)
            {
            }

            public void CreateModel()
            {
            }
        }
    }
}
