using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using LLC_BABEL.Models;

internal static class CloudFrontEndpointSelectorTests
{
    private const string SensitiveFailureText = "sensitive raw response body";

    public static async Task QualificationProbesEachCandidateExactlyOnce()
    {
        var candidates = Addresses(
            "198.51.100.1",
            "198.51.100.2",
            "198.51.100.3");
        var probe = new ScriptedProbe();
        foreach (IPAddress candidate in candidates)
            probe.Add(candidate, FailureMs(10));

        var selector = new CloudFrontEndpointSelector(probe);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            candidates);

        TestAssert.Equal<CloudFrontSelectionResult?>(null, result, "selection result");
        TestAssert.Equal(3, probe.TotalCalls, "total qualification calls");
        foreach (IPAddress candidate in candidates)
            TestAssert.Equal(1, probe.CallCount(candidate), $"calls for {candidate}");
    }

    public static async Task StableDeduplicatesCandidatesBeforeQualification()
    {
        IPAddress first = Address("198.51.100.4");
        IPAddress second = Address("198.51.100.2");
        IPAddress third = Address("198.51.100.3");
        var probe = new ScriptedProbe();
        probe.Add(first, FailureMs(1), FailureMs(2));
        probe.Add(second, FailureMs(1), FailureMs(2));
        probe.Add(third, FailureMs(1));
        var selector = new CloudFrontEndpointSelector(probe);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            new[] { first, second, first, third, second });

        TestAssert.Equal<CloudFrontSelectionResult?>(null, result, "deduplicated selection result");
        TestAssert.Sequence(
            new[] { first, second, third },
            probe.InvocationIps(),
            "stable unique qualification order");
        TestAssert.Equal(1, probe.CallCount(first), "first duplicate qualification count");
        TestAssert.Equal(1, probe.CallCount(second), "second duplicate qualification count");
        TestAssert.Equal(1, probe.CallCount(third), "third qualification count");
    }

    public static async Task OnlyFastestFiveReceiveThreeAdditionalFinalProbes()
    {
        var candidates = Addresses(
            "198.51.100.1",
            "198.51.100.2",
            "198.51.100.3",
            "198.51.100.4",
            "198.51.100.5",
            "198.51.100.6",
            "198.51.100.7");
        var probe = new ScriptedProbe();
        probe.Add(candidates[0], SuccessMs(60));
        probe.Add(candidates[1], SuccessMs(10), SuccessMs(10), SuccessMs(11), SuccessMs(12));
        probe.Add(candidates[2], SuccessMs(50), SuccessMs(50), SuccessMs(51), SuccessMs(52));
        probe.Add(candidates[3], SuccessMs(20), SuccessMs(20), SuccessMs(21), SuccessMs(22));
        probe.Add(candidates[4], SuccessMs(40), SuccessMs(40), SuccessMs(41), SuccessMs(42));
        probe.Add(candidates[5], SuccessMs(30), SuccessMs(30), SuccessMs(31), SuccessMs(32));
        probe.Add(candidates[6], FailureMs(5));
        var selector = new CloudFrontEndpointSelector(probe);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            candidates);

        TestAssert.Equal(candidates[1], result?.Ip, "selected IP");
        TestAssert.Equal(22, probe.TotalCalls, "total two-stage calls");
        TestAssert.Equal(1, probe.CallCount(candidates[0]), "slow successful candidate calls");
        TestAssert.Equal(1, probe.CallCount(candidates[6]), "failed qualification candidate calls");
        foreach (int index in new[] { 1, 2, 3, 4, 5 })
            TestAssert.Equal(4, probe.CallCount(candidates[index]), $"finalist {candidates[index]} calls");
    }

    public static async Task EqualQualificationLatenciesUseOrdinalIpAtFiveCandidateCutoff()
    {
        IReadOnlyList<IPAddress> candidates = Addresses(
            "198.51.100.6",
            "198.51.100.3",
            "198.51.100.5",
            "198.51.100.2",
            "198.51.100.4",
            "198.51.100.1");
        var probe = new ScriptedProbe();
        foreach (IPAddress candidate in candidates)
        {
            if (candidate.Equals(Address("198.51.100.6")))
            {
                probe.Add(candidate, SuccessMs(10));
            }
            else
            {
                probe.Add(
                    candidate,
                    SuccessMs(10),
                    SuccessMs(20),
                    SuccessMs(21),
                    SuccessMs(22));
            }
        }

        var selector = new CloudFrontEndpointSelector(probe);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            candidates);

        TestAssert.Equal(Address("198.51.100.1"), result?.Ip, "ordinal cutoff selected IP");
        TestAssert.Equal(1, probe.CallCount(Address("198.51.100.6")), "ordinal cutoff excluded IP");
        foreach (int suffix in new[] { 1, 2, 3, 4, 5 })
        {
            IPAddress finalist = Address($"198.51.100.{suffix}");
            TestAssert.Equal(4, probe.CallCount(finalist), $"ordinal cutoff finalist {finalist}");
        }
    }

    public static async Task RejectsFinalistWithFewerThanTwoFinalSuccesses()
    {
        IPAddress rejectedIp = Address("198.51.100.10");
        IPAddress selectedIp = Address("198.51.100.20");
        var probe = new ScriptedProbe();
        probe.Add(
            rejectedIp,
            SuccessMs(1),
            SuccessMs(10),
            FailureMs(11),
            FailureMs(12));
        probe.Add(
            selectedIp,
            SuccessMs(2),
            SuccessMs(20),
            SuccessMs(22),
            FailureMs(24));
        var messages = new List<string>();
        var selector = new CloudFrontEndpointSelector(probe);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            new[] { rejectedIp, selectedIp },
            messages.Add);

        TestAssert.Equal(selectedIp, result?.Ip, "eligible selected IP");
        string log = string.Join(Environment.NewLine, messages);
        TestAssert.Contains(log, "qualification", "qualification summary log");
        TestAssert.Contains(log, $"rejected {rejectedIp}", "rejected finalist log");
        TestAssert.Contains(log, $"selected {selectedIp}", "selected finalist log");
        TestAssert.DoesNotContain(log, SensitiveFailureText, "raw response body log");
    }

    public static async Task EvenSuccessfulMedianAveragesExactTicks()
    {
        IPAddress candidate = Address("198.51.100.30");
        var probe = new ScriptedProbe();
        probe.Add(
            candidate,
            SuccessTicks(1),
            SuccessTicks(11),
            SuccessTicks(15),
            FailureTicks(20));
        var selector = new CloudFrontEndpointSelector(probe);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Notice,
            new[] { candidate });

        TestAssert.Equal(TimeSpan.FromTicks(13), result?.MedianLatency, "even median");
        TestAssert.Equal(TimeSpan.FromTicks(15), result?.WorstLatency, "worst successful latency");
        TestAssert.Equal(2, result?.SuccessCount, "successful final count");
    }

    public static void MedianHelperIsInternalAndUsesExactTicks()
    {
        TimeSpan oddMedian = CloudFrontEndpointSelector.Median(
            new[]
            {
                TimeSpan.FromTicks(3),
                TimeSpan.FromTicks(7),
                TimeSpan.FromTicks(11),
            });
        TimeSpan evenMedian = CloudFrontEndpointSelector.Median(
            new[]
            {
                TimeSpan.FromTicks(3),
                TimeSpan.FromTicks(7),
                TimeSpan.FromTicks(11),
                TimeSpan.FromTicks(15),
            });
        TimeSpan adjacentMedian = CloudFrontEndpointSelector.Median(
            new[]
            {
                TimeSpan.FromTicks(10),
                TimeSpan.FromTicks(11),
            });

        TestAssert.Equal(TimeSpan.FromTicks(7), oddMedian, "odd exact-tick median");
        TestAssert.Equal(TimeSpan.FromTicks(9), evenMedian, "even exact-tick median");
        TestAssert.Equal(TimeSpan.FromTicks(10), adjacentMedian, "adjacent-tick median rounding");
    }

    public static void MedianRejectsNegativeElapsedValues()
    {
        AssertThrows<ArgumentOutOfRangeException>(
            () => CloudFrontEndpointSelector.Median(
                new[]
                {
                    TimeSpan.FromTicks(-1),
                    TimeSpan.FromTicks(3),
                }),
            "negative elapsed median input");
    }

    public static async Task RanksByMedianThenWorstThenFailuresThenOrdinalIp()
    {
        IPAddress medianWinner = await SelectBetweenAsync(
            Address("198.51.100.1"),
            new[] { SuccessTicks(10), SuccessTicks(10), SuccessTicks(100) },
            Address("198.51.100.2"),
            new[] { SuccessTicks(11), SuccessTicks(11), SuccessTicks(11) });
        TestAssert.Equal(Address("198.51.100.1"), medianWinner, "median winner");

        IPAddress worstWinner = await SelectBetweenAsync(
            Address("198.51.100.3"),
            new[] { SuccessTicks(10), SuccessTicks(20), SuccessTicks(100) },
            Address("198.51.100.4"),
            new[] { SuccessTicks(19), SuccessTicks(20), SuccessTicks(30) });
        TestAssert.Equal(Address("198.51.100.4"), worstWinner, "worst latency winner");

        IPAddress failureWinner = await SelectBetweenAsync(
            Address("198.51.100.5"),
            new[] { SuccessTicks(10), SuccessTicks(20), FailureTicks(30) },
            Address("198.51.100.6"),
            new[] { SuccessTicks(10), SuccessTicks(15), SuccessTicks(20) });
        TestAssert.Equal(Address("198.51.100.6"), failureWinner, "failure count winner");

        IPAddress ordinalWinner = await SelectBetweenAsync(
            Address("198.51.100.2"),
            new[] { SuccessTicks(10), SuccessTicks(15), SuccessTicks(20) },
            Address("198.51.100.10"),
            new[] { SuccessTicks(10), SuccessTicks(15), SuccessTicks(20) });
        TestAssert.Equal(Address("198.51.100.10"), ordinalWinner, "ordinal IP winner");
    }

    public static async Task ConfiguredFourAttemptsStillRequireOnlyTwoSuccesses()
    {
        IPAddress candidate = Address("198.51.100.40");
        var probe = new ScriptedProbe();
        probe.Add(
            candidate,
            SuccessMs(1),
            SuccessTicks(10),
            SuccessTicks(20),
            FailureTicks(30),
            FailureTicks(40));
        var selector = new CloudFrontEndpointSelector(
            probe,
            finalistCount: 1,
            finalAttempts: 4);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            new[] { candidate });

        TestAssert.Equal(candidate, result?.Ip, "configured-attempt selected IP");
        TestAssert.Equal(2, result?.SuccessCount, "configured-attempt success count");
        TestAssert.Equal(TimeSpan.FromTicks(15), result?.MedianLatency, "configured-attempt median");
        TestAssert.Equal(5, probe.CallCount(candidate), "configured-attempt total calls");
    }

    public static async Task ConcurrentSelectionsShareOneSixProbeGate()
    {
        var probe = new BlockingConcurrencyProbe();
        var selector = new CloudFrontEndpointSelector(
            probe,
            maxConcurrency: 6,
            finalistCount: 1,
            finalAttempts: 2);
        IReadOnlyList<IPAddress> wwwCandidates = Addresses(
            "198.51.100.51",
            "198.51.100.52",
            "198.51.100.53",
            "198.51.100.54");
        IReadOnlyList<IPAddress> noticeCandidates = Addresses(
            "198.51.100.61",
            "198.51.100.62",
            "198.51.100.63",
            "198.51.100.64");

        Task<CloudFrontSelectionResult?> wwwTask = selector.SelectAsync(
            CloudFrontEndpoint.Api,
            wwwCandidates);
        Task<CloudFrontSelectionResult?> noticeTask = selector.SelectAsync(
            CloudFrontEndpoint.Notice,
            noticeCandidates);

        try
        {
            await probe.SixStarted.WaitAsync(TimeSpan.FromSeconds(3));
            TestAssert.Equal(6, probe.Active, "active probes at shared gate");
            TestAssert.Equal(6, probe.MaxActive, "maximum probes before release");
        }
        finally
        {
            probe.Release();
        }

        CloudFrontSelectionResult?[] results = await Task.WhenAll(wwwTask, noticeTask)
            .WaitAsync(TimeSpan.FromSeconds(3));
        TestAssert.Equal(true, results.All(result => result is not null), "concurrent selection results");
        if (probe.MaxActive > 6)
        {
            throw new InvalidOperationException(
                $"shared probe gate: expected at most 6 active probes, got {probe.MaxActive}");
        }
    }

    public static async Task ConcurrentSelectionsShareSixProbeGateDuringFinals()
    {
        var probe = new PhaseAwareBlockingProbe();
        var selector = new CloudFrontEndpointSelector(
            probe,
            maxConcurrency: 6,
            finalistCount: 2,
            finalAttempts: 2);
        IReadOnlyList<IPAddress> wwwCandidates = Addresses(
            "198.51.100.55",
            "198.51.100.56");
        IReadOnlyList<IPAddress> noticeCandidates = Addresses(
            "198.51.100.57",
            "198.51.100.58");

        Task<CloudFrontSelectionResult?> wwwTask = selector.SelectAsync(
            CloudFrontEndpoint.Api,
            wwwCandidates);
        Task<CloudFrontSelectionResult?> noticeTask = selector.SelectAsync(
            CloudFrontEndpoint.Notice,
            noticeCandidates);

        try
        {
            await probe.SixFinalsStarted.WaitAsync(TimeSpan.FromSeconds(3));
            TestAssert.Equal(4, probe.QualificationCalls, "final-gate qualification calls");
            TestAssert.Equal(6, probe.FinalCallsStarted, "final calls before release");
            TestAssert.Equal(6, probe.ActiveFinalCalls, "active final calls before release");
            TestAssert.Equal(false, probe.SeventhFinalStarted.IsCompleted, "seventh final blocked");
        }
        finally
        {
            probe.ReleaseFinals();
        }

        CloudFrontSelectionResult?[] results = await Task.WhenAll(wwwTask, noticeTask)
            .WaitAsync(TimeSpan.FromSeconds(3));
        await probe.SeventhFinalStarted.WaitAsync(TimeSpan.FromSeconds(3));
        TestAssert.Equal(true, results.All(result => result is not null), "final-gate selection results");
        TestAssert.Equal(8, probe.FinalCallsStarted, "total final calls");
        TestAssert.Equal(6, probe.MaxActiveFinalCalls, "maximum active final calls");
    }

    public static async Task ConcurrentSelectionsSerializeSharedLogCallback()
    {
        IPAddress wwwIp = Address("198.51.100.65");
        IPAddress noticeIp = Address("198.51.100.66");
        var probe = new ScriptedProbe();
        probe.Add(wwwIp, SuccessMs(1), SuccessMs(2), SuccessMs(3));
        probe.Add(noticeIp, SuccessMs(1), SuccessMs(2), SuccessMs(3));
        var selector = new CloudFrontEndpointSelector(
            probe,
            maxConcurrency: 2,
            finalistCount: 1,
            finalAttempts: 2);
        using var callback = new BlockingLogCallback();
        (Thread firstThread, Task firstCompletion) = CreateThreadedOperation(
            () => selector.SelectAsync(
                CloudFrontEndpoint.Api,
                new[] { wwwIp },
                callback.Report));
        firstThread.Start();

        Thread? secondThread = null;
        Task? secondCompletion = null;
        try
        {
            await callback.FirstEntered.WaitAsync(TimeSpan.FromSeconds(3));
            var secondStarted = new TaskCompletionSource<object?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            (secondThread, secondCompletion) = CreateThreadedOperation(
                () => selector.SelectAsync(
                    CloudFrontEndpoint.Notice,
                    new[] { noticeIp },
                    callback.Report),
                () => secondStarted.TrySetResult(null));
            secondThread.Start();
            await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));

            bool reachedCallbackBoundary = SpinWait.SpinUntil(
                () => callback.MaxConcurrent > 1
                    || !secondThread.IsAlive
                    || (secondThread.ThreadState & ThreadState.WaitSleepJoin) != 0,
                TimeSpan.FromSeconds(3));
            TestAssert.Equal(true, reachedCallbackBoundary, "second log callback boundary");
            TestAssert.Equal(1, callback.MaxConcurrent, "shared log callback before release");
        }
        finally
        {
            callback.ReleaseFirst();
        }

        if (secondCompletion is null)
            throw new InvalidOperationException("The second selection thread was not started.");

        await Task.WhenAll(firstCompletion, secondCompletion)
            .WaitAsync(TimeSpan.FromSeconds(3));
        TestAssert.Equal(1, callback.MaxConcurrent, "shared log callback concurrency");
    }

    public static async Task CallerCancellationPropagatesAndReleasesGatePermit()
    {
        IPAddress blockedIp = Address("198.51.100.70");
        IPAddress waitingIp = Address("198.51.100.71");
        IPAddress laterIp = Address("198.51.100.72");
        var entered = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new ScriptedProbe();
        probe.AddScripts(
            blockedIp,
            async (endpoint, ip, ct) =>
            {
                entered.TrySetResult(null);
                await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                return SuccessfulResult(endpoint, ip, TimeSpan.FromMilliseconds(1));
            });
        probe.AddScripts(
            waitingIp,
            async (endpoint, ip, ct) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                return SuccessfulResult(endpoint, ip, TimeSpan.FromMilliseconds(1));
            });
        probe.Add(laterIp, SuccessMs(1), SuccessMs(2), SuccessMs(3));
        var selector = new CloudFrontEndpointSelector(
            probe,
            maxConcurrency: 1,
            finalistCount: 1,
            finalAttempts: 2);
        using var cts = new CancellationTokenSource();

        Task<CloudFrontSelectionResult?> canceledSelection = selector.SelectAsync(
            CloudFrontEndpoint.Api,
            new[] { blockedIp, waitingIp },
            ct: cts.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        cts.Cancel();

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            () => canceledSelection,
            "caller cancellation");

        CloudFrontSelectionResult? laterResult = await selector.SelectAsync(
                CloudFrontEndpoint.Api,
                new[] { laterIp })
            .WaitAsync(TimeSpan.FromSeconds(3));
        TestAssert.Equal(laterIp, laterResult?.Ip, "selection after cancellation");
    }

    public static async Task ReportsProgressTotalsAndStages()
    {
        var candidates = Addresses(
            "198.51.100.80",
            "198.51.100.81",
            "198.51.100.82");
        var probe = new ScriptedProbe();
        probe.Add(candidates[0], SuccessMs(1), SuccessMs(10), SuccessMs(11), SuccessMs(12));
        probe.Add(candidates[1], SuccessMs(2), SuccessMs(20), SuccessMs(21), SuccessMs(22));
        probe.Add(candidates[2], FailureMs(3));
        var progress = new RecordingProgress();
        var selector = new CloudFrontEndpointSelector(
            probe,
            finalistCount: 2,
            finalAttempts: 3);

        await selector.SelectAsync(
            CloudFrontEndpoint.Notice,
            candidates,
            progress: progress);

        IReadOnlyList<CloudFrontSelectionProgress> reports = progress.Snapshot();
        TestAssert.Equal(9, reports.Count, "progress report count");
        for (int index = 0; index < 3; index++)
        {
            CloudFrontSelectionProgress report = reports[index];
            TestAssert.Equal(CloudFrontEndpoint.Notice.Domain, report.Domain, "qualification domain");
            TestAssert.Equal(CloudFrontSelectionStage.Qualification, report.Stage, "qualification stage");
            TestAssert.Equal(index + 1, report.Completed, "qualification completed");
            TestAssert.Equal(3, report.Total, "qualification total");
        }

        for (int index = 0; index < 6; index++)
        {
            CloudFrontSelectionProgress report = reports[index + 3];
            TestAssert.Equal(CloudFrontEndpoint.Notice.Domain, report.Domain, "finals domain");
            TestAssert.Equal(CloudFrontSelectionStage.Finals, report.Stage, "finals stage");
            TestAssert.Equal(index + 1, report.Completed, "finals completed");
            TestAssert.Equal(6, report.Total, "finals total");
        }

        TestAssert.Equal(1, progress.MaxConcurrent, "progress callback concurrency");
    }

    public static async Task ConcurrentSelectionsSerializeSharedProgressCallback()
    {
        var probe = new ControlledCompletionProbe(expectedCalls: 4);
        var selector = new CloudFrontEndpointSelector(probe, maxConcurrency: 6);
        using var progress = new BlockingProgressCallback();
        Task<CloudFrontSelectionResult?> wwwTask = selector.SelectAsync(
            CloudFrontEndpoint.Api,
            Addresses("198.51.100.83", "198.51.100.84"),
            progress: progress);
        Task<CloudFrontSelectionResult?> noticeTask = selector.SelectAsync(
            CloudFrontEndpoint.Notice,
            Addresses("198.51.100.85", "198.51.100.86"),
            progress: progress);
        await probe.AllCallsStarted.WaitAsync(TimeSpan.FromSeconds(3));
        IReadOnlyList<ControlledCompletionProbe.PendingProbe> pending = probe.PendingProbes();

        (Thread firstThread, Task firstCompletion) = CreateThreadedOperation(() =>
        {
            pending[0].CompleteFailure();
            return Task.CompletedTask;
        });
        firstThread.Start();

        var otherThreads = new List<Thread>();
        var otherCompletions = new List<Task>();
        try
        {
            await progress.FirstEntered.WaitAsync(TimeSpan.FromSeconds(3));
            for (int index = 1; index < pending.Count; index++)
            {
                ControlledCompletionProbe.PendingProbe item = pending[index];
                (Thread thread, Task completion) = CreateThreadedOperation(() =>
                {
                    item.CompleteFailure();
                    return Task.CompletedTask;
                });
                otherThreads.Add(thread);
                otherCompletions.Add(completion);
                thread.Start();
            }

            bool reachedCallbackBoundary = SpinWait.SpinUntil(
                () => progress.MaxConcurrent > 1
                    || otherThreads.All(thread =>
                        (thread.ThreadState & ThreadState.WaitSleepJoin) != 0),
                TimeSpan.FromSeconds(3));
            TestAssert.Equal(true, reachedCallbackBoundary, "concurrent progress callback boundary");
            TestAssert.Equal(1, progress.MaxConcurrent, "shared progress before release");
        }
        finally
        {
            progress.ReleaseFirst();
        }

        await Task.WhenAll(otherCompletions.Append(firstCompletion))
            .WaitAsync(TimeSpan.FromSeconds(3));
        await Task.WhenAll(wwwTask, noticeTask).WaitAsync(TimeSpan.FromSeconds(3));
        TestAssert.Equal(4, progress.ReportCount, "shared progress report count");
        TestAssert.Equal(1, progress.MaxConcurrent, "shared progress callback concurrency");
    }

    public static async Task CallbackExceptionsPropagateInsteadOfBecomingProbeFailures()
    {
        IPAddress progressIp = Address("198.51.100.90");
        var progressProbe = new ScriptedProbe();
        progressProbe.Add(progressIp, FailureMs(1));
        var progressSelector = new CloudFrontEndpointSelector(progressProbe);

        await TestAssert.ThrowsAsync<CallbackException>(
            () => progressSelector.SelectAsync(
                CloudFrontEndpoint.Api,
                new[] { progressIp },
                progress: new DelegateProgress<CloudFrontSelectionProgress>(
                    _ => throw new CallbackException())),
            "progress callback exception");

        IPAddress logIp = Address("198.51.100.91");
        var logProbe = new ScriptedProbe();
        logProbe.Add(logIp, FailureMs(1));
        var logSelector = new CloudFrontEndpointSelector(logProbe);

        await TestAssert.ThrowsAsync<CallbackException>(
            () => logSelector.SelectAsync(
                CloudFrontEndpoint.Api,
                new[] { logIp },
                _ => throw new CallbackException()),
            "log callback exception");
    }

    public static async Task ValidatesConstructorAndInputsWithoutMutatingCandidates()
    {
        var probe = new ScriptedProbe();
        AssertThrows<ArgumentNullException>(
            () => new CloudFrontEndpointSelector(null!),
            "null probe");
        AssertThrows<ArgumentOutOfRangeException>(
            () => new CloudFrontEndpointSelector(probe, maxConcurrency: 0),
            "zero max concurrency");
        AssertThrows<ArgumentOutOfRangeException>(
            () => new CloudFrontEndpointSelector(probe, finalistCount: 0),
            "zero finalist count");
        AssertThrows<ArgumentOutOfRangeException>(
            () => new CloudFrontEndpointSelector(probe, finalAttempts: 0),
            "zero final attempts");
        AssertThrows<ArgumentOutOfRangeException>(
            () => new CloudFrontEndpointSelector(probe, finalAttempts: 1),
            "single final attempt");
        _ = new CloudFrontEndpointSelector(probe, finalAttempts: 2);

        var selector = new CloudFrontEndpointSelector(probe);
        await TestAssert.ThrowsAsync<ArgumentNullException>(
            () => selector.SelectAsync(null!, Array.Empty<IPAddress>()),
            "null endpoint");
        await TestAssert.ThrowsAsync<ArgumentNullException>(
            () => selector.SelectAsync(CloudFrontEndpoint.Api, null!),
            "null candidates");

        CloudFrontSelectionResult? emptyResult = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            Array.Empty<IPAddress>());
        TestAssert.Equal<CloudFrontSelectionResult?>(null, emptyResult, "empty candidates result");
        TestAssert.Equal(0, probe.TotalCalls, "empty candidates probe calls");

        IPAddress candidate = Address("198.51.100.100");
        probe.Add(candidate, SuccessMs(1), SuccessMs(2), SuccessMs(3), SuccessMs(4));
        var mutableCandidates = new List<IPAddress> { candidate };
        IPAddress[] originalCandidates = mutableCandidates.ToArray();

        await selector.SelectAsync(CloudFrontEndpoint.Api, mutableCandidates);

        TestAssert.Sequence(originalCandidates, mutableCandidates, "caller candidates");
    }

    private static async Task<IPAddress> SelectBetweenAsync(
        IPAddress firstIp,
        IReadOnlyList<ProbeOutcome> firstFinals,
        IPAddress secondIp,
        IReadOnlyList<ProbeOutcome> secondFinals)
    {
        var probe = new ScriptedProbe();
        probe.Add(firstIp, WithQualification(firstFinals));
        probe.Add(secondIp, WithQualification(secondFinals));
        var selector = new CloudFrontEndpointSelector(
            probe,
            finalistCount: 2,
            finalAttempts: 3);

        CloudFrontSelectionResult? result = await selector.SelectAsync(
            CloudFrontEndpoint.Api,
            new[] { firstIp, secondIp });

        return result?.Ip
            ?? throw new InvalidOperationException("ranking case did not select an endpoint");
    }

    private static ProbeOutcome[] WithQualification(IReadOnlyList<ProbeOutcome> finals)
    {
        var outcomes = new ProbeOutcome[finals.Count + 1];
        outcomes[0] = SuccessMs(1);
        for (int index = 0; index < finals.Count; index++)
            outcomes[index + 1] = finals[index];
        return outcomes;
    }

    private static IReadOnlyList<IPAddress> Addresses(params string[] values) =>
        values.Select(Address).ToArray();

    private static IPAddress Address(string value) => IPAddress.Parse(value);

    private static ProbeOutcome SuccessMs(long milliseconds) =>
        new(true, TimeSpan.FromMilliseconds(milliseconds));

    private static ProbeOutcome FailureMs(long milliseconds) =>
        new(false, TimeSpan.FromMilliseconds(milliseconds));

    private static ProbeOutcome SuccessTicks(long ticks) =>
        new(true, TimeSpan.FromTicks(ticks));

    private static ProbeOutcome FailureTicks(long ticks) =>
        new(false, TimeSpan.FromTicks(ticks));

    private static CloudFrontProbeResult SuccessfulResult(
        CloudFrontEndpoint endpoint,
        IPAddress ip,
        TimeSpan elapsed) =>
        new(
            endpoint,
            ip,
            Success: true,
            elapsed,
            StatusCode: 200,
            CloudFrontProbeFailure.None,
            ErrorMessage: null);

    private static void AssertThrows<TException>(Action action, string name)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"{name}: expected {typeof(TException).Name}");
    }

    private static void UpdateMax(ref int maximum, int value)
    {
        int observed = Volatile.Read(ref maximum);
        while (value > observed)
        {
            int original = Interlocked.CompareExchange(ref maximum, value, observed);
            if (original == observed)
                return;
            observed = original;
        }
    }

    private static (Thread Thread, Task Completion) CreateThreadedOperation(
        Func<Task> operation,
        Action? beforeOperation = null)
    {
        var completion = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            beforeOperation?.Invoke();
            try
            {
                operation().GetAwaiter().GetResult();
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
        return (thread, completion.Task);
    }

    private readonly record struct ProbeOutcome(bool Success, TimeSpan Elapsed);

    private delegate Task<CloudFrontProbeResult> ProbeScript(
        CloudFrontEndpoint endpoint,
        IPAddress ip,
        CancellationToken ct);

    private sealed class ScriptedProbe : ICloudFrontEndpointProbe
    {
        private readonly object _sync = new();
        private readonly Dictionary<string, Queue<ProbeScript>> _scripts =
            new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _callCounts =
            new(StringComparer.Ordinal);
        private readonly List<IPAddress> _invocationIps = new();
        private int _totalCalls;

        public int TotalCalls => Volatile.Read(ref _totalCalls);

        public void Add(IPAddress ip, params ProbeOutcome[] outcomes) =>
            AddScripts(
                ip,
                outcomes.Select<ProbeOutcome, ProbeScript>(outcome =>
                    (endpoint, candidate, _) => Task.FromResult(
                        new CloudFrontProbeResult(
                            endpoint,
                            candidate,
                            outcome.Success,
                            outcome.Elapsed,
                            outcome.Success ? 200 : null,
                            outcome.Success
                                ? CloudFrontProbeFailure.None
                                : CloudFrontProbeFailure.Network,
                            outcome.Success ? null : SensitiveFailureText)))
                    .ToArray());

        public void AddScripts(IPAddress ip, params ProbeScript[] scripts)
        {
            lock (_sync)
                _scripts.Add(ip.ToString(), new Queue<ProbeScript>(scripts));
        }

        public int CallCount(IPAddress ip)
        {
            lock (_sync)
            {
                return _callCounts.TryGetValue(ip.ToString(), out int count)
                    ? count
                    : 0;
            }
        }

        public IReadOnlyList<IPAddress> InvocationIps()
        {
            lock (_sync)
                return _invocationIps.ToArray();
        }

        public async Task<CloudFrontProbeResult> ProbeAsync(
            CloudFrontEndpoint endpoint,
            IPAddress ip,
            CancellationToken ct = default)
        {
            ProbeScript script;
            lock (_sync)
            {
                string key = ip.ToString();
                if (!_scripts.TryGetValue(key, out Queue<ProbeScript>? scripts)
                    || scripts.Count == 0)
                {
                    throw new InvalidOperationException($"No scripted probe result remains for {key}.");
                }

                script = scripts.Dequeue();
                _invocationIps.Add(ip);
                _callCounts[key] = _callCounts.TryGetValue(key, out int count)
                    ? count + 1
                    : 1;
                Interlocked.Increment(ref _totalCalls);
            }

            return await script(endpoint, ip, ct).ConfigureAwait(false);
        }
    }

    private sealed class BlockingConcurrencyProbe : ICloudFrontEndpointProbe
    {
        private readonly TaskCompletionSource<object?> _sixStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _release =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active;
        private int _maxActive;
        private int _started;

        public Task SixStarted => _sixStarted.Task;
        public int Active => Volatile.Read(ref _active);
        public int MaxActive => Volatile.Read(ref _maxActive);

        public void Release() => _release.TrySetResult(null);

        public async Task<CloudFrontProbeResult> ProbeAsync(
            CloudFrontEndpoint endpoint,
            IPAddress ip,
            CancellationToken ct = default)
        {
            int active = Interlocked.Increment(ref _active);
            UpdateMax(ref _maxActive, active);
            if (Interlocked.Increment(ref _started) == 6)
                _sixStarted.TrySetResult(null);

            try
            {
                await _release.Task.WaitAsync(ct).ConfigureAwait(false);
                return SuccessfulResult(endpoint, ip, TimeSpan.FromMilliseconds(1));
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }
    }

    private sealed class PhaseAwareBlockingProbe : ICloudFrontEndpointProbe
    {
        private readonly object _sync = new();
        private readonly Dictionary<string, int> _callsByTarget = new(StringComparer.Ordinal);
        private readonly TaskCompletionSource<object?> _sixFinalsStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _seventhFinalStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<object?> _releaseFinals =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _qualificationCalls;
        private int _finalCallsStarted;
        private int _activeFinalCalls;
        private int _maxActiveFinalCalls;

        public Task SixFinalsStarted => _sixFinalsStarted.Task;
        public Task SeventhFinalStarted => _seventhFinalStarted.Task;
        public int QualificationCalls => Volatile.Read(ref _qualificationCalls);
        public int FinalCallsStarted => Volatile.Read(ref _finalCallsStarted);
        public int ActiveFinalCalls => Volatile.Read(ref _activeFinalCalls);
        public int MaxActiveFinalCalls => Volatile.Read(ref _maxActiveFinalCalls);

        public void ReleaseFinals() => _releaseFinals.TrySetResult(null);

        public async Task<CloudFrontProbeResult> ProbeAsync(
            CloudFrontEndpoint endpoint,
            IPAddress ip,
            CancellationToken ct = default)
        {
            bool qualification;
            lock (_sync)
            {
                string key = $"{endpoint.Domain}|{ip}";
                int call = _callsByTarget.TryGetValue(key, out int count)
                    ? count + 1
                    : 1;
                _callsByTarget[key] = call;
                qualification = call == 1;
            }

            if (qualification)
            {
                Interlocked.Increment(ref _qualificationCalls);
                return SuccessfulResult(endpoint, ip, TimeSpan.FromMilliseconds(1));
            }

            int active = Interlocked.Increment(ref _activeFinalCalls);
            UpdateMax(ref _maxActiveFinalCalls, active);
            int started = Interlocked.Increment(ref _finalCallsStarted);
            if (started == 6)
                _sixFinalsStarted.TrySetResult(null);
            if (started == 7)
                _seventhFinalStarted.TrySetResult(null);

            try
            {
                await _releaseFinals.Task.WaitAsync(ct).ConfigureAwait(false);
                return SuccessfulResult(endpoint, ip, TimeSpan.FromMilliseconds(2));
            }
            finally
            {
                Interlocked.Decrement(ref _activeFinalCalls);
            }
        }
    }

    private sealed class ControlledCompletionProbe : ICloudFrontEndpointProbe
    {
        private readonly object _sync = new();
        private readonly int _expectedCalls;
        private readonly List<PendingProbe> _pending = new();
        private readonly TaskCompletionSource<object?> _allCallsStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ControlledCompletionProbe(int expectedCalls) =>
            _expectedCalls = expectedCalls;

        public Task AllCallsStarted => _allCallsStarted.Task;

        public Task<CloudFrontProbeResult> ProbeAsync(
            CloudFrontEndpoint endpoint,
            IPAddress ip,
            CancellationToken ct = default)
        {
            var pending = new PendingProbe(endpoint, ip);
            lock (_sync)
            {
                _pending.Add(pending);
                if (_pending.Count == _expectedCalls)
                    _allCallsStarted.TrySetResult(null);
            }

            return pending.Task;
        }

        public IReadOnlyList<PendingProbe> PendingProbes()
        {
            lock (_sync)
                return _pending.ToArray();
        }

        public sealed class PendingProbe
        {
            private readonly CloudFrontEndpoint _endpoint;
            private readonly IPAddress _ip;
            private readonly TaskCompletionSource<CloudFrontProbeResult> _completion = new();

            public PendingProbe(CloudFrontEndpoint endpoint, IPAddress ip)
            {
                _endpoint = endpoint;
                _ip = ip;
            }

            public Task<CloudFrontProbeResult> Task => _completion.Task;

            public void CompleteFailure() =>
                _completion.TrySetResult(
                    new CloudFrontProbeResult(
                        _endpoint,
                        _ip,
                        Success: false,
                        TimeSpan.FromMilliseconds(1),
                        StatusCode: null,
                        CloudFrontProbeFailure.Network,
                        SensitiveFailureText));
        }
    }

    private sealed class RecordingProgress : IProgress<CloudFrontSelectionProgress>
    {
        private readonly object _sync = new();
        private readonly List<CloudFrontSelectionProgress> _reports = new();
        private int _active;
        private int _maxConcurrent;

        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

        public void Report(CloudFrontSelectionProgress value)
        {
            int active = Interlocked.Increment(ref _active);
            UpdateMax(ref _maxConcurrent, active);
            try
            {
                lock (_sync)
                    _reports.Add(value);
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }

        public IReadOnlyList<CloudFrontSelectionProgress> Snapshot()
        {
            lock (_sync)
                return _reports.ToArray();
        }
    }

    private sealed class BlockingLogCallback : IDisposable
    {
        private readonly ManualResetEventSlim _releaseFirst = new(initialState: false);
        private readonly TaskCompletionSource<object?> _firstEntered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active;
        private int _maxConcurrent;
        private int _firstClaimed;

        public Task FirstEntered => _firstEntered.Task;
        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

        public void Report(string _)
        {
            int active = Interlocked.Increment(ref _active);
            UpdateMax(ref _maxConcurrent, active);
            try
            {
                if (Interlocked.CompareExchange(ref _firstClaimed, 1, 0) == 0)
                {
                    _firstEntered.TrySetResult(null);
                    _releaseFirst.Wait();
                }
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }

        public void ReleaseFirst() => _releaseFirst.Set();

        public void Dispose() => _releaseFirst.Dispose();
    }

    private sealed class BlockingProgressCallback :
        IProgress<CloudFrontSelectionProgress>,
        IDisposable
    {
        private readonly ManualResetEventSlim _releaseFirst = new(initialState: false);
        private readonly TaskCompletionSource<object?> _firstEntered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active;
        private int _maxConcurrent;
        private int _firstClaimed;
        private int _reportCount;

        public Task FirstEntered => _firstEntered.Task;
        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);
        public int ReportCount => Volatile.Read(ref _reportCount);

        public void Report(CloudFrontSelectionProgress value)
        {
            _ = value;
            Interlocked.Increment(ref _reportCount);
            int active = Interlocked.Increment(ref _active);
            UpdateMax(ref _maxConcurrent, active);
            try
            {
                if (Interlocked.CompareExchange(ref _firstClaimed, 1, 0) == 0)
                {
                    _firstEntered.TrySetResult(null);
                    _releaseFirst.Wait();
                }
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }

        public void ReleaseFirst() => _releaseFirst.Set();

        public void Dispose() => _releaseFirst.Dispose();
    }

    private sealed class DelegateProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private sealed class CallbackException : Exception
    {
    }
}
