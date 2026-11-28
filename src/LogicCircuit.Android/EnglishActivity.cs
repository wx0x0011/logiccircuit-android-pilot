// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content;
using Android.Content.Res;
using System.Globalization;

namespace LogicCircuit.AndroidPilot;

public abstract class EnglishActivity : Activity
{
    protected override void AttachBaseContext(Context? context)
    {
        base.AttachBaseContext(context);
        // Native dialogs and text-editing controls obtain their strings from the activity context.
        using var resourcesOverride = new Configuration { FontScale = 0 };
        resourcesOverride.SetLocale(Java.Util.Locale.English);
        ApplyOverrideConfiguration(resourcesOverride);
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture;
    }
}
