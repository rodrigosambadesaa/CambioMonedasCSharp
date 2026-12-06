using ProgVorazCs.Core;

internal static class LocaleTests
{
    private static void Check(bool condition, string reason)
    {
        if (!condition)
            throw new Exception(reason);
    }

    public static void Run()
    {
        // Locale API parity: the original C aliases plus the existing C# normalization.
        Check(ProgVorazLocale.SetFromCode("English"), "locale English");
        Check(ProgVorazLocale.IsEnglish() && ProgVorazLocale.Code() == "en", "locale code");
        Check(ProgVorazLocale.Translate("hola", "hello") == "hello", "locale translation");
        Check(!ProgVorazLocale.SetFromCode("invalid") && ProgVorazLocale.IsEnglish(), "invalid locale preserves state");
        Check(ProgVorazLocale.SetFromCode("español"), "locale Spanish");
        foreach (var (alias, expected) in new (string, string)[]
        {
            ("EUR", "euro"), ("euros", "euro"), ("US dollar", "dolar"), ("dólares", "dolar"), ("dolares", "dolar"), ("dólar", "dolar"),
            ("Japanese yen", "yen"), ("yenes", "yen"), ("British pound", "libra"), ("libras", "libra"), ("Swiss franc", "franco_suizo"),
            ("Canadian dollar", "dolar_canadiense"), ("Australian dollar", "dolar_australiano"),
            ("Chinese yuan", "yuan_chino"), ("Mexican peso", "peso_mexicano"),
            ("custom currency", "custom_currency")
        })
            Check(PortableServices.MapCurrency(alias) == expected, "currency alias " + alias);
        Check(ProgVorazLocale.IsExit("QUIT") && ProgVorazLocale.IsBack("back")
            && ProgVorazLocale.IsMode("mode") && ProgVorazLocale.IsHistory("history")
            && ProgVorazLocale.IsSummary("summary") && ProgVorazLocale.IsSnapshot("snapshot")
            && ProgVorazLocale.IsRestore("restore") && ProgVorazLocale.IsReport("report")
            && ProgVorazLocale.IsJson("JSON") && ProgVorazLocale.IsConvert("convert")
            && ProgVorazLocale.IsLimited("limited") && ProgVorazLocale.IsUnlimited("unlimited")
            && ProgVorazLocale.IsAdd("añadir") && ProgVorazLocale.IsRemove("remove")
            && ProgVorazLocale.IsCalculate("calculate") && ProgVorazLocale.IsRegister("register")
            && ProgVorazLocale.IsSpecific("specific") && ProgVorazLocale.IsTraditional("traditional")
            && ProgVorazLocale.IsSpecific("específico") && ProgVorazLocale.IsLimit("límite")
            && ProgVorazLocale.IsLimit("limit") && !ProgVorazLocale.IsExit(null), "locale command aliases");
        Console.WriteLine("LocaleTests contract passed.");
    }
}
