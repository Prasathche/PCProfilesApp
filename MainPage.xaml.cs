using PCProfilesApp.Models;
using PCProfilesApp.Services;
using Microsoft.Maui.ApplicationModel;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
#if ANDROID
using Android.Content;
using Android.Media;
using Android.Net;
using Android.Bluetooth;
using Android.App;
using Android.Provider;
using Android.OS;
using AndroidX.Core.Content;
#endif

namespace PCProfilesApp
{
    public partial class MainPage : ContentPage
    {
        List<Profile> profiles = new();

        private Profile? _pendingDeleteProfile = null;
        private DateTime _pendingDeleteRequestedAt = DateTime.MinValue;
        private readonly TimeSpan _deleteConfirmWindow = TimeSpan.FromSeconds(6);

        private static bool _permissionsPrompted = false;

        public MainPage()
        {
            InitializeComponent();

#if ANDROID
            try { global::Android.Util.Log.Info("PCProfilesApp.Main", "MainPage ctor completed"); } catch { }
#endif

            WeakReferenceMessenger.Default.Register<MainPage, ProfilesChangedMessage>(
                this,
                (recipient, message) => _ = recipient.RefreshProfilesAsync());
            WeakReferenceMessenger.Default.Register<MainPage, BluetoothStateChangedMessage>(
                this,
                (recipient, message) => MainThread.BeginInvokeOnMainThread(
                    () => _ = recipient.ShowFlyout(message.Value ? "Bluetooth enabled" : "Bluetooth disabled")));
        }

        private async Task RefreshProfilesAsync()
        {
            try
            {
                profiles = await ProfileService.LoadProfilesAsync();
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    profilesList.ItemsSource = null;
                    profilesList.ItemsSource = profiles;
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Profile refresh error: {ex}");
            }
        }

        // 🔴 DO NOT use async void for startup logic
        protected override void OnAppearing()
        {
            base.OnAppearing();
            _ = LoadPageAsync(); // fire-and-forget safely
        }

        // ✅ Safe startup logic
        private async Task LoadPageAsync()
        {
            try
            {
                // 1️⃣ Show cached data immediately
                var cached = ProfileService.GetCachedProfiles();
                if (cached != null)
                {
                    profiles = cached;
                    await MainThread.InvokeOnMainThreadAsync(() =>
                        profilesList.ItemsSource = profiles);
                }
                else
                {
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        loadingOverlay.IsVisible = true;
                        loadingIndicator.IsRunning = true;
                    });
                }

                // 2️⃣ Load fresh data in background
                var fresh = await ProfileService.LoadProfilesAsync().ConfigureAwait(false);

                // 3️⃣ Update UI after first render
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    profiles = fresh;
                    profilesList.ItemsSource = null;
                    profilesList.ItemsSource = profiles;
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Startup load error: {ex}");
            }
            finally
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    loadingIndicator.IsRunning = false;
                    loadingOverlay.IsVisible = false;
                });

