using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Multiplayer.Utils;

namespace DVMP;

public static class DvmpLocale
{
    private const string DefaultLanguage = "English";
    private static ReadOnlyDictionary<string, Dictionary<string, string>> _csv;

    public static void Load(string localeDir)
    {
        string path = Path.Combine(localeDir, "locale.csv");
        if (!File.Exists(path))
            return;
        _csv = Csv.Parse(File.ReadAllText(path));
    }

    public static string Get(string key, params object[] placeholders)
    {
        if (_csv == null)
            return key;

        if (!_csv.TryGetValue(DefaultLanguage, out Dictionary<string, string> dict))
            return key;

        string actualKey = key.StartsWith("dvmp/") ? key.Substring(5) : key;
        if (!dict.TryGetValue(actualKey, out string value))
            value = key;

        if (placeholders != null && placeholders.Length > 0)
        {
            try { return string.Format(value, placeholders); }
            catch { return value; }
        }
        return value;
    }
}
