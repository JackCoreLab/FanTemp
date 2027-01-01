// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection;
using System.Runtime.CompilerServices;

namespace FanTemp;

internal static class BuiltInResources
{
    private static readonly Assembly App = typeof(BuiltInResources).Assembly;
    private static readonly string[] Files = App.GetManifestResourceNames();

    // Install before any WinForms type or hardware library is first used.
    [ModuleInitializer]
    internal static void Initialize() => AppDomain.CurrentDomain.AssemblyResolve += ResolveLibrary;

    // Framework WinForms reads its high-DPI settings from a file. Keep the
    // generated copy with the application data, before WinForms initializes.
    internal static void ConfigureDisplay()
    {
        string path = Path.Combine(PortablePaths.DataDirectory, "Display.config");
        try
        {
            using var reader = new StreamReader(App.GetManifestResourceStream("FanTemp.App.config")!);
            string config = reader.ReadToEnd();
            if (!File.Exists(path) || File.ReadAllText(path) != config)
            {
                Directory.CreateDirectory(PortablePaths.DataDirectory);
                string temporary = Path.Combine(PortablePaths.DataDirectory, Path.GetRandomFileName());
                var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);
                try
                {
                    using (file)
                    using (var writer = new StreamWriter(file)) writer.Write(config);
                    PortablePaths.CommitFile(temporary, path);
                }
                catch
                {
                    File.Delete(temporary);
                    throw;
                }
            }
            AppDomain.CurrentDomain.SetData("APP_CONFIG_FILE", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private static Assembly? ResolveLibrary(object? sender, ResolveEventArgs args)
    {
        var name = new AssemblyName(args.Name);
        string culture = string.IsNullOrEmpty(name.CultureName) ? "" : name.CultureName + "\\";
        using var stream = App.GetManifestResourceStream($"FanTemp.lib.{culture}{name.Name}.dll");
        if (stream == null) return null;
        using var reader = new BinaryReader(stream);
        return Assembly.Load(reader.ReadBytes(checked((int)stream.Length)));
    }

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
