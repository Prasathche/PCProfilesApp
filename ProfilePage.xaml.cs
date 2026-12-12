using System.Linq;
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
using Android.Net.Wifi;
using Android.Provider;
using Android.OS;
using Android.App;
using Android.Content.PM;
using Android;
using AndroidX.Core.Content;
using AndroidX.Core.App;
#endif

namespace PCProfilesApp
{
    public partial class ProfilePage : ContentPage
    {
        List<Profile> profiles = new();
        private string selectedRingtoneUri = string.Empty;
        private string selectedRingtoneName = "Select Ringtone";
        private string? originalProfileName;
        // (was userSelectedRingtone) no longer needed
        private System.Collections.Generic.List<string> appsToLaunch = new();

        public ProfilePage()
        {
            InitializeComponent();
            ringtoneButton.Clicked += OnRingtoneButtonClicked;
        }

        // --------------------------
        // Load data when page opens
        // --------------------------
        protected override async void OnAppearing()
        {
            base.OnAppearing();
            profiles = await ProfileService.LoadProfilesAsync();

            // Distinguish between editing an existing saved profile vs creating a new one.
            // If the BindingContext is a Profile and it matches an entry in persisted profiles
            // (by name), treat it as editing. Otherwise treat as a new profile and do NOT
            // replace the existing BindingContext object — preserve it so fields aren't lost
            // when returning from modal pages like the AppPicker.

            if (BindingContext is Profile bound && profiles.Any(p => p.Name == bound.Name))
            {
                // Editing existing profile
                originalProfileName = bound.Name;
                headerTitleLabel.Text = "Edit Profile";
                this.Title = headerTitleLabel.Text;

                // Populate UI from the bound profile
                nameEntry.Text = bound.Name;
                mediaSlider.Value = bound.MediaVolume;
                alarmSlider.Value = bound.AlarmVolume;
                notificationSlider.Value = bound.NotificationVolume;
                brightnessSlider.Value = bound.Brightness;

                // Load ringtone from profile
                if (!string.IsNullOrWhiteSpace(bound.RingtoneUri))
                {
                    selectedRingtoneUri = bound.RingtoneUri;
#if ANDROID
                    try
                    {
                        var uri = Android.Net.Uri.Parse(selectedRingtoneUri);
                        var rt = RingtoneManager.GetRingtone(Platform.CurrentActivity, uri);
                        selectedRingtoneName = rt?.GetTitle(Platform.CurrentActivity)
                                               ?? bound.RingtoneTitle
                                               ?? "Select Ringtone";
                    }
                    catch
                    {
                        selectedRingtoneName = bound.RingtoneTitle ?? "Select Ringtone";
                    }
#else
                    selectedRingtoneName = bound.RingtoneTitle ?? "Select Ringtone";
#endif
                }
                else if (!string.IsNullOrWhiteSpace(bound.RingtoneTitle))
                {
                    selectedRingtoneName = bound.RingtoneTitle;
                }

                ringtoneButton.Text = selectedRingtoneName;
                try { ringtoneSlider.Value = bound.RingtoneVolume; } catch { }

                // Load toggle preferences
                bluetoothSwitch.IsToggled = bound.IsBluetoothEnabled;
                wifiSwitch.IsToggled = bound.IsWifiEnabled;

                // Load apps to launch and keep reference to same list
                appsToLaunch = bound.AppsToLaunch ?? new System.Collections.Generic.List<string>();
                UpdateAppsSummary();
            }
            else
            {
                // New profile flow. If a caller has already provided a Profile instance as the
                // BindingContext (e.g., a previously-created new profile), preserve it. Do NOT
                // replace BindingContext because that would discard user-entered values when the
                // page reappears after modal navigation.
                Profile newBound;
                var createdHere = false;
                if (BindingContext is Profile existingUnsaved)
                {
                    newBound = existingUnsaved;
                }
                else
                {
                    newBound = new Profile();
                    BindingContext = newBound;
                    createdHere = true;
                }

                headerTitleLabel.Text = "Create Profile";
                this.Title = headerTitleLabel.Text;

                ringtoneButton.Text = string.IsNullOrWhiteSpace(newBound.RingtoneTitle) ? "Select Ringtone" : newBound.RingtoneTitle;
                bluetoothSwitch.IsToggled = newBound.IsBluetoothEnabled;
                wifiSwitch.IsToggled = newBound.IsWifiEnabled;
                appsToLaunch = newBound.AppsToLaunch ?? new System.Collections.Generic.List<string>();

                // New profile: default ringtone slider to 0 only when we created the
                // new Profile instance here. If the BindingContext was provided by
                // the caller (e.g. user started creating a profile and returned from
                // a modal picker), preserve any previously-entered values.
                if (createdHere)
                {
                    try
                    {
                        ringtoneSlider.Value = 0;
                        // Also set the bound profile's ringtone volume to 0 so saving picks it up
                        newBound.RingtoneVolume = 0;
                    }
                    catch { }
                }
                UpdateAppsSummary();
            }
        }

