using Kerf.Swarf.Spikes.Aot;

// dotnet run -c Release --project spikes/aot/Bench.Desktop -- <tests/files> [warm runs]
var root = args[0];
var warm = args.Length > 1 ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 5;
await AotBench.Run(() => Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories)
                                  .Select(f => (Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText(f))), Console.WriteLine, warm);
