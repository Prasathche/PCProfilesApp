using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.IO;
using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using System.Threading;
using System.Collections.Concurrent;

#if ANDROID
using Android.Content.PM;
using Android.Content;
using Android.App;
using Android.Graphics.Drawables;
#endif

namespace PCProfilesApp
{
    public partial class AppPickerPage : ContentPage
    {
        TaskCompletionSource<List<string>>? _tcs;

        // Cancellation for background icon loading so we can stop work when page disappears
        private CancellationTokenSource? _iconCts;

        // In-memory cache to avoid disk/IO on subsequent shows while app is running
        private static readonly ConcurrentDictionary<string, Microsoft.Maui.Controls.ImageSource> _memoryIconCache = new();

        public Task<List<string>> Result => (_tcs ??= new TaskCompletionSource<List<string>>()).Task;

        public class AppItem : INotifyPropertyChanged
        {
            private string _packageName = string.Empty;
            private string _label = string.Empty;
            private bool _isSelected;
            private Microsoft.Maui.Controls.ImageSource? _icon;

            public string PackageName
            {
                get => _packageName;
                set => SetProperty(ref _packageName, value);
            }

            public string Label
            {
                get => _label;
                set => SetProperty(ref _label, value);
            }

            public bool IsSelected
            {
                get => _isSelected;
                set => SetProperty(ref _isSelected, value);
            }

            public Microsoft.Maui.Controls.ImageSource? Icon
            {
                get => _icon;
                set
                {
                    if (SetProperty(ref _icon, value))
                    {
                        OnPropertyChanged(nameof(IconVisibleSize));
                    }
                }
            }

            // Image size: 0 when no icon, 40 when icon available. Bound in XAML to collapse spacing before icons are loaded.
            public int IconVisibleSize => _icon != null ? 40 : 0;

            public event PropertyChangedEventHandler? PropertyChanged;

            protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }

            protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
            {
                if (EqualityComparer<T>.Default.Equals(field, value))
                    return false;
                field = value;
                OnPropertyChanged(propertyName);
                return true;
            }
        }

        // Store the PackageManager and current items so we can start icon loading later on demand
        private PackageManager? _pm;
        private ObservableCollection<AppItem>? _sortedItems;
        // In-memory lightweight cache of package + label to avoid re-querying PackageManager repeatedly
        private static List<(string PackageName, string Label)>? _appListCache;

        public AppPickerPage(List<string>? preselected = null)
        {
            InitializeComponent();

            appsListView.ItemsSource = new ObservableCollection<AppItem>();

            // Load installed launchable apps on Android; on other platforms show empty list and an info label
    #if ANDROID
            // Show loading overlay immediately
            try { MainThread.BeginInvokeOnMainThread(() => { loadingOverlay.IsVisible = true; loadingIndicator.IsRunning = true; }); } catch { }

            // If we have a cached lightweight app list, populate immediately to reduce launch latency
            if (_appListCache != null)
            {
                try
                {
                    var items = new ObservableCollection<AppItem>(_appListCache.Select(a => new AppItem { PackageName = a.PackageName, Label = a.Label, IsSelected = preselected != null && preselected.Contains(a.PackageName), Icon = null }));
                    _sortedItems = items;
                    _ = MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        appsListView.ItemsSource = items;
                        loadingIndicator.IsRunning = false;
                        loadingOverlay.IsVisible = false;
                    });
                }
                catch
                {
                    // Fall back to background load if cache reading fails
                    _ = Task.Run(() => LoadInstalledApps(preselected));
                }
            }
            else
            {
                // Start loading asynchronously to avoid blocking the UI thread
                _ = Task.Run(() => LoadInstalledApps(preselected));
            }
    #else
            appsListView.ItemsSource = new List<AppItem>();
    #endif
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            try
            {
                _iconCts?.Cancel();
                _iconCts?.Dispose();
                _iconCts = null;
            }
            catch { }
        }

