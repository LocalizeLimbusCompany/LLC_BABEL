using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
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
await MainWindowViewModelCloudFrontTests.TwoCloudFrontSuccessesAreDisplayedAndAppliedPerDomain();
await MainWindowViewModelCloudFrontTests.MissingCloudFrontDomainFallsBackAndIsOmittedFromMappings();
await MainWindowViewModelCloudFrontTests.AllCloudFrontMissingStillAllowsEmptyHostsCleanup();
await MainWindowViewModelCloudFrontTests.CallerCancellationDoesNotEnablePendingOrRaiseCompletion();
await MainWindowViewModelCloudFrontTests.CloudflareSuccessExpandsToAllCanonicalDomains();
await MainWindowViewModelCloudFrontTests.AllFallbackStillRaisesCompletion();
await MainWindowViewModelCloudFrontTests.ElevationCancellationPreservesPendingMappingsForRetry();
await MainWindowViewModelCloudFrontTests.UnauthorizedWritePreservesPendingMappingsAndGuidance();
await MainWindowViewModelCloudFrontTests.WorkflowErrorDoesNotEnablePendingOrRaiseCompletion();
MainWindowViewModelCloudFrontTests.StaleDialogCannotApplyDifferentSubscribedViewModel();
MainWindowViewModelCloudFrontTests.CurrentDialogCanApplySameViewModel();
CdnTargetTests.DomainsDefensivelyCopyInitializerArray();
CdnTargetTests.ManagedDomainsExposeReadOnlyCollection();
await HostsWriterTests.UpdateWritesIndependentCloudFrontDomainIps();
await HostsWriterTests.UpdateRemovesOmittedDomainFromManagedBlock();
await HostsWriterTests.EmptyMappingsRemoveManagedBlocks();
await HostsWriterTests.EmptyMappingsWithoutManagedBlocksAreNoOp();
await HostsWriterTests.RejectsDomainOutsideTargetBeforeDiskMutation();
await HostsWriterTests.PreservesUnmanagedTextAndOrder();
await HostsWriterTests.ExistingHostsUpdateCreatesExactBackup();
await HostsWriterTests.EmptyMappingsDoNotCreateMissingHosts();
await HostsWriterTests.MappingsCreateMissingHostsWithoutFakeBackup();
await HostsWriterTests.DuplicatesUseLastValueAndCanonicalDomainOrder();
await HostsWriterTests.RejectsBlankAndInvalidIpsBeforeDiskMutation();
await HostsWriterTests.RejectsUnknownTargetBeforeDiskMutation();
await HostsWriterTests.ForgedTargetCannotExpandManagedDomainWhitelist();
HostsWriterTests.ServicesImplementContract();
HostsWriterTests.ElevatedEntriesRoundTrip();
HostsWriterTests.ElevatedEntryRejectsDomainOutsideResolvedTarget();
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

internal static class CdnTargetTests
{
    public static void DomainsDefensivelyCopyInitializerArray()
    {
        string[] source = { "original.example" };
        var target = new CdnTarget
        {
            Name = "Test",
            Tag = "TEST",
            Domains = source,
        };

        source[0] = "mutated.example";

        CloudFrontCandidateSelectorTests.AssertEqual(
            "original.example",
            target.Domains[0],
            "defensive domain copy");
    }

    public static void ManagedDomainsExposeReadOnlyCollection()
    {
        var domains = (ICollection<string>)CdnTarget.CloudFront.Domains;

        CloudFrontCandidateSelectorTests.AssertEqual(
            true,
            domains.IsReadOnly,
            "managed domains read-only collection");
    }
}

internal static class HostsWriterTests
{
    public static async Task UpdateWritesIndependentCloudFrontDomainIps()
    {
        string hostsPath = NewHostsPath();

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(new[]
            {
                new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "18.65.25.42"),
                new HostMapping(CdnTarget.CloudFront, "notice.limbuscompanyapi.com", "3.167.227.5"),
            });

