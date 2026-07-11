# CloudFront DNS Candidate Selection Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace full AWS CloudFront CIDR TCP scanning with per-domain DNS candidate discovery and real HTTPS latency selection, then write successful CloudFront domains to hosts independently.

**Architecture:** Three DNS sources feed a bounded per-domain candidate provider. A pinned-IP HTTPS probe preserves the original URI, SNI, Host, and certificate validation; a two-stage selector ranks valid candidates by median request time. A 45-second orchestration service returns independent `www` and `notice` results, while hosts writing moves from one-IP-per-target blocks to validated per-domain mappings.

**Tech Stack:** C# 14 / .NET 10, Avalonia 12, CommunityToolkit.Mvvm, `HttpClient`/`SocketsHttpHandler`, existing console test harness.

**Source spec:** `docs/superpowers/specs/2026-07-11-cloudfront-dns-candidate-selection-design.md`

---

## File Structure

### Create

- `Models/CloudFrontDnsCandidateProvider.cs` — DNS source contract, aggregation, public IPv4 filtering, source timeouts, and 24-candidate cap.
- `Models/CloudFrontDnsSources.cs` — system DNS and JSON DoH implementations, including bounded CNAME following.
- `Models/CloudFrontEndpoint.cs` — endpoint definitions and immutable probe/selection/progress result types.
- `Models/CloudFrontEndpointProbe.cs` — pinned-IP HTTPS transport, response limits, validation, timing, and failure classification.
- `Models/CloudFrontEndpointSelector.cs` — global concurrency gate and two-stage ranking.
- `Models/CloudFrontOptimizationService.cs` — two-domain orchestration, 45-second deadline, partial-result handling, and default composition.
- `Models/HostMapping.cs` — validated per-domain hosts input and hosts-write service contract.
- `Tests/TestAssert.cs` — shared assertions for the console test harness.
- `Tests/CloudFrontDnsCandidateProviderTests.cs` — DNS aggregation and DoH parsing tests.
- `Tests/CloudFrontEndpointProbeTests.cs` — response validation and structured probe failure tests.
- `Tests/CloudFrontEndpointSelectorTests.cs` — two-stage selection, median ranking, and concurrency tests.
- `Tests/CloudFrontOptimizationServiceTests.cs` — independent domain and overall deadline tests.
- `Tests/CloudFrontLiveSmoke.cs` — explicitly invoked real-network smoke test.

### Modify

- `Models/HostsWriter.cs` — consume per-domain mappings and replace hosts atomically.
- `Models/HostsWriteElevator.cs` — serialize per-domain mappings and enforce the target-domain allowlist in the elevated helper.
- `Models/CfstRunner.cs` — retain only Cloudflare behavior and expose an interface for ViewModel tests.
- `ViewModels/MainWindowViewModel.cs` — call the new CloudFront service, store per-domain results, and allow applying DNS fallbacks.
- `Views/MainWindow.axaml` — remove the special-measures checkbox and display two CloudFront result lines.
- `Views/MainWindow.axaml.cs` — prompt after every completed optimization, including an all-fallback result.
- `Tests/Program.cs` — register the new tests and remove legacy CloudFront selector tests.

### Delete after callers are removed

- `Models/AwsIpRangeFetcher.cs`
- `Models/Ipv4CidrMatcher.cs`
- `Models/CloudFrontCandidateSelector.cs`
- `Models/CloudFrontIpValidator.cs`

---

### Task 1: DNS candidate sources and aggregation

**Files:**
- Create: `Models/CloudFrontDnsCandidateProvider.cs`
- Create: `Models/CloudFrontDnsSources.cs`
- Create: `Tests/TestAssert.cs`
- Create: `Tests/CloudFrontDnsCandidateProviderTests.cs`
- Modify: `Tests/Program.cs`

- [ ] **Step 1: Add failing aggregation tests**

Create `Tests/TestAssert.cs` with shared assertions:

```csharp
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

internal static class TestAssert
{
    public static void Equal<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
    }

    public static void Sequence<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual, string name)
    {
        Equal(expected.Count, actual.Count, $"{name} count");
        for (int i = 0; i < expected.Count; i++)
            Equal(expected[i], actual[i], $"{name}[{i}]");
    }

    public static async Task ThrowsAsync<TException>(Func<Task> action, string name)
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

    public static void Contains(string text, string expected, string name)
    {
        if (!text.Contains(expected, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name}: missing {expected}");
    }

    public static void DoesNotContain(string text, string unexpected, string name)
    {
        if (text.Contains(unexpected, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name}: unexpectedly contained {unexpected}");
    }
}
```

Create `Tests/CloudFrontDnsCandidateProviderTests.cs`. The first tests must cover source round-robin ordering, deduplication, rejection of non-public IPv4, continuation after one source throws, a delayed source exceeding an injected short timeout, caller cancellation propagation, and the 24-address limit:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using LLC_BABEL.Models;

