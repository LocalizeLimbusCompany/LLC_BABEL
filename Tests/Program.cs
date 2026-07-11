using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using LLC_BABEL.Models;
using LLC_BABEL.ViewModels;

await CloudFrontDnsCandidateProviderTests.AggregatesSourcesRoundRobinAndDeduplicates();
await CloudFrontDnsCandidateProviderTests.DuplicateDoesNotConsumeSourceRoundRobinTurn();
await CloudFrontDnsCandidateProviderTests.FiltersEachSourceBeforeRoundRobinMerge();
await CloudFrontDnsCandidateProviderTests.RejectsNonPublicIpv4Addresses();
await CloudFrontDnsCandidateProviderTests.ContinuesAfterSourceFailureAndLogsIt();
await CloudFrontDnsCandidateProviderTests.TimesOutDelayedSourceAndKeepsOtherResults();
await CloudFrontDnsCandidateProviderTests.FaultObserverCompletesAfterLateSourceFailure();
await CloudFrontDnsCandidateProviderTests.PropagatesCallerCancellation();
await CloudFrontDnsCandidateProviderTests.CallerCancellationWinsOverLaterSourceFailure();
await CloudFrontDnsCandidateProviderTests.PropagatesCancellationTriggeredBySourceLog();
await CloudFrontDnsCandidateProviderTests.StopsAtConfiguredCandidateLimit();
await CloudFrontDnsCandidateProviderTests.RejectsEmptyDomain();
await CloudFrontDnsCandidateProviderTests.StartsAllSourcesBeforeAwaitingAnyResult();
await CloudFrontDnsCandidateProviderTests.LogsEachSourceCountAndFinalUniqueCount();
await CloudFrontDnsCandidateProviderTests.LogsSourcesSeriallyInConfiguredOrder();
await CloudFrontDnsCandidateProviderTests.PropagatesLogCallbackExceptionOnce();
await CloudFrontDnsCandidateProviderTests.DohReturnsDirectAResponse();
await CloudFrontDnsCandidateProviderTests.DohIgnoresUnrelatedAAndFollowsQueriedCname();
await CloudFrontDnsCandidateProviderTests.DohIgnoresUnrelatedCname();
await CloudFrontDnsCandidateProviderTests.DohUsesReachableCnameAndTargetAFromSameAnswer();
await CloudFrontDnsCandidateProviderTests.DohFollowsCnameOnlyResponseToAResponse();
await CloudFrontDnsCandidateProviderTests.DohRejectsCnameLoop();
await CloudFrontDnsCandidateProviderTests.DohRejectsNonZeroDnsStatus();
await CloudFrontDnsCandidateProviderTests.DohRejectsSixthCnameRedirect();
await CloudFrontDnsCandidateProviderTests.DohRequiresSuccessfulHttpResponse();
await CloudFrontDnsCandidateProviderTests.DohRejectsNonHttpsEndpoint();
await CloudFrontDnsCandidateProviderTests.DohDoesNotDisposeInjectedHttpClient();
CloudFrontDnsCandidateProviderTests.SystemDnsSourceHasExpectedName();
await CloudFrontOptimizationServiceTests.UsesPerDomainCandidatesAndReturnsIndependentResults();
await CloudFrontOptimizationServiceTests.NullEndpointResultDoesNotDiscardOtherResult();
await CloudFrontOptimizationServiceTests.EndpointFailureIsLoggedAndFallsBackIndependently();
await CloudFrontOptimizationServiceTests.OverallTimeoutKeepsCompletedResultAndAwaitsShutdown();
await CloudFrontOptimizationServiceTests.ProgressCallbackExceptionPropagates();
await CloudFrontOptimizationServiceTests.ProgressCallbackCancellationSurvivesOverallTimeout();
await CloudFrontOptimizationServiceTests.ResultFinishingAfterDeadlineIsOmitted();
await CloudFrontOptimizationServiceTests.EndpointCancellationWithoutTerminationSourcePropagates();
await CloudFrontOptimizationServiceTests.EndpointCancellationBeforeDeadlineKeepsOriginalException();
await CloudFrontOptimizationServiceTests.CallerCancellationRemainsFirstAfterDeadlineDuringCleanup();
await CloudFrontOptimizationServiceTests.InternalDeadlineRemainsFirstDuringLaterCallerCancellation();
await CloudFrontOptimizationServiceTests.CallerCancellationIsRethrown();
await CloudFrontOptimizationServiceTests.RunsDomainsConcurrentlyAndNormalizesProgress();
await CloudFrontOptimizationServiceTests.ConcurrentEndpointProgressCallbacksAreSerialized();
CloudFrontEndpointProbeTests.EndpointDefinitionsCannotBeReplaced();
CloudFrontEndpointProbeTests.NoticeAcceptsExpectedBusinessContent();
CloudFrontEndpointProbeTests.NoticeRejectsNonOkStatus();
CloudFrontEndpointProbeTests.NoticeRejectsMissingEitherBusinessMarker();
CloudFrontEndpointProbeTests.ApiAcceptsGatewayResponsesThroughStatus499();
CloudFrontEndpointProbeTests.ApiRejectsStatusOutsideReachableRange();
CloudFrontEndpointProbeTests.ApiRejectsMissingGatewayHeader();
await CloudFrontEndpointProbeTests.RejectsHttpProbeUriBeforeTransport();
await CloudFrontEndpointProbeTests.RejectsRelativeProbeUriBeforeTransport();
await CloudFrontEndpointProbeTests.RejectsHostMismatchBeforeTransport();
await CloudFrontEndpointProbeTests.RejectsUserInfoBeforeTransport();
await CloudFrontEndpointProbeTests.RejectsUnsupportedDomainBeforeTransport();
await CloudFrontEndpointProbeTests.ProbePreservesSuccessfulResponseDetails();
await CloudFrontEndpointProbeTests.ProbePreservesValidationFailureDetailsWithoutLeakingBody();
await CloudFrontEndpointProbeTests.TypedTlsTransportFailureReturnsFailedResult();
await CloudFrontEndpointProbeTests.NestedAuthenticationFailureReturnsTlsResult();
await CloudFrontEndpointProbeTests.NestedSocketFailureReturnsConnectionResult();
await CloudFrontEndpointProbeTests.OtherHttpAndIoFailuresReturnNetworkResults();
await CloudFrontEndpointProbeTests.AggregateFailureUsesTlsPriorityAcrossAllBranches();
await CloudFrontEndpointProbeTests.AggregateFailureFindsSocketInNonFirstBranch();
await CloudFrontEndpointProbeTests.AggregateFailureFindsNetworkInNonFirstBranch();
await CloudFrontEndpointProbeTests.TransportFailuresUseFixedSafeErrorSummaries();
await CloudFrontEndpointProbeTests.CallerCancellationIsRethrown();
await CloudFrontEndpointProbeTests.InternalTimeoutReturnsTimeoutResult();
await CloudFrontEndpointProbeTests.DeadlineSignalDoesNotOverwriteTypedTransportFailure();
await CloudFrontEndpointProbeTests.TransportCancellationBeforeDeadlineReturnsCanceledResult();
await CloudFrontEndpointProbeTests.OversizedNoticeBodyIsLimitedAndRejected();
await CloudFrontEndpointProbeTests.ExactSizeNoticeBodyIsAcceptedAcrossSegmentedReads();
await CloudFrontEndpointProbeTests.ApiResponseBodyIsNotRead();
await CloudFrontEndpointProbeTests.NoticeNonOkStatusDoesNotReadResponseBody();
CloudFrontEndpointProbeTests.PinnedTransportUsesSafeHandlerConfiguration();
await CloudFrontEndpointSelectorTests.QualificationProbesEachCandidateExactlyOnce();
await CloudFrontEndpointSelectorTests.StableDeduplicatesCandidatesBeforeQualification();
await CloudFrontEndpointSelectorTests.OnlyFastestFiveReceiveThreeAdditionalFinalProbes();
await CloudFrontEndpointSelectorTests.EqualQualificationLatenciesUseOrdinalIpAtFiveCandidateCutoff();
await CloudFrontEndpointSelectorTests.RejectsFinalistWithFewerThanTwoFinalSuccesses();
await CloudFrontEndpointSelectorTests.EvenSuccessfulMedianAveragesExactTicks();
CloudFrontEndpointSelectorTests.MedianHelperIsInternalAndUsesExactTicks();
CloudFrontEndpointSelectorTests.MedianRejectsNegativeElapsedValues();
await CloudFrontEndpointSelectorTests.RanksByMedianThenWorstThenFailuresThenOrdinalIp();
await CloudFrontEndpointSelectorTests.ConfiguredFourAttemptsStillRequireOnlyTwoSuccesses();
await CloudFrontEndpointSelectorTests.ConcurrentSelectionsShareOneSixProbeGate();
await CloudFrontEndpointSelectorTests.ConcurrentSelectionsShareSixProbeGateDuringFinals();
await CloudFrontEndpointSelectorTests.ConcurrentSelectionsSerializeSharedLogCallback();
await CloudFrontEndpointSelectorTests.CallerCancellationPropagatesAndReleasesGatePermit();
await CloudFrontEndpointSelectorTests.ReportsProgressTotalsAndStages();
await CloudFrontEndpointSelectorTests.ConcurrentSelectionsSerializeSharedProgressCallback();
await CloudFrontEndpointSelectorTests.CallbackExceptionsPropagateInsteadOfBecomingProbeFailures();
await CloudFrontEndpointSelectorTests.ValidatesConstructorAndInputsWithoutMutatingCandidates();
MainWindowViewModelTests.AppendLogKeepsRecentEntries();
await HostsWriterTests.UpdateRemovesMissingManagedTargetBlocks();
await HostsWriterTests.UpdateDoesNotWriteWhenAllIpsAreBlank();
await HostsWriterTests.UpdateDoesNotCreateHostsWhenAllIpsAreBlank();
await HostsWriterTests.UpdateRemovesDuplicateMissingManagedTargetBlocks();
await CloudFrontCandidateSelectorTests.SelectorSkipsUnusableCandidates();
await CloudFrontCandidateSelectorTests.SelectorStopsAtCandidateLimit();
await CloudFrontCandidateSelectorTests.SelectorSkipsCandidatesFromFailedCidr();
await CloudFrontCandidateSelectorTests.SelectorDoesNotFilterLowLatencyByDefault();
await CloudFrontCandidateSelectorTests.SelectorCanEnableMinimumLatencyFilter();
CloudFrontCandidateSelectorTests.ParseResultsReturnsOrderedCandidates();
CloudFrontCandidateSelectorTests.ProgressParsingUsesLastProgressInChunk();
CloudFrontCandidateSelectorTests.CloudflareDownloadTestCountDefaultsToTwentyFive();
CloudFrontCandidateSelectorTests.CloudFrontProbeClassificationRequiresRealSignals();
CloudFrontCandidateSelectorTests.RegisterKillOnCancellationKillsProcessTree();

