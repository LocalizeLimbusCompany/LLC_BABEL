using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LLC_BABEL.Models;

internal static class CloudFrontDnsCandidateProviderTests
{
    public static async Task AggregatesSourcesRoundRobinAndDeduplicates()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource("system", "18.65.25.42", "18.65.25.89"),
                new ImmediateDnsSource("alidns", "3.167.227.5", "18.65.25.42", "3.167.227.81"),
                new ImmediateDnsSource("dnspod", "18.154.144.24"),
            },
            sourceTimeout: TimeSpan.FromSeconds(1),
            maxCandidates: 24);

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("www.limbuscompanyapi.com");

        TestAssert.Sequence(
            Addresses(
                "18.65.25.42",
                "3.167.227.5",
                "18.154.144.24",
                "18.65.25.89",
                "3.167.227.81"),
            actual,
            "round-robin candidates");
    }

    public static async Task FiltersEachSourceBeforeRoundRobinMerge()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource(
                    "system",
                    "127.0.0.1",
                    "18.65.25.42"),
                new ImmediateDnsSource(
                    "alidns",
                    "3.167.227.5",
                    "3.167.227.81"),
            });

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("www.limbuscompanyapi.com");

        TestAssert.Sequence(
            Addresses("18.65.25.42", "3.167.227.5", "3.167.227.81"),
            actual,
            "filtered round-robin candidates");
    }

    public static async Task DuplicateDoesNotConsumeSourceRoundRobinTurn()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource(
                    "system",
                    "18.65.25.42",
                    "18.65.25.89"),
                new ImmediateDnsSource(
                    "alidns",
                    "18.65.25.42",
                    "3.167.227.5"),
            },
            maxCandidates: 2);

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("www.limbuscompanyapi.com");

        TestAssert.Sequence(
            Addresses("18.65.25.42", "3.167.227.5"),
            actual,
            "deduplicated round-robin candidates");
    }

    public static async Task RejectsNonPublicIpv4Addresses()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource(
                    "system",
                    "0.1.2.3",
                    "10.0.0.1",
                    "100.64.0.1",
                    "100.127.255.254",
                    "127.0.0.1",
                    "169.254.10.20",
                    "172.16.0.1",
                    "172.31.255.254",
                    "192.168.1.1",
                    "192.0.2.10",
                    "198.51.100.10",
                    "203.0.113.10",
                    "198.18.0.1",
                    "198.19.255.254",
                    "224.0.0.1",
                    "239.255.255.255",
                    "240.0.0.1",
                    "255.255.255.255",
                    "::1",
                    "2001:4860:4860::8888",
                    "18.65.25.42",
                    "3.167.227.5"),
            });

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("notice.limbuscompanyapi.com");

        TestAssert.Sequence(
            Addresses("18.65.25.42", "3.167.227.5"),
            actual,
            "public IPv4 candidates");
    }

    public static async Task ContinuesAfterSourceFailureAndLogsIt()
    {
        var messages = new List<string>();
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ThrowingDnsSource("system"),
                new ImmediateDnsSource("alidns", "18.65.25.42"),
            },
            sourceTimeout: TimeSpan.FromSeconds(1));

        IReadOnlyList<IPAddress> actual = await provider.GetCandidatesAsync(
            "notice.limbuscompanyapi.com",
            messages.Add);

        TestAssert.Sequence(
            Addresses("18.65.25.42"),
            actual,
            "candidates after source failure");
        TestAssert.Contains(
            string.Join(Environment.NewLine, messages),
            "DNS 来源 system 失败：source unavailable",
            "source failure log");
    }

    public static async Task TimesOutDelayedSourceAndKeepsOtherResults()
    {
        var neverCompletes = new TaskCompletionSource<IReadOnlyList<IPAddress>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new DelegateDnsSource(
                    "slow",
                    _ => neverCompletes.Task),
                new ImmediateDnsSource("fast", "3.167.227.5"),
            },
            sourceTimeout: TimeSpan.FromMilliseconds(75));

        try
        {
            IReadOnlyList<IPAddress> actual = await provider
                .GetCandidatesAsync("www.limbuscompanyapi.com")
                .WaitAsync(TimeSpan.FromSeconds(3));

            TestAssert.Sequence(
                Addresses("3.167.227.5"),
                actual,
                "candidates after source timeout");
        }
        finally
        {
            neverCompletes.TrySetCanceled();
        }
    }

    public static async Task FaultObserverCompletesAfterLateSourceFailure()
    {
        var lateSource = new TaskCompletionSource<IReadOnlyList<IPAddress>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Task observer = CloudFrontDnsCandidateProvider.ObserveFault(lateSource.Task);

        lateSource.TrySetException(
            new InvalidOperationException("late source failure"));
        await observer.WaitAsync(TimeSpan.FromSeconds(1));

        TestAssert.Equal(
            TaskStatus.RanToCompletion,
            observer.Status,
            "fault observer status");
    }

    public static async Task PropagatesCallerCancellation()
    {
        var started = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new DelegateDnsSource(
                    "slow",
                    async ct =>
                    {
                        started.TrySetResult(true);
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                        return Array.Empty<IPAddress>();
                    }),
            },
            sourceTimeout: TimeSpan.FromSeconds(5));
        using var cts = new CancellationTokenSource();

        Task<IReadOnlyList<IPAddress>> pending = provider.GetCandidatesAsync(
            "www.limbuscompanyapi.com",
            ct: cts.Token);
        await started.Task;
        cts.Cancel();

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            async () => await pending,
            "caller cancellation");
    }

    public static async Task CallerCancellationWinsOverLaterSourceFailure()
    {
        var started = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFailure = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new DelegateDnsSource(
                    "ignores cancellation",
                    async _ =>
                    {
                        started.TrySetResult(true);
                        await releaseFailure.Task;
                        throw new InvalidOperationException("late source failure");
                    }),
            },
            sourceTimeout: TimeSpan.FromSeconds(5));
        using var cts = new CancellationTokenSource();

        Task<IReadOnlyList<IPAddress>> pending = provider.GetCandidatesAsync(
            "www.limbuscompanyapi.com",
            ct: cts.Token);
        await started.Task;
        cts.Cancel();
        releaseFailure.TrySetResult(true);

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            async () => await pending,
            "caller cancellation after source failure");
    }

    public static async Task PropagatesCancellationTriggeredBySourceLog()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource("system", "18.65.25.42"),
            });
        using var cts = new CancellationTokenSource();
        bool canceled = false;

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            async () => await provider.GetCandidatesAsync(
                "www.limbuscompanyapi.com",
                _ =>
                {
                    if (canceled)
                        return;

                    canceled = true;
                    cts.Cancel();
                },
                cts.Token),
            "source log cancellation");
    }

    public static async Task StopsAtConfiguredCandidateLimit()
    {
        string[] sourceAddresses = Enumerable.Range(1, 30)
            .Select(lastOctet => $"18.65.25.{lastOctet}")
            .ToArray();
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource("system", sourceAddresses),
            },
            maxCandidates: 24);

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("www.limbuscompanyapi.com");

        TestAssert.Sequence(
            Addresses(sourceAddresses.Take(24).ToArray()),
            actual,
            "bounded candidates");
    }

    public static async Task RejectsEmptyDomain()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource("system", "18.65.25.42"),
            });

        await TestAssert.ThrowsAsync<ArgumentException>(
            async () => await provider.GetCandidatesAsync("   "),
            "empty domain");
    }

    public static async Task StartsAllSourcesBeforeAwaitingAnyResult()
    {
        var secondSourceStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new DelegateDnsSource(
                    "first",
                    async ct =>
                    {
                        Task completed = await Task.WhenAny(
                            secondSourceStarted.Task,
                            Task.Delay(TimeSpan.FromMilliseconds(100), ct));
                        return ReferenceEquals(completed, secondSourceStarted.Task)
                            ? Addresses("18.65.25.42")
                            : Array.Empty<IPAddress>();
                    }),
                new DelegateDnsSource(
                    "second",
                    _ =>
                    {
                        secondSourceStarted.TrySetResult(true);
                        return Task.FromResult<IReadOnlyList<IPAddress>>(
                            Addresses("3.167.227.5"));
                    }),
            },
            sourceTimeout: TimeSpan.FromSeconds(1));

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("www.limbuscompanyapi.com");

        TestAssert.Sequence(
            Addresses("18.65.25.42", "3.167.227.5"),
            actual,
            "concurrently started sources");
    }

    public static async Task LogsEachSourceCountAndFinalUniqueCount()
    {
        var messages = new List<string>();
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource("system", "18.65.25.42", "18.65.25.89"),
                new ImmediateDnsSource("alidns", "18.65.25.42"),
            });

        await provider.GetCandidatesAsync(
            "www.limbuscompanyapi.com",
            messages.Add);

        string log = string.Join(Environment.NewLine, messages);
        TestAssert.Contains(log, "DNS 来源 system 返回 2 个 IPv4", "system count log");
        TestAssert.Contains(log, "DNS 来源 alidns 返回 1 个 IPv4", "AliDNS count log");
        TestAssert.Contains(log, "DNS 聚合完成：2 个唯一公网 IPv4", "final count log");
    }

    public static async Task LogsSourcesSeriallyInConfiguredOrder()
    {
        var firstResult = new TaskCompletionSource<IReadOnlyList<IPAddress>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var messages = new List<string>();
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new DelegateDnsSource("first", _ => firstResult.Task),
                new DelegateDnsSource(
                    "second",
                    _ =>
                    {
                        secondStarted.TrySetResult(true);
                        return Task.FromResult<IReadOnlyList<IPAddress>>(
                            Addresses("3.167.227.5"));
                    }),
            },
            sourceTimeout: TimeSpan.FromSeconds(1));

        Task<IReadOnlyList<IPAddress>> pending = provider.GetCandidatesAsync(
            "www.limbuscompanyapi.com",
            messages.Add);
        await secondStarted.Task;
        firstResult.TrySetResult(Addresses("18.65.25.42"));
        await pending;

        TestAssert.Sequence(
            new[]
            {
                "DNS 来源 first 返回 1 个 IPv4",
                "DNS 来源 second 返回 1 个 IPv4",
                "DNS 聚合完成：2 个唯一公网 IPv4",
            },
            messages,
            "serial source logs");
    }

    public static async Task PropagatesLogCallbackExceptionOnce()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ImmediateDnsSource("system", "18.65.25.42"),
            });
        var expected = new InvalidOperationException("log callback failed");
        Exception? actual = null;
        int callbackCount = 0;

        try
        {
            await provider.GetCandidatesAsync(
                "www.limbuscompanyapi.com",
                _ =>
                {
                    callbackCount++;
                    throw expected;
                });
        }
        catch (Exception ex)
        {
            actual = ex;
        }

        TestAssert.Equal(expected, actual, "log callback exception");
        TestAssert.Equal(1, callbackCount, "log callback invocation count");
    }

    public static async Task DohReturnsDirectAResponse()
    {
        var handler = new StubHttpMessageHandler(
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"alias.example.\",\"type\":1,\"TTL\":60,\"data\":\"18.65.25.42\"}]}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/dns-query"),
            client);

        IReadOnlyList<IPAddress> actual =
            await source.ResolveIpv4Async("alias.example");

        TestAssert.Sequence(
            Addresses("18.65.25.42"),
            actual,
            "direct DoH A records");
        TestAssert.Sequence(
            new[] { "https://resolver.example/dns-query?name=alias.example&type=A" },
            handler.RequestedUris,
            "direct DoH requests");
        TestAssert.Equal(true, handler.AcceptsDnsJson[0], "DoH Accept header");
    }

    public static async Task DohIgnoresUnrelatedAAndFollowsQueriedCname()
    {
        var handler = new StubHttpMessageHandler(
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"unrelated.example.\",\"type\":1,\"TTL\":60,\"data\":\"18.65.25.42\"},{\"name\":\"alias.example.\",\"type\":5,\"TTL\":60,\"data\":\"target.example.\"}]}"),
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"target.example.\",\"type\":1,\"TTL\":60,\"data\":\"3.167.227.5\"}]}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        IReadOnlyList<IPAddress> actual =
            await source.ResolveIpv4Async("alias.example");

        TestAssert.Sequence(
            Addresses("3.167.227.5"),
            actual,
            "owner-filtered DoH A records");
        TestAssert.Sequence(
            new[]
            {
                "https://resolver.example/resolve?name=alias.example&type=A",
                "https://resolver.example/resolve?name=target.example&type=A",
            },
            handler.RequestedUris,
            "owner-filtered DoH requests");
    }

    public static async Task DohIgnoresUnrelatedCname()
    {
        var handler = new StubHttpMessageHandler(
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"unrelated.example.\",\"type\":5,\"TTL\":60,\"data\":\"trap.example.\"}]}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        IReadOnlyList<IPAddress> actual =
            await source.ResolveIpv4Async("alias.example");

        TestAssert.Sequence(
            Array.Empty<IPAddress>(),
            actual,
            "unrelated CNAME result");
        TestAssert.Equal(1, handler.RequestedUris.Count, "unrelated CNAME request count");
    }

    public static async Task DohUsesReachableCnameAndTargetAFromSameAnswer()
    {
        var handler = new StubHttpMessageHandler(
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"TARGET.EXAMPLE.\",\"type\":1,\"TTL\":60,\"data\":\"18.154.144.24\"},{\"name\":\"alias.example.\",\"type\":5,\"TTL\":60,\"data\":\"target.example.\"}]}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        IReadOnlyList<IPAddress> actual =
            await source.ResolveIpv4Async("alias.example");

        TestAssert.Sequence(
            Addresses("18.154.144.24"),
            actual,
            "inline CNAME A records");
        TestAssert.Equal(1, handler.RequestedUris.Count, "inline CNAME request count");
    }

    public static async Task DohFollowsCnameOnlyResponseToAResponse()
    {
        var handler = new StubHttpMessageHandler(
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"alias.example.\",\"type\":5,\"TTL\":60,\"data\":\"target.example.\"}]}"),
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"target.example.\",\"type\":1,\"TTL\":60,\"data\":\"3.167.227.5\"}]}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        IReadOnlyList<IPAddress> actual =
            await source.ResolveIpv4Async("alias.example");

        TestAssert.Sequence(
            Addresses("3.167.227.5"),
            actual,
            "CNAME DoH A records");
        TestAssert.Sequence(
            new[]
            {
                "https://resolver.example/resolve?name=alias.example&type=A",
                "https://resolver.example/resolve?name=target.example&type=A",
            },
            handler.RequestedUris,
            "CNAME DoH requests");
    }

    public static async Task DohRejectsCnameLoop()
    {
        var handler = new StubHttpMessageHandler(
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"alias.example.\",\"type\":5,\"TTL\":60,\"data\":\"target.example.\"}]}"),
            DnsResponse(
                "{\"Status\":0,\"Answer\":[{\"name\":\"target.example.\",\"type\":5,\"TTL\":60,\"data\":\"ALIAS.EXAMPLE.\"}]}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        await TestAssert.ThrowsAsync<InvalidOperationException>(
            async () => await source.ResolveIpv4Async("alias.example"),
            "CNAME loop");
        TestAssert.Equal(2, handler.RequestedUris.Count, "CNAME loop request count");
    }

    public static async Task DohRejectsNonZeroDnsStatus()
    {
        var handler = new StubHttpMessageHandler(
            DnsResponse("{\"Status\":2,\"Answer\":[]}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        await TestAssert.ThrowsAsync<InvalidOperationException>(
            async () => await source.ResolveIpv4Async("alias.example"),
            "non-zero DNS status");
    }

    public static async Task DohRejectsSixthCnameRedirect()
    {
        StubResponse[] responses = Enumerable.Range(0, 6)
            .Select(hop => DnsResponse(
                $"{{\"Status\":0,\"Answer\":[{{\"name\":\"hop{hop}.example.\",\"type\":5,\"TTL\":60,\"data\":\"hop{hop + 1}.example.\"}}]}}"))
            .ToArray();
        var handler = new StubHttpMessageHandler(responses);
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        await TestAssert.ThrowsAsync<InvalidOperationException>(
            async () => await source.ResolveIpv4Async("hop0.example"),
            "sixth CNAME redirect");
        TestAssert.Equal(6, handler.RequestedUris.Count, "deep CNAME request count");
    }

    public static async Task DohRequiresSuccessfulHttpResponse()
    {
        var handler = new StubHttpMessageHandler(
            new StubResponse(HttpStatusCode.BadGateway, "{}"));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        await TestAssert.ThrowsAsync<HttpRequestException>(
            async () => await source.ResolveIpv4Async("alias.example"),
            "DoH HTTP failure");
    }

    public static async Task DohRejectsNonHttpsEndpoint()
    {
        await TestAssert.ThrowsAsync<ArgumentException>(
            () =>
            {
                _ = new DohJsonDnsSource(
                    "test DoH",
                    new Uri("http://resolver.example/resolve"));
                return Task.CompletedTask;
            },
            "non-HTTPS DoH endpoint");
    }

    public static async Task DohDoesNotDisposeInjectedHttpClient()
    {
        const string response =
            "{\"Status\":0,\"Answer\":[{\"name\":\"alias.example.\",\"type\":1,\"TTL\":60,\"data\":\"18.154.144.24\"}]}";
        var handler = new StubHttpMessageHandler(
            DnsResponse(response),
            DnsResponse(response));
        using var client = new HttpClient(handler);
        var source = new DohJsonDnsSource(
            "test DoH",
            new Uri("https://resolver.example/resolve"),
            client);

        await source.ResolveIpv4Async("alias.example");
        IReadOnlyList<IPAddress> second =
            await source.ResolveIpv4Async("alias.example");

        TestAssert.Sequence(
            Addresses("18.154.144.24"),
            second,
            "reused injected DoH client");
    }

    public static void SystemDnsSourceHasExpectedName()
    {
        TestAssert.Equal("系统 DNS", new SystemDnsSource().Name, "system DNS source name");
    }

    private static IPAddress[] Addresses(params string[] addresses) =>
        addresses.Select(IPAddress.Parse).ToArray();

    private sealed class ImmediateDnsSource : ICloudFrontDnsSource
    {
        private readonly IReadOnlyList<IPAddress> _addresses;

        public ImmediateDnsSource(string name, params string[] addresses)
        {
            Name = name;
            _addresses = Addresses(addresses);
        }

        public string Name { get; }

        public Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
            string domain,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(_addresses);
        }
    }

    private sealed class DelegateDnsSource : ICloudFrontDnsSource
    {
        private readonly Func<CancellationToken, Task<IReadOnlyList<IPAddress>>> _resolve;

        public DelegateDnsSource(
            string name,
            Func<CancellationToken, Task<IReadOnlyList<IPAddress>>> resolve)
        {
            Name = name;
            _resolve = resolve;
        }

        public string Name { get; }

        public Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
            string domain,
            CancellationToken ct = default) => _resolve(ct);
    }

    private sealed class ThrowingDnsSource : ICloudFrontDnsSource
    {
        public ThrowingDnsSource(string name) => Name = name;

        public string Name { get; }

        public Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
            string domain,
            CancellationToken ct = default) =>
            throw new InvalidOperationException("source unavailable");
    }

    private static StubResponse DnsResponse(string body) =>
        new(HttpStatusCode.OK, body);

    private sealed record StubResponse(HttpStatusCode StatusCode, string Body);

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<StubResponse> _responses;

        public StubHttpMessageHandler(params StubResponse[] responses)
        {
            _responses = new Queue<StubResponse>(responses);
        }

        public List<string> RequestedUris { get; } = new();

        public List<bool> AcceptsDnsJson { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_responses.Count == 0)
                throw new InvalidOperationException("No in-memory DoH response remains.");

            RequestedUris.Add(
                request.RequestUri?.AbsoluteUri
                ?? throw new InvalidOperationException("DoH request URI was missing."));
            AcceptsDnsJson.Add(request.Headers.Accept.Any(
                value => string.Equals(
                    value.MediaType,
                    "application/dns-json",
                    StringComparison.OrdinalIgnoreCase)));

            StubResponse response = _responses.Dequeue();
            return Task.FromResult(new HttpResponseMessage(response.StatusCode)
            {
                Content = new StringContent(
                    response.Body,
                    Encoding.UTF8,
                    "application/dns-json"),
            });
        }
    }
}