#if ANDROID
                try
                {
                    global::Android.Util.Log.Info("PCProfilesApp.Main", "UI_READY_MARKER");
                    // Prompt for necessary runtime permissions once at startup so the user can grant them
                    try
                    {
                        var mainAct = Platform.CurrentActivity as MainActivity;
                        if (mainAct != null && !_permissionsPrompted)
                        {
                            _permissionsPrompted = true;
                            try
                            {
                                await MainThread.InvokeOnMainThreadAsync(async () =>
                                {
                                    try
                                    {
                                        var bt = await mainAct.RequestBluetoothConnectPermissionAsync().ConfigureAwait(false);
                                        if (!bt)
                                        {
                                            await ShowFlyout("Bluetooth permission is required for Bluetooth control.");
                                            try
                                            {
                                                var act = Platform.CurrentActivity;
                                                if (act != null)
                                                {
                                                    var intent = new Android.Content.Intent(Android.Provider.Settings.ActionApplicationDetailsSettings,
                                                        Android.Net.Uri.Parse($"package:{act.PackageName}"));
                                                    intent.AddFlags(Android.Content.ActivityFlags.NewTask);
                                                    act.StartActivity(intent);
                                                }
                                            }
                                            catch { }
                                        }

                                        var write = await mainAct.RequestWriteSettingsPermissionAsync().ConfigureAwait(false);
                                        if (!write)
                                            await ShowFlyout("Please grant Modify system settings to allow ringtone/brightness changes.");
                                    }
                                    catch { }
                                });
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                catch { }
#endif
            }
        }

        // =========================
        // UI Helpers
        // =========================
        private async Task ShowFlyout(string message)
        {
#if ANDROID
            try
            {
                var ctx = Android.App.Application.Context;
                MainThread.BeginInvokeOnMainThread(() =>
                    Android.Widget.Toast.MakeText(ctx, message, Android.Widget.ToastLength.Long)?.Show());
                return;
            }
            catch { }
#endif
            try
            {
                var snackbar = Snackbar.Make(message, duration: TimeSpan.FromSeconds(3));
                if (snackbar != null)
                    await snackbar.Show();
            }
            catch { }
        }

        // =========================
        // Button Handlers
        // =========================
        private async void OnAddProfileClicked(object? sender, EventArgs? e)
        {
            await Shell.Current.GoToAsync("profile");
        }

        private async void OnEditClicked(object? sender, EventArgs? e)
        {
            if ((sender as VisualElement)?.BindingContext is Profile profile)
            {
                var page = new ProfilePage { BindingContext = profile };
                await Navigation.PushAsync(page);
            }
        }

        private async void OnDeleteClicked(object? sender, EventArgs? e)
        {
            if ((sender as VisualElement)?.BindingContext is not Profile profile)
                return;

            var now = DateTime.UtcNow;
            if (_pendingDeleteProfile == profile &&
                (now - _pendingDeleteRequestedAt) <= _deleteConfirmWindow)
            {
                profiles.Remove(profile);
                await ProfileService.SaveProfilesAsync(profiles);
                profilesList.ItemsSource = null;
                profilesList.ItemsSource = profiles;
                _pendingDeleteProfile = null;
                await ShowFlyout($"Profile '{profile.Name}' deleted");
            }
            else
            {
                _pendingDeleteProfile = profile;
                _pendingDeleteRequestedAt = now;
                await ShowFlyout($"Tap Delete again within {_deleteConfirmWindow.TotalSeconds}s to confirm");
            }
        }

        private async void OnProfileTapped(object? sender, EventArgs e)
        {
            if ((sender as VisualElement)?.BindingContext is not Profile profile)
                return;

            var (success, results) = await ApplyProfileAsync(profile);
            await ShowFlyout(success
                ? $"{profile.Name} profile applied"
                : string.Join("\n", results));
        }

        // =========================
        // Apply Profile (unchanged)
        // =========================
        private async Task<(bool anySucceeded, List<string> results)> ApplyProfileAsync(Profile p)
        {
#if ANDROID
            bool anySucceeded = false;
            var results = new List<string>();
            var ctx = Android.App.Application.Context;

            try
            {
                var audio = ctx.GetSystemService(Context.AudioService) as AudioManager;
                if (audio != null)
                {
                    void SetVol(Android.Media.Stream s, int percent, string name)
                    {
                        try
                        {
                            var max = audio.GetStreamMaxVolume(s);
                            audio.SetStreamVolume(s, (percent * max) / 100, 0);
                            anySucceeded = true;
                            results.Add($"{name}: OK");
                        }
                        catch (Exception ex)
                        {
                            results.Add($"{name}: Failed ({ex.Message})");
                        }
                    }

                    SetVol(Android.Media.Stream.Music, p.MediaVolume, "Media");
                    SetVol(Android.Media.Stream.Alarm, p.AlarmVolume, "Alarm");
                    SetVol(Android.Media.Stream.Notification, p.NotificationVolume, "Notification");
                    SetVol(Android.Media.Stream.Ring, p.RingtoneVolume, "Ringtone");
                }
            }
            catch (Exception ex)
            {
                results.Add($"Apply failed: {ex.Message}");
            }

            // Additional Android-specific settings: ringtone, brightness, Bluetooth, apps
            try
            {
                // Request WRITE_SETTINGS if needed for ringtone/brightness
                var needsWriteSettings = !string.IsNullOrWhiteSpace(p.RingtoneUri) || p.Brightness > 0.0;
                var mainAct = Platform.CurrentActivity as MainActivity;
                if (needsWriteSettings && mainAct != null)
                {
                    try
                    {
                        var granted = await mainAct.RequestWriteSettingsPermissionAsync().ConfigureAwait(false);
                        if (!granted)
                            results.Add("WriteSettings: Permission denied");
                    }
                    catch { results.Add("WriteSettings: Request failed"); }
                }

                // Set default ringtone (if provided)
                if (!string.IsNullOrWhiteSpace(p.RingtoneUri))
                {
                    try
                    {
                        var act = Platform.CurrentActivity;
                        if (act != null)
                        {
                            var uri = Android.Net.Uri.Parse(p.RingtoneUri);
                            Android.Media.RingtoneManager.SetActualDefaultRingtoneUri(act, Android.Media.RingtoneType.Ringtone, uri);
                            anySucceeded = true;
                            results.Add("Ringtone: OK");
                        }
                        else results.Add("Ringtone: Activity unavailable");
                    }
                    catch (System.Exception ex)
                    {
                        results.Add($"Ringtone: Failed ({ex.Message})");
                    }
                }

                // Set system brightness (0.0 - 1.0 scaled to 0-255)
                try
                {
                    if (p.Brightness >= 0)
                    {
                        var resolver = Android.App.Application.Context.ContentResolver;
                        var bright = (int)(p.Brightness * 255);
                        Android.Provider.Settings.System.PutInt(resolver, Android.Provider.Settings.System.ScreenBrightness, bright);
                        anySucceeded = true;
                        results.Add("Brightness: OK");
                    }
                }
                catch (System.Exception ex)
                {
                    results.Add($"Brightness: Failed ({ex.Message})");
                }

                // Apply Android Do Not Disturb using Priority interruptions.
                if (p.IsDoNotDisturbEnabled)
                {
                    try
                    {
                        var notificationManager = (Android.App.NotificationManager?)
                            ctx.GetSystemService(Android.Content.Context.NotificationService);
                        if (notificationManager == null)
                        {
                            results.Add("Do Not Disturb: Notification service unavailable");
                        }
                        else if (!notificationManager.IsNotificationPolicyAccessGranted)
                        {
                            var dndIntent = new Android.Content.Intent(Android.Provider.Settings.ActionNotificationPolicyAccessSettings);
                            dndIntent.AddFlags(Android.Content.ActivityFlags.NewTask);
                            ctx.StartActivity(dndIntent);
                            results.Add("Do Not Disturb: Allow SmartProfiles access, then apply this profile again");
                        }
                        else
                        {
                            notificationManager.SetInterruptionFilter(Android.App.InterruptionFilter.Priority);
                            anySucceeded = true;
                            results.Add("Do Not Disturb: Priority only enabled");
                        }
                    }
                    catch (System.Exception ex)
                    {
                        results.Add($"Do Not Disturb: Failed ({ex.Message})");
                    }
                }

                else
                {
                    try
                    {
                        var notificationManager = (Android.App.NotificationManager?)
                            ctx.GetSystemService(Android.Content.Context.NotificationService);
                        if (notificationManager != null && notificationManager.IsNotificationPolicyAccessGranted)
                        {
                            notificationManager.SetInterruptionFilter(Android.App.InterruptionFilter.All);
                            results.Add("Do Not Disturb: Turned off");
                        }
                    }
                    catch (System.Exception ex)
                    {
                        results.Add($"Do Not Disturb: Unable to turn off ({ex.Message})");
                    }
                }

                // Apply Bluetooth preference using the supported Android mechanism.
                try
                {
                    var bluetoothManager = (Android.Bluetooth.BluetoothManager?)
                        Android.App.Application.Context.GetSystemService(Android.Content.Context.BluetoothService);
                    var adapter = bluetoothManager?.Adapter;

                    if (adapter == null)
                    {
                        results.Add("Bluetooth: This device does not have a Bluetooth adapter");
                    }
                    else
                    {
                        // Reading Bluetooth state requires BLUETOOTH_CONNECT on Android 12+.
                        var permissionGranted = mainAct == null ||
                            !OperatingSystem.IsAndroidVersionAtLeast(31) ||
                            await mainAct.RequestBluetoothConnectPermissionAsync();

                        if (!permissionGranted)
                        {
                            results.Add("Bluetooth: Nearby devices permission was not granted");
                        }
                        else if (adapter.IsEnabled == p.IsBluetoothEnabled)
                        {
                            results.Add($"Bluetooth: Already {(p.IsBluetoothEnabled ? "enabled" : "disabled")}");
                        }
                        else if (OperatingSystem.IsAndroidVersionAtLeast(33))
                        {
                            // Android 13+ blocks apps from enabling/disabling Bluetooth directly.
                            // Enabling uses the OS confirmation dialog; disabling must be done in Settings.
                            var act = Platform.CurrentActivity;
                            if (act == null)
                            {
                                results.Add("Bluetooth: Unable to open Android Bluetooth controls");
                            }
                            else if (p.IsBluetoothEnabled)
                            {
                                var intent = new Android.Content.Intent(Android.Bluetooth.BluetoothAdapter.ActionRequestEnable);
                                act.StartActivity(intent);
                                results.Add("Bluetooth: Confirm the Android prompt to enable Bluetooth");
                            }
                            else
                            {
                                var intent = new Android.Content.Intent(Android.Provider.Settings.ActionBluetoothSettings);
                                act.StartActivity(intent);
                                results.Add("Bluetooth: Turn off Bluetooth in Android Settings");
                            }
                        }
                        else if (mainAct != null)
                        {
                            var changed = await mainAct.ToggleBluetoothAsync(p.IsBluetoothEnabled);
                            results.Add(changed
                                ? $"Bluetooth: {(p.IsBluetoothEnabled ? "enable" : "disable")} request accepted"
                                : "Bluetooth: Android did not accept the toggle request");
                            if (changed)
                                anySucceeded = true;
                        }
                        else
                        {
                            results.Add("Bluetooth: Main activity unavailable");
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    results.Add($"Bluetooth: Failed ({ex.Message})");
                }


                // Android 10+ does not allow ordinary apps to toggle Wi-Fi directly.
                // Open the system Internet panel so the user can confirm/change Wi-Fi.
                try
                {
                    var act = Platform.CurrentActivity;
                    if (act != null)
                    {
                        var wifiManager = (Android.Net.Wifi.WifiManager?)
                            Android.App.Application.Context.GetSystemService(Android.Content.Context.WifiService);
                        var wifiAlreadyMatches = wifiManager != null &&
                            wifiManager.IsWifiEnabled == p.IsWifiEnabled;

                        if (wifiAlreadyMatches)
                        {
                            results.Add($"Wi-Fi: Already {(p.IsWifiEnabled ? "enabled" : "disabled")}");
                        }
                        else
                        {
                            try
                            {
                                act.StartActivity(new Android.Content.Intent("android.settings.panel.action.INTERNET_CONNECTIVITY"));
                                results.Add($"Wi-Fi: Use the Android Internet panel to turn it {(p.IsWifiEnabled ? "on" : "off")}");
                            }
                            catch
                            {
                                act.StartActivity(new Android.Content.Intent(Android.Provider.Settings.ActionWifiSettings));
                                results.Add("Wi-Fi: Change the setting in Android Wi-Fi Settings");
                            }
                        }
                    }
                    else results.Add("Wi-Fi: Android activity unavailable");
                }
                catch (System.Exception ex)
                {
                    results.Add($"Wi-Fi: Unable to open Android controls ({ex.Message})");
                }

                // Device Location is controlled by Android. Open system Location Settings
                // when the saved profile's requested state differs from the current state.
                try
                {
                    var act = Platform.CurrentActivity;
                    if (act != null)
                    {
                        var locationManager = (Android.Locations.LocationManager?)
                            Android.App.Application.Context.GetSystemService(Android.Content.Context.LocationService);
                        var locationAlreadyMatches = false;
                        if (locationManager != null)
                        {
                            if (OperatingSystem.IsAndroidVersionAtLeast(28))
                                locationAlreadyMatches = locationManager.IsLocationEnabled == p.IsLocationEnabled;
                            else
                            {
                                var gpsEnabled = locationManager.IsProviderEnabled(Android.Locations.LocationManager.GpsProvider);
                                var networkEnabled = locationManager.IsProviderEnabled(Android.Locations.LocationManager.NetworkProvider);
                                locationAlreadyMatches = (gpsEnabled || networkEnabled) == p.IsLocationEnabled;
                            }
                        }

                        if (locationAlreadyMatches)
                        {
                            results.Add($"Location: Already {(p.IsLocationEnabled ? "enabled" : "disabled")}");
                        }
                        else if (p.IsLocationEnabled)
                        {
                            // Only open Location Settings when the profile requests ON and
                            // Android reports that device Location is currently OFF.
                            act.StartActivity(new Android.Content.Intent(Android.Provider.Settings.ActionLocationSourceSettings));
                            results.Add("Location: Turn on device Location, then return to SmartProfiles");
                        }
                        else
                        {
                            // Android does not let ordinary apps switch device Location OFF.
                            // Avoid repeatedly opening Settings for profiles that request OFF.
                            results.Add("Location: To turn it off, use Android Quick Settings");
                        }
                    }
                    else results.Add("Location: Android activity unavailable");
                }
                catch (System.Exception ex)
                {
                    results.Add($"Location: Unable to open Android controls ({ex.Message})");
                }

                // Launch selected apps (package names)
                try
                {
                    var ctxApp = Android.App.Application.Context;
                    if (p.AppsToLaunch != null && p.AppsToLaunch.Count > 0)
                    {
                        foreach (var pkg in p.AppsToLaunch)
                        {
                            try
                            {
                                var pm = ctxApp.PackageManager;
                                var intent = pm?.GetLaunchIntentForPackage(pkg);
                                if (intent != null)
                                {
                                    intent.AddFlags(Android.Content.ActivityFlags.NewTask);
                                    ctxApp.StartActivity(intent);
                                    anySucceeded = true;
                                }
                                else
                                {
                                    results.Add($"Launch {pkg}: No launch intent");
                                }
                            }
                            catch (System.Exception ex)
                            {
                                results.Add($"Launch {pkg}: Failed ({ex.Message})");
                            }
                        }
                        if (anySucceeded) results.Add("Apps: launch attempted");
                    }
                }
                catch { }
            }
            catch { }

            return (anySucceeded, results);
#else
            await ShowFlyout("Profile apply supported only on Android");
            return (false, new List<string>());
#endif
        }
    }
}