Console.WriteLine("All tests passed.");

internal static class MainWindowViewModelTests
{
    public static void AppendLogKeepsRecentEntries()
    {
        var vm = new MainWindowViewModel();
        MethodInfo appendLog = typeof(MainWindowViewModel).GetMethod(
            "AppendLog",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("AppendLog method was not found.");

        appendLog.Invoke(vm, new object[] { "first log entry" });
        Dispatcher.UIThread.RunJobs();

        CloudFrontCandidateSelectorTests.AssertEqual(1, vm.Log.Count, "log entry count");
        CloudFrontCandidateSelectorTests.AssertEqual("first log entry", vm.Log[0], "first log entry");
    }
}

internal static class HostsWriterTests
{
    public static async Task UpdateRemovesMissingManagedTargetBlocks()
    {
        string hostsPath = Path.Combine(Path.GetTempPath(), $"llc-babel-hosts-{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(hostsPath, string.Join(Environment.NewLine, new[]
        {
            "127.0.0.1 localhost",
            "# START-OF-LLC-BABEL-CF",
            "1.1.1.1\tdownload.limbuscompanycdn.org",
            "1.1.1.1\tdownloadcommon.limbuscompanycdn.org",
            "1.1.1.1\tdownloadfmod.limbuscompanycdn.org",
            "# END-OF-LLC-BABEL-CF",
            "# START-OF-LLC-BABEL-AMAZON",
            "2.2.2.2\twww.limbuscompanyapi.com",
            "2.2.2.2\tnotice.limbuscompanyapi.com",
            "# END-OF-LLC-BABEL-AMAZON",
        }));

