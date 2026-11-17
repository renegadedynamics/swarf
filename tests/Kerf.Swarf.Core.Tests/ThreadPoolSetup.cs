using System.Runtime.CompilerServices;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The evaluator runs nodes on the thread pool, and the evaluator tests' slow operation blocks its thread on purpose
/// (Thread.Sleep), while other test classes run at once. On a two-core CI runner the pool then adds threads only slowly
/// (about one each half second), and a node could wait longer than a test allows to start (EvaluatorTests timed out on
/// Linux twice). A minimum of threads, set once before any test, keeps the pool from starving; the evaluator's own
/// behaviour is what's tested, not the pool's warm-up.
/// </summary>
internal static class ThreadPoolSetup
{
    [ModuleInitializer]
    internal static void Initialise()
    {
        ThreadPool.GetMinThreads(out var workers, out var io);
        ThreadPool.SetMinThreads(Math.Max(workers, 64), io);
    }
}
