// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection;

namespace FanTemp;

internal static class BuiltInResources
{
    private static readonly Assembly App = typeof(BuiltInResources).Assembly;
    private static readonly string[] Files = App.GetManifestResourceNames();

    internal static IEnumerable<string> Names(string group)
    {
        string prefix = $"FanTemp.{group}.";
        foreach (string file in Files)
            if (file.StartsWith(prefix, StringComparison.Ordinal))
                yield return file.Substring(prefix.Length);
    }

    internal static string ReadText(string group, string fileName)
    {
        string name = $"FanTemp.{group}.{fileName}";
        string resource = Array.Find(Files, file => string.Equals(file, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException("Embedded file not found.", name);
        using var reader = new StreamReader(App.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }
}
