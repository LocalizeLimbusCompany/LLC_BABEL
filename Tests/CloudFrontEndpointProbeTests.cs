using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LLC_BABEL.Models;

internal static class CloudFrontEndpointProbeTests
{
    private static readonly IPAddress CandidateIp = IPAddress.Parse("198.51.100.42");

    public static void NoticeAcceptsExpectedBusinessContent()
    {
        CloudFrontProbeFailure failure = CloudFrontEndpointProbe.ValidateResponse(
            CloudFrontEndpoint.Notice,
            statusCode: 200,
            hasApiGatewayHeader: false,
            body: "{\"latestUpdateDate\":\"x\",\"noticeDetailList\":[]}");

        TestAssert.Equal(CloudFrontProbeFailure.None, failure, "notice failure");
    }

    public static void EndpointDefinitionsCannotBeReplaced()
    {
        var endpoints = (IList<CloudFrontEndpoint>)CloudFrontEndpoint.All;
        CloudFrontEndpoint original = endpoints[0];
        bool mutationRejected = false;

        try
        {
            endpoints[0] = CloudFrontEndpoint.Notice;
        }
        catch (NotSupportedException)
        {
            mutationRejected = true;
        }
        finally
        {
            if (!mutationRejected)
                endpoints[0] = original;
        }

        TestAssert.Equal(true, mutationRejected, "endpoint mutation rejected");
        TestAssert.Equal(CloudFrontEndpoint.Api, endpoints[0], "first endpoint");
    }

    public static void NoticeRejectsNonOkStatus()
    {
        CloudFrontProbeFailure failure = CloudFrontEndpointProbe.ValidateResponse(
            CloudFrontEndpoint.Notice,
            statusCode: 400,
            hasApiGatewayHeader: false,
            body: "{\"latestUpdateDate\":\"x\",\"noticeDetailList\":[]}");

        TestAssert.Equal(CloudFrontProbeFailure.HttpStatus, failure, "notice failure");
    }

    public static void NoticeRejectsMissingEitherBusinessMarker()
    {
        CloudFrontProbeFailure missingDate = CloudFrontEndpointProbe.ValidateResponse(
            CloudFrontEndpoint.Notice,
            statusCode: 200,
            hasApiGatewayHeader: false,
            body: "{\"noticeDetailList\":[]}");
        CloudFrontProbeFailure missingList = CloudFrontEndpointProbe.ValidateResponse(
            CloudFrontEndpoint.Notice,
            statusCode: 200,
            hasApiGatewayHeader: false,
            body: "{\"latestUpdateDate\":\"x\"}");

        TestAssert.Equal(CloudFrontProbeFailure.BusinessContent, missingDate, "missing date failure");
        TestAssert.Equal(CloudFrontProbeFailure.BusinessContent, missingList, "missing list failure");
    }

    public static void ApiAcceptsGatewayResponsesThroughStatus499()
    {
        foreach (int statusCode in new[] { 200, 400, 499 })
        {
            CloudFrontProbeFailure failure = CloudFrontEndpointProbe.ValidateResponse(
                CloudFrontEndpoint.Api,
                statusCode,
                hasApiGatewayHeader: true,
                body: string.Empty);

            TestAssert.Equal(CloudFrontProbeFailure.None, failure, $"API {statusCode} failure");
        }
    }

    public static void ApiRejectsStatusOutsideReachableRange()
    {
        foreach (int statusCode in new[] { 199, 500 })
        {
            CloudFrontProbeFailure failure = CloudFrontEndpointProbe.ValidateResponse(
                CloudFrontEndpoint.Api,
                statusCode,
                hasApiGatewayHeader: true,
                body: string.Empty);

            TestAssert.Equal(CloudFrontProbeFailure.HttpStatus, failure, $"API {statusCode} failure");
        }
    }

    public static void ApiRejectsMissingGatewayHeader()
    {
        CloudFrontProbeFailure failure = CloudFrontEndpointProbe.ValidateResponse(
            CloudFrontEndpoint.Api,
            statusCode: 400,
            hasApiGatewayHeader: false,
            body: string.Empty);

        TestAssert.Equal(CloudFrontProbeFailure.BusinessContent, failure, "API failure");
    }

    public static Task RejectsHttpProbeUriBeforeTransport() =>
        AssertEndpointRejectedAsync(
            new CloudFrontEndpoint(
                "www",
                CloudFrontEndpoint.Api.Domain,
                new Uri("http://www.limbuscompanyapi.com/")),
            "HTTP probe URI");

