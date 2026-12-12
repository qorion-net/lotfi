using System.Text;
using Lotfi.IO;
using Lotfi.Tests.Support;

namespace Lotfi.Tests.IO;

public sealed class FileShortcutTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "lotfi-io-tests-" + Guid.NewGuid().ToString("N"));

    public FileShortcutTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("model.fll")]
    [InlineData("model.FLL")]
    [InlineData("model.fis")]
    [InlineData("Model.Fis")]
    public void Save_and_Load_choose_the_format_by_extension(string file)
    {
        var path = Path.Combine(_folder, file);
        var system = Systems.Tipper(Integration.Midpoint(100));
        system.Save(path);

        var text = File.ReadAllText(path);
        Assert.Equal(file.EndsWith("fll", StringComparison.OrdinalIgnoreCase) ? system.ToFll() : system.ToFis(), text);
        var bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "no byte-order mark");

        var loaded = FuzzySystem.Load(path);
        ModelAssert.SameDefinition(system, loaded);
        ModelAssert.SameEvaluation(system, loaded);
    }

    [Fact]
    public void The_shortcuts_match_the_format_classes()
    {
        var system = Systems.Tipper();
        Assert.Equal(FllFormat.Write(system), system.ToFll());
        Assert.Equal(FisFormat.Write(system), system.ToFis());
        Assert.Equal(FllFormat.Write(system, new FllWriteOptions { Indent = "\t" }), system.ToFll(new FllWriteOptions { Indent = "\t" }));
        Assert.Equal(FisFormat.Write(system, new FisWriteOptions { NewLine = "\r\n" }), system.ToFis(new FisWriteOptions { NewLine = "\r\n" }));
        ModelAssert.SameDefinition(system, FuzzySystem.FromFll(system.ToFll()));
        ModelAssert.SameDefinition(system, FuzzySystem.FromFis(system.ToFis()));

        var exact = new FisReadOptions { Integration = Integration.Exact };
        Assert.Equal(Integration.Exact, FuzzySystem.FromFis(system.ToFis(), exact).Outputs[0].Defuzzifier.Integration);
        Assert.Equal(Integration.Exact, FuzzySystem.FromFll(system.ToFll(), new FllReadOptions { Integration = Integration.Exact }).Outputs[0].Defuzzifier.Integration);
    }

    [Fact]
    public void Load_reads_files_with_a_byte_order_mark()
    {
        var path = Path.Combine(_folder, "bom.fll");
        File.WriteAllText(path, Systems.Rich().ToFll(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        ModelAssert.SameDefinition(Systems.Rich(), FuzzySystem.Load(path));
    }

    [Fact]
    public void Load_errors_name_the_file_and_the_line()
    {
        var path = Path.Combine(_folder, "broken.fll");
        File.WriteAllText(path, "InputVariable: x\n  range: 0 1\n  term: t Triangel 0 0.5 1\n");
        var error = Assert.Throws<FuzzyFormatException>(() => FuzzySystem.Load(path));
        Assert.Equal(3, error.Line);
        Assert.StartsWith($"{path}: Line 3: term 't': unknown term type 'Triangel'", error.Message, StringComparison.Ordinal);
        Assert.IsType<FuzzyFormatException>(error.InnerException);
    }

    [Fact]
    public void Unknown_extensions_are_rejected()
    {
        var path = Path.Combine(_folder, "model.txt");
        var load = Assert.Throws<ArgumentException>(() => FuzzySystem.Load(path));
        Assert.Equal("path", load.ParamName);
        Assert.Contains("use .fll (FuzzyLite) or .fis (MATLAB)", load.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Systems.Tipper().Save(path));
        Assert.Throws<ArgumentException>(() => Systems.Tipper().Save(Path.Combine(_folder, "no-extension")));
        Assert.False(File.Exists(path));
        Assert.Throws<ArgumentNullException>(() => FuzzySystem.Load(null!));
    }

    [Fact]
    public void Missing_files_raise_the_usual_IO_exception() =>
        Assert.Throws<FileNotFoundException>(() => FuzzySystem.Load(Path.Combine(_folder, "missing.fis")));

    [Fact]
    public void Null_arguments_are_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => FllFormat.Read(null!));
        Assert.Throws<ArgumentNullException>(() => FisFormat.Read(null!));
        Assert.Throws<ArgumentNullException>(() => FllFormat.Write(null!));
        Assert.Throws<ArgumentNullException>(() => FisFormat.Write(null!));
    }

    [Fact]
    public void Saves_and_loads_under_a_culture_with_a_decimal_comma() =>
        ModelAssert.UnderPolishCulture(() =>
        {
            foreach (var file in new[] { "polish.fll", "polish.fis" })
            {
                var path = Path.Combine(_folder, file);
                var system = Systems.Tipper(Integration.Riemann(101));
                system.Save(path);
                Assert.DoesNotContain("0,5", File.ReadAllText(path), StringComparison.Ordinal);
                ModelAssert.SameEvaluation(system, FuzzySystem.Load(path));
            }
        });
}
