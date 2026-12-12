using System.Globalization;
using System.Text;
using Lotfi.DocGen;

// Regenerates every documentation figure, deterministically.
//
//   dotnet run --project tools/Lotfi.DocGen [-- --out <directory>]
//
// The default output directory is docs/images of the repository (found by walking up to Lotfi.slnx).

var output = ParseOutput(args) ?? Path.Combine(FindRepositoryRoot(), "docs", "images");
Directory.CreateDirectory(output);

var figures = new (string Name, Func<Theme, List<string>, string> Render)[]
{
    ("exact-vs-sampled", ExactVsSampledFigure.Render),
    ("inference", InferenceFigure.Render),
    ("tipper-variables", VariablesFigure.Render),
    ("membership-gallery", GalleryFigure.Render),
    ("response-surface", ContourFigure.Render),
};

var problems = new List<string>();
var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
foreach (var (name, render) in figures)
{
    foreach (var theme in Theme.All)
    {
        var path = Path.Combine(output, $"{name}-{theme.Name}.svg");
        var text = render(theme, theme == Theme.Light ? problems : []);
        File.WriteAllText(path, text, utf8);
        Console.WriteLine($"{Path.GetRelativePath(Directory.GetCurrentDirectory(), path)}  {(text.Length / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KiB");
    }
}

Console.WriteLine();
Console.WriteLine(ExactVsSampledFigure.Summary());

if (problems.Count > 0)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine("Layout problems (sans-serif measured with Arial's advance widths, monospace at 0.61 em):");
    foreach (var problem in problems)
    {
        Console.Error.WriteLine("  " + problem);
    }

    return 1;
}

return 0;

static string? ParseOutput(string[] arguments)
{
    for (var i = 0; i < arguments.Length - 1; i++)
    {
        if (arguments[i] == "--out")
        {
            return Path.GetFullPath(arguments[i + 1]);
        }
    }

    return null;
}

static string FindRepositoryRoot()
{
    for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
    {
        if (File.Exists(Path.Combine(directory.FullName, "Lotfi.slnx")))
        {
            return directory.FullName;
        }
    }

    throw new InvalidOperationException("Lotfi.slnx not found above the current directory; run from inside the repository or pass --out <directory>.");
}
