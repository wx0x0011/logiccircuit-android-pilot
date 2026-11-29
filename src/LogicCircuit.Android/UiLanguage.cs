// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Content;
using Android.OS;
using System.Globalization;

namespace LogicCircuit.AndroidPilot;

internal static partial class UiLanguage
{
    internal static string CurrentTag { get; private set; } = "en";

    // The locale service is shared by the editor, diagnostics and the console's separate process.
    private static LocaleManager Manager(Context context) =>
        (LocaleManager)context.GetSystemService(Context.LocaleService)!;

    internal static string Match(string? languageList)
    {
        foreach (string requested in (languageList ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string tagName = requested.Trim();
            var parts = tagName.Split('-');
            int exact = Array.FindIndex(Tags, tag => tag.Equals(tagName, StringComparison.OrdinalIgnoreCase));
            if (exact >= 0) return Tags[exact];
            string language = parts[0].ToLowerInvariant();
            if (language == "iw") language = "he";
            if (language == "pt")
            {
                string? region = parts.Skip(1).FirstOrDefault(part => part.Length == 2);
                return region == null || region.Equals("BR", StringComparison.OrdinalIgnoreCase) ? "pt-BR" : "pt-PT";
            }
            // The original catalog contains simplified Chinese only. Honor another preferred
            // language when Android explicitly requests the traditional script.
            if (language == "zh" && !parts.Contains("Hans", StringComparer.OrdinalIgnoreCase) &&
                parts.Skip(1).Any(part => part.ToUpperInvariant() is "HANT" or "TW" or "HK" or "MO")) continue;
            int related = Array.FindIndex(Tags, tag => tag.Split('-')[0].Equals(language, StringComparison.OrdinalIgnoreCase));
            if (related >= 0) return Tags[related];
        }
        return "en";
    }

    private static string EffectiveTag(Context context)
    {
        var service = Manager(context);
        var locales = service.ApplicationLocales;
        return Match((locales.IsEmpty ? service.SystemLocales : locales).ToLanguageTags());
    }

    internal static int Index(Context context) => Array.IndexOf(Tags, EffectiveTag(context));

    internal static int SelectionIndex(Context context) =>
        Manager(context).ApplicationLocales.IsEmpty ? Tags.Length : Index(context);

    internal static void Sync(Context context)
    {
        CurrentTag = EffectiveTag(context);
        var culture = CultureInfo.GetCultureInfo(CurrentTag);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    internal static bool Apply(Activity activity, int index)
    {
        if (index < 0 || index > Tags.Length || index == SelectionIndex(activity)) return false;
        // ForLanguageTags("") can return Android's shared empty locale list.
        Manager(activity).ApplicationLocales = LocaleList.ForLanguageTags(index == Tags.Length ? "" : Tags[index])!;
        return true;
    }
}
