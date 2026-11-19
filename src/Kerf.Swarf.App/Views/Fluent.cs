using Avalonia;
using Avalonia.VisualTree;

namespace Kerf.Swarf.App.Views;

internal static class Fluent
{
    /// <summary>Does something to an object and returns it, for building controls in one expression.</summary>
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }

    public static T? FindDescendantOfType<T>(this Visual root, Func<T, bool> match) where T : Visual
    {
        foreach (var child in root.GetVisualChildren())
        {
            if (child is T t && match(t))
            {
                return t;
            }

            if (child.FindDescendantOfType(match) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