        // --------------------------
        // SAVE PROFILE
        // --------------------------
        private async void OnSaveClicked(object? sender, EventArgs? e)
        {
            profiles = await ProfileService.LoadProfilesAsync();
            // Validate required fields and collect missing ones
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(nameEntry.Text))
                missing.Add("Profile Name");

            if (string.IsNullOrWhiteSpace(selectedRingtoneName) ||
                string.Equals(selectedRingtoneName, "Select Ringtone", StringComparison.OrdinalIgnoreCase))
                missing.Add("Ringtone");

            if (missing.Count > 0)
            {
                // Build concise missing fields message
                var lines = missing.Select(m => $"Missing: {m}");
                var msg = string.Join("\n", lines);
                // Show error popup (non-blocking) and do not navigate
                _ = ShowAutoPopup(msg);
                return;
            }

            // Do not allow saving if ringtone volume is zero (user must select audible ringtone level)
            try
            {
                if ((int)ringtoneSlider.Value == 0)
                {
                    _ = ShowAutoPopup("Ringtone volume cannot be 0%. Please increase it before saving.");
                    return;
                }
            }
            catch
            {
                // If ringtoneSlider is unexpectedly null, fall back to existing behavior (allow save to proceed to other checks)
            }

            // Ensure the profile name is capitalized (first letter uppercase)
            var rawName = (nameEntry.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(rawName))
            {
                rawName = char.ToUpper(rawName[0]) + (rawName.Length > 1 ? rawName.Substring(1) : string.Empty);
            }

            // Enforce maximum length of 15 characters
            if (!string.IsNullOrEmpty(rawName) && rawName.Length > 15)
            {
                rawName = rawName.Substring(0, 15);
                _ = ShowAutoPopup("Name truncated to 15 characters");
            }

            var newProfile = new Profile
            {
                Name = rawName,
                RingtoneUri = selectedRingtoneUri ?? string.Empty,
                RingtoneTitle = selectedRingtoneName != "Select Ringtone" ? selectedRingtoneName : string.Empty,
                Ringtone = selectedRingtoneName != "Select Ringtone" ? selectedRingtoneName : string.Empty,
                RingtoneVolume = (int)ringtoneSlider.Value,
                MediaVolume = (int)mediaSlider.Value,
                AlarmVolume = (int)alarmSlider.Value,
                NotificationVolume = (int)notificationSlider.Value,
                Brightness = brightnessSlider.Value,
                IsBluetoothEnabled = bluetoothSwitch.IsToggled,
                IsWifiEnabled = wifiSwitch.IsToggled,
                AppsToLaunch = appsToLaunch
            };

            Profile? existingProfile = null;

            if (!string.IsNullOrEmpty(originalProfileName))
                existingProfile = profiles.Find(p => p.Name == originalProfileName);
            else
                existingProfile = profiles.Find(p => p.Name == newProfile.Name);

