using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LLC_BABEL.Models
{
    /// <summary>
    /// 从 AWS 官方 ip-ranges.json 拉取并过滤出 CLOUDFRONT 服务的 IPv4 段。
    /// </summary>
    public static class AwsIpRangeFetcher
    {
        private const string IpRangesUrl = "https://ip-ranges.amazonaws.com/ip-ranges.json";

        /// <summary>
        /// 返回 CLOUDFRONT 的 IPv4 CIDR 段列表（去重）。
        /// </summary>
        public static async Task<List<string>> FetchCloudFrontIpv4Async(
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            log?.Invoke($"正在从 AWS 拉取 IP 段清单：{IpRangesUrl}");

            string json = await http.GetStringAsync(IpRangesUrl, ct).ConfigureAwait(false);

            using var doc = JsonDocument.Parse(json);
            var prefixes = doc.RootElement.GetProperty("prefixes");

            // 用 HashSet 去重：同一 CIDR 可能在多个 region 下重复出现。
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();

            foreach (var item in prefixes.EnumerateArray())
            {
                if (!item.TryGetProperty("service", out var service))
                    continue;
                if (!string.Equals(service.GetString(), "CLOUDFRONT", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!item.TryGetProperty("ip_prefix", out var prefix))
                    continue;

                string? cidr = prefix.GetString();
                if (!string.IsNullOrWhiteSpace(cidr) && seen.Add(cidr))
                    result.Add(cidr);
            }

            log?.Invoke($"已过滤出 CLOUDFRONT 的 IPv4 段 {result.Count} 个。");
            return result;
        }
    }
}
