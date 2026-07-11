using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LLC_BABEL.Models
{
    public sealed class HostsWriteElevationCanceledException : OperationCanceledException
    {
        public HostsWriteElevationCanceledException()
            : base("用户取消了管理员授权。")
        {
        }
    }

    /// <summary>
    /// Runs the hosts write directly when possible, or starts this app elevated for that write only.
    /// </summary>
    public sealed class HostsWriteElevator : IHostsWriteService
    {
        private const string HelperCommand = "--llc-babel-write-hosts";
        private const int ErrorCancelled = 1223;
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
        };

        private readonly HostsWriter _hostsWriter;

        public HostsWriteElevator(HostsWriter hostsWriter)
        {
            _hostsWriter = hostsWriter;
        }

        public static bool IsHelperInvocation(string[] args) =>
            args.Length == 2 && string.Equals(args[0], HelperCommand, StringComparison.Ordinal);

        public static async Task<int> RunHelperAsync(string[] args)
        {
            if (!IsHelperInvocation(args))
                return 2;

            string requestPath = args[1];
            var logs = new List<string>();

            try
            {
                EnsureRequestPathIsInAppTemp(requestPath);
                string resultPath = GetResultPath(requestPath);

                string json = await File.ReadAllTextAsync(requestPath).ConfigureAwait(false);
                HostsOperationRequest request = JsonSerializer.Deserialize<HostsOperationRequest>(json, JsonOptions)
                    ?? throw new InvalidOperationException("写入请求为空。");

                string backup = request.Operation switch
                {
                    HostsOperation.Update => await RunUpdateAsync(request, logs).ConfigureAwait(false),
                    HostsOperation.Restore => await new HostsWriter()
                        .RestoreBackupAsync(logs.Add, CancellationToken.None)
                        .ConfigureAwait(false),
                    _ => throw new InvalidOperationException("未知 hosts 操作。"),
                };

                await WriteResultAsync(resultPath, new HostsWriteResult
                {
                    Success = true,
                    BackupPath = backup,
                    Logs = logs,
                }).ConfigureAwait(false);

                return 0;
            }
            catch (Exception ex)
            {
                logs.Add($"写入失败：{ex.Message}");

                try
                {
                    if (IsRequestPathInAppTemp(requestPath))
                    {
                        await WriteResultAsync(GetResultPath(requestPath), new HostsWriteResult
                        {
                            Success = false,
                            ErrorMessage = ex.Message,
                            Logs = logs,
                        }).ConfigureAwait(false);
                    }
                }
                catch
                {
                    // There is no UI in helper mode; keep the original failure as the exit code.
                }

                return 1;
            }
        }

        public async Task<string> UpdateAsync(
            IReadOnlyList<HostMapping> mappings,
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            IReadOnlyList<HostMapping> normalized = HostsWriter.NormalizeMappings(mappings);

            if (!ShouldElevate())
                return await _hostsWriter.UpdateAsync(normalized, log, ct).ConfigureAwait(false);

            log?.Invoke("写入系统 hosts 需要管理员权限，正在请求授权…");
            var request = new HostsOperationRequest
            {
                Operation = HostsOperation.Update,
                Blocks = normalized
                    .Select(ToEntry)
                    .ToList(),
            };
            return await RunElevatedAsync(request, log, ct).ConfigureAwait(false);
        }

        // Task 5 -> Task 6 source-compatibility bridge for the existing ViewModel caller.
        public Task<string> UpdateAsync(
            IReadOnlyList<(CdnTarget Target, string Ip)> blocks,
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(blocks);

            var mappings = new List<HostMapping>();
            foreach ((CdnTarget target, string ip) in blocks)
            {
                CdnTarget managedTarget = HostsWriter.ResolveManagedTarget(target);
                foreach (string domain in managedTarget.Domains)
                    mappings.Add(new HostMapping(managedTarget, domain, ip));
            }

            return UpdateAsync(mappings, log, ct);
        }

        public async Task<string> RestoreBackupAsync(
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            if (!ShouldElevate())
                return await _hostsWriter.RestoreBackupAsync(log, ct).ConfigureAwait(false);

            log?.Invoke("还原系统 hosts 需要管理员权限，正在请求授权…");
            var request = new HostsOperationRequest
            {
                Operation = HostsOperation.Restore,
            };
            return await RunElevatedAsync(request, log, ct).ConfigureAwait(false);
        }

        private bool ShouldElevate()
        {
            return OperatingSystem.IsWindows()
                && IsDefaultSystemHostsPath(_hostsWriter.HostsPath)
                && !IsCurrentProcessElevated();
        }

        private static bool IsDefaultSystemHostsPath(string hostsPath)
        {
            string fullHostsPath = Path.GetFullPath(hostsPath);
            string fullDefaultPath = Path.GetFullPath(HostsWriter.DefaultHostsPath());
            return string.Equals(fullHostsPath, fullDefaultPath, StringComparison.OrdinalIgnoreCase);
        }

        [SupportedOSPlatform("windows")]
        private static bool IsCurrentProcessElevated()
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }

        private static async Task<string> RunElevatedAsync(
            HostsOperationRequest request,
            Action<string>? log,
            CancellationToken ct)
        {
            Directory.CreateDirectory(GetRequestDirectory());

            string requestPath = Path.Combine(GetRequestDirectory(), $"{Guid.NewGuid():N}.json");
            string resultPath = GetResultPath(requestPath);

            try
            {
                await File.WriteAllTextAsync(
                    requestPath,
                    JsonSerializer.Serialize(request, JsonOptions),
                    Encoding.UTF8,
                    ct).ConfigureAwait(false);

                using Process process = StartElevatedHelper(requestPath);
                await process.WaitForExitAsync(ct).ConfigureAwait(false);

                if (!File.Exists(resultPath))
                    throw new InvalidOperationException("管理员写入进程没有返回结果。");

                string resultJson = await File.ReadAllTextAsync(resultPath, ct).ConfigureAwait(false);
                HostsWriteResult result = JsonSerializer.Deserialize<HostsWriteResult>(resultJson, JsonOptions)
                    ?? throw new InvalidOperationException("管理员写入结果为空。");

                foreach (string message in result.Logs)
                    log?.Invoke(message);

                if (!result.Success)
                    throw new InvalidOperationException(result.ErrorMessage ?? "管理员写入 hosts 失败。");

                log?.Invoke("管理员 hosts 操作已完成。");
                return result.BackupPath ?? string.Empty;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                throw new HostsWriteElevationCanceledException();
            }
            finally
            {
                TryDelete(requestPath);
                TryDelete(resultPath);
            }
        }

        private static Process StartElevatedHelper(string requestPath)
        {
            string executablePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("无法定位当前程序路径。");

            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = $"{QuoteArgument(HelperCommand)} {QuoteArgument(requestPath)}",
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory,
                WindowStyle = ProcessWindowStyle.Hidden,
            };

            return Process.Start(startInfo)
                ?? throw new InvalidOperationException("无法启动管理员写入进程。");
        }

        internal static HostsWriteEntry ToEntry(HostMapping mapping)
        {
            HostMapping normalized = HostsWriter.NormalizeMapping(mapping);
            return new HostsWriteEntry
            {
                Tag = normalized.Target.Tag,
                Domain = normalized.Domain,
                Ip = normalized.Ip,
            };
        }

        internal static HostMapping FromEntry(HostsWriteEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);

            CdnTarget target = HostsWriter.ResolveManagedTarget(entry.Tag);
            return HostsWriter.NormalizeMapping(new HostMapping(target, entry.Domain, entry.Ip));
        }

        private static string GetRequestDirectory() =>
            Path.Combine(Path.GetTempPath(), "LLC_BABEL", "hosts-write-requests");

        private static async Task<string> RunUpdateAsync(
            HostsOperationRequest request,
            List<string> logs)
        {
            var mappings = request.Blocks.Select(FromEntry).ToList();
            return await new HostsWriter()
                .UpdateAsync(mappings, logs.Add, CancellationToken.None)
                .ConfigureAwait(false);
        }

        private static string GetResultPath(string requestPath) => requestPath + ".result.json";

        private static void EnsureRequestPathIsInAppTemp(string requestPath)
        {
            if (IsRequestPathInAppTemp(requestPath))
                return;

            throw new InvalidOperationException("写入请求路径无效。");
        }

        private static bool IsRequestPathInAppTemp(string requestPath)
        {
            string fullRequestPath = Path.GetFullPath(requestPath);
            string fullRequestDirectory = Path.GetFullPath(GetRequestDirectory());

            if (!fullRequestDirectory.EndsWith(Path.DirectorySeparatorChar))
                fullRequestDirectory += Path.DirectorySeparatorChar;

            return fullRequestPath.StartsWith(fullRequestDirectory, StringComparison.OrdinalIgnoreCase);
        }

        private static async Task WriteResultAsync(string resultPath, HostsWriteResult result)
        {
            await File.WriteAllTextAsync(
                resultPath,
                JsonSerializer.Serialize(result, JsonOptions),
                Encoding.UTF8).ConfigureAwait(false);
        }

        private static string QuoteArgument(string value)
        {
            if (value.Length == 0)
                return "\"\"";

            var builder = new StringBuilder(value.Length + 2);
            builder.Append('"');

            int backslashCount = 0;
            foreach (char c in value)
            {
                if (c == '\\')
                {
                    backslashCount++;
                    continue;
                }

                if (c == '"')
                {
                    builder.Append('\\', backslashCount * 2 + 1);
                    builder.Append(c);
                    backslashCount = 0;
                    continue;
                }

                builder.Append('\\', backslashCount);
                builder.Append(c);
                backslashCount = 0;
            }

            builder.Append('\\', backslashCount * 2);
            builder.Append('"');
            return builder.ToString();
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best-effort cleanup of temporary request/result files.
            }
        }

        private enum HostsOperation
        {
            Update,
            Restore,
        }

        private sealed class HostsOperationRequest
        {
            public HostsOperation Operation { get; set; }
            public List<HostsWriteEntry> Blocks { get; set; } = new();
        }

        private sealed class HostsWriteResult
        {
            public bool Success { get; set; }
            public string? BackupPath { get; set; }
            public string? ErrorMessage { get; set; }
            public List<string> Logs { get; set; } = new();
        }
    }

    internal sealed class HostsWriteEntry
    {
        public string Tag { get; set; } = string.Empty;

        public string Domain { get; set; } = string.Empty;

        public string Ip { get; set; } = string.Empty;
    }
}