            string text = await File.ReadAllTextAsync(hostsPath);
            CloudFrontCandidateSelectorTests.AssertEqual(string.Empty, backup, "new hosts backup path");
            CloudFrontCandidateSelectorTests.AssertContains(
                text,
                "18.65.25.42\twww.limbuscompanyapi.com",
                "CloudFront www mapping");
            CloudFrontCandidateSelectorTests.AssertContains(
                text,
                "3.167.227.5\tnotice.limbuscompanyapi.com",
                "CloudFront notice mapping");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task UpdateRemovesOmittedDomainFromManagedBlock()
    {
        string hostsPath = NewHostsPath();
        await File.WriteAllTextAsync(hostsPath, string.Join("\r\n", new[]
        {
            "127.0.0.1 localhost",
            CdnTarget.CloudFront.StartMarker,
            "2.2.2.2\twww.limbuscompanyapi.com",
            "2.2.2.2\tnotice.limbuscompanyapi.com",
            CdnTarget.CloudFront.EndMarker,
            string.Empty,
        }));

        try
        {
            var writer = new HostsWriter(hostsPath);

            await writer.UpdateAsync(new[]
            {
                new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "18.65.25.42"),
            });

            string text = await File.ReadAllTextAsync(hostsPath);
            CloudFrontCandidateSelectorTests.AssertContains(
                text,
                "18.65.25.42\twww.limbuscompanyapi.com",
                "retained www mapping");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(
                text,
                "notice.limbuscompanyapi.com",
                "omitted notice mapping");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task EmptyMappingsRemoveManagedBlocks()
    {
        string hostsPath = NewHostsPath();
        await File.WriteAllTextAsync(hostsPath, string.Join("\r\n", new[]
        {
            "127.0.0.1 localhost",
            CdnTarget.CloudFront.StartMarker,
            "2.2.2.2\twww.limbuscompanyapi.com",
            CdnTarget.CloudFront.EndMarker,
            "192.0.2.10 unmanaged.example",
        }));

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(Array.Empty<HostMapping>());

            string text = await File.ReadAllTextAsync(hostsPath);
            CloudFrontCandidateSelectorTests.AssertEqual(writer.BackupPath, backup, "cleanup backup path");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(
                text,
                CdnTarget.CloudFront.StartMarker,
                "removed CloudFront block");
            CloudFrontCandidateSelectorTests.AssertContains(
                text,
                "127.0.0.1 localhost\r\n192.0.2.10 unmanaged.example",
                "unmanaged lines preserved around removed block");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task EmptyMappingsWithoutManagedBlocksAreNoOp()
    {
        string hostsPath = NewHostsPath();
        string backupPath = hostsPath + ".llcbabel.bak";
        byte[] original = Encoding.UTF8.GetBytes("127.0.0.1 localhost\r\n# unmanaged comment\r\n");
        byte[] existingBackup = Encoding.UTF8.GetBytes("existing backup must remain unchanged");
        await File.WriteAllBytesAsync(hostsPath, original);
        await File.WriteAllBytesAsync(backupPath, existingBackup);

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(Array.Empty<HostMapping>());

            CloudFrontCandidateSelectorTests.AssertEqual(string.Empty, backup, "no-op backup path");
            AssertBytesEqual(original, await File.ReadAllBytesAsync(hostsPath), "no-op hosts bytes");
            AssertBytesEqual(existingBackup, await File.ReadAllBytesAsync(backupPath), "no-op backup bytes");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task RejectsDomainOutsideTargetBeforeDiskMutation()
    {
        string hostsPath = NewHostsPath();
        string backupPath = hostsPath + ".llcbabel.bak";
        byte[] original = Encoding.UTF8.GetBytes("127.0.0.1 localhost\r\n");
        byte[] existingBackup = Encoding.UTF8.GetBytes("existing backup");
        await File.WriteAllBytesAsync(hostsPath, original);
        await File.WriteAllBytesAsync(backupPath, existingBackup);

        try
        {
            var writer = new HostsWriter(hostsPath);

            await AssertThrowsAsync<ArgumentException>(
                () => writer.UpdateAsync(new[]
                {
                    new HostMapping(CdnTarget.CloudFront, "download.limbuscompanycdn.org", "18.65.25.42"),
                }),
                "foreign domain");

            AssertBytesEqual(original, await File.ReadAllBytesAsync(hostsPath), "invalid domain hosts bytes");
            AssertBytesEqual(existingBackup, await File.ReadAllBytesAsync(backupPath), "invalid domain backup bytes");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task PreservesUnmanagedTextAndOrder()
    {
        string hostsPath = NewHostsPath();
        string original = string.Join("\r\n", new[]
        {
            "# header with spacing  ",
            "127.0.0.1 localhost",
            CdnTarget.CloudFront.StartMarker,
            "2.2.2.2\twww.limbuscompanyapi.com",
            "2.2.2.2\tnotice.limbuscompanyapi.com",
            CdnTarget.CloudFront.EndMarker,
            string.Empty,
            "# middle comment",
            "192.0.2.10 unmanaged.example",
            string.Empty,
        });
        await File.WriteAllTextAsync(hostsPath, original);

        try
        {
            var writer = new HostsWriter(hostsPath);

            await writer.UpdateAsync(new[]
            {
                new HostMapping(CdnTarget.CloudFront, "notice.limbuscompanyapi.com", "3.167.227.5"),
            });

            string expected = string.Join("\r\n", new[]
            {
                "# header with spacing  ",
                "127.0.0.1 localhost",
                CdnTarget.CloudFront.StartMarker,
                "3.167.227.5\tnotice.limbuscompanyapi.com",
                CdnTarget.CloudFront.EndMarker,
                string.Empty,
                "# middle comment",
                "192.0.2.10 unmanaged.example",
                string.Empty,
            });
            CloudFrontCandidateSelectorTests.AssertEqual(
                expected,
                await File.ReadAllTextAsync(hostsPath),
                "unmanaged text and order");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task ExistingHostsUpdateCreatesExactBackup()
    {
        string hostsPath = NewHostsPath();
        byte[] preamble = Encoding.UTF8.GetPreamble();
        byte[] body = Encoding.UTF8.GetBytes("# original\r\n127.0.0.1 localhost\r\n");
        byte[] original = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, original, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, original, preamble.Length, body.Length);
        await File.WriteAllBytesAsync(hostsPath, original);

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(new[]
            {
                new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "18.65.25.42"),
            });

            CloudFrontCandidateSelectorTests.AssertEqual(writer.BackupPath, backup, "existing hosts backup path");
            AssertBytesEqual(original, await File.ReadAllBytesAsync(backup), "exact pre-update backup bytes");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task EmptyMappingsDoNotCreateMissingHosts()
    {
        string hostsPath = NewHostsPath();

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(Array.Empty<HostMapping>());

            CloudFrontCandidateSelectorTests.AssertEqual(string.Empty, backup, "missing hosts no-op backup path");
            CloudFrontCandidateSelectorTests.AssertEqual(false, File.Exists(hostsPath), "missing hosts created");
            CloudFrontCandidateSelectorTests.AssertEqual(false, File.Exists(writer.BackupPath), "fake backup created");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task MappingsCreateMissingHostsWithoutFakeBackup()
    {
        string hostsPath = NewHostsPath();

        try
        {
            var writer = new HostsWriter(hostsPath);

            string backup = await writer.UpdateAsync(new[]
            {
                new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "18.65.25.42"),
            });

            CloudFrontCandidateSelectorTests.AssertEqual(string.Empty, backup, "new hosts backup path");
            CloudFrontCandidateSelectorTests.AssertEqual(true, File.Exists(hostsPath), "new hosts created");
            CloudFrontCandidateSelectorTests.AssertEqual(false, File.Exists(writer.BackupPath), "fake backup created");
            CloudFrontCandidateSelectorTests.AssertContains(
                await File.ReadAllTextAsync(hostsPath),
                "18.65.25.42\twww.limbuscompanyapi.com",
                "new hosts mapping");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task DuplicatesUseLastValueAndCanonicalDomainOrder()
    {
        string hostsPath = NewHostsPath();

        try
        {
            var writer = new HostsWriter(hostsPath);

            await writer.UpdateAsync(new[]
            {
                new HostMapping(CdnTarget.CloudFront, "NOTICE.LIMBUSCOMPANYAPI.COM", "3.167.227.4"),
                new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "18.65.25.41"),
                new HostMapping(CdnTarget.CloudFront, "notice.limbuscompanyapi.com", "3.167.227.5"),
                new HostMapping(CdnTarget.CloudFront, "WWW.LIMBUSCOMPANYAPI.COM", "18.65.25.42"),
            });

            string text = await File.ReadAllTextAsync(hostsPath);
            string expectedBlock = string.Join(Environment.NewLine, new[]
            {
                CdnTarget.CloudFront.StartMarker,
                "18.65.25.42\twww.limbuscompanyapi.com",
                "3.167.227.5\tnotice.limbuscompanyapi.com",
                CdnTarget.CloudFront.EndMarker,
            });
            CloudFrontCandidateSelectorTests.AssertContains(text, expectedBlock, "canonical domain order");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "18.65.25.41", "superseded www IP");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "3.167.227.4", "superseded notice IP");
            CloudFrontCandidateSelectorTests.AssertDoesNotContain(text, "NOTICE.LIMBUSCOMPANYAPI.COM", "non-canonical domain casing");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    public static async Task RejectsBlankAndInvalidIpsBeforeDiskMutation()
    {
        await AssertInvalidMappingLeavesDiskUntouched(
            new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "   "),
            "blank IP");
        await AssertInvalidMappingLeavesDiskUntouched(
            new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "not-an-ip"),
            "non-IP value");
    }

    public static async Task RejectsUnknownTargetBeforeDiskMutation()
    {
        var unknown = new CdnTarget
        {
            Name = "Forged",
            Tag = "UNKNOWN",
            Domains = new[] { "www.limbuscompanyapi.com" },
        };

        await AssertInvalidMappingLeavesDiskUntouched(
            new HostMapping(unknown, "www.limbuscompanyapi.com", "18.65.25.42"),
            "unknown target");
    }

    public static async Task ForgedTargetCannotExpandManagedDomainWhitelist()
    {
        var forgedCloudFront = new CdnTarget
        {
            Name = "Forged CloudFront",
            Tag = CdnTarget.CloudFront.Tag,
            Domains = new[] { "attacker.example" },
        };

        await AssertInvalidMappingLeavesDiskUntouched(
            new HostMapping(forgedCloudFront, "attacker.example", "18.65.25.42"),
            "forged managed target domain");
    }

    public static void ServicesImplementContract()
    {
        var writer = new HostsWriter(NewHostsPath());
        IHostsWriteService writerService = writer;
        IHostsWriteService elevatorService = new HostsWriteElevator(writer);

        CloudFrontCandidateSelectorTests.AssertEqual(writer, writerService, "writer service contract");
        CloudFrontCandidateSelectorTests.AssertEqual(
            typeof(HostsWriteElevator),
            elevatorService.GetType(),
            "elevator service contract");
    }

    public static void ElevatedEntriesRoundTrip()
    {
        var mapping = new HostMapping(
            CdnTarget.CloudFront,
            "notice.limbuscompanyapi.com",
            "3.167.227.5");

        HostsWriteEntry entry = HostsWriteElevator.ToEntry(mapping);
        HostMapping roundTrip = HostsWriteElevator.FromEntry(entry);

        CloudFrontCandidateSelectorTests.AssertEqual("AMAZON", entry.Tag, "elevated tag");
        CloudFrontCandidateSelectorTests.AssertEqual(mapping.Domain, entry.Domain, "elevated domain");
        CloudFrontCandidateSelectorTests.AssertEqual(mapping.Ip, entry.Ip, "elevated IP");
        CloudFrontCandidateSelectorTests.AssertEqual(CdnTarget.CloudFront, roundTrip.Target, "round-trip target");
        CloudFrontCandidateSelectorTests.AssertEqual(mapping.Domain, roundTrip.Domain, "round-trip domain");
        CloudFrontCandidateSelectorTests.AssertEqual(mapping.Ip, roundTrip.Ip, "round-trip IP");
    }

    public static void ElevatedEntryRejectsDomainOutsideResolvedTarget()
    {
        var entry = new HostsWriteEntry
        {
            Tag = CdnTarget.CloudFront.Tag,
            Domain = CdnTarget.Cloudflare.Domains[0],
            Ip = "18.65.25.42",
        };

        AssertThrows<ArgumentException>(
            () => HostsWriteElevator.FromEntry(entry),
            "elevated foreign domain");
    }

    private static async Task AssertInvalidMappingLeavesDiskUntouched(HostMapping mapping, string name)
    {
        string hostsPath = NewHostsPath();
        string backupPath = hostsPath + ".llcbabel.bak";
        byte[] original = Encoding.UTF8.GetBytes("127.0.0.1 localhost\r\n");
        byte[] existingBackup = Encoding.UTF8.GetBytes("existing backup");
        await File.WriteAllBytesAsync(hostsPath, original);
        await File.WriteAllBytesAsync(backupPath, existingBackup);

        try
        {
            var writer = new HostsWriter(hostsPath);
            await AssertThrowsAsync<ArgumentException>(
                () => writer.UpdateAsync(new[] { mapping }),
                name);
            AssertBytesEqual(original, await File.ReadAllBytesAsync(hostsPath), $"{name} hosts bytes");
            AssertBytesEqual(existingBackup, await File.ReadAllBytesAsync(backupPath), $"{name} backup bytes");
        }
        finally
        {
            Cleanup(hostsPath);
        }
    }

    private static async Task AssertThrowsAsync<TException>(Func<Task> action, string name)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"{name}: expected {typeof(TException).Name}");
    }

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

    private static void AssertBytesEqual(IReadOnlyList<byte> expected, IReadOnlyList<byte> actual, string name)
    {
        CloudFrontCandidateSelectorTests.AssertEqual(expected.Count, actual.Count, $"{name} length");
        for (int i = 0; i < expected.Count; i++)
            CloudFrontCandidateSelectorTests.AssertEqual(expected[i], actual[i], $"{name}[{i}]");
    }

    private static string NewHostsPath() =>
        Path.Combine(Path.GetTempPath(), $"llc-babel-hosts-{Guid.NewGuid():N}");

    private static void Cleanup(string hostsPath)
    {
        DeleteIfExists(hostsPath);
        DeleteIfExists(hostsPath + ".llcbabel.bak");

        string directory = Path.GetDirectoryName(hostsPath) ?? Path.GetTempPath();
        string fileName = Path.GetFileName(hostsPath);
        foreach (string tempPath in Directory.GetFiles(directory, $".{fileName}.*.tmp"))
            DeleteIfExists(tempPath);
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
