using Android.App;
using Android.Content;
using Android.OS;
using System.Threading.Tasks;

namespace PCProfilesApp.Platforms.Android
{
    [Activity(Label = "SmartProfiles", Theme = "@style/Maui.SplashTheme", MainLauncher = false, Exported = true)]
    public class SplashActivity : Activity
    {
        private BroadcastReceiver? _receiver;

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            // Minimum time to keep splash visible (ms)
            const int minMs = 2000;
            // Maximum wait to avoid indefinite blocking (ms) — set to 3 seconds maximum
            const int maxWaitMs = 3000;

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var mauiReady = false;

            // Register a simple receiver to be notified when MAUI signals readiness
            try
            {
                global::Android.Util.Log.Info("PCProfilesApp.Splash", "SplashActivity created");
                _receiver = new BroadcastReceiverImpl(() =>
                {
                    global::Android.Util.Log.Info("PCProfilesApp.Splash", "MAUI_READY received");
                    mauiReady = true;
                });
                RegisterReceiver(_receiver, new IntentFilter("com.companyname.pcprofilesapp.MAUI_READY"));
            }
            catch { /* non-fatal */ }

            // Start MainActivity immediately; keep this splash activity alive until we receive the readiness signal
            try
            {
                var intent = new Intent(this, typeof(MainActivity));
                StartActivity(intent);
            }
            catch { }

            // Wait until both minimum time elapsed and MAUI signals ready, or until max wait
            Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        if ((stopwatch.ElapsedMilliseconds >= minMs && mauiReady) || stopwatch.ElapsedMilliseconds >= maxWaitMs)
                            break;
                        await Task.Delay(100);
                    }
                }
                catch { }

                // Unregister receiver and finish splash
                try { if (_receiver != null) UnregisterReceiver(_receiver); } catch { }
                try { RunOnUiThread(() => Finish()); } catch { }
            });
        }

        private class BroadcastReceiverImpl : BroadcastReceiver
        {
            private readonly Action _onReady;
            public BroadcastReceiverImpl(Action onReady) => _onReady = onReady;
            public override void OnReceive(Context? context, Intent? intent) => _onReady();
        }
    }
}
