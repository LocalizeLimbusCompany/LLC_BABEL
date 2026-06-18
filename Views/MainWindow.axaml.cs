using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using LLC_BABEL.ViewModels;

namespace LLC_BABEL.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            Closing += OnClosing;
            DataContextChanged += OnDataContextChanged;
        }

        private void OnDataContextChanged(object? sender, System.EventArgs e)
        {
            if (DataContext is MainWindowViewModel vm)
                vm.OptimizationCompletedWithResults += OnOptimizationCompletedWithResultsAsync;
        }

        private void OnClosing(object? sender, WindowClosingEventArgs e)
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.OptimizationCompletedWithResults -= OnOptimizationCompletedWithResultsAsync;
                vm.CancelRunningOperation();
            }

            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        }

        private async Task OnOptimizationCompletedWithResultsAsync()
        {
            if (DataContext is not MainWindowViewModel vm)
                return;

            bool applyHosts = await ShowApplyHostsDialogAsync();
            if (applyHosts)
                await vm.ApplyHostsAsync();
        }

        private async Task<bool> ShowApplyHostsDialogAsync()
        {
            var dialog = new Window
            {
                Title = "应用 hosts",
                Width = 360,
                Height = 180,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
            };

            var text = new TextBlock
            {
                Text = "优选已完成，是否立即写入 hosts？",
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16),
            };

            var applyButton = new Button
            {
                Content = "应用 hosts",
                MinWidth = 96,
            };
            var cancelButton = new Button
            {
                Content = "稍后",
                MinWidth = 72,
            };

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { cancelButton, applyButton },
            };

            dialog.Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 8,
                Children = { text, buttons },
            };

            applyButton.Click += (_, _) => dialog.Close(true);
            cancelButton.Click += (_, _) => dialog.Close(false);

            return await dialog.ShowDialog<bool>(this);
        }
    }
}
