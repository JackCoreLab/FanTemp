using System.Text.Json;
using FanTemp;
using FanTemp.src.Core;
using FanTemp.src.Plugins;

static partial class Program
{
    static void CheckEmbeddedPlugins()
    {
        var languages = LanguageManager.AvailableLanguages();
        Check(languages.Length == 9 && new HashSet<string>(BuiltInResources.Names("lang"))
            .SetEquals(languages.Select(l => l.Code + ".json")), "all language choices have embedded JSON");
        string previous = LanguageManager.CurrentLang;
        const string key = "Tests.EmbeddedOverride";
        LanguageManager.SetOverride(key, "custom");
        try
        {
            foreach (var (code, _) in languages)
            {
                using var json = JsonDocument.Parse(BuiltInResources.ReadText("lang", code + ".json"));
                LanguageManager.Load(code);
                Check(LanguageManager.CurrentLang == code && LanguageManager.T(key) == "custom" &&
                      LanguageManager.GetOriginal("Fan.Title") == json.RootElement.GetProperty("Fan").GetProperty("Title").GetString(),
                    "embedded translation and user override for " + code);
            }
        }
        finally
        {
            LanguageManager.SetOverride(key, "");
            LanguageManager.Load(previous);
        }

        // Parse templates in isolation. Never start the manager or change real settings.
        string directory = Path.Combine(Path.GetTempPath(), "FanTemp.UI.Tests." + Guid.NewGuid().ToString("N"));
        var templates = PluginManager.ReadTemplates(directory);
        Check(!Directory.Exists(directory) && templates.Count == 12 &&
              templates.All(t => t.Meta.Name.Length > 0 && t.Outputs.Count > 0) &&
              new HashSet<string>(BuiltInResources.Names("plugins")).SetEquals(templates.Select(t => t.Id + ".json")),
            "embedded templates load without a plugin directory");

        Directory.CreateDirectory(directory);
        string replacement = Path.Combine(directory, "github.json");
        string custom = Path.Combine(directory, "Extra.json");
        try
        {
            File.WriteAllText(replacement, """{"id":"Replacement"}""");
            File.WriteAllText(custom, """{"id":"Extra"}""");
            var combined = PluginManager.ReadTemplates(directory);
            Check(combined.Count == templates.Count + 1 && !combined.Any(t => t.Id == "GitHub") &&
                  combined.Any(t => t.Id == "Replacement") && combined.Any(t => t.Id == "Extra"),
                "local templates override by filename and support additional plugins");
        }
        finally
        {
            File.Delete(replacement);
            File.Delete(custom);
            Directory.Delete(directory);
        }
    }
}
