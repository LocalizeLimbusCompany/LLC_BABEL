using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LLC_BABEL.Models;

namespace LLC_BABEL.ViewModels
{
    public partial class MainWindowViewModel : ViewModelBase
    {
        private readonly ICfstRunner _cfst;
        private readonly ICloudFrontOptimizationService _cloudFrontOptimizer;
        private readonly IHostsWriteService _hosts;

        // 优选出的最优 IP，写入 hosts 时使用。
        private string? _cfIp;
        private readonly Dictionary<string, CloudFrontSelectionResult> _cloudFrontSelections =
            new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _operationCts;

        public MainWindowViewModel()
        {
            var hostsWriter = new HostsWriter();
            _cfst = new CfstRunner();
            _cloudFrontOptimizer = CloudFrontOptimizationService.CreateDefault();
            _hosts = new HostsWriteElevator(hostsWriter);
            HostsPath = hostsWriter.HostsPath;
        }

        public MainWindowViewModel(
            ICfstRunner cfst,
            ICloudFrontOptimizationService cloudFront,
            IHostsWriteService hosts,
            string hostsPath)
        {
            ArgumentNullException.ThrowIfNull(cfst);
            ArgumentNullException.ThrowIfNull(cloudFront);
            ArgumentNullException.ThrowIfNull(hosts);
            ArgumentException.ThrowIfNullOrWhiteSpace(hostsPath);

            _cfst = cfst;
            _cloudFrontOptimizer = cloudFront;
            _hosts = hosts;
            HostsPath = hostsPath;
        }

        public event Func<Task>? OptimizationCompleted;

