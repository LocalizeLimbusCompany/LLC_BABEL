using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using LLC_BABEL.Models;
using LLC_BABEL.ViewModels;

internal static class MainWindowViewModelCloudFrontTests
{
    public static void StaleDialogCannotApplyDifferentSubscribedViewModel()
    {
        MainWindowViewModel captured = CreateViewModel();
        MainWindowViewModel current = CreateViewModel();

        TestAssert.Equal(
            false,
            MainWindowViewModel.CanApplyOptimizationDialog(captured, current, current),
            "stale captured ViewModel");
    }

    public static void CurrentDialogCanApplySameViewModel()
    {
        MainWindowViewModel current = CreateViewModel();

        TestAssert.Equal(
            true,
            MainWindowViewModel.CanApplyOptimizationDialog(current, current, current),
            "current captured ViewModel");
    }

    public static async Task TwoCloudFrontSuccessesAreDisplayedAndAppliedPerDomain()
    {
        var hosts = new RecordingHostsWriteService();
        MainWindowViewModel vm = CreateViewModel(
            cloudFrontResult: Result(
                Selection(CloudFrontEndpoint.Notice, "3.167.227.5", 105.6),
                Selection(CloudFrontEndpoint.Api, "18.65.25.42", 81.6)),
            hosts: hosts);

        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(
            "www：18.65.25.42（82 ms）\nnotice：3.167.227.5（106 ms）",
            vm.CloudFrontResult,
            "CloudFront endpoint display order");
        TestAssert.Equal(true, vm.HasPendingHostsUpdate, "pending hosts update");
        TestAssert.Equal(true, vm.WriteHostsCommand.CanExecute(null), "write command enabled");

        TestAssert.Equal(true, await vm.ApplyHostsAsync(), "hosts apply result");
        HostMapping[] cloudFrontMappings = hosts.LastMappings
            .Where(mapping => ReferenceEquals(mapping.Target, CdnTarget.CloudFront))
            .ToArray();
        TestAssert.Equal(2, cloudFrontMappings.Length, "CloudFront mapping count");
        AssertMapping(cloudFrontMappings[0], CloudFrontEndpoint.Api.Domain, "18.65.25.42", "www mapping");
        AssertMapping(cloudFrontMappings[1], CloudFrontEndpoint.Notice.Domain, "3.167.227.5", "notice mapping");
    }

    public static async Task MissingCloudFrontDomainFallsBackAndIsOmittedFromMappings()
    {
        var hosts = new RecordingHostsWriteService();
        MainWindowViewModel vm = CreateViewModel(
            cloudFrontResult: Result(
                Selection(CloudFrontEndpoint.Api, "18.65.25.42", 82)),
            hosts: hosts);

        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(
            "www：18.65.25.42（82 ms）\nnotice：回退 DNS",
            vm.CloudFrontResult,
            "single-domain display");

        await vm.ApplyHostsAsync();
        HostMapping[] cloudFrontMappings = hosts.LastMappings
            .Where(mapping => ReferenceEquals(mapping.Target, CdnTarget.CloudFront))
            .ToArray();
        TestAssert.Equal(1, cloudFrontMappings.Length, "single CloudFront mapping count");
        AssertMapping(cloudFrontMappings[0], CloudFrontEndpoint.Api.Domain, "18.65.25.42", "single mapping");
        TestAssert.Equal(
            false,
            cloudFrontMappings.Any(mapping => string.Equals(
                mapping.Domain,
                CloudFrontEndpoint.Notice.Domain,
                StringComparison.OrdinalIgnoreCase)),
            "failed domain omitted");
    }

    public static async Task AllCloudFrontMissingStillAllowsEmptyHostsCleanup()
    {
        var hosts = new RecordingHostsWriteService();
        MainWindowViewModel vm = CreateViewModel(
            cloudflareResult: null,
            cloudFrontResult: Result(),
            hosts: hosts);

        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(true, vm.HasPendingHostsUpdate, "all-fallback pending update");
        TestAssert.Equal(true, vm.WriteHostsCommand.CanExecute(null), "all-fallback write enabled");
        TestAssert.Equal(true, await vm.ApplyHostsAsync(), "empty cleanup apply result");
        TestAssert.Equal(1, hosts.UpdateCalls, "empty cleanup update calls");
        TestAssert.Equal(0, hosts.LastMappings.Length, "empty cleanup mapping count");
    }