internal static class CloudFrontDnsCandidateProviderTests
{
    public static async Task AggregatesSourcesRoundRobinAndDeduplicates()
    {
        var sources = new ICloudFrontDnsSource[]
        {
            new FakeDnsSource("system", "18.65.25.42", "18.65.25.89"),
            new FakeDnsSource("alidns", "3.167.227.5", "18.65.25.42"),
            new FakeDnsSource("dnspod", "18.154.144.24"),
        };
        var provider = new CloudFrontDnsCandidateProvider(
            sources,
            sourceTimeout: TimeSpan.FromSeconds(1),
            maxCandidates: 24);

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("www.limbuscompanyapi.com");

        TestAssert.Sequence(
            new[]
            {
                IPAddress.Parse("18.65.25.42"),
                IPAddress.Parse("3.167.227.5"),
                IPAddress.Parse("18.154.144.24"),
                IPAddress.Parse("18.65.25.89"),
            },
            actual,
            "round-robin candidates");
    }

    public static async Task IgnoresFailedSourceAndNonPublicAddresses()
    {
        var provider = new CloudFrontDnsCandidateProvider(
            new ICloudFrontDnsSource[]
            {
                new ThrowingDnsSource("system"),
                new FakeDnsSource("alidns", "127.0.0.1", "10.0.0.1", "18.65.25.42"),
            },
            sourceTimeout: TimeSpan.FromSeconds(1),
            maxCandidates: 24);

        IReadOnlyList<IPAddress> actual =
            await provider.GetCandidatesAsync("notice.limbuscompanyapi.com");

        TestAssert.Sequence(
            new[] { IPAddress.Parse("18.65.25.42") },
            actual,
            "public candidates");
    }

    private sealed class FakeDnsSource : ICloudFrontDnsSource
    {
        private readonly IReadOnlyList<IPAddress> _addresses;
        public FakeDnsSource(string name, params string[] addresses)
        {
            Name = name;
            _addresses = addresses.Select(IPAddress.Parse).ToArray();
        }

        public string Name { get; }

        public Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
            string domain,
            CancellationToken ct = default) =>
            Task.FromResult(_addresses);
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
}
```

Register both methods near the top of `Tests/Program.cs`.

- [ ] **Step 2: Run the test executable and verify the new tests fail**

Run:

```powershell
dotnet run --project Tests/LLC_BABEL.Tests.csproj
```

Expected: compilation fails because `ICloudFrontDnsSource` and `CloudFrontDnsCandidateProvider` do not exist.

- [ ] **Step 3: Implement the DNS source contract and aggregator**

Create `Models/CloudFrontDnsCandidateProvider.cs` with these public signatures:

```csharp
public interface ICloudFrontDnsSource
{
    string Name { get; }
    Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
        string domain,
        CancellationToken ct = default);
}

public interface ICloudFrontDnsCandidateProvider
{
    Task<IReadOnlyList<IPAddress>> GetCandidatesAsync(
        string domain,
        Action<string>? log = null,
        CancellationToken ct = default);
}
```

Implement `CloudFrontDnsCandidateProvider` so that it:

- validates `domain` is non-empty;
- starts all source calls before awaiting any one;
- gives each source a linked 3-second timeout;
- converts source exceptions other than caller cancellation into an empty source result and logs `DNS 来源 {Name} 失败：{Message}`;
- filters via an internal `IsPublicIpv4(IPAddress)` helper;
- round-robins source result lists while deduplicating;
- stops at 24 candidates;
- logs per-source counts and the final unique count.

Use this constructor so tests can shorten timeouts without sleeping for three seconds:

```csharp
public CloudFrontDnsCandidateProvider(
    IReadOnlyList<ICloudFrontDnsSource> sources,
    TimeSpan? sourceTimeout = null,
    int maxCandidates = 24)
```

The public IPv4 helper must reject at least `0/8`, `10/8`, `100.64/10`, `127/8`, `169.254/16`, `172.16/12`, `192.168/16`, documentation ranges, `198.18/15`, multicast, and reserved `240/4`.

- [ ] **Step 4: Add failing DoH parsing tests**

Extend `Tests/CloudFrontDnsCandidateProviderTests.cs` with an in-memory `HttpMessageHandler`. Test:

- a direct A response;
- a CNAME-only first response followed by an A response;
- a CNAME loop;
- non-zero DNS `Status`;
- more than five CNAME hops.

Use a response body matching the real providers:

```json
{"Status":0,"Answer":[{"name":"alias.example.","type":5,"TTL":60,"data":"target.example."}]}
```

Run the test executable and expect compilation failure because `DohJsonDnsSource` is missing.

- [ ] **Step 5: Implement system DNS and JSON DoH sources**

Create `Models/CloudFrontDnsSources.cs` with:

```csharp
public sealed class SystemDnsSource : ICloudFrontDnsSource
{
    public string Name => "系统 DNS";

    public async Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
        string domain,
        CancellationToken ct = default)
    {
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(domain, ct);
        return addresses
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
            .ToArray();
    }
}
```

Implement `DohJsonDnsSource` with constructor:

```csharp
public DohJsonDnsSource(string name, Uri endpoint, HttpClient? client = null)
```

It must issue `GET {endpoint}?name={escapedName}&type=A` with `Accept: application/dns-json`, require HTTP success and DNS `Status == 0`, collect type `1` A records, follow a type `5` CNAME only when no A record was returned, trim a trailing dot, detect repeats case-insensitively, and reject a sixth redirect.

Expose a factory on the provider:

```csharp
public static CloudFrontDnsCandidateProvider CreateDefault() => new(
    new ICloudFrontDnsSource[]
    {
        new SystemDnsSource(),
        new DohJsonDnsSource("阿里 DoH", new Uri("https://dns.alidns.com/resolve")),
        new DohJsonDnsSource("DNSPod DoH", new Uri("https://doh.pub/dns-query")),
    });
