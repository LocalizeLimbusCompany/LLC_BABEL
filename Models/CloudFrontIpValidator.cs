using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LLC_BABEL.Models
{
    public sealed class CloudFrontIpValidator
    {
        private static readonly Uri ApiProbeUri = new("https://www.limbuscompanyapi.com/");
        private static readonly Uri NoticeProbeUri = new("https://notice.limbuscompanyapi.com/");

        private readonly TimeSpan _timeout;

        public CloudFrontIpValidator(TimeSpan? timeout = null)
        {
            _timeout = timeout ?? TimeSpan.FromSeconds(6);
        }

        public async Task<bool> IsUsableAsync(CfstResult candidate, CancellationToken ct = default)
        {
            if (!IPAddress.TryParse(candidate.Ip, out IPAddress? ipAddress))
                return false;

            ProbeResponse notice = await ProbeAsync(ipAddress, NoticeProbeUri, ct).ConfigureAwait(false);
            if (!IsNoticeResponseUsable(notice.StatusCode, notice.Body))
                return false;

            ProbeResponse api = await ProbeAsync(ipAddress, ApiProbeUri, ct).ConfigureAwait(false);
            return IsApiGatewayResponseUsable(api.StatusCode, api.HasApiGatewayHeader);
        }

        public static bool IsNoticeResponseUsable(int statusCode, string body) =>
            statusCode == 200
            && body.Contains("latestUpdateDate", StringComparison.Ordinal)
            && body.Contains("noticeDetailList", StringComparison.Ordinal);

        public static bool IsApiGatewayResponseUsable(int statusCode, bool hasApiGatewayHeader) =>
            hasApiGatewayHeader && statusCode is >= 200 and < 500;

        private async Task<ProbeResponse> ProbeAsync(IPAddress ipAddress, Uri uri, CancellationToken ct)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_timeout);

            using var handler = new SocketsHttpHandler
            {
                ConnectTimeout = _timeout,
                PooledConnectionLifetime = TimeSpan.Zero,
                PooledConnectionIdleTimeout = TimeSpan.Zero,
                ConnectCallback = async (context, cancellationToken) =>
                {
                    var socket = new Socket(ipAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        await socket.ConnectAsync(ipAddress, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                },
            };

            using var client = new HttpClient(handler)
            {
                Timeout = _timeout,
            };

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("LLC_BABEL/1.0");

            try
            {
                using HttpResponseMessage response = await client.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeoutCts.Token).ConfigureAwait(false);

                int code = (int)response.StatusCode;
                bool hasApiGatewayHeader = response.Headers.Contains("x-amz-apigw-id");
                string body = string.Empty;

                if (uri == NoticeProbeUri && response.Content.Headers.ContentLength is null or <= 32768)
                {
                    byte[] bytes = await response.Content.ReadAsByteArrayAsync(timeoutCts.Token).ConfigureAwait(false);
                    body = Encoding.UTF8.GetString(bytes);
                }

                return new ProbeResponse(code, hasApiGatewayHeader, body);
            }
            catch (HttpRequestException)
            {
                return ProbeResponse.Failed;
            }
            catch (TaskCanceledException)
            {
                return ProbeResponse.Failed;
            }
            catch (IOException)
            {
                return ProbeResponse.Failed;
            }
            catch (SocketException)
            {
                return ProbeResponse.Failed;
            }
        }

        private readonly record struct ProbeResponse(int StatusCode, bool HasApiGatewayHeader, string Body)
        {
            public static ProbeResponse Failed { get; } = new(0, false, string.Empty);
        }
    }
}