            if (existingProfile != null)
            {
                // Update existing
                existingProfile.Name = newProfile.Name;
                existingProfile.RingtoneUri = newProfile.RingtoneUri;
                existingProfile.RingtoneTitle = newProfile.RingtoneTitle;
                existingProfile.Ringtone = newProfile.Ringtone;
                existingProfile.MediaVolume = newProfile.MediaVolume;
                existingProfile.AlarmVolume = newProfile.AlarmVolume;
                existingProfile.NotificationVolume = newProfile.NotificationVolume;
                existingProfile.RingtoneVolume = newProfile.RingtoneVolume;
                existingProfile.Brightness = newProfile.Brightness;
                existingProfile.IsBluetoothEnabled = newProfile.IsBluetoothEnabled;
                existingProfile.IsWifiEnabled = newProfile.IsWifiEnabled;
                existingProfile.AppsToLaunch = new System.Collections.Generic.List<string>(newProfile.AppsToLaunch ?? new System.Collections.Generic.List<string>());
            }
            else
            {
                // Add new
                profiles.Add(newProfile);
            }

            await ProfileService.SaveProfilesAsync(profiles);

            // Success: show non-blocking auto-dismiss message for 3 seconds (do not block), then navigate back
            _ = ShowAutoPopup("Profile saved successfully");
            // Notify listeners that profiles changed so UI can refresh immediately
            WeakReferenceMessenger.Default.Send(new ProfilesChangedMessage());
            // Use Shell navigation when available to return to the previous page
            try { await Shell.Current.GoToAsync(".."); } catch { await Navigation.PopAsync(); }
        }

        // Reusable helper to show a non-blocking auto-dismiss popup. Uses CommunityToolkit Snackbar first,
        // falls back to Android Toast, then DisplayAlert as final fallback.
        private async Task ShowAutoPopup(string message)
        {
            var duration = TimeSpan.FromSeconds(3);

#if ANDROID
            try
            {
                var ctx = Android.App.Application.Context;
                MainThread.BeginInvokeOnMainThread(() => Android.Widget.Toast.MakeText(ctx, message, Android.Widget.ToastLength.Long)?.Show());
                // don't await here — allow the toast to display while we continue
                return;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ShowAutoPopup: Toast failed: {ex}");
            }
#endif

            // Fallback to CommunityToolkit Snackbar if toast isn't available
            try
            {
                var snackbar = Snackbar.Make(message, duration: duration);
                if (snackbar != null)
                    await snackbar.Show();
                return;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ShowAutoPopup: Snackbar failed: {ex}");
            }

            // Final fallback: log the message if snackbar/toast paths fail
            System.Diagnostics.Debug.WriteLine($"ShowAutoPopup (fallback): {message}");
        }

        private void UpdateAppsSummary()
        {
            if (appsSummaryLabel == null)
                return;

            if (appsToLaunch == null || appsToLaunch.Count == 0)
                appsSummaryLabel.Text = "No apps selected";
            else
            {
                try
                {
#if ANDROID
                    var activity = Platform.CurrentActivity as Android.App.Activity;
                    if (activity != null)
                    {
                        var pm = activity.PackageManager;
                        var names = new System.Collections.Generic.List<string>();
                        foreach (var pkg in appsToLaunch)
                        {
                            try
                            {
                                var ai = pm?.GetApplicationInfo(pkg, 0);
                                if (ai == null)
                                {
                                    names.Add(pkg);
                                    continue;
                                }
                                var label = pm?.GetApplicationLabel(ai)?.ToString() ?? pkg;
                                names.Add(label);
                            }
                            catch
                            {
                                names.Add(pkg);
                            }
                        }

                        appsSummaryLabel.Text = $"Apps Selected: {string.Join(", ", names)}";
                        return;
                    }
#endif
                    // Fallback: show package names/count
                    appsSummaryLabel.Text = $"Apps Selected: {string.Join(", ", appsToLaunch)}";
                }
                catch
                {
                    appsSummaryLabel.Text = $"{appsToLaunch.Count} app(s) selected";
                }
            }
        }

