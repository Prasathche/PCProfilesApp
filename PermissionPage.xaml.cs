using System;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
#if ANDROID
using Android.OS;
#endif

namespace PCProfilesApp
{
    public partial class PermissionPage : ContentPage
    {
        TaskCompletionSource<(bool writeGranted, bool btGranted)> _tcs = new TaskCompletionSource<(bool, bool)>();

        public PermissionPage()
        {
            InitializeComponent();
        }

        public Task<(bool writeGranted, bool btGranted)> Result => _tcs.Task;

        private async void OnCancelClicked(object? sender, EventArgs e)
        {
            _tcs.TrySetResult((false, false));
            await Navigation.PopModalAsync();
        }

        private async void OnGrantClicked(object? sender, EventArgs e)
        {
            // Disable buttons while requesting
            grantButton.IsEnabled = false;
            cancelButton.IsEnabled = false;

            bool writeGranted = false;
            bool btGranted = false;

#if ANDROID
            try
            {
                var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity as MainActivity;
                if (activity != null)
                {
                    try
                    {
                        writeGranted = await activity.RequestWriteSettingsPermissionAsync();
                    }
                    catch { writeGranted = false; }

                    try
                    {
                        if ((int)Build.VERSION.SdkInt >= 31)
                            btGranted = await activity.RequestBluetoothConnectPermissionAsync();
                        else
                            btGranted = true;
                    }
                    catch { btGranted = false; }
                }
            }
            catch { }
#endif

            _tcs.TrySetResult((writeGranted, btGranted));
            await Navigation.PopModalAsync();
        }
    }
}