```

- [ ] **Step 6: Run DNS tests and the existing suite**

Run:

```powershell
dotnet run --project Tests/LLC_BABEL.Tests.csproj
```

Expected: `All tests passed.`

- [ ] **Step 7: Commit Task 1**

```powershell
git add Models/CloudFrontDnsCandidateProvider.cs Models/CloudFrontDnsSources.cs Tests/TestAssert.cs Tests/CloudFrontDnsCandidateProviderTests.cs Tests/Program.cs
git commit -m "feat: discover CloudFront candidates through DNS"
```

---

### Task 2: Pinned-IP HTTPS endpoint probe

**Files:**
- Create: `Models/CloudFrontEndpoint.cs`
- Create: `Models/CloudFrontEndpointProbe.cs`
- Create: `Tests/CloudFrontEndpointProbeTests.cs`
- Modify: `Tests/Program.cs`

- [ ] **Step 1: Add failing endpoint validation tests**

Create `Tests/CloudFrontEndpointProbeTests.cs` with cases that assert:

```csharp
CloudFrontEndpointProbe.ValidateResponse(
    CloudFrontEndpoint.Notice,
    statusCode: 200,
    hasApiGatewayHeader: false,
    body: "{\"latestUpdateDate\":\"x\",\"noticeDetailList\":[]}")
```

returns `CloudFrontProbeFailure.None`; notice status 400 returns `HttpStatus`; notice without the two fields returns `BusinessContent`; API status 400 with `x-amz-apigw-id` returns `None`; API status 400 without the header returns `BusinessContent`.

Add a fake internal transport that returns a fixed response and another that throws a typed TLS failure. Verify `CloudFrontEndpointProbe.ProbeAsync` preserves the endpoint/IP, elapsed time, status, success flag, and failure category.

Use this deterministic transport helper in the test file:

```csharp
private sealed class StubTransport : ICloudFrontHttpTransport
{
    private readonly Func<CloudFrontEndpoint, IPAddress, CloudFrontHttpResponse> _send;

    public StubTransport(
        Func<CloudFrontEndpoint, IPAddress, CloudFrontHttpResponse> send) =>
        _send = send;

    public Task<CloudFrontHttpResponse> SendAsync(
        CloudFrontEndpoint endpoint,
        IPAddress ip,
        TimeSpan timeout,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(_send(endpoint, ip));
    }
}
```

Register the tests in `Tests/Program.cs`.

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: compilation fails because the endpoint and probe result types are missing.

- [ ] **Step 3: Define immutable endpoint and result types**

Create `Models/CloudFrontEndpoint.cs` with these exact public shapes:

```csharp
public sealed record CloudFrontEndpoint(string Label, string Domain, Uri ProbeUri)
{
    public static CloudFrontEndpoint Api { get; } =
        new("www", "www.limbuscompanyapi.com", new Uri("https://www.limbuscompanyapi.com/"));

    public static CloudFrontEndpoint Notice { get; } =
        new("notice", "notice.limbuscompanyapi.com", new Uri("https://notice.limbuscompanyapi.com/"));

    public static IReadOnlyList<CloudFrontEndpoint> All { get; } =
        new[] { Api, Notice };
}

public enum CloudFrontProbeFailure
{
    None,
    Connection,
    Timeout,
    Tls,
    HttpStatus,
    BusinessContent,
    Canceled,
    Network,
}

public sealed record CloudFrontProbeResult(
    CloudFrontEndpoint Endpoint,
    IPAddress Ip,
    bool Success,
    TimeSpan Elapsed,
    int? StatusCode,
    CloudFrontProbeFailure Failure,
    string? ErrorMessage);

public interface ICloudFrontEndpointProbe
{
    Task<CloudFrontProbeResult> ProbeAsync(
        CloudFrontEndpoint endpoint,
        IPAddress ip,
        CancellationToken ct = default);
}
```

- [ ] **Step 4: Implement the real pinned-IP transport and validator**

Create `Models/CloudFrontEndpointProbe.cs`. The real transport must:

- create a fresh `SocketsHttpHandler` and `HttpClient` per measurement;
- use `ConnectCallback` to connect the socket to the supplied IP and `context.DnsEndPoint.Port`;
- send a request to `endpoint.ProbeUri` so SNI, Host, and certificate checks retain the original domain;
- use a linked 4-second cancellation token and `HttpCompletionOption.ResponseHeadersRead`;
- read at most 32,769 bytes for `notice` and classify 32,769 bytes as `BusinessContent`;
- read no API body;
- rethrow caller cancellation;
- classify internal timeout, nested `AuthenticationException`, nested `SocketException`, and other `HttpRequestException` values separately;
- never disable certificate validation.

Use these internal transport seams so tests can supply deterministic responses without opening sockets:

```csharp
internal sealed record CloudFrontHttpResponse(
    int StatusCode,
    bool HasApiGatewayHeader,
    string Body,
    TimeSpan Elapsed);

