using System.Threading;

namespace ProgVorazCs.Core;

/// <summary>Language, currency aliases and command recognition, matching progvoraz_locale.c.</summary>
public static class ProgVorazLocale
{
    public enum Language
    {
        Spanish = 0,
        English = 1
    }

    private static int currentLanguage = (int)Language.Spanish;

    /// <summary>Read the environment without changing the existing language on invalid input.</summary>
    public static void InitializeFromEnvironment()
    {
        string? configured = Environment.GetEnvironmentVariable("PROGVORAZ_LANG");
        if (configured is not null)
        {
            SetFromCode(configured);
        }
    }

    public static void Set(Language language)
    {
        if (language is not (Language.Spanish or Language.English))
        {
            throw new ArgumentOutOfRangeException(nameof(language));
        }

        Volatile.Write(ref currentLanguage, (int)language);
    }

    public static bool SetFromCode(string? code)
    {
        switch (NormalizeToken(code))
        {
            case "en":
            case "english":
                Set(Language.English);
                return true;
            case "es":
            case "spanish":
            case "espanol":
                Set(Language.Spanish);
                return true;
            default:
                return false;
        }
    }

    public static Language Get()
    {
        return (Language)Volatile.Read(ref currentLanguage);
    }

    public static bool IsEnglish()
    {
        return Get() == Language.English;
    }

    public static string Code()
    {
        return IsEnglish() ? "en" : "es";
    }

    public static string Translate(string spanish, string english)
    {
        return IsEnglish() ? english : spanish;
    }

    /// <summary>Preserve the C# accent-insensitive normalization and all whitespace aliases.</summary>
    private static string NormalizeToken(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        string normalized = TextKey.Normalize(input);
        return new string(normalized.Select(c => char.IsWhiteSpace(c) || c == '-' ? '_' : c).ToArray());
    }

    /// <summary>Return the internal currency key; retain unknown keys for custom currencies.</summary>
    public static string MapCurrency(string? input)
    {
        string token = NormalizeToken(input);
        switch (token)
        {
            case "eur":
            case "e":
            case "euros":
                return "euro";
            case "usd":
            case "us":
            case "dollar":
            case "dolares":
            case "us_dollar":
                return "dolar";
            case "jpy":
            case "japanese_yen":
            case "yenes":
                return "yen";
            case "gbp":
            case "pound":
            case "british_pound":
            case "libras":
                return "libra";
            case "chf":
            case "franc":
            case "swiss_franc":
                return "franco_suizo";
            case "cad":
            case "canadian_dollar":
                return "dolar_canadiense";
            case "aud":
            case "australian_dollar":
                return "dolar_australiano";
            case "cny":
            case "rmb":
            case "chinese_yuan":
                return "yuan_chino";
            case "mxn":
            case "mexican_peso":
                return "peso_mexicano";
            default:
                return token;
        }
    }

    private static bool CommandEquals(string? text, string spanish, string english)
    {
        string token = NormalizeToken(text);
        return token == spanish || token == english;
    }

    public static bool IsExit(string? text)
    {
        return CommandEquals(text, "salir", "exit") || NormalizeToken(text) == "quit";
    }

    public static bool IsBack(string? text)
    {
        return CommandEquals(text, "volver", "back");
    }

    public static bool IsMode(string? text)
    {
        return CommandEquals(text, "modo", "mode");
    }

    public static bool IsHistory(string? text)
    {
        return CommandEquals(text, "historial", "history");
    }

    public static bool IsSummary(string? text)
    {
        return CommandEquals(text, "resumen", "summary");
    }

    public static bool IsSnapshot(string? text)
    {
        return CommandEquals(text, "snapshot", "snapshot");
    }

    public static bool IsRestore(string? text)
    {
        return CommandEquals(text, "restaurar", "restore");
    }

    public static bool IsReport(string? text)
    {
        return CommandEquals(text, "reporte", "report");
    }

    public static bool IsJson(string? text)
    {
        return CommandEquals(text, "json", "json");
    }

    public static bool IsConvert(string? text)
    {
        return CommandEquals(text, "convertir", "convert");
    }

    public static bool IsLimited(string? text)
    {
        return CommandEquals(text, "limitado", "limited");
    }

    public static bool IsUnlimited(string? text)
    {
        return CommandEquals(text, "ilimitado", "unlimited");
    }

    public static bool IsAdd(string? text)
    {
        return CommandEquals(text, "anadir", "add");
    }

    public static bool IsRemove(string? text)
    {
        return CommandEquals(text, "quitar", "remove");
    }

    public static bool IsCalculate(string? text)
    {
        return CommandEquals(text, "calcular", "calculate");
    }

    public static bool IsRegister(string? text)
    {
        return CommandEquals(text, "caja", "register");
    }

    public static bool IsSpecific(string? text)
    {
        return CommandEquals(text, "especifico", "specific");
    }

    public static bool IsTraditional(string? text)
    {
        return CommandEquals(text, "tradicional", "traditional");
    }

    public static bool IsLimit(string? text)
    {
        return CommandEquals(text, "limite", "limit");
    }
}