    public static Task RejectsRelativeProbeUriBeforeTransport() =>
        AssertEndpointRejectedAsync(
            new CloudFrontEndpoint(
                "www",
                CloudFrontEndpoint.Api.Domain,
                new Uri("/", UriKind.Relative)),
            "relative probe URI");

    public static Task RejectsHostMismatchBeforeTransport() =>
        AssertEndpointRejectedAsync(
            new CloudFrontEndpoint(
                "www",
                CloudFrontEndpoint.Api.Domain,
                CloudFrontEndpoint.Notice.ProbeUri),
            "host mismatch");

    public static Task RejectsUserInfoBeforeTransport() =>
        AssertEndpointRejectedAsync(
            new CloudFrontEndpoint(
                "www",
                CloudFrontEndpoint.Api.Domain,
                new Uri("https://user:password@www.limbuscompanyapi.com/")),
            "URI user info");

    public static Task RejectsUnsupportedDomainBeforeTransport() =>
        AssertEndpointRejectedAsync(
            new CloudFrontEndpoint(
                "other",
                "example.com",
                new Uri("https://example.com/")),
            "unsupported domain");

    public static async Task ProbePreservesSuccessfulResponseDetails()
    {
        TimeSpan elapsed = TimeSpan.FromMilliseconds(37);
        var transport = new StubTransport((endpoint, ip) =>
        {
            TestAssert.Equal(CloudFrontEndpoint.Api, endpoint, "transport endpoint");
            TestAssert.Equal(CandidateIp, ip, "transport IP");
            return new CloudFrontHttpResponse(400, true, string.Empty, elapsed);
        });
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        CloudFrontProbeResult result = await probe.ProbeAsync(CloudFrontEndpoint.Api, CandidateIp);

        TestAssert.Equal(CloudFrontEndpoint.Api, result.Endpoint, "result endpoint");
        TestAssert.Equal(CandidateIp, result.Ip, "result IP");
        TestAssert.Equal(true, result.Success, "result success");
        TestAssert.Equal(elapsed, result.Elapsed, "result elapsed");
        TestAssert.Equal<int?>(400, result.StatusCode, "result status");
        TestAssert.Equal(CloudFrontProbeFailure.None, result.Failure, "result failure");
        TestAssert.Equal<string?>(null, result.ErrorMessage, "result error");
    }

    public static async Task ProbePreservesValidationFailureDetailsWithoutLeakingBody()
    {
        const string rawBody = "private-response-body";
        TimeSpan elapsed = TimeSpan.FromMilliseconds(19);
        var transport = new StubTransport((_, _) =>
            new CloudFrontHttpResponse(200, false, rawBody, elapsed));
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        CloudFrontProbeResult result = await probe.ProbeAsync(CloudFrontEndpoint.Notice, CandidateIp);

        TestAssert.Equal(CloudFrontEndpoint.Notice, result.Endpoint, "result endpoint");
        TestAssert.Equal(CandidateIp, result.Ip, "result IP");
        TestAssert.Equal(false, result.Success, "result success");
        TestAssert.Equal(elapsed, result.Elapsed, "result elapsed");
        TestAssert.Equal<int?>(200, result.StatusCode, "result status");
        TestAssert.Equal(CloudFrontProbeFailure.BusinessContent, result.Failure, "result failure");
        TestAssert.Equal(false, string.IsNullOrWhiteSpace(result.ErrorMessage), "result error exists");
        TestAssert.DoesNotContain(result.ErrorMessage!, rawBody, "result error body");
    }

    public static async Task TypedTlsTransportFailureReturnsFailedResult()
    {
        var transport = new StubTransport((_, _) =>
            throw new CloudFrontTransportException(
                CloudFrontProbeFailure.Tls,
                "TLS validation failed"));
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        CloudFrontProbeResult result = await probe.ProbeAsync(CloudFrontEndpoint.Api, CandidateIp);

        TestAssert.Equal(false, result.Success, "result success");
        TestAssert.Equal<int?>(null, result.StatusCode, "result status");
        TestAssert.Equal(CloudFrontProbeFailure.Tls, result.Failure, "result failure");
    }

    public static async Task NestedAuthenticationFailureReturnsTlsResult()
    {
        var exception = new HttpRequestException(
            "request failed",
            new IOException("TLS I/O failed", new AuthenticationException("bad certificate")));
        var transport = new StubTransport((_, _) => throw exception);
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        CloudFrontProbeResult result = await probe.ProbeAsync(CloudFrontEndpoint.Api, CandidateIp);

        TestAssert.Equal(false, result.Success, "result success");
        TestAssert.Equal(CloudFrontProbeFailure.Tls, result.Failure, "result failure");
    }