        private async void OnSelectAppsClicked(object? sender, EventArgs e)
        {
            try
            {
                var picker = new AppPickerPage(appsToLaunch);
                await Navigation.PushModalAsync(picker);
                var selected = await picker.Result;
                if (selected != null)
                {
                    appsToLaunch = selected;
                    UpdateAppsSummary();

                    // If editing existing bound profile, update it in-memory
                    if (BindingContext is Profile bound)
                    {
                        bound.AppsToLaunch = new System.Collections.Generic.List<string>(appsToLaunch);
                    }
                    else
                    {
                        // For new profiles BindingContext was initialized in OnAppearing;
                        // simply update the bound profile's AppsToLaunch if available.
                        if (BindingContext is Profile newBound)
                        {
                            newBound.AppsToLaunch = new System.Collections.Generic.List<string>(appsToLaunch);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"OnSelectAppsClicked error: {ex}");
                await ShowAutoPopup("Unable to open app picker.");
            }
        }

        // ------------------------------------------
        // RINGTONE PICKER OPEN
        // ------------------------------------------
        private async void OnRingtoneButtonClicked(object? sender, EventArgs? e)
        {
            await PickRingtoneAsync();
        }

        // ------------------------------------------
        // RINGTONE PICKER IMPLEMENTATION
        // ------------------------------------------
        private async Task PickRingtoneAsync()
        {
#if ANDROID
            try
            {
                var intent = new Intent(RingtoneManager.ActionRingtonePicker);
                intent.PutExtra(RingtoneManager.ExtraRingtoneType, (int)RingtoneType.Ringtone);
                intent.PutExtra(RingtoneManager.ExtraRingtoneShowDefault, true);
                intent.PutExtra(RingtoneManager.ExtraRingtoneShowSilent, true);

                // Preselect existing ringtone
                if (!string.IsNullOrWhiteSpace(selectedRingtoneUri))
                {
                    try
                    {
                        var existing = Android.Net.Uri.Parse(selectedRingtoneUri);
                        intent.PutExtra("android.intent.extra.ringtone.EXISTING_URI", existing);
                    }
                    catch { }
                }

                var tcs = new TaskCompletionSource<string?>();
                MainActivity.RingtonePickerTcs = tcs;

                var activity = Platform.CurrentActivity;
                if (activity == null)
                {
                    await ShowAutoPopup("Unable to access Android activity.");
                    return;
                }

                activity.StartActivityForResult(intent, MainActivity.RingtonePickerRequestCode);

                var result = await tcs.Task.ConfigureAwait(false);

                // Apply result on main thread
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    if (!string.IsNullOrEmpty(result))
                    {
                        selectedRingtoneUri = result;
                        try
                        {
                            var uri = Android.Net.Uri.Parse(result);
                            var rt = RingtoneManager.GetRingtone(Platform.CurrentActivity, uri);
                            selectedRingtoneName = rt?.GetTitle(Platform.CurrentActivity) ?? result;
                        }
                        catch
                        {
                            selectedRingtoneName = result;
                        }

                        ringtoneButton.Text = selectedRingtoneName;
                        // mark that user explicitly selected a ringtone (no longer tracked in a field)

                        // If editing an existing profile, update immediately in memory
                        if (BindingContext is Profile bound)
                        {
                            bound.RingtoneUri = selectedRingtoneUri;
                            bound.RingtoneTitle = selectedRingtoneName;
                            bound.Ringtone = selectedRingtoneName;
                        }
                    }
                });
            }
            catch (Exception)
            {
                await ShowAutoPopup("Unable to open ringtone picker.");
            }
#else
            await ShowAutoPopup("Ringtone selection is only available on Android.");
#endif
        }

        // ---------------------------
        // Simple preference toggle handlers
        // ---------------------------
        private void OnBluetoothToggled(object? sender, ToggledEventArgs e)
        {
            // Simply store the user's preference - no system-level changes
            // The toggle value will be saved to the profile when the user clicks Save
            
            // If editing an existing profile, update immediately in memory
            if (BindingContext is Profile bound)
            {
                bound.IsBluetoothEnabled = e.Value;
            }
        }

        private void OnWifiToggled(object? sender, ToggledEventArgs e)
        {
            // Simply store the user's preference - no system-level changes
            // The toggle value will be saved to the profile when the user clicks Save
            
            // If editing an existing profile, update immediately in memory
            if (BindingContext is Profile bound)
            {
                bound.IsWifiEnabled = e.Value;
            }
        }

        private async void OnProfileBackClicked(object? sender, EventArgs? e)
        {
            // Pop the page when the header back button is clicked
            if (Navigation != null && Navigation.NavigationStack.Count > 0)
            {
                await Navigation.PopAsync();
            }
        }
    }
}