internal interface ICloudFrontHttpTransport
{
    Task<CloudFrontHttpResponse> SendAsync(
        CloudFrontEndpoint endpoint,
        IPAddress ip,
        TimeSpan timeout,
        CancellationToken ct);
}

internal sealed class CloudFrontTransportException : Exception
{
    public CloudFrontTransportException(
        CloudFrontProbeFailure failure,
        string message,
        Exception? innerException = null)
        : base(message, innerException) => Failure = failure;

    public CloudFrontProbeFailure Failure { get; }
}
```

Expose a public production constructor and an internal test constructor:

```csharp
public CloudFrontEndpointProbe(TimeSpan? timeout = null)
internal CloudFrontEndpointProbe(
    ICloudFrontHttpTransport transport,
    TimeSpan timeout)
```

Caller cancellation must still throw `OperationCanceledException`; `Canceled` exists for completeness in stored diagnostics, while the internal four-second deadline returns `Timeout`.

Keep `ValidateResponse` internal static so the linked test project can call it:

```csharp
internal static CloudFrontProbeFailure ValidateResponse(
    CloudFrontEndpoint endpoint,
    int statusCode,
    bool hasApiGatewayHeader,
    string body)
```

- [ ] **Step 5: Run tests**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: `All tests passed.`

- [ ] **Step 6: Commit Task 2**

```powershell
git add Models/CloudFrontEndpoint.cs Models/CloudFrontEndpointProbe.cs Tests/CloudFrontEndpointProbeTests.cs Tests/Program.cs
git commit -m "feat: probe CloudFront candidates over real HTTPS"
```

---

### Task 3: Two-stage endpoint selection

**Files:**
- Create: `Models/CloudFrontEndpointSelector.cs`
- Create: `Tests/CloudFrontEndpointSelectorTests.cs`
- Modify: `Tests/Program.cs`

- [ ] **Step 1: Write failing selector tests**

Use a scripted fake `ICloudFrontEndpointProbe` keyed by IP and call number. Cover:

1. qualification probes every candidate exactly once;
2. only the fastest five successful qualification results enter finals;
3. each finalist receives exactly three new probes;
4. a finalist with fewer than two successful final probes is rejected;
5. two-success median is the average of the two elapsed tick values;
6. the lowest median wins, then lowest worst successful latency, then fewest failures, then ordinal IP text;
7. concurrent calls for `www` and `notice` never exceed a shared limit of six;
8. caller cancellation is propagated.

The main assertion should resemble:

```csharp
CloudFrontSelectionResult? result = await selector.SelectAsync(
    CloudFrontEndpoint.Api,
    candidates,
    log: null,
    progress: null,
    CancellationToken.None);

TestAssert.Equal("18.65.25.42", result!.Ip.ToString(), "selected IP");
TestAssert.Equal(TimeSpan.FromMilliseconds(82), result.MedianLatency, "median latency");
```

Use a scripted probe whose queue contains the qualification result first and the three final results after it:

```csharp
private sealed class ScriptedProbe : ICloudFrontEndpointProbe
{
    private readonly Dictionary<string, Queue<CloudFrontProbeResult>> _results = new();
    private int _active;
    private int _maxActive;

    public int MaxActive => _maxActive;

    public void Add(string ip, params CloudFrontProbeResult[] results) =>
        _results[ip] = new Queue<CloudFrontProbeResult>(results);

    public async Task<CloudFrontProbeResult> ProbeAsync(
        CloudFrontEndpoint endpoint,
        IPAddress ip,
        CancellationToken ct = default)
    {
        int active = Interlocked.Increment(ref _active);
        InterlockedExtensions.Max(ref _maxActive, active);
        try
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            lock (_results)
                return _results[ip.ToString()].Dequeue();
        }
        finally
        {
            Interlocked.Decrement(ref _active);
        }
    }
}
```

Define the test-only helper in the same file and assert `MaxActive <= 6` after running both endpoint selections with `Task.WhenAll`:

```csharp
private static class InterlockedExtensions
{
    public static void Max(ref int location, int value)
    {
        while (true)
        {
            int current = Volatile.Read(ref location);
            if (current >= value)
                return;
            if (Interlocked.CompareExchange(ref location, value, current) == current)
                return;
        }
    }
}
```

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: compilation fails because `CloudFrontEndpointSelector` and selection result types do not exist.

- [ ] **Step 3: Implement selector types and the shared concurrency gate**

Create `Models/CloudFrontEndpointSelector.cs` with:

```csharp
public enum CloudFrontSelectionStage
{
    Qualification,
    Finals,
}

public sealed record CloudFrontSelectionProgress(
    string Domain,
    CloudFrontSelectionStage Stage,
    int Completed,
    int Total);

public sealed record CloudFrontSelectionResult(
    CloudFrontEndpoint Endpoint,
    IPAddress Ip,
    TimeSpan MedianLatency,
    TimeSpan WorstLatency,
    int SuccessCount);