    public static async Task CallerCancellationDoesNotEnablePendingOrRaiseCompletion()
    {
        var cfst = new FakeCfstRunner
        {
            Run = async (_, _, ct) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return null;
            },
        };
        MainWindowViewModel vm = CreateViewModel(cfst: cfst);
        int completionCount = 0;
        vm.OptimizationCompleted += () =>
        {
            completionCount++;
            return Task.CompletedTask;
        };

        Task optimization = vm.OptimizeCommand.ExecuteAsync(null);
        cfst.Started.Task.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        vm.CancelRunningOperation();
        optimization.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(false, vm.HasPendingHostsUpdate, "canceled pending update");
        TestAssert.Equal(false, vm.WriteHostsCommand.CanExecute(null), "canceled write disabled");
        TestAssert.Equal(0, completionCount, "canceled completion count");
    }

    public static async Task CloudflareSuccessExpandsToAllCanonicalDomains()
    {
        var hosts = new RecordingHostsWriteService();
        MainWindowViewModel vm = CreateViewModel(
            cloudflareResult: new CfstResult
            {
                Ip = "104.16.1.2",
                AvgLatencyMs = 24,
                DownloadMbps = 12.5,
            },
            hosts: hosts);

        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        await vm.ApplyHostsAsync();

        HostMapping[] cloudflareMappings = hosts.LastMappings
            .Where(mapping => ReferenceEquals(mapping.Target, CdnTarget.Cloudflare))
            .ToArray();
        TestAssert.Equal(CdnTarget.Cloudflare.Domains.Count, cloudflareMappings.Length, "Cloudflare mapping count");
        TestAssert.Sequence(
            CdnTarget.Cloudflare.Domains,
            cloudflareMappings.Select(mapping => mapping.Domain).ToArray(),
            "Cloudflare canonical domains");
        TestAssert.Equal(
            true,
            cloudflareMappings.All(mapping => mapping.Ip == "104.16.1.2"),
            "Cloudflare mapping IPs");
    }

    public static async Task AllFallbackStillRaisesCompletion()
    {
        MainWindowViewModel vm = CreateViewModel(
            cloudflareResult: null,
            cloudFrontResult: Result());
        int completionCount = 0;
        vm.OptimizationCompleted += () =>
        {
            completionCount++;
            return Task.CompletedTask;
        };

        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(1, completionCount, "all-fallback completion count");
    }

    public static async Task ElevationCancellationPreservesPendingMappingsForRetry()
    {
        var hosts = new RecordingHostsWriteService
        {
            UpdateFailure = new HostsWriteElevationCanceledException(),
        };
        MainWindowViewModel vm = CreateViewModel(hosts: hosts);
        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(false, await vm.ApplyHostsAsync(), "elevation cancellation result");
        Dispatcher.UIThread.RunJobs();
        TestAssert.Contains(vm.Status, "取消", "elevation cancellation status");
        TestAssert.Equal(true, vm.HasPendingHostsUpdate, "elevation cancellation pending update");

        HostMapping[] firstAttempt = hosts.LastMappings;
        hosts.UpdateFailure = null;
        TestAssert.Equal(true, await vm.ApplyHostsAsync(), "elevation retry result");
        TestAssert.Sequence(firstAttempt, hosts.LastMappings, "elevation retry mappings");
    }

    public static async Task UnauthorizedWritePreservesPendingMappingsAndGuidance()
    {
        var hosts = new RecordingHostsWriteService
        {
            UpdateFailure = new UnauthorizedAccessException("denied"),
        };
        MainWindowViewModel vm = CreateViewModel(hosts: hosts);
        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(false, await vm.ApplyHostsAsync(), "unauthorized result");
        Dispatcher.UIThread.RunJobs();
        TestAssert.Contains(string.Join("\n", vm.Log), "授予管理员权限", "unauthorized guidance");
        TestAssert.Equal(true, vm.HasPendingHostsUpdate, "unauthorized pending update");

        HostMapping[] firstAttempt = hosts.LastMappings;
        hosts.UpdateFailure = null;
        TestAssert.Equal(true, await vm.ApplyHostsAsync(), "unauthorized retry result");
        TestAssert.Sequence(firstAttempt, hosts.LastMappings, "unauthorized retry mappings");
    }

    public static async Task WorkflowErrorDoesNotEnablePendingOrRaiseCompletion()
    {
        var cloudFront = new FakeCloudFrontOptimizationService
        {
            Run = (_, _, _) => throw new InvalidOperationException("workflow failed"),
        };
        MainWindowViewModel vm = CreateViewModel(cloudFront: cloudFront);
        int completionCount = 0;
        vm.OptimizationCompleted += () =>
        {
            completionCount++;
            return Task.CompletedTask;
        };

        await vm.OptimizeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        TestAssert.Equal(false, vm.HasPendingHostsUpdate, "error pending update");
        TestAssert.Equal(0, completionCount, "error completion count");
        TestAssert.Contains(vm.Status, "出错", "error status");
    }

    private static MainWindowViewModel CreateViewModel(
        CfstResult? cloudflareResult = null,
        CloudFrontOptimizationResult? cloudFrontResult = null,
        FakeCfstRunner? cfst = null,
        FakeCloudFrontOptimizationService? cloudFront = null,
        RecordingHostsWriteService? hosts = null)
    {
        cfst ??= new FakeCfstRunner { Result = cloudflareResult };
        cloudFront ??= new FakeCloudFrontOptimizationService
        {
            Result = cloudFrontResult ?? Result(
                Selection(CloudFrontEndpoint.Api, "18.65.25.42", 82),
                Selection(CloudFrontEndpoint.Notice, "3.167.227.5", 106)),
        };
        hosts ??= new RecordingHostsWriteService();
        return new MainWindowViewModel(cfst, cloudFront, hosts, hostsPath: "test-hosts");
    }

    private static CloudFrontOptimizationResult Result(params CloudFrontSelectionResult[] selections)
    {
        var results = new Dictionary<string, CloudFrontSelectionResult>(StringComparer.OrdinalIgnoreCase);
        foreach (CloudFrontSelectionResult selection in selections)
            results[selection.Endpoint.Domain] = selection;
        return new CloudFrontOptimizationResult(results, TimedOut: false);
    }

    private static CloudFrontSelectionResult Selection(
        CloudFrontEndpoint endpoint,
        string ip,
        double medianMilliseconds) =>
        new(
            endpoint,
            IPAddress.Parse(ip),
            TimeSpan.FromMilliseconds(medianMilliseconds),
            TimeSpan.FromMilliseconds(medianMilliseconds + 10),
            SuccessCount: 3);

    private static void AssertMapping(HostMapping mapping, string domain, string ip, string name)
    {
        TestAssert.Equal(CdnTarget.CloudFront, mapping.Target, $"{name} target");
        TestAssert.Equal(domain, mapping.Domain, $"{name} domain");
        TestAssert.Equal(ip, mapping.Ip, $"{name} IP");
    }

    private sealed class FakeCfstRunner : ICfstRunner
    {
        public CfstResult? Result { get; init; }

        public Func<Action<string>?, Action<CfstProgress>?, CancellationToken, Task<CfstResult?>>? Run { get; init; }

        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<CfstResult?> RunCloudflareAsync(
            Action<string>? log = null,
            Action<CfstProgress>? progress = null,
            CancellationToken ct = default)
        {
            Started.TrySetResult();
            return Run?.Invoke(log, progress, ct) ?? Task.FromResult(Result);
        }
    }

    private sealed class FakeCloudFrontOptimizationService : ICloudFrontOptimizationService
    {
        public CloudFrontOptimizationResult Result { get; init; } =
            new(new Dictionary<string, CloudFrontSelectionResult>(), TimedOut: false);

        public Func<Action<string>?, IProgress<CloudFrontOptimizationProgress>?, CancellationToken,
            Task<CloudFrontOptimizationResult>>? Run { get; init; }

        public Task<CloudFrontOptimizationResult> OptimizeAsync(
            Action<string>? log = null,
            IProgress<CloudFrontOptimizationProgress>? progress = null,
            CancellationToken ct = default) =>
            Run?.Invoke(log, progress, ct) ?? Task.FromResult(Result);
    }

    private sealed class RecordingHostsWriteService : IHostsWriteService
    {
        public Exception? UpdateFailure { get; set; }

        public int UpdateCalls { get; private set; }

        public HostMapping[] LastMappings { get; private set; } = Array.Empty<HostMapping>();

        public Task<string> UpdateAsync(
            IReadOnlyList<HostMapping> mappings,
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            UpdateCalls++;
            LastMappings = mappings.ToArray();
            if (UpdateFailure is not null)
                throw UpdateFailure;
            return Task.FromResult("test-hosts.backup");
        }

        public Task<string> RestoreBackupAsync(
            Action<string>? log = null,
            CancellationToken ct = default) =>
            Task.FromResult("test-hosts.backup");
    }
}
