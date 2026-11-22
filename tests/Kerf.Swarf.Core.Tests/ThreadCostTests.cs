using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a thread costs (22 November 2026): M3 × 6, M6 × 20 and M10 × 40 cut through a plate, alone and as eight, timed,
/// their faces counted, meshed at the default tolerance for the STL's size and how far the flanks' triangles stand off the
/// true form. Off unless <c>SWARF_THREAD_COST=1</c>, as it reads the clock and only reports.
/// </summary>
public sealed class ThreadCostTests(ITestOutputHelper output)
{
    [Fact]
    public void What_a_thread_costs()
    {
        if (Environment.GetEnvironmentVariable("SWARF_THREAD_COST") != "1")
        {
            return;
        }

        foreach (var (major, pitch, length) in new[] { (3.0, 0.5, 6.0), (6.0, 1.0, 20.0), (10.0, 1.5, 40.0) })
        {
            foreach (var count in new[] { 1, 8 })
            {
                var spacing = 3 * major;
                var plate = new Box(spacing * count, spacing, length, align: new Alignment(Align.Min, Align.Center, Align.Max));
                var at = Enumerable.Range(0, count).Select(n => new Location(new Vector3D(spacing * (n + 0.5), 0, 0))).ToList();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var part = Threads.Tapped(plate, at, "M", major, pitch, BuiltIn.FirstAllowance, true, 0, null, false, true, []);
                var cut = clock.ElapsedMilliseconds;
                clock.Restart();
                var notices = new List<Notice>();
                var mesh = BodyMeshes.Mesh(new ExportBody(null, part.Solids()[0]), "the plate", ExportSettings.Default, notices, cancellationToken: TestContext.Current.CancellationToken);
                var meshed = clock.ElapsedMilliseconds;
                // How far each triangle's centre is from the true form, in the first hole's middle third.
                var rMajor = (major + BuiltIn.FirstAllowance) / 2;
                var rMinor = (Threads.MinorOf(major, pitch) + BuiltIn.FirstAllowance) / 2;
                var side = Threads.Side(rMajor, rMinor, pitch);
                var bottom = Threads.ScrewBottom(length, true, null, pitch, 0);
                var worst = 0.0;
                for (var t = 0; t < mesh.Triangles.Length; t += 3)
                {
                    double x = 0, y = 0, z = 0;
                    for (var q = 0; q < 3; q++)
                    {
                        x += mesh.Positions[3 * mesh.Triangles[t + q]] / 3.0;
                        y += mesh.Positions[3 * mesh.Triangles[t + q] + 1] / 3.0;
                        z += mesh.Positions[3 * mesh.Triangles[t + q] + 2] / 3.0;
                    }

                    x -= spacing / 2;
                    var r = Math.Sqrt(x * x + y * y);
                    if (r < rMinor - 0.05 || r > rMajor + 0.05 || z > -length / 3 || z < -2 * length / 3)
                    {
                        continue;
                    }

                    var phi = Math.Atan2(y, x);
                    phi = phi < 0 ? phi + 2 * Math.PI : phi;
                    var local = z - bottom - pitch / 2 - pitch * phi / (2 * Math.PI);
                    local -= pitch * Math.Round(local / pitch);
                    var best = double.MaxValue;
                    for (var s = 0; s + 1 < side.Length; s++)
                    {
                        var (r1, z1) = side[s];
                        var (r2, z2) = side[s + 1];
                        double dr = r2 - r1, dz = z2 - z1;
                        var u = Math.Clamp(((r - r1) * dr + (local - z1) * dz) / (dr * dr + dz * dz), 0, 1);
                        best = Math.Min(best, Math.Sqrt(Math.Pow(r - r1 - u * dr, 2) + Math.Pow(local - z1 - u * dz, 2)));
                    }

                    worst = Math.Max(worst, best);
                }

                output.WriteLine($"M{major} x {length}, {count} hole(s): cut {cut} ms, {part.Faces().Count} faces; mesh {meshed} ms, " +
                                 $"{mesh.Triangles.Length / 3} triangles, STL {(84 + 50L * mesh.Triangles.Length / 3) / 1024} KiB; worst triangle centre on the flanks " +
                                 $"{worst:0.0000} mm off the form; {string.Join(", ", notices.Select(n => n.Code))}");
            }
        }
    }
}