    public static async Task NestedSocketFailureReturnsConnectionResult()
    {
        var exception = new HttpRequestException(
            "request failed",
            new IOException("socket I/O failed", new SocketException((int)SocketError.ConnectionRefused)));
        var transport = new StubTransport((_, _) => throw exception);
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        CloudFrontProbeResult result = await probe.ProbeAsync(CloudFrontEndpoint.Api, CandidateIp);

        TestAssert.Equal(false, result.Success, "result success");
        TestAssert.Equal(CloudFrontProbeFailure.Connection, result.Failure, "result failure");
    }

    public static async Task OtherHttpAndIoFailuresReturnNetworkResults()
    {
        foreach (Exception exception in new Exception[]
        {
            new HttpRequestException("request failed"),
            new IOException("response stream failed"),
        })
        {
            var transport = new StubTransport((_, _) => throw exception);
            var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

            CloudFrontProbeResult result = await probe.ProbeAsync(CloudFrontEndpoint.Api, CandidateIp);

            TestAssert.Equal(false, result.Success, $"{exception.GetType().Name} success");
            TestAssert.Equal(
                CloudFrontProbeFailure.Network,
                result.Failure,
                $"{exception.GetType().Name} failure");
        }
    }

    public static async Task AggregateFailureUsesTlsPriorityAcrossAllBranches()
    {
        var exception = new AggregateException(
            new HttpRequestException(
                "first branch",
                new SocketException((int)SocketError.ConnectionRefused)),
            new IOException(
                "second branch",
                new AuthenticationException("certificate rejected")));

        CloudFrontProbeFailure failure = await ProbeFailureAsync(exception);

        TestAssert.Equal(CloudFrontProbeFailure.Tls, failure, "aggregate failure");
    }

    public static async Task AggregateFailureFindsSocketInNonFirstBranch()
    {
        var exception = new AggregateException(
            new InvalidOperationException("first branch"),
            new IOException(
                "second branch",
                new SocketException((int)SocketError.ConnectionRefused)));

        CloudFrontProbeFailure failure = await ProbeFailureAsync(exception);

        TestAssert.Equal(CloudFrontProbeFailure.Connection, failure, "aggregate failure");
    }

    public static async Task AggregateFailureFindsNetworkInNonFirstBranch()
    {
        var exception = new AggregateException(
            new InvalidOperationException("first branch"),
            new HttpRequestException("second branch"));

        CloudFrontProbeFailure failure = await ProbeFailureAsync(exception);

        TestAssert.Equal(CloudFrontProbeFailure.Network, failure, "aggregate failure");
    }

    public static async Task TransportFailuresUseFixedSafeErrorSummaries()
    {
        const string rawMessage = "secret transport detail\r\ninjected line";
        var cases = new[]
        {
            (
                Exception: (Exception)new CloudFrontTransportException(
                    CloudFrontProbeFailure.Tls,
                    rawMessage),
                Failure: CloudFrontProbeFailure.Tls,
                Summary: "TLS negotiation or certificate validation failed."),
            (
                Exception: (Exception)new HttpRequestException(
                    rawMessage,
                    new SocketException((int)SocketError.ConnectionRefused)),
                Failure: CloudFrontProbeFailure.Connection,
                Summary: "Connection to the endpoint failed."),
            (
                Exception: (Exception)new HttpRequestException(rawMessage),
                Failure: CloudFrontProbeFailure.Network,
                Summary: "The endpoint probe failed due to a network error."),
        };

        foreach (var item in cases)
        {
            CloudFrontProbeResult result = await ProbeResultAsync(item.Exception);

            TestAssert.Equal(item.Failure, result.Failure, $"{item.Failure} failure");
            TestAssert.Equal(item.Summary, result.ErrorMessage, $"{item.Failure} summary");
            TestAssert.DoesNotContain(result.ErrorMessage!, "secret", $"{item.Failure} raw detail");
            TestAssert.DoesNotContain(result.ErrorMessage!, "\r", $"{item.Failure} carriage return");
            TestAssert.DoesNotContain(result.ErrorMessage!, "\n", $"{item.Failure} newline");
        }
    }

