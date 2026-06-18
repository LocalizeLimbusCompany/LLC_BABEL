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
        private readonly CfstRunner _cfst = new();
        private readonly CloudFrontIpValidator _cloudFrontValidator = new();
        private readonly HostsWriter _hosts = new();
        private readonly HostsWriteElevator _hostsElevator;

        // 优选出的最优 IP，写入 hosts 时使用。
        private string? _cfIp;
        private string? _amazonIp;
        private CancellationTokenSource? _operationCts;

        public MainWindowViewModel()
        {
            _hostsElevator = new HostsWriteElevator(_hosts);
        }

        public event Func<Task>? OptimizationCompletedWithResults;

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
        private bool _hasResults;

        [ObservableProperty]
        private string _cloudflareResult = "—";

        [ObservableProperty]
        private string _cloudFrontResult = "—";

        [ObservableProperty]
        private bool _useCloudFrontSpecialMeasures;

        public ObservableCollection<string> Log { get; } = new();

        public string HostsPath => _hosts.HostsPath;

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
            HasResults = false;
            _cfIp = null;
            _amazonIp = null;
            CloudflareResult = "测速中…";
            CloudFrontResult = "等待中…";
            SetProgress(0, "准备测速");
            Log.Clear();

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

                // 2) CloudFront：拉 AWS 段 → 延迟测速
                SetStatus("正在获取 CloudFront IP 段…");
                CloudFrontResult = "获取 IP 段中…";
                SetProgress(48, "正在获取 CloudFront IP 段");
                AppendLog("=== 开始 CloudFront 延迟测速 ===");

                var cidrs = await AwsIpRangeFetcher.FetchCloudFrontIpv4Async(AppendLog, ct);
                if (cidrs.Count == 0)
                {
                    CloudFrontResult = "未获取到 IP 段";
                    AppendLog("CloudFront IP 段为空，跳过。");
                }
                else
                {
                    SetProgress(50, $"CloudFront IP 段 {cidrs.Count} 个");
                    string ipFile = await _cfst.WriteIpFileAsync("cloudfront.txt", cidrs, ct);
                    SetStatus("正在测速 CloudFront（延迟）…");
                    CloudFrontResult = "测速中…";
                    CfstResult? cfr = await _cfst.RunCloudFrontAsync(
                        ipFile,
                        AppendLog,
                        progress => SetSegmentProgress(50, 45, "CloudFront", progress),
                        ct);

                    if (cfr is not null)
                    {
                        var cidrMatcher = new Ipv4CidrMatcher(cidrs);
                        var candidates = CfstRunner.ParseResults(_cfst.LastCloudFrontResultPath!, AppendLog)
                            .Select(candidate => new CfstResult
                            {
                                Ip = candidate.Ip,
                                SourceCidr = cidrMatcher.FindCidr(candidate.Ip),
                                AvgLatencyMs = candidate.AvgLatencyMs,
                                DownloadMbps = candidate.DownloadMbps,
                                LossRate = candidate.LossRate,
                            })
                            .ToList();
                        AppendLog($"CloudFront 延迟候选 {candidates.Count} 个，开始验证业务域名 HTTPS 可用性。");
                        if (UseCloudFrontSpecialMeasures)
                            AppendLog($"CloudFront 特别措施已启用：跳过 {CloudFrontCandidateSelector.MinimumCandidateLatencyMs:F0} ms 以下候选 IP。");

                        CfstResult? usable = await CloudFrontCandidateSelector.SelectFirstUsableAsync(
                            candidates,
                            _cloudFrontValidator.IsUsableAsync,
                            CloudFrontCandidateSelector.DefaultMaxCandidates,
                            AppendLog,
                            ct,
                            filterLowLatency: UseCloudFrontSpecialMeasures);

                        if (usable is not null)
                        {
                            _amazonIp = usable.Ip;
                            CloudFrontResult = $"{usable.Ip}  ({usable.AvgLatencyMs:F0} ms, 已验证)";
                            AppendLog($"CloudFront 最优可用 IP：{usable.Ip}");
                        }
                        else
                        {
                            CloudFrontResult = "未测到业务可用 IP";
                            AppendLog("CloudFront 延迟候选均未通过业务域名 HTTPS 验证。");
                        }
                    }
                    else
                    {
                        CloudFrontResult = "未测到可用 IP";
                        AppendLog("CloudFront 未测到可用 IP。");
                    }
                }
                SetProgress(100, "测速完成");

                HasResults = _cfIp is not null || _amazonIp is not null;
                AppendLog(HasResults
                    ? "=== 测速完成：已获得可写入 hosts 的结果 ==="
                    : "=== 测速完成：未获得可用结果 ===");
                SetStatus(HasResults
                    ? "优选完成。可点击「写入 hosts」应用结果。"
                    : "优选结束，但没有可用结果。");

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

            if (HasResults && OptimizationCompletedWithResults is not null)
                await OptimizationCompletedWithResults.Invoke();
        }

        private bool CanWriteHosts() => !IsBusy && HasResults;

        private bool CanRestoreHosts() => !IsBusy;

        [RelayCommand(CanExecute = nameof(CanWriteHosts))]
        private async Task WriteHostsAsync()
        {
            await ApplyHostsAsync(CancellationToken.None);
        }

        public async Task<bool> ApplyHostsAsync(CancellationToken ct = default)
        {
            IsBusy = true;
            try
            {
                var blocks = new List<(CdnTarget, string)>();
                if (_cfIp is not null)
                    blocks.Add((CdnTarget.Cloudflare, _cfIp));
                if (_amazonIp is not null)
                    blocks.Add((CdnTarget.CloudFront, _amazonIp));

                if (blocks.Count == 0)
                {
                    SetStatus("没有可写入的结果。");
                    return false;
                }

                SetStatus("正在写入 hosts…");
                AppendLog("=== 写入 hosts ===");
                string backup = await _hostsElevator.UpdateAsync(blocks, AppendLog, ct);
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
                string backup = await _hostsElevator.RestoreBackupAsync(AppendLog, CancellationToken.None);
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