        try
        {
            var writer = new HostsWriter(hostsPath);

            await writer.UpdateAsync(new[] { (CdnTarget.Cloudflare, "203.0.113.10") });

            string text = await File.ReadAllTextAsync(hostsPath);
            CloudFrontCandidateSelectorTests.AssertContains(text, "# START-OF-LLC-BABEL-CF", "Cloudflare marker");
            CloudFrontCandidateSelectorTests.AssertContains(text, "203.0.113.10\tdownload.limbuscompanycdn.org", "Cloudflare domain");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "# START-OF-LLC-BABEL-AMAZON", "Amazon marker");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "www.limbuscompanyapi.com", "Amazon domain");
        }
        finally
        {
            DeleteIfExists(hostsPath);
            DeleteIfExists(hostsPath + ".llcbabel.bak");
        }
    }

    public static async Task UpdateDoesNotWriteWhenAllIpsAreBlank()
    {
        string hostsPath = Path.Combine(Path.GetTempPath(), $"llc-babel-hosts-{Guid.NewGuid():N}");
        string original = "127.0.0.1 localhost" + Environment.NewLine;
        await File.WriteAllTextAsync(hostsPath, original);

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(new[]
            {
                (CdnTarget.Cloudflare, ""),
                (CdnTarget.CloudFront, "   "),
            });

            string text = await File.ReadAllTextAsync(hostsPath);
            CloudFrontCandidateSelectorTests.AssertEqual(string.Empty, backup, "backup path");
            CloudFrontCandidateSelectorTests.AssertEqual(original, text, "hosts content");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "[IP]", "placeholder IP");
            CloudFrontCandidateSelectorTests.AssertEqual(false, File.Exists(hostsPath + ".llcbabel.bak"), "backup created");
        }
        finally
        {
            DeleteIfExists(hostsPath);
            DeleteIfExists(hostsPath + ".llcbabel.bak");
        }
    }

    public static async Task UpdateDoesNotCreateHostsWhenAllIpsAreBlank()
    {
        string hostsPath = Path.Combine(Path.GetTempPath(), $"llc-babel-hosts-{Guid.NewGuid():N}");

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(new[]
            {
                (CdnTarget.Cloudflare, ""),
                (CdnTarget.CloudFront, "   "),
            });

            CloudFrontCandidateSelectorTests.AssertEqual(string.Empty, backup, "backup path");
            CloudFrontCandidateSelectorTests.AssertEqual(false, File.Exists(hostsPath), "hosts created");
            CloudFrontCandidateSelectorTests.AssertEqual(false, File.Exists(hostsPath + ".llcbabel.bak"), "backup created");
        }
        finally
        {
            DeleteIfExists(hostsPath);
            DeleteIfExists(hostsPath + ".llcbabel.bak");
        }
    }

    public static async Task UpdateRemovesDuplicateMissingManagedTargetBlocks()
    {
        string hostsPath = Path.Combine(Path.GetTempPath(), $"llc-babel-hosts-{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(hostsPath, string.Join(Environment.NewLine, new[]
        {
            "# START-OF-LLC-BABEL-AMAZON",
            "2.2.2.2\twww.limbuscompanyapi.com",
            "# END-OF-LLC-BABEL-AMAZON",
            "# START-OF-LLC-BABEL-AMAZON",
            "3.3.3.3\tnotice.limbuscompanyapi.com",
            "# END-OF-LLC-BABEL-AMAZON",
        }));

        try
        {
            var writer = new HostsWriter(hostsPath);

            await writer.UpdateAsync(new[] { (CdnTarget.Cloudflare, "203.0.113.10") });

            string text = await File.ReadAllTextAsync(hostsPath);
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "# START-OF-LLC-BABEL-AMAZON", "Amazon marker");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "www.limbuscompanyapi.com", "Amazon www domain");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "notice.limbuscompanyapi.com", "Amazon notice domain");
        }
        finally
        {
            DeleteIfExists(hostsPath);
            DeleteIfExists(hostsPath + ".llcbabel.bak");
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}