    public static async Task CallerCancellationIsRethrown()
    {
        using var callerCts = new CancellationTokenSource();
        callerCts.Cancel();
        var transport = new StubTransport((_, _) =>
            new CloudFrontHttpResponse(200, true, string.Empty, TimeSpan.Zero));
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        await TestAssert.ThrowsAsync<OperationCanceledException>(
            () => probe.ProbeAsync(CloudFrontEndpoint.Api, CandidateIp, callerCts.Token),
            "caller cancellation");
    }

    public static async Task InternalTimeoutReturnsTimeoutResult()
    {
        var transport = new StubTransport(async (_, _, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new InvalidOperationException("unreachable");
        });
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromMilliseconds(20));

        CloudFrontProbeResult result = await probe.ProbeAsync(CloudFrontEndpoint.Api, CandidateIp);

        TestAssert.Equal(false, result.Success, "result success");
        TestAssert.Equal<int?>(null, result.StatusCode, "result status");
        TestAssert.Equal(CloudFrontProbeFailure.Timeout, result.Failure, "result failure");
    }

    public static async Task DeadlineSignalDoesNotOverwriteTypedTransportFailure()
    {
        foreach (CloudFrontProbeFailure expected in new[]
        {
            CloudFrontProbeFailure.Tls,
            CloudFrontProbeFailure.Connection,
            CloudFrontProbeFailure.Network,
        })
        {
            var transport = new StubTransport(async (_, _, ct) =>
            {
                var canceled = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                using CancellationTokenRegistration registration = ct.Register(
                    () => canceled.TrySetResult(true));
                await canceled.Task;
                throw new CloudFrontTransportException(expected, "raw transport failure");
            });
            var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromMilliseconds(10));

            CloudFrontProbeResult result = await probe.ProbeAsync(
                CloudFrontEndpoint.Api,
                CandidateIp);

            TestAssert.Equal(expected, result.Failure, $"{expected} failure");
        }
    }

    public static async Task TransportCancellationBeforeDeadlineReturnsCanceledResult()
    {
        var transport = new StubTransport((_, _) => throw new OperationCanceledException());
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        CloudFrontProbeResult result = await probe.ProbeAsync(
            CloudFrontEndpoint.Api,
            CandidateIp);

        TestAssert.Equal(false, result.Success, "result success");
        TestAssert.Equal(CloudFrontProbeFailure.Canceled, result.Failure, "result failure");
    }

    public static async Task OversizedNoticeBodyIsLimitedAndRejected()
    {
        const string markers = "{\"latestUpdateDate\":\"x\",\"noticeDetailList\":[]}";
        byte[] bytes = Encoding.UTF8.GetBytes(markers + new string('x', 40 * 1024));
        await using var stream = new SegmentedReadStream(bytes, maxSegmentBytes: 17);

        string body = await PinnedCloudFrontHttpTransport.ReadNoticeBodyAsync(
            stream,
            CancellationToken.None);
        CloudFrontProbeFailure failure = CloudFrontEndpointProbe.ValidateResponse(
            CloudFrontEndpoint.Notice,
            statusCode: 200,
            hasApiGatewayHeader: false,
            body);

        TestAssert.Equal(32 * 1024 + 1, Encoding.UTF8.GetByteCount(body), "read byte count");
        TestAssert.Equal(32 * 1024 + 1L, stream.Position, "stream position");
        TestAssert.Equal(CloudFrontProbeFailure.BusinessContent, failure, "notice failure");
    }

    public static async Task ExactSizeNoticeBodyIsAcceptedAcrossSegmentedReads()
    {
        const string markers = "{\"latestUpdateDate\":\"x\",\"noticeDetailList\":[]}";
        int markerBytes = Encoding.UTF8.GetByteCount(markers);
        byte[] bytes = Encoding.UTF8.GetBytes(
            markers + new string('x', 32 * 1024 - markerBytes));
        await using var stream = new SegmentedReadStream(bytes, maxSegmentBytes: 13);

        string body = await PinnedCloudFrontHttpTransport.ReadNoticeBodyAsync(
            stream,
            CancellationToken.None);
        CloudFrontProbeFailure failure = CloudFrontEndpointProbe.ValidateResponse(
            CloudFrontEndpoint.Notice,
            statusCode: 200,
            hasApiGatewayHeader: false,
            body);

        TestAssert.Equal(32 * 1024, Encoding.UTF8.GetByteCount(body), "read byte count");
        TestAssert.Equal(32 * 1024L, stream.Position, "stream position");
        TestAssert.Equal(CloudFrontProbeFailure.None, failure, "notice failure");
    }

    public static async Task ApiResponseBodyIsNotRead()
    {
        using var content = new TrackingHttpContent();

        string body = await PinnedCloudFrontHttpTransport.ReadRequiredBodyAsync(
            CloudFrontEndpoint.Api,
            statusCode: 200,
            content,
            CancellationToken.None);

        TestAssert.Equal(string.Empty, body, "API body");
        TestAssert.Equal(false, content.WasRead, "API content read");
    }

    public static async Task NoticeNonOkStatusDoesNotReadResponseBody()
    {
        using var content = new TrackingHttpContent();
        string body = await PinnedCloudFrontHttpTransport.ReadRequiredBodyAsync(
            CloudFrontEndpoint.Notice,
            statusCode: 503,
            content,
            CancellationToken.None);
        var transport = new StubTransport((_, _) =>
            new CloudFrontHttpResponse(503, false, body, TimeSpan.FromMilliseconds(8)));
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        CloudFrontProbeResult result = await probe.ProbeAsync(
            CloudFrontEndpoint.Notice,
            CandidateIp);

        TestAssert.Equal(false, content.WasRead, "notice content read");
        TestAssert.Equal<int?>(503, result.StatusCode, "notice status");
        TestAssert.Equal(CloudFrontProbeFailure.HttpStatus, result.Failure, "notice failure");
    }

    public static void PinnedTransportUsesSafeHandlerConfiguration()
    {
        using SocketsHttpHandler handler =
            PinnedCloudFrontHttpTransport.CreateHandler(CandidateIp);

        TestAssert.Equal(false, handler.UseProxy, "proxy enabled");
        TestAssert.Equal(false, handler.AllowAutoRedirect, "automatic redirects");
        TestAssert.Equal(false, handler.ConnectCallback is null, "connect callback missing");
        TestAssert.Equal<RemoteCertificateValidationCallback?>(
            null,
            handler.SslOptions.RemoteCertificateValidationCallback,
            "certificate validation callback");
    }

    private static async Task AssertEndpointRejectedAsync(
        CloudFrontEndpoint endpoint,
        string name)
    {
        bool transportCalled = false;
        var transport = new StubTransport((_, _) =>
        {
            transportCalled = true;
            return new CloudFrontHttpResponse(400, true, string.Empty, TimeSpan.Zero);
        });
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));

        await TestAssert.ThrowsAsync<ArgumentException>(
            () => probe.ProbeAsync(endpoint, CandidateIp),
            name);
        TestAssert.Equal(false, transportCalled, $"{name} transport called");
    }

    private static async Task<CloudFrontProbeFailure> ProbeFailureAsync(Exception exception)
    {
        CloudFrontProbeResult result = await ProbeResultAsync(exception);
        return result.Failure;
    }

    private static async Task<CloudFrontProbeResult> ProbeResultAsync(Exception exception)
    {
        var transport = new StubTransport((_, _) => throw exception);
        var probe = new CloudFrontEndpointProbe(transport, TimeSpan.FromSeconds(1));
        return await probe.ProbeAsync(
            CloudFrontEndpoint.Api,
            CandidateIp);
    }

    private sealed class StubTransport : ICloudFrontHttpTransport
    {
        private readonly Func<CloudFrontEndpoint, IPAddress, CancellationToken,
            Task<CloudFrontHttpResponse>> _send;

        public StubTransport(
            Func<CloudFrontEndpoint, IPAddress, CloudFrontHttpResponse> send)
            : this((endpoint, ip, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult(send(endpoint, ip));
            })
        {
        }

        public StubTransport(
            Func<CloudFrontEndpoint, IPAddress, CancellationToken,
                Task<CloudFrontHttpResponse>> send) =>
            _send = send;

        public Task<CloudFrontHttpResponse> SendAsync(
            CloudFrontEndpoint endpoint,
            IPAddress ip,
            TimeSpan timeout,
            CancellationToken ct) =>
            _send(endpoint, ip, ct);
    }

    private sealed class TrackingHttpContent : HttpContent
    {
        public bool WasRead { get; private set; }

        protected override Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context)
        {
            WasRead = true;
            throw new InvalidOperationException("API response content must not be read.");
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return true;
        }
    }

    private sealed class SegmentedReadStream : MemoryStream
    {
        private readonly int _maxSegmentBytes;

        public SegmentedReadStream(byte[] buffer, int maxSegmentBytes)
            : base(buffer) =>
            _maxSegmentBytes = maxSegmentBytes;

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default) =>
            base.ReadAsync(
                buffer[..Math.Min(buffer.Length, _maxSegmentBytes)],
                cancellationToken);
    }
}