#if ANDROID
        private void LoadInstalledApps(List<string>? preselected)
        {
            try
            {
                var activity = Platform.CurrentActivity as Activity;
                if (activity == null)
                {
                    MainThread.BeginInvokeOnMainThread(() => appsListView.ItemsSource = new ObservableCollection<AppItem>());
                    return;
                }

                var pm = activity.PackageManager;
                if (pm == null)
                {
                    MainThread.BeginInvokeOnMainThread(() => appsListView.ItemsSource = new ObservableCollection<AppItem>());
                    return;
                }

                // Use the MAIN+LAUNCHER intent to find all launchable apps
                var mainIntent = new Intent(Intent.ActionMain, null);
                mainIntent.AddCategory(Intent.CategoryLauncher);

                // Query on background thread (we are already running inside Task.Run from ctor)
                var resolveInfos = pm?.QueryIntentActivities(mainIntent, 0) ?? new System.Collections.Generic.List<ResolveInfo>();
                var myPackage = activity.PackageName;

                // Create lightweight AppItem entries (labels only) to populate the list quickly
                var items = new List<AppItem>(resolveInfos.Count);
                var addedPackages = new System.Collections.Generic.HashSet<string>();

                foreach (var ri in resolveInfos)
                {
                    try
                    {
                        var activityInfo = ri.ActivityInfo;
                        if (activityInfo == null)
                            continue;

                        var pkg = activityInfo.PackageName;
                        if (string.IsNullOrEmpty(pkg))
                            continue;

                        if (pkg == myPackage)
                            continue;

                        var label = ri.LoadLabel(pm)?.ToString() ?? pkg;
                        var isSel = preselected != null && preselected.Contains(pkg);

                        if (!addedPackages.Add(pkg))
                            continue;

                        items.Add(new AppItem { PackageName = pkg, Label = label, IsSelected = isSel, Icon = null });
                    }
                    catch { }
                }

                // Sort by label and set ItemsSource quickly on UI thread (use ObservableCollection for incremental updates)
                var sorted = new ObservableCollection<AppItem>(items.OrderBy(i => i.Label));
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    appsListView.ItemsSource = sorted;
                    loadingIndicator.IsRunning = false;
                    loadingOverlay.IsVisible = false;
                });

                // Don't load icons yet - store PackageManager and sorted items so we can load icons on demand
                _pm = pm;
                _sortedItems = sorted;

                // Cache lightweight package+label list for faster subsequent openings
                try
                {
                    _appListCache = sorted.Select(i => (i.PackageName, i.Label)).ToList();
                }
                catch { }
            }
            catch
            {
                MainThread.BeginInvokeOnMainThread(() => appsListView.ItemsSource = new List<AppItem>());
            }
        }