internal static class CloudFrontCandidateSelectorTests
{
    public static async Task SelectorSkipsUnusableCandidates()
    {
        var candidates = new[]
        {
            Candidate("198.51.100.1", 220),
            Candidate("198.51.100.2", 230),
            Candidate("198.51.100.3", 240),
        };
        var checkedIps = new List<string>();

        CfstResult? selected = await CloudFrontCandidateSelector.SelectFirstUsableAsync(
            candidates,
            async (candidate, _) =>
            {
                await Task.Yield();
                checkedIps.Add(candidate.Ip);
                return candidate.Ip == "198.51.100.2";
            },
            maxCandidates: 10,
            log: null,
            CancellationToken.None);

        AssertEqual("198.51.100.2", selected?.Ip, "selected IP");
        AssertSequence(
            new[] { "198.51.100.1", "198.51.100.2" },
            checkedIps,
            "validated IP order");
    }

    public static async Task SelectorStopsAtCandidateLimit()
    {
        var candidates = new[]
        {
            Candidate("198.51.100.1", 220),
            Candidate("198.51.100.2", 230),
            Candidate("198.51.100.3", 240),
        };
        var checkedIps = new List<string>();

        CfstResult? selected = await CloudFrontCandidateSelector.SelectFirstUsableAsync(
            candidates,
            async (candidate, _) =>
            {
                await Task.Yield();
                checkedIps.Add(candidate.Ip);
                return candidate.Ip == "198.51.100.3";
            },
            maxCandidates: 2,
            log: null,
            CancellationToken.None);

        AssertEqual(null, selected?.Ip, "selected IP");
        AssertSequence(
            new[] { "198.51.100.1", "198.51.100.2" },
            checkedIps,
            "validated IP order");
    }

