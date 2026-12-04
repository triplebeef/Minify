using System.Globalization;

namespace MinifyApp;

internal sealed record AppSettings(
    bool SupportLegacyIe = false,
    bool MangleNames = false,
    bool MangleFunctionNames = false,
    bool KeepComments = false,
    bool CopyOtherFiles = false)
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Minify",
        "minify.ini");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFile))
            {
                var defaults = new AppSettings();
                defaults.Save();
                return defaults;
            }

            var values = File.ReadLines(SettingsFile)
                .Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0], parts => IsTrue(parts[1]), StringComparer.OrdinalIgnoreCase);

            return new AppSettings(
                Get(values, "support_legacy_ie"),
                Get(values, "mangle_names"),
                Get(values, "mangle_function_names"),
                Get(values, "keep_comments"),
                Get(values, "copy_other_files"));
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllLines(SettingsFile,
        [
            "; Minify settings",
            "[javascript]",
            $"support_legacy_ie={Format(SupportLegacyIe)}",
            $"mangle_names={Format(MangleNames)}",
            $"mangle_function_names={Format(MangleFunctionNames)}",
            $"keep_comments={Format(KeepComments)}",
            "[output]",
            $"copy_other_files={Format(CopyOtherFiles)}"
        ]);
    }

    private static bool Get(IReadOnlyDictionary<string, bool> values, string key) =>
        values.TryGetValue(key, out var value) && value;

    private static bool IsTrue(string value) =>
        value.Equals("1", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("on", StringComparison.OrdinalIgnoreCase);

    private static string Format(bool value) => value.ToString(CultureInfo.InvariantCulture).ToLowerInvariant();
}
