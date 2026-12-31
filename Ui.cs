global using static Sektor.Ui;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace Sektor;

internal static class Ui
{
    internal static readonly string[] Languages = ["en", "de", "pl"];
    static readonly Dictionary<string, Dictionary<string, string>> Catalogs =
        Languages.ToDictionary(code => code, Load);
    internal static string Code { get; private set; } = "en";
    internal static CultureInfo Culture => CultureInfo.GetCultureInfo(Code switch
    {
        "de" => "de-DE", "pl" => "pl-PL", _ => "en-US"
    });

    static Dictionary<string, string> Load(string code)
    {
        using var stream = typeof(Ui).Assembly.GetManifestResourceStream($"Sektor.Locales.{code}.json")
            ?? throw new InvalidDataException($"Missing locale: {code}");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    internal static string T(string key, params object[] values)
    {
        string format = Catalogs[Code][key];
        return values.Length == 0 ? format : string.Format(Culture, format, values);
    }

    internal static void Validate()
    {
        var baseline = Catalogs["en"];
        foreach (var (language, messages) in Catalogs)
        {
            if (!baseline.Keys.ToHashSet().SetEquals(messages.Keys)) throw new InvalidDataException(language);
            foreach (var (key, value) in messages)
                if (string.IsNullOrWhiteSpace(value) ||
                    CompositeFormat.Parse(value).MinimumArgumentCount != CompositeFormat.Parse(baseline[key]).MinimumArgumentCount)
                    throw new InvalidDataException($"{language}/{key}");
        }
    }

    internal static string ReadLanguage(string home)
    {
        try
        {
            string code = File.ReadAllText(Path.Combine(home, "ui-language.txt")).Trim();
            if (Languages.Contains(code)) return code;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.Contains(system) ? system : "en";
    }

    internal static void Select(string code, string? saveIn = null)
    {
        if (!Languages.Contains(code)) throw new ArgumentOutOfRangeException(nameof(code));
        if (saveIn != null) GameFiles.Atomic(Path.Combine(saveIn, "ui-language.txt"), Encoding.UTF8.GetBytes(code));
        Code = code;
        if (Application.Current is { } app)
            foreach (var (key, value) in Catalogs[code]) app.Resources["Ui." + key] = value;
    }
}