    public static async Task SelectorSkipsCandidatesFromFailedCidr()
    {
        var candidates = new[]
        {
            Candidate("13.32.0.10", 220, "13.32.0.0/15"),
            Candidate("13.32.0.20", 221, "13.32.0.0/15"),
            Candidate("18.172.49.162", 250, "18.172.0.0/15"),
        };
        var checkedIps = new List<string>();

        CfstResult? selected = await CloudFrontCandidateSelector.SelectFirstUsableAsync(
            candidates,
            async (candidate, _) =>
            {
                await Task.Yield();
                checkedIps.Add(candidate.Ip);
                return candidate.Ip == "18.172.49.162";
            },
            maxCandidates: 10,
            log: null,
            CancellationToken.None);

        AssertEqual("18.172.49.162", selected?.Ip, "selected IP");
        AssertSequence(
            new[] { "13.32.0.10", "18.172.49.162" },
            checkedIps,
            "validated IP order");
    }

    public static async Task SelectorDoesNotFilterLowLatencyByDefault()
    {
        var candidates = new[]
        {
            Candidate("13.32.0.10", 150, "13.32.0.0/15"),
            Candidate("18.172.49.162", 250, "18.172.0.0/15"),
        };
        var checkedIps = new List<string>();

        CfstResult? selected = await CloudFrontCandidateSelector.SelectFirstUsableAsync(
            candidates,
            async (candidate, _) =>
            {
                await Task.Yield();
                checkedIps.Add(candidate.Ip);
                return true;
            },
            maxCandidates: 10,
            log: null,
            CancellationToken.None);

        AssertEqual("13.32.0.10", selected?.Ip, "selected IP");
        AssertSequence(
            new[] { "13.32.0.10" },
            checkedIps,
            "validated IP order");
    }

    public static async Task SelectorCanEnableMinimumLatencyFilter()
    {
        var candidates = new[]
        {
            Candidate("52.82.132.7", 24, "52.82.128.0/20"),
            Candidate("13.32.0.10", 150, "13.32.0.0/15"),
            Candidate("18.172.49.162", 250, "18.172.0.0/15"),
        };
        var checkedIps = new List<string>();

        CfstResult? selected = await CloudFrontCandidateSelector.SelectFirstUsableAsync(
            candidates,
            async (candidate, _) =>
            {
                await Task.Yield();
                checkedIps.Add(candidate.Ip);
                return true;
            },
            maxCandidates: 10,
            log: null,
            CancellationToken.None,
            filterLowLatency: true);

        AssertEqual("18.172.49.162", selected?.Ip, "selected IP");
        AssertSequence(
            new[] { "18.172.49.162" },
            checkedIps,
            "validated IP order");
    }

