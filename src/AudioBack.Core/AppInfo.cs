using System.Reflection;

namespace AudioBack.Core;

/// <summary>Product identity, read from the assembly attributes set in Directory.Build.props.</summary>
public static class AppInfo
{
    private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

    public static string Name { get; } =
        Assembly.GetCustomAttribute<AssemblyProductAttribute>()!.Product;

    public static string Version { get; } =
        Assembly.GetName().Version!.ToString(3);
}
