#if ANDROID
using Android;
using Android.App;
using Android.Bluetooth;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using CommunityToolkit.Mvvm.Messaging;
using PCProfilesApp.Models;

namespace PCProfilesApp
{
    [Activity(
        Theme = "@style/Maui.SplashTheme",
        MainLauncher = true,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
            ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize |
            ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        public const int RingtonePickerRequestCode = 9001;
        private const int BluetoothPermissionRequestCode = 9002;

        private TaskCompletionSource<bool>? _bluetoothPermissionCompletion;
        public static TaskCompletionSource<string?>? RingtonePickerTcs { get; set; }

        public Task<bool> RequestBluetoothConnectPermissionAsync()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31))
                return Task.FromResult(true);

            if (ContextCompat.CheckSelfPermission(this, Manifest.Permission.BluetoothConnect) ==
                Permission.Granted)
                return Task.FromResult(true);

            _bluetoothPermissionCompletion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            ActivityCompat.RequestPermissions(
                this,
                new[] { Manifest.Permission.BluetoothConnect },
                BluetoothPermissionRequestCode);
            return _bluetoothPermissionCompletion.Task;
        }

        public Task<bool> RequestWriteSettingsPermissionAsync()
        {
            if (Build.VERSION.SdkInt < BuildVersionCodes.M || Settings.System.CanWrite(this))
                return Task.FromResult(true);

            var intent = new Intent(Settings.ActionManageWriteSettings);
            intent.SetData(Android.Net.Uri.Parse($"package:{PackageName}"));
            StartActivity(intent);
            return Task.FromResult(false);
        }

        public async Task<bool> ToggleBluetoothAsync(bool enabled)
        {
            // Android 12+ requires the Nearby devices / BLUETOOTH_CONNECT permission.
            if (OperatingSystem.IsAndroidVersionAtLeast(31) &&
                !await RequestBluetoothConnectPermissionAsync())
                return false;

            // Android 13+ does not permit apps to toggle Bluetooth directly.
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
                return false;

            var bluetoothManager = (BluetoothManager?)GetSystemService(BluetoothService);
            var adapter = bluetoothManager?.Adapter;
            if (adapter == null)
                return false;

            if (adapter.IsEnabled == enabled)
                return true;

            var changed = enabled ? adapter.Enable() : adapter.Disable();
            if (changed)
                WeakReferenceMessenger.Default.Send(new BluetoothStateChangedMessage(enabled));

            return changed;
        }

        public override void OnRequestPermissionsResult(
            int requestCode,
            string[] permissions,
            Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);

            if (requestCode != BluetoothPermissionRequestCode)
                return;

            _bluetoothPermissionCompletion?.TrySetResult(
                grantResults.Length > 0 && grantResults[0] == Permission.Granted);
            _bluetoothPermissionCompletion = null;
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);

            if (requestCode != RingtonePickerRequestCode)
                return;

            string? pickedUri = null;
            if (resultCode == Result.Ok && data != null)
            {
                var uri = OperatingSystem.IsAndroidVersionAtLeast(33)
                    ? data.GetParcelableExtra("android.intent.extra.ringtone.PICKED_URI", Java.Lang.Class.FromType(typeof(Android.Net.Uri))) as Android.Net.Uri
                    : data.GetParcelableExtra("android.intent.extra.ringtone.PICKED_URI") as Android.Net.Uri;
                pickedUri = uri?.ToString();
            }
            RingtonePickerTcs?.TrySetResult(pickedUri);
            RingtonePickerTcs = null;
        }
    }
}
#endif
