using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace LLC_BABEL.Models
{
    public static class CloudFrontCandidateSelector
    {
        public const int DefaultMaxCandidates = 20;
        public const double MinimumCandidateLatencyMs = 200d;

        public static async Task<CfstResult?> SelectFirstUsableAsync(
            IEnumerable<CfstResult> candidates,
            Func<CfstResult, CancellationToken, Task<bool>> isUsableAsync,
            int maxCandidates = DefaultMaxCandidates,
            Action<string>? log = null,
            CancellationToken ct = default,
            bool filterLowLatency = false)
        {
            if (maxCandidates <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxCandidates), "候选数量必须大于 0。");

            var failedCidrs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int checkedCount = 0;
            foreach (CfstResult candidate in candidates)
            {
                ct.ThrowIfCancellationRequested();
                if (filterLowLatency && candidate.AvgLatencyMs < MinimumCandidateLatencyMs)
                {
                    log?.Invoke($"跳过低延迟 CloudFront 候选：{candidate.Ip} ({candidate.AvgLatencyMs:F0} ms < {MinimumCandidateLatencyMs:F0} ms)");
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(candidate.SourceCidr) && failedCidrs.Contains(candidate.SourceCidr))
                {
                    log?.Invoke($"跳过同 IP 段 CloudFront 候选：{candidate.Ip} ({candidate.SourceCidr})");
                    continue;
                }

                if (checkedCount >= maxCandidates)
                    break;

                checkedCount++;
                log?.Invoke($"验证 CloudFront 候选 {checkedCount}/{maxCandidates}：{candidate.Ip} ({candidate.AvgLatencyMs:F0} ms)");

                if (await isUsableAsync(candidate, ct).ConfigureAwait(false))
                {
                    log?.Invoke($"CloudFront 候选可用：{candidate.Ip}");
                    return candidate;
                }

                if (!string.IsNullOrWhiteSpace(candidate.SourceCidr))
                    failedCidrs.Add(candidate.SourceCidr);
                log?.Invoke($"CloudFront 候选不可用，跳过：{candidate.Ip}");
            }

            log?.Invoke($"已验证 {checkedCount} 个 CloudFront 候选，未找到业务可用 IP。");
            return null;
        }
    }
}
