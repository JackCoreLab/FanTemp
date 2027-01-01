// SPDX-License-Identifier: GPL-3.0-only
using FanTemp;
using FanTemp.src.Core;
using FanTemp.ThemeEditor;

static partial class Program
{
    static void CheckEmbeddedThemes()
    {
        const string original = ThemeFileService.DefaultTheme;
        const string copy = "Copy", renamed = "Renamed";
        var folder = Path.Combine(Path.GetTempPath(), "FanTemp.Themes." + Guid.NewGuid().ToString("N"));
        var files = new ThemeFileService(folder);
        var names = files.ListThemes();
        Check(names.Contains(original) && names.Length == BuiltInResources.Names("themes").Count(),
            "all built-in themes are listed without a theme directory");

        string Background(string name)
        {
            var theme = files.LoadTheme(name);
            try { return theme.Color.Background; }
            finally { theme.DisposeFonts(); }
        }

        static bool Refused(Action action)
        {
            try { action(); return false; }
            catch (IOException) { return true; }
        }

        foreach (string name in names)
            Check(!files.IsUserTheme(name) && !string.IsNullOrWhiteSpace(Background(name)),
                "embedded theme loads without extracting " + name);
        files.DeleteTheme(original);
        Check(!Directory.Exists(folder), "reading and protecting built-in themes does not create files");

        var draft = files.LoadTheme(original);
        try
        {
            string baseline = draft.Color.Background;
            files.CreateTheme(copy);
            Check(Background(copy) == baseline && Refused(() => files.RenameTheme(original, renamed)) &&
                  Refused(() => files.RenameTheme(copy, original.ToUpperInvariant())),
                "new themes copy the default and cannot rename or replace a built-in theme");

            draft.Color.Background = "#123456";
            files.SaveTheme(original, draft, replace: false);
            Check(files.IsUserTheme(original) && files.ListThemes().Length == names.Length + 1 &&
                  Background(original.ToUpperInvariant()) == "#123456",
                "a saved edit takes precedence without duplicating the menu entry");
            draft.Color.Background = "#abcdef";
            Check(Refused(() => files.SaveTheme(original, draft, replace: false)) &&
                  Refused(() => files.DuplicateTheme(original, copy)) && Background(copy) == baseline &&
                  Background(original) == "#123456", "creating from another editor never clobbers user themes");

            files.SaveTheme(original, draft, replace: true);
            files.DeleteTheme(copy);
            files.DuplicateTheme(original, copy);
            files.RenameTheme(original, renamed);
            Check(Background(original) == baseline && Background(renamed) == "#abcdef" &&
                  Background(copy) == "#abcdef", "renaming an override reveals the original and keeps both user edits");
            files.SaveTheme(original, draft, replace: false);
            files.DeleteTheme(original);
            files.DeleteTheme(copy);
            files.DeleteTheme(renamed);
            Check(files.ListThemes().SequenceEqual(names) && Background(original) == baseline &&
                  !Directory.EnumerateFiles(folder).Any(), "deleting user themes restores the embedded set");
        }
        finally
        {
            draft.DisposeFonts();
            if (Directory.Exists(folder))
            {
                foreach (string name in new[] { original, copy, renamed }) files.DeleteTheme(name);
                Directory.Delete(folder);
            }
        }
    }
}