public interface ICloudFrontEndpointSelector
{
    Task<CloudFrontSelectionResult?> SelectAsync(
        CloudFrontEndpoint endpoint,
        IReadOnlyList<IPAddress> candidates,
        Action<string>? log = null,
        IProgress<CloudFrontSelectionProgress>? progress = null,
        CancellationToken ct = default);
}
```

`CloudFrontEndpointSelector` must own one `SemaphoreSlim` created in its constructor, so two domain selections share the same global limit. Implement qualification with `Task.WhenAll`, final selection with three fresh probe calls per finalist, and a pure helper:

```csharp
public CloudFrontEndpointSelector(
    ICloudFrontEndpointProbe probe,
    int maxConcurrency = 6,
    int finalistCount = 5,
    int finalAttempts = 3)
```

```csharp
internal static TimeSpan Median(IReadOnlyList<TimeSpan> sorted)
```

For an even count, average the two middle tick values without converting through milliseconds.

- [ ] **Step 4: Run selector and full tests**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: `All tests passed.`

- [ ] **Step 5: Commit Task 3**

```powershell
git add Models/CloudFrontEndpointSelector.cs Tests/CloudFrontEndpointSelectorTests.cs Tests/Program.cs
git commit -m "feat: rank CloudFront endpoints in two stages"
```

---

### Task 4: Two-domain optimization service and 45-second deadline

**Files:**
- Create: `Models/CloudFrontOptimizationService.cs`
- Create: `Tests/CloudFrontOptimizationServiceTests.cs`
- Modify: `Tests/Program.cs`

- [ ] **Step 1: Add failing orchestration tests**

Create fakes for `ICloudFrontDnsCandidateProvider` and `ICloudFrontEndpointSelector`. Test:

- both endpoints receive their own DNS candidates and return independent results;
- one endpoint returning null does not discard the other result;
- one endpoint throwing a non-cancellation exception is logged and treated as fallback;
- an injected 50 ms overall timeout returns a result that completed before the deadline and omits the canceled result;
- caller cancellation throws `OperationCanceledException` instead of being converted to a timeout result.

Use this result contract in assertions:

```csharp
CloudFrontOptimizationResult result =
    await service.OptimizeAsync(log: messages.Add, progress: null);

TestAssert.Equal(false, result.TimedOut, "timed out");
TestAssert.Equal(true, result.Results.ContainsKey("www.limbuscompanyapi.com"), "www result");
TestAssert.Equal(false, result.Results.ContainsKey("notice.limbuscompanyapi.com"), "notice fallback");
```

Use these exact fake seams:

```csharp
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
```

- [ ] **Step 2: Run tests and verify failure**

Expected: compilation fails because `CloudFrontOptimizationService` is missing.

- [ ] **Step 3: Implement orchestration and default composition**

Create `Models/CloudFrontOptimizationService.cs` with:

```csharp
public sealed record CloudFrontOptimizationProgress(double Percent, string Message);

public sealed record CloudFrontOptimizationResult(
    IReadOnlyDictionary<string, CloudFrontSelectionResult> Results,
    bool TimedOut);

public interface ICloudFrontOptimizationService
{
    Task<CloudFrontOptimizationResult> OptimizeAsync(
        Action<string>? log = null,
        IProgress<CloudFrontOptimizationProgress>? progress = null,
        CancellationToken ct = default);
}
```

The implementation must:

- use the two static endpoints from `CloudFrontEndpoint.All`;
- query candidates for both endpoints concurrently;
- run both selections concurrently through one selector instance;
- catch and log per-endpoint non-cancellation failures;
- apply one linked overall timeout, defaulting to 45 seconds;
- after timeout, await task shutdown, retain only tasks with a completed non-null result, and set `TimedOut = true`;
- rethrow when the caller token, rather than the internal deadline, caused cancellation;
- report normalized 0–100 progress by averaging per-endpoint stage fractions.

Use this constructor so tests can inject a short deadline:

```csharp
public CloudFrontOptimizationService(
    ICloudFrontDnsCandidateProvider candidateProvider,
    ICloudFrontEndpointSelector selector,
    TimeSpan? overallTimeout = null)