    public static void ParseResultsReturnsOrderedCandidates()
    {
        string csvPath = Path.Combine(Path.GetTempPath(), $"cfst-result-{Guid.NewGuid():N}.csv");
        File.WriteAllLines(csvPath, new[]
        {
            "IP 地址,已发送,已接收,丢包率,平均延迟,下载速度(MB/s),地区码",
            "52.82.132.7,2,2,0.00,23.68,0.00,N/A",
            "180.163.57.14,2,2,0.00,24.81,0.00,N/A",
        });

        try
        {
            IReadOnlyList<CfstResult> results = CfstRunner.ParseResults(csvPath, log: null);

            AssertEqual(2, results.Count, "result count");
            AssertEqual("52.82.132.7", results[0].Ip, "first IP");
            AssertEqual(23.68, results[0].AvgLatencyMs, "first latency");
            AssertEqual("180.163.57.14", results[1].Ip, "second IP");
        }
        finally
        {
            File.Delete(csvPath);
        }
    }

    public static void ProgressParsingUsesLastProgressInChunk()
    {
        string output = "0 / 2 [____] 可用: 0   2 / 2 [----] 可用: 1  ";

        bool parsed = CfstRunner.TryParseProgress(output, out CfstProgress progress);

        AssertEqual(true, parsed, "progress parsed");
        AssertEqual(2, progress.Current, "progress current");
        AssertEqual(2, progress.Total, "progress total");
    }

    public static void CloudflareDownloadTestCountDefaultsToTwentyFive()
    {
        string args = CfstRunner.BuildCloudflareArguments("https://example.test/file", "result.csv");

        AssertEqual(true, args.Contains("-dn 25", StringComparison.Ordinal), "download count argument");
    }

    public static void CloudFrontProbeClassificationRequiresRealSignals()
    {
        AssertEqual(
            true,
            CloudFrontIpValidator.IsNoticeResponseUsable(200, "{\"latestUpdateDate\":\"x\",\"noticeDetailList\":[]}"),
            "notice JSON is usable");
        AssertEqual(
            false,
            CloudFrontIpValidator.IsNoticeResponseUsable(400, string.Empty),
            "notice 400 is not usable");
        AssertEqual(
            true,
            CloudFrontIpValidator.IsApiGatewayResponseUsable(400, hasApiGatewayHeader: true),
            "API Gateway 400 means API reached");
        AssertEqual(
            false,
            CloudFrontIpValidator.IsApiGatewayResponseUsable(400, hasApiGatewayHeader: false),
            "plain 400 is not usable");
    }

    public static void RegisterKillOnCancellationKillsProcessTree()
    {
        AssertEqual(
            true,
            ProcessTermination.KillProcessTreeOnCancellation,
            "process tree cancellation is enabled");
    }

    private static CfstResult Candidate(string ip, double latencyMs, string? sourceCidr = null) => new()
    {
        Ip = ip,
        SourceCidr = sourceCidr,
        AvgLatencyMs = latencyMs,
        DownloadMbps = 0,
        LossRate = 0,
    };

    public static void AssertEqual<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
    }

    public static void AssertContains(string text, string expected, string name)
    {
        if (!text.Contains(expected, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name}: expected text to contain {expected}");
    }

    public static void AssertDoesNotContain(string text, string unexpected, string name)
    {
        if (text.Contains(unexpected, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name}: expected text not to contain {unexpected}");
    }

    private static void AssertSequence<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual, string name)
    {
        if (expected.Count != actual.Count)
            throw new InvalidOperationException($"{name}: expected {expected.Count} items, got {actual.Count}");

        for (int i = 0; i < expected.Count; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(expected[i], actual[i]))
                throw new InvalidOperationException($"{name}[{i}]: expected {expected[i]}, got {actual[i]}");
        }
    }
}
