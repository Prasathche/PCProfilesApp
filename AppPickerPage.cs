using System.Collections.ObjectModel;

namespace PCProfilesApp
{
    public class AppPickerPage : ContentPage
    {
        private readonly TaskCompletionSource<List<string>?> _result =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly ObservableCollection<AppPickerItem> _items = new();

        public Task<List<string>?> Result => _result.Task;

        public AppPickerPage(IEnumerable<string>? initiallySelected)
        {
            Title = "Select Apps";
            var selected = new HashSet<string>(initiallySelected ?? Enumerable.Empty<string>());

#if ANDROID
            var packageManager = Android.App.Application.Context.PackageManager;
            var launches = packageManager?.GetInstalledApplications(
                0);

            if (launches != null)
            {
                foreach (var app in launches)
                {
                    var launchIntent = packageManager.GetLaunchIntentForPackage(app.PackageName);
                    if (launchIntent == null)
                        continue;

                    var label = packageManager.GetApplicationLabel(app)?.ToString()
                        ?? app.PackageName;
                    _items.Add(new AppPickerItem(app.PackageName, label, selected.Contains(app.PackageName)));
                }
            }
#endif

            var collection = new CollectionView
            {
                ItemsSource = _items,
                SelectionMode = SelectionMode.None
            };

            collection.ItemTemplate = new DataTemplate(() =>
            {
                var item = new Label { VerticalOptions = LayoutOptions.Center };
                item.SetBinding(Label.TextProperty, nameof(AppPickerItem.Label));

                var toggle = new CheckBox { VerticalOptions = LayoutOptions.Center };
                toggle.SetBinding(CheckBox.IsCheckedProperty, nameof(AppPickerItem.IsSelected), BindingMode.TwoWay);

                var row = new Grid
                {
                    Padding = new Thickness(12),
                    ColumnDefinitions =
                    {
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto)
                    }
                };
                row.Add(item, 0, 0);
                row.Add(toggle, 1, 0);
                return row;
            });

            var done = new Button { Text = "Done" };
            done.Clicked += async (_, _) =>
            {
                var selectedApps = _items
                    .Where(app => app.IsSelected)
                    .Select(app => app.PackageName)
                    .Distinct()
                    .ToList();
                _result.TrySetResult(selectedApps);
                await Navigation.PopModalAsync();
            };

            var cancel = new Button { Text = "Cancel" };
            cancel.Clicked += async (_, _) =>
            {
                _result.TrySetResult(null);
                await Navigation.PopModalAsync();
            };

            Content = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Star),
                    new RowDefinition(GridLength.Auto)
                },
                Children = { collection, new HorizontalStackLayout
                {
                    HorizontalOptions = LayoutOptions.End,
                    Spacing = 12,
                    Padding = new Thickness(12),
                    Children = { cancel, done }
                } }
            };
            Grid.SetRow(collection, 0);
            Grid.SetRow(((HorizontalStackLayout)((Grid)Content).Children[1]), 1);
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            _result.TrySetResult(null);
        }

        private sealed class AppPickerItem : BindableObject
        {
            public AppPickerItem(string packageName, string label, bool isSelected)
            {
                PackageName = packageName;
                Label = label;
                IsSelected = isSelected;
            }

            public string PackageName { get; }
            public string Label { get; }
            public static readonly BindableProperty IsSelectedProperty =
                BindableProperty.Create(nameof(IsSelected), typeof(bool), typeof(AppPickerItem), false);
            public bool IsSelected
            {
                get => (bool)GetValue(IsSelectedProperty);
                set => SetValue(IsSelectedProperty, value);
            }
        }
    }
}