```

For progress, treat candidate discovery as 0–10%, qualification as 10–70%, and final measurements as 70–100% for each endpoint, then average the two endpoint fractions. Store results in a case-insensitive dictionary keyed by the exact endpoint domain.

Add:

```csharp
public static CloudFrontOptimizationService CreateDefault()
{
    var provider = CloudFrontDnsCandidateProvider.CreateDefault();
    var probe = new CloudFrontEndpointProbe(TimeSpan.FromSeconds(4));
    var selector = new CloudFrontEndpointSelector(probe, maxConcurrency: 6);
    return new CloudFrontOptimizationService(
        provider,
        selector,
        overallTimeout: TimeSpan.FromSeconds(45));
}
```

- [ ] **Step 4: Run tests**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: `All tests passed.`

- [ ] **Step 5: Commit Task 4**

```powershell
git add Models/CloudFrontOptimizationService.cs Tests/CloudFrontOptimizationServiceTests.cs Tests/Program.cs
git commit -m "feat: orchestrate per-domain CloudFront optimization"
```

---

### Task 5: Per-domain and atomic hosts updates

**Files:**
- Create: `Models/HostMapping.cs`
- Modify: `Models/HostsWriter.cs`
- Modify: `Models/HostsWriteElevator.cs`
- Modify: `Tests/Program.cs`

- [ ] **Step 1: Replace old hosts tests with failing per-domain tests**

Update `HostsWriterTests` so calls use:

```csharp
new HostMapping(CdnTarget.CloudFront, "www.limbuscompanyapi.com", "18.65.25.42")
new HostMapping(CdnTarget.CloudFront, "notice.limbuscompanyapi.com", "3.167.227.5")
```

Add tests for:

- different IPs are written on separate CloudFront lines;
- a request containing only `www` removes an existing `notice` line;
- no mappings plus an existing CloudFront block removes that block;
- no mappings plus no managed blocks leaves the file and backup untouched;
- a domain not present in `CdnTarget.Domains` throws `ArgumentException`;
- lines outside managed blocks retain the same text and order;
- an existing hosts file produces `.llcbabel.bak` containing the pre-update content;
- a nonexistent hosts path with no mappings remains nonexistent;
- a nonexistent hosts path with mappings is created without a fake backup.
- elevated helper conversion round-trips tag/domain/IP and rejects a CloudFront tag paired with a non-CloudFront domain.

- [ ] **Step 2: Run tests and verify failure**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: compilation fails because `HostMapping` does not exist and `HostsWriter.UpdateAsync` still takes target/IP blocks.

- [ ] **Step 3: Add the mapping and write-service contracts**

Create `Models/HostMapping.cs`:

```csharp
public sealed record HostMapping(CdnTarget Target, string Domain, string Ip);

public interface IHostsWriteService
{
    Task<string> UpdateAsync(
        IReadOnlyList<HostMapping> mappings,
        Action<string>? log = null,
        CancellationToken ct = default);

    Task<string> RestoreBackupAsync(
        Action<string>? log = null,
        CancellationToken ct = default);
}
```

Make both `HostsWriter` and `HostsWriteElevator` implement `IHostsWriteService`.

- [ ] **Step 4: Refactor HostsWriter to mappings and atomic replacement**

Change `HostsWriter.UpdateAsync` to validate and normalize mappings before touching disk:

- `Target` must be one of the managed target instances/tags;
- `Domain` must match one of `Target.Domains` case-insensitively;
- `Ip` must parse as an IP address;
- duplicate target/domain pairs use the last mapping;
- block lines follow `CdnTarget.Domains` order and include only supplied domains.

Replace the current direct `File.WriteAllLinesAsync(_hostsPath, working, ct)` call with:

1. write the complete new content to a unique temporary file in the hosts directory;
2. open and flush the temporary file with `Flush(flushToDisk: true)`;
3. if hosts exists, remove an old backup if necessary and call `File.Replace(temp, hosts, backup, ignoreMetadataErrors: true)`;
4. if hosts does not exist, call `File.Move(temp, hosts)` and return an empty backup path;
5. delete a leftover temp file in `finally`.

If there are no mappings and no managed block exists, return without creating or backing up a file.

- [ ] **Step 5: Update the elevated helper payload**

Change each helper entry from `Tag + Ip` to `Tag + Domain + Ip`. Add internal conversion methods so the linked test assembly can verify them:

```csharp
internal static HostsWriteEntry ToEntry(HostMapping mapping)
internal static HostMapping FromEntry(HostsWriteEntry entry)
```

The serialized entry shape is:

```csharp
internal sealed class HostsWriteEntry
{
    public string Tag { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string Ip { get; set; } = string.Empty;
}
```

`FromEntry` must resolve the target by tag and reject a domain outside that target before invoking `HostsWriter`. Keep request-path validation and temporary request cleanup unchanged.

- [ ] **Step 6: Run tests**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: `All tests passed.`

- [ ] **Step 7: Commit Task 5**

```powershell
git add Models/HostMapping.cs Models/HostsWriter.cs Models/HostsWriteElevator.cs Tests/Program.cs
git commit -m "feat: write hosts mappings per domain"
```

---

### Task 6: ViewModel and UI integration

**Files:**
- Modify: `Models/CfstRunner.cs`
- Modify: `ViewModels/MainWindowViewModel.cs`
- Modify: `Views/MainWindow.axaml`
- Modify: `Views/MainWindow.axaml.cs`
- Create: `Tests/MainWindowViewModelCloudFrontTests.cs`
- Modify: `Tests/Program.cs`

- [ ] **Step 1: Introduce an injectable Cloudflare runner**

Add this interface above `CfstRunner` and implement it:

```csharp
public interface ICfstRunner
{
    Task<CfstResult?> RunCloudflareAsync(
        Action<string>? log = null,
        Action<CfstProgress>? progress = null,
        CancellationToken ct = default);
}

public sealed class CfstRunner : ICfstRunner
```

Do not remove CloudFront-specific methods yet; that happens in Task 7 after the ViewModel no longer calls them.

- [ ] **Step 2: Add failing ViewModel behavior tests**

Create `Tests/MainWindowViewModelCloudFrontTests.cs` with fake `ICfstRunner`, `ICloudFrontOptimizationService`, and `IHostsWriteService`. Exercise the generated `OptimizeCommand` and `ApplyHostsAsync`. Cover:

- two CloudFront successes produce two result lines and two different mappings;
- one CloudFront success shows the other domain as `回退 DNS` and sends only one CloudFront mapping;
- all CloudFront results missing still marks a completed optimization as applicable, so applying sends no CloudFront mappings and can clear old blocks;
- caller cancellation does not enable a pending hosts update;
- existing Cloudflare success still expands one IP to its three domains;
- completion event fires after a completed all-fallback optimization.
- a fake hosts service throwing `HostsWriteElevationCanceledException` returns false and reports cancellation without losing the pending desired mappings;
- a fake hosts service throwing `UnauthorizedAccessException` returns false and reports the existing permission guidance.

Use a constructor with explicit dependencies:

```csharp
var vm = new MainWindowViewModel(
    fakeCfst,
    fakeCloudFront,
    fakeHosts,
    hostsPath: "test-hosts");
```

Execute asynchronous commands in tests with `await vm.OptimizeCommand.ExecuteAsync(null)` and call `Dispatcher.UIThread.RunJobs()` before reading posted UI properties.

The recording hosts fake must copy the submitted list so later ViewModel mutations cannot change the assertion:

```csharp
private sealed class RecordingHostsService : IHostsWriteService
{
    public IReadOnlyList<HostMapping> LastMappings { get; private set; } =
        Array.Empty<HostMapping>();
    public Exception? UpdateException { get; init; }

