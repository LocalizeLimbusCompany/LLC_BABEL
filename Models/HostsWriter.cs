using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LLC_BABEL.Models
{
    /// <summary>
    /// 负责把优选出的 IP 写入系统 hosts 文件。
    /// 以 # START-OF-LLC-BABEL-{Tag} / # END-OF-LLC-BABEL-{Tag} 作为标记块，
    /// 已存在则整块替换，不存在则追加；写入前自动备份。
    /// </summary>
    public sealed class HostsWriter
    {
        private static readonly CdnTarget[] ManagedTargets =
        {
            CdnTarget.Cloudflare,
            CdnTarget.CloudFront,
        };

        private readonly string _hostsPath;

        public HostsWriter(string? hostsPath = null)
        {
            _hostsPath = hostsPath ?? DefaultHostsPath();
        }

        public string HostsPath => _hostsPath;

        public string BackupPath => GetBackupPath(_hostsPath);

        public static string DefaultHostsPath()
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            return Path.Combine(sys, "drivers", "etc", "hosts");
        }

        /// <summary>
        /// 把若干 (CdnTarget, IP) 块更新进 hosts。返回备份文件路径。
        /// </summary>
        public async Task<string> UpdateAsync(
            IReadOnlyList<(CdnTarget Target, string Ip)> blocks,
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            var blockByTag = blocks
                .Where(block => !string.IsNullOrWhiteSpace(block.Ip))
                .GroupBy(block => block.Target.Tag, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);

            if (!File.Exists(_hostsPath))
            {
                if (blockByTag.Count == 0)
                {
                    log?.Invoke("没有可写入的 hosts 结果，跳过更新。");
                    return string.Empty;
                }

                log?.Invoke($"hosts 不存在，将新建：{_hostsPath}");
                await File.WriteAllTextAsync(_hostsPath, string.Empty, ct).ConfigureAwait(false);
            }

            string[] lines = await File.ReadAllLinesAsync(_hostsPath, ct).ConfigureAwait(false);
            var working = lines.ToList();

            if (blockByTag.Count == 0 && !ManagedTargets.Any(target => ContainsBlock(working, target)))
            {
                log?.Invoke("没有可写入的 hosts 结果，跳过更新。");
                return string.Empty;
            }

            // 备份
            string backup = BackupPath;
            File.Copy(_hostsPath, backup, overwrite: true);
            log?.Invoke($"已备份 hosts 到：{backup}");

            foreach (CdnTarget target in ManagedTargets)
            {
                if (blockByTag.TryGetValue(target.Tag, out var block))
                {
                    string ip = block.Ip.Trim();
                    var blockLines = BuildBlock(target, ip);
                    ReplaceOrAppendBlock(working, target.StartMarker, target.EndMarker, blockLines, log);
                    log?.Invoke($"[{target.Name}] 使用 IP {ip}");
                    continue;
                }

                RemoveBlock(working, target.StartMarker, target.EndMarker, log);
                log?.Invoke($"[{target.Name}] 未检测到可用 IP，已移除对应 hosts 标记块。");
            }

            await File.WriteAllLinesAsync(_hostsPath, working, ct).ConfigureAwait(false);
            log?.Invoke($"hosts 已更新：{_hostsPath}");
            return backup;
        }

        /// <summary>
        /// 从上次写入前生成的备份文件还原 hosts。返回备份文件路径。
        /// </summary>
        public async Task<string> RestoreBackupAsync(
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            string backup = BackupPath;
            if (!File.Exists(backup))
                throw new FileNotFoundException($"找不到 hosts 备份文件：{backup}", backup);

            await using FileStream source = new(backup, FileMode.Open, FileAccess.Read, FileShare.Read);
            await using FileStream target = new(_hostsPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await source.CopyToAsync(target, ct).ConfigureAwait(false);

            log?.Invoke($"已从备份还原 hosts：{backup}");
            log?.Invoke($"hosts 已还原：{_hostsPath}");
            return backup;
        }

        private static string GetBackupPath(string hostsPath) => hostsPath + ".llcbabel.bak";

        private static List<string> BuildBlock(CdnTarget target, string ip)
        {
            var block = new List<string> { target.StartMarker };
            foreach (var domain in target.Domains)
                block.Add($"{ip}\t{domain}");
            block.Add(target.EndMarker);
            return block;
        }

        private static bool ContainsBlock(List<string> lines, CdnTarget target) =>
            lines.Any(line => line.Trim() == target.StartMarker);

        /// <summary>
        /// 在行列表中查找标记块：找到则整块替换，否则追加到末尾。
        /// </summary>
        private static void ReplaceOrAppendBlock(
            List<string> lines, string startMarker, string endMarker,
            List<string> newBlock, Action<string>? log)
        {
            int start = lines.FindIndex(l => l.Trim() == startMarker);

            if (start >= 0)
            {
                int end = lines.FindIndex(start, l => l.Trim() == endMarker);
                if (end >= start)
                {
                    // 移除旧块 [start, end]
                    lines.RemoveRange(start, end - start + 1);
                    lines.InsertRange(start, newBlock);
                    log?.Invoke($"已替换已有标记块 {startMarker}");
                    return;
                }

                // 有起始无结束：视为损坏，从 start 截到末尾后重建。
                lines.RemoveRange(start, lines.Count - start);
                lines.AddRange(newBlock);
                log?.Invoke($"标记块 {startMarker} 缺少结束标记，已修复重建。");
                return;
            }

            // 追加前确保与上文有空行分隔。
            if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
                lines.Add(string.Empty);
            lines.AddRange(newBlock);
            log?.Invoke($"已追加新标记块 {startMarker}");
        }

        private static void RemoveBlock(
            List<string> lines, string startMarker, string endMarker,
            Action<string>? log)
        {
            while (true)
            {
                int start = lines.FindIndex(l => l.Trim() == startMarker);
                if (start < 0)
                    return;

                int end = lines.FindIndex(start, l => l.Trim() == endMarker);
                int count = end >= start ? end - start + 1 : lines.Count - start;
                lines.RemoveRange(start, count);
                log?.Invoke(end >= start
                    ? $"已移除标记块 {startMarker}"
                    : $"标记块 {startMarker} 缺少结束标记，已从起始标记清理到文件末尾。");
            }
        }
    }
}