#endif

        private void OnShowIconsToggled(object? sender, ToggledEventArgs e)
        {
            try
            {
                if (e.Value)
                {
                    // Turned on -> start loading icons
                    if (_sortedItems == null || _pm == null)
                        return;

                    _iconCts?.Cancel();
                    _iconCts?.Dispose();
                    _iconCts = new CancellationTokenSource();
                    var token = _iconCts.Token;

                    // Start the parallel icon loader without blocking the UI
                    _ = StartIconLoadingAsync(_pm, _sortedItems, token);
                }
                else
                {
                    // Turned off -> cancel background work and hide icons in the UI
                    try
                    {
                        _iconCts?.Cancel();
                        _iconCts?.Dispose();
                        _iconCts = null;
                    }
                    catch { }

                    var items = _sortedItems;
                    if (items != null)
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            foreach (var it in items)
                            {
                                try { it.Icon = null; } catch { }
                            }
                        });
                    }
                }
            }
            catch { }
        }

        // Start loading icons for the provided sorted item collection using the provided PackageManager
        private async Task StartIconLoadingAsync(PackageManager pm, ObservableCollection<AppItem> sorted, CancellationToken token)
        {
            try
            {
                PruneIconCache(cacheDir: FileSystem.CacheDirectory, prefix: "appicon_", maxAgeDays: 14);
                PruneIconCacheBySize(cacheDir: FileSystem.CacheDirectory, prefix: "appicon_", maxBytes: 10 * 1024 * 1024); // 10 MB
            }
            catch { }

            var cacheDir = FileSystem.CacheDirectory ?? "";
            var maxParallel = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
            using var semaphore = new SemaphoreSlim(maxParallel);

            var tasks = new List<Task>();

            foreach (var item in sorted)
            {
                if (token.IsCancellationRequested)
                    break;

                var pkg = item.PackageName;
                if (string.IsNullOrEmpty(pkg))
                    continue;

                tasks.Add(Task.Run(async () =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    try
                    {
                        // Check in-memory cache first
                        if (_memoryIconCache.TryGetValue(pkg, out var memIcon))
                        {
                            MainThread.BeginInvokeOnMainThread(() => item.Icon = memIcon);
                            return;
                        }

                        var cacheFile = Path.Combine(cacheDir, $"appicon_{pkg.Replace('/', '_').Replace('\\', '_')}.png");

                        // Check disk cache
                        if (!string.IsNullOrEmpty(cacheFile) && File.Exists(cacheFile))
                        {
                            try
                            {
                                var img = Microsoft.Maui.Controls.ImageSource.FromFile(cacheFile);
                                _memoryIconCache[pkg] = img;
                                MainThread.BeginInvokeOnMainThread(() =>
                                {
                                    item.Icon = img;
                                    try { File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow); } catch { }
                                });
                                return;
                            }
                            catch { }
                        }

                        await semaphore.WaitAsync(token).ConfigureAwait(false);
                        try
                        {
                            if (token.IsCancellationRequested)
                                return;

                            byte[]? bytes = null;
                            Microsoft.Maui.Controls.ImageSource? imgSource = null;

                            try
                            {
                                var drawable = pm.GetApplicationIcon(pkg);
                                if (drawable != null)
                                {
                                    Android.Graphics.Bitmap? bmp = null;
                                    if (drawable is Android.Graphics.Drawables.BitmapDrawable bd)
                                    {
                                        bmp = bd.Bitmap;
                                    }
                                    else
                                    {
                                        var targetSize = 64;
                                        var bitmap = Android.Graphics.Bitmap.CreateBitmap(targetSize, targetSize, Android.Graphics.Bitmap.Config.Argb8888!);
                                        var canvas = new Android.Graphics.Canvas(bitmap);
                                        drawable.SetBounds(0, 0, canvas.Width, canvas.Height);
                                        drawable.Draw(canvas);
                                        bmp = bitmap;
                                    }

                                    if (bmp != null)
                                    {
                                        using (var ms = new System.IO.MemoryStream())
                                        {
                                            bmp.Compress(Android.Graphics.Bitmap.CompressFormat.Png!, 80, ms);
                                            bytes = ms.ToArray();
                                            imgSource = Microsoft.Maui.Controls.ImageSource.FromStream(() => new System.IO.MemoryStream(bytes));
                                        }
                                    }
                                }
                            }
                            catch { }

                            if (bytes != null && !string.IsNullOrEmpty(cacheFile))
                            {
                                try
                                {
                                    await File.WriteAllBytesAsync(cacheFile, bytes, token).ConfigureAwait(false);
                                    try { File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow); } catch { }
                                }
                                catch { }
                            }

                            if (imgSource != null)
                            {
                                _memoryIconCache[pkg] = imgSource;
                                MainThread.BeginInvokeOnMainThread(() => item.Icon = imgSource);
                            }
                        }
                        finally
                        {
                            try { semaphore.Release(); } catch { }
                        }
                    }
                    catch { }
                }, token));
            }

            try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch { }
        }

        // Helper: remove cached icon files older than `maxAgeDays`
        private static void PruneIconCache(string? cacheDir, string prefix, int maxAgeDays)
        {
            try
            {
                if (string.IsNullOrEmpty(cacheDir) || !Directory.Exists(cacheDir))
                    return;

                var cutoff = DateTime.UtcNow.AddDays(-maxAgeDays);
                var di = new DirectoryInfo(cacheDir);
                foreach (var fi in di.GetFiles())
                {
                    try
                    {
                        if (!fi.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (fi.LastWriteTimeUtc < cutoff)
                        {
                            fi.Delete();
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        // Helper: enforce a maximum cache size by deleting oldest files first
        private static void PruneIconCacheBySize(string? cacheDir, string prefix, long maxBytes)
        {
            try
            {
                if (string.IsNullOrEmpty(cacheDir) || !Directory.Exists(cacheDir))
                    return;

                var di = new DirectoryInfo(cacheDir);
                var files = di.GetFiles()
                             .Where(f => f.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                             .OrderBy(f => f.LastWriteTimeUtc)
                             .ToList();

                long total = files.Sum(f => f.Length);
                if (total <= maxBytes)
                    return;

                // Delete oldest files until under limit
                foreach (var f in files)
                {
                    try
                    {
                        var len = f.Length;
                        f.Delete();
                        total -= len;
                        if (total <= maxBytes)
                            break;
                    }
                    catch { }
                }
            }
            catch { }
        }

        private async void OnCancelClicked(object? sender, System.EventArgs e)
        {
            // return empty selection if cancelled
            _tcs?.TrySetResult(new List<string>());
            await Navigation.PopModalAsync();
        }

        private void OnItemTapped(object? sender, Microsoft.Maui.Controls.ItemTappedEventArgs e)
        {
            try
            {
                if (e?.Item is AppItem item)
                {
                    // Toggle selection when user taps the row (INotifyPropertyChanged will update UI)
                    item.IsSelected = !item.IsSelected;
                }
            }
            catch { }
            finally
            {
                // Clear selection to avoid stuck highlight
                if (appsListView != null)
                    appsListView.SelectedItem = null;
            }
        }

        private async void OnSaveClicked(object? sender, System.EventArgs e)
        {
            var items = appsListView.ItemsSource as IEnumerable<AppItem>;
            var selected = items?.Where(i => i.IsSelected).Select(i => i.PackageName).Where(s => !string.IsNullOrEmpty(s)).ToList() ?? new List<string>();
            _tcs?.TrySetResult(selected);
            await Navigation.PopModalAsync();
        }
    }
}
