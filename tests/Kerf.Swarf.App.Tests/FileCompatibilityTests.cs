using System.Globalization;
using System.Text.Json;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The promise (release-0.1.0.md, B2): a sheet saved by a release opens in every later one and gives the same results.
/// tests/files/&lt;release&gt;/ holds sheets that release saved, each example and a sheet for every operation as a new row
/// makes it, with each top-level row's result beside them (its kind and its measure: a volume, an area, a number, an
/// error's code). Each release adds its folder; none is ever changed, and a change that breaks one breaks the promise.
/// </summary>
public sealed class FileCompatibilityTests
{
    private const string Release = "0.1";

    private static string Folder(string release)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", release);
            if (Directory.Exists(Path.Combine(dir.FullName, "tests", "files")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    public static TheoryData<string> Saved()
    {
        var data = new TheoryData<string>();
        var root = Path.GetDirectoryName(Folder(Release))!;
        foreach (var file in Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Saved))]
    public async Task A_saved_sheet_opens_and_gives_the_same_results(string file)
    {
        var root = Path.GetDirectoryName(Folder(Release))!;
        var path = Path.Combine(root, file);
        var sheet = SheetFile.Read(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(Path.ChangeExtension(path, ".results.json"), TestContext.Current.CancellationToken))!;
        var actual = await Results(sheet);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        foreach (var (row, want) in expected)
        {
            Assert.True(Same(want, actual[row]), $"{file}, row {row}: saved {want}, now {actual[row]}");
        }
    }

    /// <summary>Writes this release's files: run by hand, once, when a release is made (never to change an older one).</summary>
    [Fact(Explicit = true)]
    public async Task Write_this_releases_files()
    {
        var folder = Folder(Release);
        Directory.CreateDirectory(Path.Combine(folder, "operations"));
        var examples = new (string Name, Sheet Sheet)[]
        {
            ("bracket", Examples.Bracket()), ("sketched-link", Examples.SketchedLink()), ("constrained-link", Examples.ConstrainedLink()),
            ("hole-plate", Examples.HolePlate()), ("spacer", Examples.Spacer()),
        };
        foreach (var (name, sheet) in examples)
        {
            await Save(Path.Combine(folder, name + ".swarf"), sheet);
        }

        var registry = Registry.Default;
        foreach (var op in registry.All)
        {
            var s = AppState.Empty;
            if (op.Parameters.FirstOrDefault(p => p.TakesAbove)?.Kind switch
                {
                    ValueKind.Part or ValueKind.Faces or ValueKind.Edges => "part.box",
                    ValueKind.Sketch => "sketch.rectangle",
                    ValueKind.Outline => "outline.line",
                    _ => null,
                } is { } first)
            {
                s = Commands.AddRow(s, registry, first);
            }

            s = Commands.AddRow(s, registry, op.Id);
            await Save(Path.Combine(folder, "operations", op.Id + ".swarf"), s.Sheet);
        }
    }

    private static async Task Save(string path, Sheet sheet)
    {
        await File.WriteAllTextAsync(path, SheetFile.Write(sheet));
        // Read back, as a maker's file is: the results are those of the file, not of the sheet in memory.
        var results = await Results(SheetFile.Read(await File.ReadAllTextAsync(path)));
        await File.WriteAllTextAsync(Path.ChangeExtension(path, ".results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Each top-level row's result, by its place from 1: its kind and its measure.</summary>
    private static async Task<Dictionary<string, string>> Results(Sheet sheet)
    {
        var values = await new Evaluator().Evaluate(sheet, TestContext.Current.CancellationToken);
        var results = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < sheet.Rows.Count; i++)
        {
            results[(i + 1).ToString(CultureInfo.InvariantCulture)] = values[sheet.Rows[i].Id] switch
            {
                PartValue p => $"solid {Number(p.Part.Volume)}",
                SketchValue k => $"sketch {Number(k.Sketch.Area)}",
                NumberValue n => $"number {Number(n.Number)} {n.Dimension}",
                ErrorValue e => $"error {e.Code}",
                var v => v.Kind.ToString(),
            };
        }

        return results;
    }

    private static string Number(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The same kind and, for a measure, the same to a millionth (a newer Kerf may differ in the last bits).</summary>
    private static bool Same(string saved, string now)
    {
        var (a, b) = (saved.Split(' '), now.Split(' '));
        if (a.Length != b.Length || a[0] != b[0])
        {
            return false;
        }

        if (a[0] is "solid" or "sketch" or "number")
        {
            var (x, y) = (double.Parse(a[1], CultureInfo.InvariantCulture), double.Parse(b[1], CultureInfo.InvariantCulture));
            return Math.Abs(x - y) <= 1e-6 * Math.Max(1, Math.Abs(x)) && a.Skip(2).SequenceEqual(b.Skip(2));
        }

        return saved == now;
    }
}
