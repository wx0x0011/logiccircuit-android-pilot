// SPDX-License-Identifier: GPL-3.0-only
using Android.Icu.Util;
using System.Globalization;
using System.Text.Json;

namespace LogicCircuit.AndroidPilot;

internal static partial class UiLanguage
{
    private static readonly Lazy<DesktopStrings> Desktop = new(() => new DesktopStrings());
    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> AndroidLabels = new(LoadAndroidLabels);
    internal static string[] Tags => Desktop.Value.Tags;

    internal static string[] Names => ChooserNames(CurrentTag);

    internal static string[] ChooserNames(string displayTag)
    {
        // Locale.ForLanguageTag may return the same Java peer for the item and the
        // display language. ICU's string overload keeps shared peers out of this loop.
        string displayId = displayTag.Replace('-', '_');
        bool displayRtl = CultureInfo.GetCultureInfo(displayTag).TextInfo.IsRightToLeft;
        var names = new string[Tags.Length];
        for (int i = 0; i < Tags.Length; i++)
        {
            string tag = Tags[i];
            string id = tag.Replace('-', '_');
            var culture = CultureInfo.GetCultureInfo(tag);
            string native = ULocale.GetDisplayName(id, id) ?? culture.NativeName;
            string translated = id == displayId || tag == "en" ? native :
                ULocale.GetDisplayName(id, displayId) ?? native;
            if (string.Equals(native, translated, StringComparison.OrdinalIgnoreCase))
                names[i] = native;
            else if (displayRtl || culture.TextInfo.IsRightToLeft)
                names[i] = "\u2068" + native + "\u2069 - \u2068" + translated + "\u2069";
            else
                names[i] = native + " - " + translated;
        }
        return names;
    }

    // Only pass application-owned English labels here. Circuit names, notes and other user
    // input stay in their original language even when they happen to match a menu caption.
    internal static string Text(string english)
    {
        string tag = CurrentTag;
        if (tag == "en" || english.Length == 0) return english;
        var catalog = Desktop.Value;
        if (catalog.Index.TryGetValue(tag, out int index) && catalog.ByLabel.TryGetValue(english, out var label)
            && label.Row[index] is { } translated)
            return translated + label.Suffix;
        return AndroidLabel(tag, english) ?? english;
    }

    internal static string Key(string key, string fallback)
    {
        string tag = CurrentTag;
        if (tag == "en") return fallback;
        var catalog = Desktop.Value;
        if (catalog.Index.TryGetValue(tag, out int index) && catalog.ByKey.TryGetValue(key, out var row)
            && row[index] is { } translated)
            return translated;
        return AndroidLabel(tag, fallback) ?? fallback;
    }

    private static string? AndroidLabel(string tag, string english) =>
        AndroidLabels.Value.TryGetValue(tag, out var labels) && labels.TryGetValue(english, out var text) ? text : null;

    private sealed class DesktopStrings
    {
        internal readonly string[] Tags;
        internal readonly Dictionary<string, int> Index = new(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, string?[]> ByKey = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, (string?[] Row, string Suffix)> ByLabel = new(StringComparer.Ordinal);

        internal DesktopStrings()
        {
            using var stream = typeof(UiLanguage).Assembly.GetManifestResourceStream("LogicCircuit.Localization.Desktop.json")
                ?? throw new InvalidOperationException("The desktop language catalog is missing.");
            using var json = JsonDocument.Parse(stream);
            var root = json.RootElement;
            Tags = root.GetProperty("tags").EnumerateArray().Select(x => x.GetString()!).ToArray();
            for (int i = 0; i < Tags.Length; i++) Index.Add(Tags[i], i);
            foreach (var entry in root.GetProperty("rows").EnumerateObject())
            {
                var row = entry.Value.EnumerateArray().Select(cell => cell.GetString()).ToArray();
                if (row.Length != Tags.Length || row[0] == null)
                    throw new InvalidDataException("Invalid desktop language row: " + entry.Name);
                ByKey.Add(entry.Name, row);
                ByLabel.TryAdd(row[0]!, (row, ""));
            }
            foreach (var alias in root.GetProperty("aliases").EnumerateObject())
                ByLabel[alias.Name] = (ByKey[alias.Value.GetString()!], "");
            foreach (var entry in root.GetProperty("decorated").EnumerateObject())
                ByLabel[entry.Name] = (ByKey[entry.Value[0].GetString()!], entry.Value[1].GetString()!);
        }
    }

    private static Dictionary<string, Dictionary<string, string>> LoadAndroidLabels()
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        using var stream = typeof(UiLanguage).Assembly.GetManifestResourceStream("LogicCircuit.Localization.Android.json");
        if (stream == null) return result;
        using var json = JsonDocument.Parse(stream);
        foreach (var locale in json.RootElement.EnumerateObject())
        {
            var labels = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in locale.Value.EnumerateObject())
                if (entry.Value.GetString() is { Length: > 0 } text) labels.Add(entry.Name, text);
            result.Add(locale.Name, labels);
        }
        return result;
    }
}
