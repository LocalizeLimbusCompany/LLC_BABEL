using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using LLC_BABEL.Models;

internal static class CloudFrontOptimizationServiceTests
{
    public static async Task UsesPerDomainCandidatesAndReturnsIndependentResults()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.10");
        IPAddress noticeIp = IPAddress.Parse("198.51.100.20");
        var provider = CreateCandidateProvider(apiIp, noticeIp);
        CloudFrontSelectionResult apiResult = Selection(CloudFrontEndpoint.Api, apiIp);
        CloudFrontSelectionResult noticeResult = Selection(CloudFrontEndpoint.Notice, noticeIp);
        var fakeSelector = new FakeSelector
        {
            Handler = (endpoint, _) => Task.FromResult<CloudFrontSelectionResult?>(
                endpoint == CloudFrontEndpoint.Api ? apiResult : noticeResult),
        };
        var selector = new RecordingSelector(fakeSelector);
        var service = new CloudFrontOptimizationService(provider, selector);

        CloudFrontOptimizationResult result = await service.OptimizeAsync();

        TestAssert.Equal(false, result.TimedOut, "timed out");
        TestAssert.Equal(2, result.Results.Count, "result count");
        TestAssert.Equal(apiResult, result.Results[CloudFrontEndpoint.Api.Domain], "www result");
        TestAssert.Equal(noticeResult, result.Results[CloudFrontEndpoint.Notice.Domain], "notice result");
        TestAssert.Equal(
            true,
            result.Results.ContainsKey("WWW.LIMBUSCOMPANYAPI.COM"),
            "case-insensitive result lookup");
        TestAssert.Equal(
            true,
            result.Results.Keys.Contains(CloudFrontEndpoint.Api.Domain),
            "exact www result key");
        TestAssert.Equal(
            true,
            result.Results.Keys.Contains(CloudFrontEndpoint.Notice.Domain),
            "exact notice result key");
        TestAssert.Sequence(
            provider.ByDomain[CloudFrontEndpoint.Api.Domain],
            selector.CandidatesFor(CloudFrontEndpoint.Api.Domain),
            "www candidates");
        TestAssert.Sequence(
            provider.ByDomain[CloudFrontEndpoint.Notice.Domain],
            selector.CandidatesFor(CloudFrontEndpoint.Notice.Domain),
            "notice candidates");
    }

    public static async Task NullEndpointResultDoesNotDiscardOtherResult()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.30");
        var provider = CreateCandidateProvider(
            apiIp,
            IPAddress.Parse("198.51.100.40"));
        CloudFrontSelectionResult apiResult = Selection(CloudFrontEndpoint.Api, apiIp);
        var selector = new FakeSelector
        {
            Handler = (endpoint, _) => Task.FromResult<CloudFrontSelectionResult?>(
                endpoint == CloudFrontEndpoint.Api ? apiResult : null),
        };
        var service = new CloudFrontOptimizationService(provider, selector);

        CloudFrontOptimizationResult result = await service.OptimizeAsync();

        TestAssert.Equal(false, result.TimedOut, "timed out");
        TestAssert.Equal(true, result.Results.ContainsKey(CloudFrontEndpoint.Api.Domain), "www result");
        TestAssert.Equal(false, result.Results.ContainsKey(CloudFrontEndpoint.Notice.Domain), "notice fallback");
    }

    public static async Task EndpointFailureIsLoggedAndFallsBackIndependently()
    {
        const string sensitiveDetail = "secret upstream diagnostic";
        IPAddress apiIp = IPAddress.Parse("198.51.100.50");
        var provider = CreateCandidateProvider(
            apiIp,
            IPAddress.Parse("198.51.100.60"));
        CloudFrontSelectionResult apiResult = Selection(CloudFrontEndpoint.Api, apiIp);
        var selector = new FakeSelector
        {
            Handler = (endpoint, _) =>
            {
                if (endpoint == CloudFrontEndpoint.Notice)
                    throw new InvalidOperationException(sensitiveDetail);

                return Task.FromResult<CloudFrontSelectionResult?>(apiResult);
            },
        };
        var service = new CloudFrontOptimizationService(provider, selector);
        var messages = new List<string>();

        CloudFrontOptimizationResult result =
            await service.OptimizeAsync(log: messages.Add, progress: null);

        TestAssert.Equal(false, result.TimedOut, "timed out");
        TestAssert.Equal(true, result.Results.ContainsKey(CloudFrontEndpoint.Api.Domain), "www result");
        TestAssert.Equal(false, result.Results.ContainsKey(CloudFrontEndpoint.Notice.Domain), "notice fallback");
        string logText = string.Join(Environment.NewLine, messages);
        TestAssert.Contains(logText, CloudFrontEndpoint.Notice.Domain, "failure log domain");
        TestAssert.DoesNotContain(logText, sensitiveDetail, "failure log sensitive detail");
    }

    public static async Task OverallTimeoutKeepsCompletedResultAndAwaitsShutdown()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.70");
        var provider = CreateCandidateProvider(
            apiIp,
            IPAddress.Parse("198.51.100.80"));
        CloudFrontSelectionResult apiResult = Selection(CloudFrontEndpoint.Api, apiIp);
        var noticeShutdown = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var selector = new FakeSelector
        {
            Handler = async (endpoint, ct) =>
            {
                if (endpoint == CloudFrontEndpoint.Api)
                    return apiResult;

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                    return Selection(
                        CloudFrontEndpoint.Notice,
                        IPAddress.Parse("198.51.100.80"));
                }
                finally
                {
                    if (ct.IsCancellationRequested)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(10));
                        noticeShutdown.TrySetResult(null);
                    }
                }
            },
        };
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromMilliseconds(50));

        CloudFrontOptimizationResult result = await service.OptimizeAsync();

        TestAssert.Equal(true, result.TimedOut, "timed out");
        TestAssert.Equal(true, result.Results.ContainsKey(CloudFrontEndpoint.Api.Domain), "www result");
        TestAssert.Equal(false, result.Results.ContainsKey(CloudFrontEndpoint.Notice.Domain), "notice timed out");
        TestAssert.Equal(true, noticeShutdown.Task.IsCompleted, "notice cancellation shutdown awaited");
    }

    public static async Task ResultFinishingAfterDeadlineIsOmitted()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.81");
        IPAddress noticeIp = IPAddress.Parse("198.51.100.82");
        var provider = CreateCandidateProvider(apiIp, noticeIp);
        CloudFrontSelectionResult apiResult = Selection(CloudFrontEndpoint.Api, apiIp);
        CloudFrontSelectionResult noticeResult = Selection(
            CloudFrontEndpoint.Notice,
            noticeIp);
        var selector = new DeadlineRaceSelector(apiResult, noticeResult);
        var completionProgress = new DeadlineBlockingProgress(
            CloudFrontEndpoint.Notice.Domain);
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromMilliseconds(200));

        Task<CloudFrontOptimizationResult> optimization = service.OptimizeAsync(
            progress: completionProgress);
        TestAssert.Equal(
            true,
            selector.NoticeToken.CanBeCanceled,
            "notice token captured");
        using CancellationTokenRegistration delayDeadlineSignal =
            selector.NoticeToken.Register(() =>
            {
                completionProgress.ReleaseCompletion();
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
            });

        selector.ReleaseNotice();
        completionProgress.WaitUntilCompletionEntered();
        CloudFrontOptimizationResult result = await optimization;

        TestAssert.Equal(true, completionProgress.CrossedDeadline, "deadline crossed in completion callback");
        TestAssert.Equal(true, result.TimedOut, "timed out");
        TestAssert.Equal(true, result.Results.ContainsKey(CloudFrontEndpoint.Api.Domain), "www result");
        TestAssert.Equal(false, result.Results.ContainsKey(CloudFrontEndpoint.Notice.Domain), "late notice result");
    }

    public static async Task ProgressCallbackExceptionPropagates()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.83");
        IPAddress noticeIp = IPAddress.Parse("198.51.100.84");
        var provider = CreateCandidateProvider(apiIp, noticeIp);
        var selector = new FakeSelector
        {
            Handler = (endpoint, _) => Task.FromResult<CloudFrontSelectionResult?>(
                Selection(
                    endpoint,
                    endpoint == CloudFrontEndpoint.Api ? apiIp : noticeIp)),
        };
        var service = new CloudFrontOptimizationService(provider, selector);
        var progress = new OneShotThrowingProgress(
            CloudFrontEndpoint.Notice.Domain);

        await TestAssert.ThrowsAsync<InvalidOperationException>(
            () => service.OptimizeAsync(progress: progress),
            "progress callback exception");
    }

    public static async Task ProgressCallbackCancellationSurvivesOverallTimeout()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.85");
        IPAddress noticeIp = IPAddress.Parse("198.51.100.86");
        var provider = CreateCandidateProvider(apiIp, noticeIp);
        var selector = new FakeSelector
        {
            Handler = async (endpoint, ct) =>
            {
                if (endpoint == CloudFrontEndpoint.Notice)
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);

                return Selection(endpoint, endpoint == CloudFrontEndpoint.Api
                    ? apiIp
                    : noticeIp);
            },
        };
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromMilliseconds(50));
        var progress = new CallbackCancellationProgress(
            CloudFrontEndpoint.Api.Domain);

        await TestAssert.ThrowsAsync<CallbackCanceledException>(
            () => service.OptimizeAsync(progress: progress),
            "progress callback cancellation");
    }

    public static async Task EndpointCancellationWithoutTerminationSourcePropagates()
    {
        var provider = CreateCandidateProvider(
            IPAddress.Parse("198.51.100.87"),
            IPAddress.Parse("198.51.100.88"));
        var selector = new FakeSelector
        {
            Handler = (endpoint, _) =>
            {
                if (endpoint == CloudFrontEndpoint.Api)
                    throw new OperationCanceledException("endpoint cancellation");

                return Task.FromResult<CloudFrontSelectionResult?>(null);
            },
        };
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromSeconds(2));

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            () => service.OptimizeAsync().WaitAsync(TimeSpan.FromSeconds(1)),
            "endpoint cancellation without source");
    }

    public static async Task EndpointCancellationBeforeDeadlineKeepsOriginalException()
    {
        var provider = CreateCandidateProvider(
            IPAddress.Parse("198.51.100.93"),
            IPAddress.Parse("198.51.100.94"));
        var expected = new EndpointCanceledException();
        var selector = new EndpointCancellationThenDeadlineSelector(expected);
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromMilliseconds(50));

        Task<CloudFrontOptimizationResult> optimization = service.OptimizeAsync();
        try
        {
            bool canceledBeforeDeadline = await selector.EndpointCanceled
                .WaitAsync(TimeSpan.FromSeconds(1));
            TestAssert.Equal(
                true,
                canceledBeforeDeadline,
                "endpoint canceled before work token");
            await selector.DeadlineObserved.WaitAsync(TimeSpan.FromSeconds(1));
        }
        finally
        {
            selector.ReleaseCleanup();
        }

        try
        {
            await optimization;
        }
        catch (EndpointCanceledException actual)
        {
            TestAssert.Equal(expected, actual, "original endpoint cancellation");
            return;
        }

        throw new InvalidOperationException(
            "endpoint cancellation before deadline: expected original exception");
    }

    public static async Task CallerCancellationRemainsFirstAfterDeadlineDuringCleanup()
    {
        var provider = CreateCandidateProvider(
            IPAddress.Parse("198.51.100.89"),
            IPAddress.Parse("198.51.100.90"));
        var selector = new CancellationCleanupSelector();
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromMilliseconds(200));
        using var callerCancellation = new CancellationTokenSource();

        Task<CloudFrontOptimizationResult> optimization = service.OptimizeAsync(
            ct: callerCancellation.Token);
        try
        {
            await selector.BothStarted.WaitAsync(TimeSpan.FromSeconds(1));
            callerCancellation.Cancel();
            await selector.CancellationObserved.WaitAsync(TimeSpan.FromSeconds(1));

            using var afterDeadline = new CancellationTokenSource(
                TimeSpan.FromMilliseconds(400));
            var deadlinePassed = new TaskCompletionSource<object?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            using CancellationTokenRegistration deadlineRegistration =
                afterDeadline.Token.Register(
                    () => deadlinePassed.TrySetResult(null));
            await deadlinePassed.Task.WaitAsync(TimeSpan.FromSeconds(1));
        }
        finally
        {
            selector.ReleaseCleanup();
        }

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            () => optimization,
            "caller-first cancellation");
    }

    public static async Task InternalDeadlineRemainsFirstDuringLaterCallerCancellation()
    {
        var provider = CreateCandidateProvider(
            IPAddress.Parse("198.51.100.91"),
            IPAddress.Parse("198.51.100.92"));
        var selector = new CancellationCleanupSelector();
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromMilliseconds(50));
        using var callerCancellation = new CancellationTokenSource();

        Task<CloudFrontOptimizationResult> optimization = service.OptimizeAsync(
            ct: callerCancellation.Token);
        try
        {
            await selector.CancellationObserved.WaitAsync(TimeSpan.FromSeconds(1));
            callerCancellation.Cancel();
        }
        finally
        {
            selector.ReleaseCleanup();
        }

        CloudFrontOptimizationResult result = await optimization;

        TestAssert.Equal(true, result.TimedOut, "deadline-first timed out");
        TestAssert.Equal(0, result.Results.Count, "deadline-first result count");
    }

    public static async Task CallerCancellationIsRethrown()
    {
        var provider = CreateCandidateProvider(
            IPAddress.Parse("198.51.100.90"),
            IPAddress.Parse("198.51.100.100"));
        var selector = new FakeSelector
        {
            Handler = async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return null;
            },
        };
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromSeconds(2));
        using var callerCancellation = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(30));

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            () => service.OptimizeAsync(ct: callerCancellation.Token),
            "caller cancellation");
    }

    public static async Task RunsDomainsConcurrentlyAndNormalizesProgress()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.110");
        IPAddress noticeIp = IPAddress.Parse("198.51.100.120");
        var provider = new CoordinatedCandidateProvider();
        provider.ByDomain[CloudFrontEndpoint.Api.Domain] = new[] { apiIp };
        provider.ByDomain[CloudFrontEndpoint.Notice.Domain] = new[] { noticeIp };
        var selector = new ControlledProgressSelector(
            Selection(CloudFrontEndpoint.Api, apiIp),
            Selection(CloudFrontEndpoint.Notice, noticeIp));
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromSeconds(2));
        var progress = new RecordingProgress();

        Task<CloudFrontOptimizationResult> optimization =
            service.OptimizeAsync(progress: progress);
        await provider.BothStarted.WaitAsync(TimeSpan.FromSeconds(1));
        await selector.BothStarted.WaitAsync(TimeSpan.FromSeconds(1));

        TestAssert.Equal(10d, progress.LastPercent, "candidate discovery percent");

        selector.Report(
            CloudFrontEndpoint.Api,
            CloudFrontSelectionStage.Qualification,
            completed: 1,
            total: 2);
        TestAssert.Equal(25d, progress.LastPercent, "qualification percent");

        selector.Report(
            CloudFrontEndpoint.Notice,
            CloudFrontSelectionStage.Finals,
            completed: 1,
            total: 2);
        TestAssert.Equal(62.5d, progress.LastPercent, "final measurement percent");

        selector.Report(
            CloudFrontEndpoint.Api,
            CloudFrontSelectionStage.Finals,
            completed: 2,
            total: 2);
        TestAssert.Equal(92.5d, progress.LastPercent, "www complete percent");

        selector.Report(
            CloudFrontEndpoint.Notice,
            CloudFrontSelectionStage.Finals,
            completed: 2,
            total: 2);
        TestAssert.Equal(100d, progress.LastPercent, "all complete percent");

        selector.ReleaseAll();
        CloudFrontOptimizationResult result = await optimization;

        TestAssert.Equal(false, result.TimedOut, "timed out");
        TestAssert.Equal(2, result.Results.Count, "result count");
    }

    public static async Task ConcurrentEndpointProgressCallbacksAreSerialized()
    {
        IPAddress apiIp = IPAddress.Parse("198.51.100.121");
        IPAddress noticeIp = IPAddress.Parse("198.51.100.122");
        var provider = CreateCandidateProvider(apiIp, noticeIp);
        var selector = new ConcurrentProgressSelector(
            Selection(CloudFrontEndpoint.Api, apiIp),
            Selection(CloudFrontEndpoint.Notice, noticeIp));
        var service = new CloudFrontOptimizationService(
            provider,
            selector,
            overallTimeout: TimeSpan.FromSeconds(2));
        var progress = new BlockingQualificationProgress();

        Task<CloudFrontOptimizationResult> optimization =
            service.OptimizeAsync(progress: progress);
        try
        {
            await progress.FirstEntered.WaitAsync(TimeSpan.FromSeconds(1));
            await selector.BothReportsAttempted.WaitAsync(TimeSpan.FromSeconds(1));
            Thread secondReportThread = selector.ReportThreads.Single(
                thread => thread.ManagedThreadId != progress.FirstThreadId);
            bool reachedCallbackBoundary = SpinWait.SpinUntil(
                () => progress.MaxConcurrent > 1
                    || !secondReportThread.IsAlive
                    || (secondReportThread.ThreadState &
                        ThreadState.WaitSleepJoin) != 0,
                TimeSpan.FromSeconds(1));
            TestAssert.Equal(
                true,
                reachedCallbackBoundary,
                "second service callback boundary");
            TestAssert.Equal(1, progress.CallCount, "blocked callback count");
            TestAssert.Equal(1, progress.MaxConcurrent, "blocked callback concurrency");
        }
        finally
        {
            progress.ReleaseFirst();
        }

        CloudFrontOptimizationResult result = await optimization;

        TestAssert.Equal(2, progress.CallCount, "callback count");
        TestAssert.Equal(1, progress.MaxConcurrent, "callback concurrency");
        TestAssert.Equal(2, result.Results.Count, "serialized callback result count");
    }

    private static FakeCandidateProvider CreateCandidateProvider(
        IPAddress apiIp,
        IPAddress noticeIp)
    {
        var provider = new FakeCandidateProvider();
        provider.ByDomain[CloudFrontEndpoint.Api.Domain] = new[] { apiIp };
        provider.ByDomain[CloudFrontEndpoint.Notice.Domain] = new[] { noticeIp };
        return provider;
    }

    private static CloudFrontSelectionResult Selection(
        CloudFrontEndpoint endpoint,
        IPAddress ip) => new(
            endpoint,
            ip,
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(30),
            SuccessCount: 3);

    private sealed class FakeCandidateProvider : ICloudFrontDnsCandidateProvider
    {
        public Dictionary<string, IReadOnlyList<IPAddress>> ByDomain { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public Task<IReadOnlyList<IPAddress>> GetCandidatesAsync(
            string domain,
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(ByDomain[domain]);
        }
    }

    private sealed class FakeSelector : ICloudFrontEndpointSelector
    {
        public required Func<CloudFrontEndpoint, CancellationToken,
            Task<CloudFrontSelectionResult?>> Handler { get; init; }

        public Task<CloudFrontSelectionResult?> SelectAsync(
            CloudFrontEndpoint endpoint,
            IReadOnlyList<IPAddress> candidates,
            Action<string>? log = null,
            IProgress<CloudFrontSelectionProgress>? progress = null,
            CancellationToken ct = default) => Handler(endpoint, ct);
    }

    private sealed class RecordingSelector : ICloudFrontEndpointSelector
    {
        private readonly FakeSelector _inner;
        private readonly object _sync = new();
        private readonly Dictionary<string, IReadOnlyList<IPAddress>> _candidates =
            new(StringComparer.OrdinalIgnoreCase);

        public RecordingSelector(FakeSelector inner)
        {
            _inner = inner;
        }

        public Task<CloudFrontSelectionResult?> SelectAsync(
            CloudFrontEndpoint endpoint,
            IReadOnlyList<IPAddress> candidates,
            Action<string>? log = null,
            IProgress<CloudFrontSelectionProgress>? progress = null,
            CancellationToken ct = default)
        {
            lock (_sync)
                _candidates[endpoint.Domain] = candidates;

            return _inner.SelectAsync(endpoint, candidates, log, progress, ct);
        }

        public IReadOnlyList<IPAddress> CandidatesFor(string domain)
        {
            lock (_sync)
                return _candidates[domain];
        }
    }

    private sealed class CoordinatedCandidateProvider : ICloudFrontDnsCandidateProvider
    {
        private readonly TaskCompletionSource<object?> _bothStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started;

        public Dictionary<string, IReadOnlyList<IPAddress>> ByDomain { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public Task BothStarted => _bothStarted.Task;

        public async Task<IReadOnlyList<IPAddress>> GetCandidatesAsync(
            string domain,
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (Interlocked.Increment(ref _started) == CloudFrontEndpoint.All.Count)
                _bothStarted.TrySetResult(null);

            await _bothStarted.Task.WaitAsync(ct);
            return ByDomain[domain];
        }
    }

    private sealed class ControlledProgressSelector : ICloudFrontEndpointSelector
    {
        private readonly object _sync = new();
        private readonly Dictionary<string, CloudFrontSelectionResult> _results;
        private readonly Dictionary<string, IProgress<CloudFrontSelectionProgress>?> _progress =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TaskCompletionSource<object?>> _releases =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly TaskCompletionSource<object?> _bothStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public ControlledProgressSelector(
            CloudFrontSelectionResult apiResult,
            CloudFrontSelectionResult noticeResult)
        {
            _results = new Dictionary<string, CloudFrontSelectionResult>(
                StringComparer.OrdinalIgnoreCase)
            {
                [apiResult.Endpoint.Domain] = apiResult,
                [noticeResult.Endpoint.Domain] = noticeResult,
            };
        }

        public Task BothStarted => _bothStarted.Task;

        public async Task<CloudFrontSelectionResult?> SelectAsync(
            CloudFrontEndpoint endpoint,
            IReadOnlyList<IPAddress> candidates,
            Action<string>? log = null,
            IProgress<CloudFrontSelectionProgress>? progress = null,
            CancellationToken ct = default)
        {
            TaskCompletionSource<object?> release;
            lock (_sync)
            {
                _progress[endpoint.Domain] = progress;
                release = new TaskCompletionSource<object?>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                _releases[endpoint.Domain] = release;
                if (_releases.Count == CloudFrontEndpoint.All.Count)
                    _bothStarted.TrySetResult(null);
            }

            await release.Task.WaitAsync(ct);
            return _results[endpoint.Domain];
        }

        public void Report(
            CloudFrontEndpoint endpoint,
            CloudFrontSelectionStage stage,
            int completed,
            int total)
        {
            IProgress<CloudFrontSelectionProgress>? progress;
            lock (_sync)
                progress = _progress[endpoint.Domain];

            progress?.Report(
                new CloudFrontSelectionProgress(
                    endpoint.Domain,
                    stage,
                    completed,
                    total));
        }

        public void ReleaseAll()
        {
            TaskCompletionSource<object?>[] releases;
            lock (_sync)
            {
                releases = new TaskCompletionSource<object?>[_releases.Count];
                _releases.Values.CopyTo(releases, 0);
            }

            foreach (TaskCompletionSource<object?> release in releases)
                release.TrySetResult(null);
        }
    }

    private sealed class RecordingProgress : IProgress<CloudFrontOptimizationProgress>
    {
        private readonly object _sync = new();
        private double _lastPercent;

        public double LastPercent
        {
            get
            {
                lock (_sync)
                    return _lastPercent;
            }
        }

        public void Report(CloudFrontOptimizationProgress value)
        {
            lock (_sync)
                _lastPercent = value.Percent;
        }
    }

    private sealed class DeadlineRaceSelector : ICloudFrontEndpointSelector
    {
        private readonly CloudFrontSelectionResult _apiResult;
        private readonly CloudFrontSelectionResult _noticeResult;
        private readonly TaskCompletionSource<object?> _releaseNotice = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public DeadlineRaceSelector(
            CloudFrontSelectionResult apiResult,
            CloudFrontSelectionResult noticeResult)
        {
            _apiResult = apiResult;
            _noticeResult = noticeResult;
        }

        public CancellationToken NoticeToken { get; private set; }

        public Task<CloudFrontSelectionResult?> SelectAsync(
            CloudFrontEndpoint endpoint,
            IReadOnlyList<IPAddress> candidates,
            Action<string>? log = null,
            IProgress<CloudFrontSelectionProgress>? progress = null,
            CancellationToken ct = default)
        {
            if (endpoint == CloudFrontEndpoint.Api)
            {
                return Task.FromResult<CloudFrontSelectionResult?>(
                    _apiResult);
            }

            NoticeToken = ct;
            return CompleteNoticeAsync();
        }

        public void ReleaseNotice() => _releaseNotice.TrySetResult(null);

        private async Task<CloudFrontSelectionResult?> CompleteNoticeAsync()
        {
            await _releaseNotice.Task;
            return _noticeResult;
        }
    }

    private sealed class DeadlineBlockingProgress :
        IProgress<CloudFrontOptimizationProgress>
    {
        private readonly string _domain;
        private readonly ManualResetEventSlim _completionEntered = new();
        private readonly ManualResetEventSlim _releaseCompletion = new();

        public DeadlineBlockingProgress(string domain)
        {
            _domain = domain;
        }

        public bool CrossedDeadline { get; private set; }

        public void ReleaseCompletion() => _releaseCompletion.Set();

        public void WaitUntilCompletionEntered()
        {
            if (!_completionEntered.Wait(TimeSpan.FromSeconds(1)))
            {
                throw new InvalidOperationException(
                    "The endpoint did not enter its completion callback.");
            }
        }

        public void Report(CloudFrontOptimizationProgress value)
        {
            if (!value.Message.StartsWith(_domain, StringComparison.Ordinal) ||
                !value.Message.Contains(
                    "optimization complete",
                    StringComparison.Ordinal))
            {
                return;
            }

            _completionEntered.Set();
            if (!_releaseCompletion.Wait(TimeSpan.FromSeconds(1)))
            {
                throw new InvalidOperationException(
                    "The overall deadline did not release the completion callback.");
            }

            CrossedDeadline = true;
        }
    }

    private sealed class OneShotThrowingProgress :
        IProgress<CloudFrontOptimizationProgress>
    {
        private readonly string _domain;
        private int _thrown;

        public OneShotThrowingProgress(string domain)
        {
            _domain = domain;
        }

        public void Report(CloudFrontOptimizationProgress value)
        {
            if (value.Message.StartsWith(_domain, StringComparison.Ordinal) &&
                value.Message.Contains(
                    "DNS candidate discovery",
                    StringComparison.Ordinal) &&
                Interlocked.Exchange(ref _thrown, 1) == 0)
            {
                throw new InvalidOperationException(
                    "progress callback failure");
            }
        }
    }

    private sealed class CallbackCancellationProgress :
        IProgress<CloudFrontOptimizationProgress>
    {
        private readonly string _domain;
        private int _thrown;

        public CallbackCancellationProgress(string domain)
        {
            _domain = domain;
        }

        public void Report(CloudFrontOptimizationProgress value)
        {
            if (value.Message.StartsWith(_domain, StringComparison.Ordinal) &&
                Interlocked.Exchange(ref _thrown, 1) == 0)
            {
                throw new CallbackCanceledException();
            }
        }
    }

    private sealed class CallbackCanceledException : OperationCanceledException
    {
    }

    private sealed class CancellationCleanupSelector :
        ICloudFrontEndpointSelector
    {
        private readonly TaskCompletionSource<object?> _bothStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _cancellationObserved = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _releaseCleanup = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started;

        public Task BothStarted => _bothStarted.Task;

        public Task CancellationObserved => _cancellationObserved.Task;

        public async Task<CloudFrontSelectionResult?> SelectAsync(
            CloudFrontEndpoint endpoint,
            IReadOnlyList<IPAddress> candidates,
            Action<string>? log = null,
            IProgress<CloudFrontSelectionProgress>? progress = null,
            CancellationToken ct = default)
        {
            if (Interlocked.Increment(ref _started) == CloudFrontEndpoint.All.Count)
                _bothStarted.TrySetResult(null);

            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return null;
            }
            catch (OperationCanceledException)
            {
                _cancellationObserved.TrySetResult(null);
                await _releaseCleanup.Task;
                throw;
            }
        }

        public void ReleaseCleanup() => _releaseCleanup.TrySetResult(null);
    }

    private sealed class EndpointCancellationThenDeadlineSelector :
        ICloudFrontEndpointSelector
    {
        private readonly EndpointCanceledException _exception;
        private readonly TaskCompletionSource<object?> _noticeStarted = new();
        private readonly TaskCompletionSource<bool> _endpointCanceled = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _deadlineObserved = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _releaseCleanup = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public EndpointCancellationThenDeadlineSelector(
            EndpointCanceledException exception)
        {
            _exception = exception;
        }

        public Task<bool> EndpointCanceled => _endpointCanceled.Task;

        public Task DeadlineObserved => _deadlineObserved.Task;

        public async Task<CloudFrontSelectionResult?> SelectAsync(
            CloudFrontEndpoint endpoint,
            IReadOnlyList<IPAddress> candidates,
            Action<string>? log = null,
            IProgress<CloudFrontSelectionProgress>? progress = null,
            CancellationToken ct = default)
        {
            if (endpoint == CloudFrontEndpoint.Api)
            {
                await _noticeStarted.Task;
                _endpointCanceled.TrySetResult(!ct.IsCancellationRequested);
                throw _exception;
            }

            _noticeStarted.TrySetResult(null);
            await _endpointCanceled.Task;
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return null;
            }
            catch (OperationCanceledException)
            {
                _deadlineObserved.TrySetResult(null);
                await _releaseCleanup.Task;
                throw;
            }
        }

        public void ReleaseCleanup() => _releaseCleanup.TrySetResult(null);
    }

    private sealed class EndpointCanceledException : OperationCanceledException
    {
    }

    private sealed class ConcurrentProgressSelector :
        ICloudFrontEndpointSelector
    {
        private readonly Dictionary<string, CloudFrontSelectionResult> _results;
        private readonly TaskCompletionSource<object?> _bothStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _bothReportsAttempted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _sync = new();
        private readonly List<Thread> _reportThreads = new();
        private int _started;
        private int _reportAttempts;

        public ConcurrentProgressSelector(
            CloudFrontSelectionResult apiResult,
            CloudFrontSelectionResult noticeResult)
        {
            _results = new Dictionary<string, CloudFrontSelectionResult>(
                StringComparer.OrdinalIgnoreCase)
            {
                [apiResult.Endpoint.Domain] = apiResult,
                [noticeResult.Endpoint.Domain] = noticeResult,
            };
        }

        public Task BothReportsAttempted => _bothReportsAttempted.Task;

        public IReadOnlyList<Thread> ReportThreads
        {
            get
            {
                lock (_sync)
                    return _reportThreads.ToArray();
            }
        }

        public async Task<CloudFrontSelectionResult?> SelectAsync(
            CloudFrontEndpoint endpoint,
            IReadOnlyList<IPAddress> candidates,
            Action<string>? log = null,
            IProgress<CloudFrontSelectionProgress>? progress = null,
            CancellationToken ct = default)
        {
            if (Interlocked.Increment(ref _started) == CloudFrontEndpoint.All.Count)
                _bothStarted.TrySetResult(null);

            await _bothStarted.Task.WaitAsync(ct);
            var completion = new TaskCompletionSource<object?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var reportThread = new Thread(
                () =>
                {
                    try
                    {
                        if (Interlocked.Increment(ref _reportAttempts) ==
                            CloudFrontEndpoint.All.Count)
                        {
                            _bothReportsAttempted.TrySetResult(null);
                        }

                        progress?.Report(
                            new CloudFrontSelectionProgress(
                                endpoint.Domain,
                                CloudFrontSelectionStage.Qualification,
                                Completed: 1,
                                Total: 1));
                        completion.TrySetResult(null);
                    }
                    catch (Exception exception)
                    {
                        completion.TrySetException(exception);
                    }
                })
            {
                IsBackground = true,
            };
            lock (_sync)
                _reportThreads.Add(reportThread);
            reportThread.Start();

            await completion.Task.WaitAsync(ct);
            return _results[endpoint.Domain];
        }
    }

    private sealed class BlockingQualificationProgress :
        IProgress<CloudFrontOptimizationProgress>
    {
        private readonly TaskCompletionSource<object?> _firstEntered = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _releaseFirst = new();
        private int _callCount;
        private int _concurrent;
        private int _maxConcurrent;
        private int _firstThreadId;

        public Task FirstEntered => _firstEntered.Task;

        public int CallCount => Volatile.Read(ref _callCount);

        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

        public int FirstThreadId => Volatile.Read(ref _firstThreadId);

        public void ReleaseFirst() => _releaseFirst.Set();

        public void Report(CloudFrontOptimizationProgress value)
        {
            if (!value.Message.Contains("qualification", StringComparison.Ordinal))
                return;

            int concurrent = Interlocked.Increment(ref _concurrent);
            UpdateMaximum(ref _maxConcurrent, concurrent);
            int call = Interlocked.Increment(ref _callCount);
            try
            {
                if (call == 1)
                {
                    Volatile.Write(
                        ref _firstThreadId,
                        Environment.CurrentManagedThreadId);
                    _firstEntered.TrySetResult(null);
                    if (!_releaseFirst.Wait(TimeSpan.FromSeconds(1)))
                    {
                        throw new InvalidOperationException(
                            "The blocked callback was not released.");
                    }
                }
            }
            finally
            {
                Interlocked.Decrement(ref _concurrent);
            }
        }

        private static void UpdateMaximum(ref int maximum, int value)
        {
            int snapshot;
            do
            {
                snapshot = Volatile.Read(ref maximum);
                if (snapshot >= value)
                    return;
            }
            while (Interlocked.CompareExchange(ref maximum, value, snapshot) !=
                snapshot);
        }
    }
}
