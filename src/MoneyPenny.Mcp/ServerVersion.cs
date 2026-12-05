using System.Reflection;

namespace MoneyPenny.Mcp;

internal static class ServerVersion
{
    /// <summary>Version aus <c>Directory.Build.props</c>, ohne Commit-Anhang („0.5.0+abc“ → „0.5.0“).</summary>
    public static string Text { get; } =
        (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0")
        .Split('+')[0];
}
