using System.Runtime.CompilerServices;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Every store in these tests throws on an edit that would leave a graph Swarf can't save, where the app refuses it and
/// says so (AppStore.StrictByDefault): so every test that edits through a store is also a test that no edit can do that.
/// </summary>
internal static class StrictStore
{
#pragma warning disable CA2255 // Set once, before any test runs, for the whole test assembly: what module initialisers are for.
    [ModuleInitializer]
    internal static void Strict() => AppStore.StrictByDefault = true;
#pragma warning restore CA2255
}
