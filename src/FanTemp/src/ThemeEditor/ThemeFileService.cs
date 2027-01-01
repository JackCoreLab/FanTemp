using System.Text.Json;
using FanTemp.src.Core;

namespace FanTemp.ThemeEditor;

// Only a user edit or copy creates a file. Removing an override reveals the built-in theme.
internal sealed class ThemeFileService(string directory)
{
    internal const string DefaultTheme = "DarkFlat_Classic";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    internal string[] ListThemes()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Directory.Exists(directory))
                foreach (string file in Directory.EnumerateFiles(directory, "*.json"))
                    names.Add(Path.GetFileNameWithoutExtension(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }

        foreach (string file in BuiltInResources.Names("themes"))
            names.Add(Path.GetFileNameWithoutExtension(file));
        return names.OrderBy(name => name).ToArray();
    }

    private string UserFile(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException(null, nameof(name));
        return Path.Combine(directory, name + ".json");
    }

    internal bool IsUserTheme(string name) => File.Exists(UserFile(name));

    private string ReadJson(string name)
    {
        string path = UserFile(name);
        return File.Exists(path) ? File.ReadAllText(path) : BuiltInResources.ReadText("themes", name + ".json");
    }

    internal Theme LoadTheme(string name) => Parse(ReadJson(name));

    internal static Theme LoadDefault() => Parse(BuiltInResources.ReadText("themes", DefaultTheme + ".json"));

    private static Theme Parse(string json)
    {
        var theme = JsonSerializer.Deserialize<Theme>(json, Json);
        if (theme?.Font == null || theme.Layout == null || theme.Color == null || theme.Thresholds == null)
            throw new JsonException("Theme parse failed.");

        theme.Font.Family = UIUtils.Intern(theme.Font.Family);
        if (!string.IsNullOrEmpty(theme.Font.ValueFamily))
            theme.Font.ValueFamily = UIUtils.Intern(theme.Font.ValueFamily);
        theme.BuildFonts();
        return theme;
    }

    private string NewFile(string name)
    {
        string path = UserFile(name);
        if (File.Exists(path) || BuiltInResources.Names("themes").Contains(name + ".json", StringComparer.OrdinalIgnoreCase))
            throw new IOException("Target theme already exists: " + name);
        return path;
    }

    internal void SaveTheme(string name, Theme theme, bool replace) =>
        Write(UserFile(name), JsonSerializer.Serialize(theme, Json), replace);

    internal void CreateTheme(string name) => DuplicateTheme(DefaultTheme, name);

    internal void DuplicateTheme(string source, string name) => Write(NewFile(name), ReadJson(source), false);

    internal void RenameTheme(string source, string name) => File.Move(UserFile(source), NewFile(name));

    internal void DeleteTheme(string name)
    {
        string path = UserFile(name);
        if (File.Exists(path)) File.Delete(path);
    }

    private void Write(string path, string json, bool replace)
    {
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temporary, json);
            if (replace) PortablePaths.CommitFile(temporary, path);
            else File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
