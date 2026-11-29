// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Content;
using Android.Content.Res;

namespace LogicCircuit.AndroidPilot;

public abstract class LocalizedActivity : Activity
{
    protected override void AttachBaseContext(Context? context)
    {
        base.AttachBaseContext(context);
        if (context != null) UiLanguage.Sync(context);
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        UiLanguage.Sync(this);
    }

    protected override void OnResume()
    {
        base.OnResume();
        UiLanguage.Sync(this);
    }
}
