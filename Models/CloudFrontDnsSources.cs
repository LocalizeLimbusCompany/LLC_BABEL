using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LLC_BABEL.Models
{
    public sealed class SystemDnsSource : ICloudFrontDnsSource
    {
        public string Name => "系统 DNS";

        public async Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
            string domain,
            CancellationToken ct = default)
        {
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(domain, ct)
                .ConfigureAwait(false);
            return addresses
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
                .ToArray();
        }
    }

    public sealed class DohJsonDnsSource : ICloudFrontDnsSource
    {
        private const int MaxCnameRedirects = 5;

        private static readonly HttpClient SharedClient = new()
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };

        private readonly Uri _endpoint;
        private readonly HttpClient _client;

        public DohJsonDnsSource(string name, Uri endpoint, HttpClient? client = null)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("DNS 来源名称不能为空。", nameof(name));
            ArgumentNullException.ThrowIfNull(endpoint);
            if (!endpoint.IsAbsoluteUri)
                throw new ArgumentException("DoH 端点必须是绝对 URI。", nameof(endpoint));

            Name = name;
            _endpoint = endpoint;
            _client = client ?? SharedClient;
        }

        public string Name { get; }

        public async Task<IReadOnlyList<IPAddress>> ResolveIpv4Async(
            string domain,
            CancellationToken ct = default)
        {
            string currentName = NormalizeDnsName(domain);
            if (currentName.Length == 0)
                throw new ArgumentException("域名不能为空。", nameof(domain));

            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                currentName,
            };
            int redirects = 0;

            while (true)
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    BuildRequestUri(currentName));
                request.Headers.Accept.Add(
                    new MediaTypeWithQualityHeaderValue("application/dns-json"));

                using HttpResponseMessage response = await _client.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    ct).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                string json = await response.Content.ReadAsStringAsync(ct)
                    .ConfigureAwait(false);
                using JsonDocument document = JsonDocument.Parse(json);
                JsonElement root = document.RootElement;

                if (!root.TryGetProperty("Status", out JsonElement statusElement) ||
                    !statusElement.TryGetInt32(out int status))
                {
                    throw new InvalidOperationException("DoH 响应缺少有效的 DNS Status。");
                }

                if (status != 0)
                    throw new InvalidOperationException($"DoH DNS Status 为 {status}。");

                var addresses = new List<IPAddress>();
                string? cname = null;
                if (root.TryGetProperty("Answer", out JsonElement answerElement) &&
                    answerElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement answer in answerElement.EnumerateArray())
                    {
                        if (!answer.TryGetProperty("type", out JsonElement typeElement) ||
                            !typeElement.TryGetInt32(out int recordType) ||
                            !answer.TryGetProperty("data", out JsonElement dataElement) ||
                            dataElement.ValueKind != JsonValueKind.String)
                        {
                            continue;
                        }

                        string data = dataElement.GetString()?.Trim() ?? string.Empty;
                        if (recordType == 1 &&
                            IPAddress.TryParse(data, out IPAddress? address) &&
                            address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            addresses.Add(address);
                        }
                        else if (recordType == 5 && cname is null)
                        {
                            cname = NormalizeDnsName(data);
                        }
                    }
                }

                if (addresses.Count > 0)
                    return addresses;
                if (string.IsNullOrEmpty(cname))
                    return Array.Empty<IPAddress>();
                if (!visited.Add(cname))
                    throw new InvalidOperationException("DoH CNAME 链包含循环。");

                redirects++;
                if (redirects > MaxCnameRedirects)
                    throw new InvalidOperationException("DoH CNAME 链超过 5 层。");

                currentName = cname;
            }
        }

        private Uri BuildRequestUri(string name)
        {
            var builder = new UriBuilder(_endpoint);
            string existingQuery = builder.Query.TrimStart('?');
            string dnsQuery = $"name={Uri.EscapeDataString(name)}&type=A";
            builder.Query = string.IsNullOrEmpty(existingQuery)
                ? dnsQuery
                : $"{existingQuery}&{dnsQuery}";
            return builder.Uri;
        }

        private static string NormalizeDnsName(string? name) =>
            (name ?? string.Empty).Trim().TrimEnd('.');
    }
}