        internal static bool CanApplyOptimizationDialog(
            MainWindowViewModel capturedViewModel,
            MainWindowViewModel? subscribedViewModel,
            object? dataContext) =>
            ReferenceEquals(capturedViewModel, subscribedViewModel) &&
            ReferenceEquals(capturedViewModel, dataContext);

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(OptimizeCommand))]
        [NotifyCanExecuteChangedFor(nameof(WriteHostsCommand))]
        [NotifyCanExecuteChangedFor(nameof(RestoreHostsCommand))]
        private bool _isBusy;

        [ObservableProperty]
        private string _status = "就绪。点击「开始优选」测速 Cloudflare 与 CloudFront。";

        [ObservableProperty]
        private double _progressValue;

        [ObservableProperty]
        private string _progressText = "等待开始";

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(WriteHostsCommand))]
        private bool _hasPendingHostsUpdate;

        [ObservableProperty]
        private string _cloudflareResult = "—";

        [ObservableProperty]
        private string _cloudFrontResult = "—";

        public ObservableCollection<string> Log { get; } = new();

        public string HostsPath { get; }

        private void AppendLog(string message)
        {
            Dispatcher.UIThread.Post(() =>
            {
                Log.Add(message);
                // 控制日志长度，避免无限增长。
                while (Log.Count > 1000)
                    Log.RemoveAt(0);
            });
        }

        private void SetStatus(string message) =>
            Dispatcher.UIThread.Post(() => Status = message);

        private void SetProgress(double value, string message) =>
            Dispatcher.UIThread.Post(() =>
            {
                ProgressValue = Math.Clamp(value, 0d, 100d);
                ProgressText = message;
            });

        private void SetSegmentProgress(double start, double length, string label, CfstProgress progress)
        {
            double value = start + length * progress.Percent / 100d;
            SetProgress(value, $"{label} {progress.Current}/{progress.Total}");
        }

        private bool CanOptimize() => !IsBusy;

        public void CancelRunningOperation()
        {
            _operationCts?.Cancel();
        }

        [RelayCommand(CanExecute = nameof(CanOptimize))]
        private async Task OptimizeAsync()
        {
            IsBusy = true;
            _operationCts?.Dispose();
            _operationCts = new CancellationTokenSource();
            CancellationToken ct = _operationCts.Token;
            HasPendingHostsUpdate = false;
            _cfIp = null;
            _cloudFrontSelections.Clear();
            CloudflareResult = "测速中…";
            CloudFrontResult = "等待中…";
            SetProgress(0, "准备测速");
            Log.Clear();
            bool completed = false;

            try
            {
                // 1) Cloudflare：下载测速
                SetStatus("正在测速 Cloudflare（下载速度）…");
                SetProgress(2, "Cloudflare 准备中");
                AppendLog("=== 开始 Cloudflare 下载测速 ===");
                CfstResult? cf = await _cfst.RunCloudflareAsync(
                    AppendLog,
                    progress => SetSegmentProgress(2, 43, "Cloudflare", progress),
                    ct);

                if (cf is not null)
                {
                    _cfIp = cf.Ip;
                    CloudflareResult = $"{cf.Ip}  ({cf.DownloadMbps:F2} MB/s, {cf.AvgLatencyMs:F0} ms)";
                    AppendLog($"Cloudflare 最优 IP：{cf.Ip}");
                }
                else
                {
                    CloudflareResult = "未测到可用 IP";
                    AppendLog("Cloudflare 未测到可用 IP。");
                }
                SetProgress(45, "Cloudflare 完成");

                SetStatus("正在优选 CloudFront（逐域名验证）…");
                CloudFrontResult = "优选中…";
                SetProgress(50, "CloudFront 准备中");
                AppendLog("=== 开始 CloudFront 逐域名优选 ===");

                var cloudFrontProgress = new Progress<CloudFrontOptimizationProgress>(progress =>
                    SetProgress(50 + progress.Percent * 0.45, $"CloudFront {progress.Message}"));
                CloudFrontOptimizationResult cloudFront = await _cloudFrontOptimizer.OptimizeAsync(
                    AppendLog,
                    cloudFrontProgress,
                    ct);
                ct.ThrowIfCancellationRequested();

                foreach (CloudFrontEndpoint endpoint in CloudFrontEndpoint.All)
                {
                    if (cloudFront.Results.TryGetValue(endpoint.Domain, out CloudFrontSelectionResult? selection))
                        _cloudFrontSelections[endpoint.Domain] = selection;
                }

                CloudFrontResult = FormatCloudFrontResult();
                SetProgress(100, "测速完成");

                HasPendingHostsUpdate = true;
                completed = true;
                AppendLog("=== 优选完成：可应用成功映射并清理失败域名旧映射 ===");
                SetStatus("优选完成。可点击「写入 hosts」应用结果。");

            }
            catch (OperationCanceledException)
            {
                AppendLog("操作已取消。");
                SetStatus("操作已取消。");
            }
            catch (Exception ex)
            {
                AppendLog($"出错：{ex.Message}");
                SetStatus("优选过程中出错，详见日志。");
            }
            finally
            {
                IsBusy = false;
                if (_operationCts is not null)
                {
                    _operationCts.Dispose();
                    _operationCts = null;
                }
            }

            if (completed && OptimizationCompleted is not null)
                await OptimizationCompleted.Invoke();
        }

        private string FormatCloudFrontResult() =>
            string.Join("\n", CloudFrontEndpoint.All.Select(endpoint =>
                _cloudFrontSelections.TryGetValue(endpoint.Domain, out CloudFrontSelectionResult? selection)
                    ? $"{endpoint.Label}：{selection.Ip}（{selection.MedianLatency.TotalMilliseconds:F0} ms）"
                    : $"{endpoint.Label}：回退 DNS"));

        private bool CanWriteHosts() => !IsBusy && HasPendingHostsUpdate;

        private bool CanRestoreHosts() => !IsBusy;

        [RelayCommand(CanExecute = nameof(CanWriteHosts))]
        private async Task WriteHostsAsync()
        {
            await ApplyHostsAsync(CancellationToken.None);
        }

        public async Task<bool> ApplyHostsAsync(CancellationToken ct = default)
        {
            if (!HasPendingHostsUpdate)
            {
                SetStatus("没有待应用的 hosts 更新。");
                return false;
            }

            IsBusy = true;
            try
            {
                var mappings = new List<HostMapping>();
                if (_cfIp is not null)
                {
                    foreach (string domain in CdnTarget.Cloudflare.Domains)
                        mappings.Add(new HostMapping(CdnTarget.Cloudflare, domain, _cfIp));
                }

                foreach (CloudFrontEndpoint endpoint in CloudFrontEndpoint.All)
                {
                    if (_cloudFrontSelections.TryGetValue(endpoint.Domain, out CloudFrontSelectionResult? selection))
                        mappings.Add(new HostMapping(CdnTarget.CloudFront, endpoint.Domain, selection.Ip.ToString()));
                }

                SetStatus("正在写入 hosts…");
                AppendLog("=== 写入 hosts ===");
                string backup = await _hosts.UpdateAsync(mappings, AppendLog, ct);
                HasPendingHostsUpdate = false;
                SetStatus($"已写入 hosts（备份：{backup}）。");
                return true;
            }
            catch (HostsWriteElevationCanceledException)
            {
                AppendLog("写入已取消：未授予管理员权限。");
                SetStatus("写入 hosts 已取消。");
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                AppendLog("写入失败：权限不足。请重新点击「写入 hosts」并授予管理员权限。");
                SetStatus("写入 hosts 失败：权限不足。");
                return false;
            }
            catch (Exception ex)
            {
                AppendLog($"写入失败：{ex.Message}");
                SetStatus("写入 hosts 失败，详见日志。");
                return false;
            }
            finally
            {
                IsBusy = false;
            }
        }

        [RelayCommand(CanExecute = nameof(CanRestoreHosts))]
        private async Task RestoreHostsAsync()
        {
            IsBusy = true;
            try
            {
                SetStatus("正在还原 hosts…");
                AppendLog("=== 还原 hosts ===");
                string backup = await _hosts.RestoreBackupAsync(AppendLog, CancellationToken.None);
                SetStatus($"已从备份还原 hosts（备份：{backup}）。");
            }
            catch (HostsWriteElevationCanceledException)
            {
                AppendLog("还原已取消：未授予管理员权限。");
                SetStatus("还原 hosts 已取消。");
            }
            catch (UnauthorizedAccessException)
            {
                AppendLog("还原失败：权限不足。请重新点击「还原 hosts」并授予管理员权限。");
                SetStatus("还原 hosts 失败：权限不足。");
            }
            catch (Exception ex)
            {
                AppendLog($"还原失败：{ex.Message}");
                SetStatus("还原 hosts 失败，详见日志。");
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
