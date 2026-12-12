using System.IO;
using System.Linq;
using Lotfi.IO;
using Lotfi.Unity.Editor.ModelEditor;
using Lotfi.Unity.Tests;
using NUnit.Framework;
using UnityEditor;

namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>
    /// The session of an editor window with a real file: saving writes the library's text (keeping the file's line
    /// endings), announces once what it drops, refuses a model with problems, and reverting and undoing restore the
    /// document. The files live in <c>Assets/LotfiModelEditorTests</c> while a test runs.
    /// </summary>
    public sealed class SessionTests
    {
        private const string Folder = "Assets/LotfiModelEditorTests";
        private ModelSession _session;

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
            _session?.Close();
            _session = null;
            AssetDatabase.DeleteAsset(Folder);
        }

        [Test]
        public void SavingWritesTheLibrarysTextWithTheFilesLineEndingsAndAsksOnceAboutComments()
        {
            var original = "# hand-written\r\n" + TestModels.TipperFll.Replace("\n", "\r\n");
            var path = Write("tipper.fll", original);
            _session = ModelSession.Open(path);
            var asked = 0;
            _session.ConfirmLosses = (file, losses) =>
            {
                asked++;
                Assert.That(losses, Is.EqualTo(new[] { "1 comment" }));
                return true;
            };
            var ids = Ids(_session.Document);
            _session.Edit("Change Weight", d => ModelEdits.SetRuleWeight(d, d.rules[1].id, 0.5));
            Assert.That(_session.IsDirty, Is.True);

            Assert.That(_session.Save(), Is.True);

            var expected = FuzzySystem.FromFll(TestModels.TipperFll.Replace("then tip is average\n", "then tip is average with 0.5\n")).ToFll(new FllWriteOptions { NewLine = "\r\n" });
            Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
            Assert.That(asked, Is.EqualTo(1));
            Assert.That(_session.IsDirty, Is.False);
            Assert.That(Ids(_session.Document), Is.EqualTo(ids), "selections stay valid");
            Assert.That(_session.Losses, Is.Empty, "the saved file has nothing more to drop");

            _session.Edit("Change Weight", d => ModelEdits.SetRuleWeight(d, d.rules[1].id, 0.25));
            Assert.That(_session.Save(), Is.True);
            Assert.That(asked, Is.EqualTo(1), "asked before the first save only");
        }

        [Test]
        public void DecliningTheAnnouncementWritesNothing()
        {
            var original = "# hand-written\n" + TestModels.TipperFll;
            var path = Write("tipper.fll", original);
            _session = ModelSession.Open(path);
            _session.ConfirmLosses = (file, losses) => false;
            _session.Edit("Change Weight", d => ModelEdits.SetRuleWeight(d, d.rules[1].id, 0.5));

            Assert.That(_session.Save(), Is.False);
            Assert.That(File.ReadAllText(path), Is.EqualTo(original));
            Assert.That(_session.IsDirty, Is.True);
        }

        [Test]
        public void AModelWithAProblemIsNotWritten()
        {
            var path = Write("tipper.fll", TestModels.TipperFll);
            _session = ModelSession.Open(path);
            _session.ConfirmLosses = (file, losses) => true;
            _session.Edit("Edit Rule", d => ModelEdits.SetRuleText(d, d.rules[0].id, "if service is pour then tip is cheap"));

            Assert.That(_session.Save(), Is.False);
            Assert.That(File.ReadAllText(path), Is.EqualTo(TestModels.TipperFll));
        }

        [Test]
        public void RevertRestoresTheFileAndKeepsIdsUnique()
        {
            var path = Write("tipper.fll", TestModels.TipperFll);
            _session = ModelSession.Open(path);
            var key = _session.Document.ContentKey();
            var tipId = _session.Document.outputs[0].id;
            _session.Edit("Remove Term", d => ModelEdits.RemoveTerm(d, d.outputs[0].terms[1].id));
            _session.Edit("Add Rule", d => ModelEdits.AddRule(d, 0));
            _session.Edit("Add Input", d => ModelEdits.AddVariable(d, input: true));

            _session.Revert();

            Assert.That(_session.Document.ContentKey(), Is.EqualTo(key));
            Assert.That(_session.IsDirty, Is.False);
            Assert.That(Ids(_session.Document), Is.Unique);
            Assert.That(_session.Document.outputs[0].id, Is.EqualTo(tipId), "a variable with the same name keeps its id");
        }

        [Test]
        public void UndoRestoresTheDocument()
        {
            var path = Write("tipper.fll", TestModels.TipperFll);
            _session = ModelSession.Open(path);
            var key = _session.Document.ContentKey();
            Undo.IncrementCurrentGroup();
            _session.Edit("Rename Variable", d => ModelEdits.RenameVariable(d, d.inputs[0].id, "staff"));
            Assume.That(_session.Document.rules[0].text, Does.Contain("staff"));

            Undo.PerformUndo();
            _session.OnUndoRedo();

            Assert.That(_session.Document.ContentKey(), Is.EqualTo(key));
            Assert.That(_session.IsDirty, Is.False);
        }

        [Test]
        public void AMatlabFileIsReadOnlyAndSavesAsFll()
        {
            var path = Write("tipper.fis", TestModels.TipperFis);
            _session = ModelSession.Open(path);
            _session.ConfirmLosses = (file, losses) => true;
            var key = _session.Document.ContentKey();

            _session.Edit("Rename", d => ModelEdits.RenameVariable(d, d.inputs[0].id, "quality"));
            Assert.That(_session.Document.ContentKey(), Is.EqualTo(key), "edits are ignored");
            Assert.That(_session.Save(), Is.False);

            var copy = Folder + "/tipper.fll";
            Assert.That(_session.SaveAs(copy), Is.True);
            Assert.That(File.ReadAllText(copy), Is.EqualTo(FuzzySystem.FromFis(TestModels.TipperFis).ToFll()));
            Assert.That(_session.IsReadOnly, Is.False, "the session continues with the .fll file");
            Assert.That(AssetDatabase.LoadAssetAtPath<FuzzySystemAsset>(copy).IsValid, Is.True);
        }

        private static string Write(string fileName, string text)
        {
            var path = Folder + "/" + fileName;
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        private static int[] Ids(ModelDocument document) =>
            document.AllVariables().Select(v => v.id)
                .Concat(document.AllVariables().SelectMany(v => v.terms).Select(t => t.id))
                .Concat(document.rules.Select(r => r.id))
                .ToArray();
    }
}