    public Task<string> UpdateAsync(
        IReadOnlyList<HostMapping> mappings,
        Action<string>? log = null,
        CancellationToken ct = default)
    {
        if (UpdateException is not null)
            throw UpdateException;
        LastMappings = mappings.ToArray();
        return Task.FromResult("test-hosts.llcbabel.bak");
    }

    public Task<string> RestoreBackupAsync(
        Action<string>? log = null,
        CancellationToken ct = default) =>
        Task.FromResult("test-hosts.llcbabel.bak");
}
```

- [ ] **Step 3: Run tests and verify failure**

Expected: compilation fails because the injectable constructor and per-domain state are missing.

- [ ] **Step 4: Refactor MainWindowViewModel**

Change field dependencies to `ICfstRunner`, `ICloudFrontOptimizationService`, and `IHostsWriteService`. Keep a parameterless constructor that builds production dependencies and add the explicit public constructor used above.

Replace `_amazonIp` with:

```csharp
private IReadOnlyDictionary<string, CloudFrontSelectionResult> _cloudFrontSelections =
    new Dictionary<string, CloudFrontSelectionResult>(StringComparer.OrdinalIgnoreCase);
```

Replace `HasResults` with:

```csharp
[ObservableProperty]
[NotifyCanExecuteChangedFor(nameof(WriteHostsCommand))]
private bool _hasPendingHostsUpdate;
```

Set it to false at optimization start; set it true only after the full non-canceled optimization workflow completes, even if every result is a DNS fallback. `CanWriteHosts` must use this property.

Call `_cloudFrontOptimizer.OptimizeAsync` after the existing Cloudflare phase. Format `CloudFrontResult` in endpoint order:

```text
www：18.65.25.42（82 ms）
notice：回退 DNS
```

Build hosts input by expanding:

- `_cfIp` across all `CdnTarget.Cloudflare.Domains`;
- each successful CloudFront selection to exactly its own domain.

Allow `ApplyHostsAsync` to call `UpdateAsync` with an empty mapping list when `HasPendingHostsUpdate` is true, because an empty desired state intentionally removes stale managed blocks.

Rename `OptimizationCompletedWithResults` to `OptimizationCompleted` and raise it after every completed optimization, not after cancellation or an unhandled workflow error.

- [ ] **Step 5: Update Avalonia views**

In `Views/MainWindow.axaml`:

- remove the entire `UseCloudFrontSpecialMeasures` checkbox;
- keep the CloudFront result `TextBlock` but ensure `TextWrapping="Wrap"` so the two lines render correctly.

In `Views/MainWindow.axaml.cs`:

- subscribe/unsubscribe to `OptimizationCompleted`;
- rename the handler accordingly;
- change the dialog text to `优选已完成。应用后，成功域名将写入 hosts，失败域名将清除旧映射并回退 DNS。是否继续？`.

- [ ] **Step 6: Run tests and build the app**

Run:

```powershell
dotnet run --project Tests/LLC_BABEL.Tests.csproj
dotnet build LLC_BABEL.slnx
```

Expected: tests print `All tests passed.` and build ends with `Build succeeded.`

- [ ] **Step 7: Commit Task 6**

```powershell
git add Models/CfstRunner.cs ViewModels/MainWindowViewModel.cs Views/MainWindow.axaml Views/MainWindow.axaml.cs Tests/MainWindowViewModelCloudFrontTests.cs Tests/Program.cs
git commit -m "feat: integrate per-domain CloudFront optimization"
```

---

### Task 7: Remove legacy CloudFront scanning and add opt-in live smoke

**Files:**
- Modify: `Models/CfstRunner.cs`
- Modify: `Tests/Program.cs`
- Create: `Tests/CloudFrontLiveSmoke.cs`
- Delete: `Models/AwsIpRangeFetcher.cs`
- Delete: `Models/Ipv4CidrMatcher.cs`
- Delete: `Models/CloudFrontCandidateSelector.cs`
- Delete: `Models/CloudFrontIpValidator.cs`

- [ ] **Step 1: Add the opt-in live smoke entry point**

Create `Tests/CloudFrontLiveSmoke.cs`:

```csharp
using System;
using System.Threading.Tasks;
using LLC_BABEL.Models;

internal static class CloudFrontLiveSmoke
{
    public static async Task RunAsync()
    {
        CloudFrontOptimizationResult result =
            await CloudFrontOptimizationService.CreateDefault().OptimizeAsync(Console.WriteLine);

        foreach (CloudFrontEndpoint endpoint in CloudFrontEndpoint.All)
        {
            if (!result.Results.TryGetValue(endpoint.Domain, out CloudFrontSelectionResult selection))
                throw new InvalidOperationException($"No live CloudFront result for {endpoint.Domain}");

            Console.WriteLine(
                $"{endpoint.Domain}: {selection.Ip} ({selection.MedianLatency.TotalMilliseconds:F0} ms)");
        }
    }
}
```

At the top of `Tests/Program.cs`, branch before normal tests:

```csharp
if (Array.Exists(
    args,
    arg => string.Equals(arg, "--live-cloudfront", StringComparison.Ordinal)))
{
    await CloudFrontLiveSmoke.RunAsync();
    return;
}
```

- [ ] **Step 2: Remove legacy tests and production calls**

Delete selector tests for failed CIDRs, the 20-candidate cap, and the 200 ms special measure. Keep Cloudflare progress, download-count, hosts, cancellation, DNS, probe, selector, service, and ViewModel tests.

Before deleting `CloudFrontCandidateSelectorTests`, replace every remaining `CloudFrontCandidateSelectorTests.Assert*` call in `Tests/Program.cs` with the matching `TestAssert` method.

In `Models/CfstRunner.cs` remove:

- `_lastCloudFrontResultPath` and `LastCloudFrontResultPath`;
- `RunCloudFrontAsync`;
- `WriteIpFileAsync`;
- `ParseResults` if no remaining caller uses it;
- `CfstResult.SourceCidr`.

Delete the four legacy model files listed above. Confirm with:

```powershell
rg -n "AwsIpRangeFetcher|Ipv4CidrMatcher|CloudFrontCandidateSelector|CloudFrontIpValidator|RunCloudFrontAsync|cloudfront.txt|UseCloudFrontSpecialMeasures" . -g "!docs/**"
```

Expected: no matches.

- [ ] **Step 3: Run automatic tests**

Run `dotnet run --project Tests/LLC_BABEL.Tests.csproj`.

Expected: `All tests passed.`

- [ ] **Step 4: Run the explicit live smoke test**

Run:

```powershell
dotnet run --project Tests/LLC_BABEL.Tests.csproj -- --live-cloudfront
```

Expected: one validated IP and median latency line for each of `www.limbuscompanyapi.com` and `notice.limbuscompanyapi.com`. If the external network is unavailable, preserve the automatic-test result and report the smoke failure separately; do not weaken validation.

- [ ] **Step 5: Commit Task 7**

```powershell
git add -A Models Tests
git commit -m "refactor: remove legacy CloudFront CIDR scanning"
```

---

### Task 8: Final regression verification

**Files:**
- Verify only; change production files only if a failing check identifies a defect.

- [ ] **Step 1: Verify no whitespace or uncommitted-plan errors**

Run:

```powershell
git diff --check
git status --short
```

Expected: no whitespace errors. Before final handoff, only intentional implementation changes, if any, are listed.

- [ ] **Step 2: Run the full automatic suite**

Run:

```powershell
dotnet run --project Tests/LLC_BABEL.Tests.csproj
```

Expected: `All tests passed.`

- [ ] **Step 3: Build Debug and Release**

Run:

```powershell
dotnet build LLC_BABEL.slnx
dotnet build LLC_BABEL.slnx -c Release
```

Expected: both builds end with `Build succeeded.` and no compiler warnings introduced by this change.

- [ ] **Step 4: Repeat the live smoke after the final build**

Run:

```powershell
dotnet run --project Tests/LLC_BABEL.Tests.csproj -- --live-cloudfront
```

Expected: both domains return validated selections within the 45-second deadline.

- [ ] **Step 5: Inspect the final diff against the spec**

Run:

```powershell
git diff 8eddfe2..HEAD --stat
rg -n "CloudFront|DoH|回退 DNS|HostMapping" Models ViewModels Views Tests
```

Confirm every acceptance criterion in the source spec maps to code and a test, Cloudflare CFST behavior is unchanged, and no unrelated refactor is present.

If any final verification step fails, stop and return to the numbered task that owns the failed behavior. Add the missing failing test there, make the smallest correction, rerun that task's commands, and use that task's exact commit boundary; do not create a catch-all verification commit.
