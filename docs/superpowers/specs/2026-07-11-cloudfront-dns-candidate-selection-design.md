# CloudFront DNS 候选优选设计

日期：2026-07-11

## 背景

LLC_BABEL 当前从 AWS `ip-ranges.json` 读取所有 `CLOUDFRONT` IPv4 网段，交给 CloudflareSpeedTest 做纯 TCP 延迟测试，再从排序靠前的结果中选出一个 IP，同时验证 `www.limbuscompanyapi.com` 和 `notice.limbuscompanyapi.com`，最后将同一个 IP 写给两个域名。

该策略把“443 端口延迟低”当作“目标 CloudFront 分配可用且业务响应快”的代理指标。实际运行中，低延迟候选可能无法承载目标分配；与此同时，前 20 个候选限制、单 IP 失败后淘汰整个 CIDR，以及跳过低于 200 ms 候选的“特别措施”进一步降低了找到有效地址的概率。全量网段还会展开约一万余个随机 `/24` 样本，成本高且结果不稳定。

## 目标

- 保留用户主动写入 hosts、固定 CloudFront IP 的能力。
- 从目标域名真实 DNS 结果中发现少量、与目标分配相关的候选。
- 按真实 HTTPS 业务响应耗时选择低延迟、稳定的 IPv4 地址。
- `www` 与 `notice` 两个域名独立优选、独立写入、独立回退 DNS。
- 任一 DNS 来源、候选探测或单个业务域名失败时，不影响其他来源、候选或域名。
- 保持现有 Cloudflare 下载测速行为不变。

## 非目标

- 不优化或写入 IPv6 hosts 记录。
- 不搭建中心化优选服务或多运营商远程探针。
- 不修改系统 DNS 配置。
- 不进行大文件下载测速；CloudFront 两个目标主要承载 API 和小型 JSON。
- 不迁移现有测试项目到新的测试框架。

## 已确认的产品决策

- 继续由用户点击“写入 hosts”应用结果，不在测速过程中自动修改系统文件。
- 某个 CloudFront 域名优选失败时，只移除 LLC_BABEL 为该域名管理的旧 hosts 行，让该域名恢复系统 DNS；另一个成功域名照常写入。
- CloudFront 的“快”定义为真实 HTTPS 业务请求总耗时低、失败少且波动小；Cloudflare 继续按资源下载速度衡量。
- 候选来源采用系统 DNS、阿里 DoH 和 DNSPod DoH；AWS CIDR 不再作为候选来源。

## 架构

### 1. DNS 候选来源

新增统一的候选来源抽象，由以下实现提供 IPv4 地址：

- 系统 DNS：使用 .NET DNS API 查询目标域名。
- 阿里 DoH：查询 `https://dns.alidns.com/resolve`，请求 A 记录并接受 `application/dns-json`。
- DNSPod DoH：查询 `https://doh.pub/dns-query`，请求 A 记录并接受 `application/dns-json`。

`CloudFrontDnsCandidateProvider` 并行调用三个来源，将结果按域名合并并去重。每个来源独立超时 3 秒；单个来源失败只记录诊断信息，不使聚合失败。

候选处理规则：

- 仅接受语法有效的公网 IPv4。
- 忽略环回、链路本地、私网、组播、未指定及其他不可路由地址。
- DoH 响应允许包含 A 记录和 CNAME 链；CNAME 最多跟随 5 层，并防止循环。
- 每个域名最多保留 24 个唯一候选。来源按系统 DNS、阿里 DoH、DNSPod DoH 的轮转顺序贡献地址，避免单个来源独占上限。
- 当前 IP 不硬编码，也不从 AWS CIDR 中随机生成。

TLS 证书校验和业务响应校验是候选身份的最终依据。AWS `ip-ranges.json` 从主流程移除，避免远端清单失败、更新延迟或过宽网段成为新的硬依赖。

### 2. 端点定义与 HTTPS 探测

两个域名各自拥有端点定义和响应判定器：

- `notice.limbuscompanyapi.com`：请求 `/`，要求 HTTP 200，正文包含 `latestUpdateDate` 和 `noticeDetailList`。
- `www.limbuscompanyapi.com`：请求 `/`，要求 HTTP 200–499，响应包含 `x-amz-apigw-id`。

`CloudFrontEndpointProbe` 使用候选 IP 建立 TCP 连接，但请求 URI、TLS SNI、证书校验和 HTTP Host 始终使用真实业务域名。不得关闭证书校验，也不得改用 `https://IP/`。

每次计时覆盖 TCP 连接、TLS 握手、请求发送、响应头读取，以及判定所需的小型响应体读取。每次测量使用独立连接，不跨候选复用连接池。

响应使用流式读取。`notice` 判定最多读取 32 KiB，超过上限或在上限内未找到必需字段时视为业务内容不匹配；`www` 只读取响应头，不下载无关正文。

探测返回结构化结果，而不是单个布尔值，至少包含：

- 域名和候选 IP；
- 是否通过业务验证；
- 请求总耗时；
- HTTP 状态码；
- 失败阶段：连接超时、TLS、HTTP 状态、业务内容、取消或其他网络错误；
- 可安全展示的错误摘要。

### 3. 两阶段选择

`CloudFrontEndpointSelector` 对两个域名分别执行以下流程：

1. 第一阶段对该域名的全部候选各做一次资格探测，淘汰未通过 TLS 和业务响应验证的地址。
2. 按第一阶段请求总耗时排序，最多取前 5 个进入第二阶段。
3. 第二阶段对每个入围地址做 3 次新的独立测量；第一阶段结果不计入最终分数。
4. 第二阶段至少 2 次成功的地址才有资格入选。
5. 以成功测量的中位耗时从低到高排序；中位耗时相同时，依次比较最大成功耗时、失败次数和 IP 字符串，保证结果稳定可复现。

全局最多同时运行 6 个 HTTPS 探测。单次探测超时 4 秒；CloudFront 整体流程最长 45 秒。达到整体期限时取消未完成工作，并仅从已经完整通过第二阶段的候选中选择结果；若没有完整结果，该域名回退 DNS。

### 4. 逐域名 hosts 映射

当前 `HostsWriter` 和 `HostsWriteElevator` 以 `(CdnTarget, IP)` 为单位，因此一个分组中的所有域名只能共享 IP。接口改为传递逐域名条目，概念模型为：

```text
HostMapping(TargetTag, Domain, Ip)
```

写入规则：

- Cloudflare 的三个下载域名仍可生成三个相同 IP 的条目。
- CloudFront 的 `www` 和 `notice` 根据各自结果生成不同 IP 的条目。
- elevated helper 的 JSON 请求同步改为逐域名条目，并校验每个域名确实属于其 `CdnTarget`，不允许通过辅助进程写入任意域名。
- `HostsWriter` 仍只替换或删除 LLC_BABEL 管理的标记块，不修改块外内容。
- 写入前先在内存中生成完整新内容，再写入 hosts 同目录的临时文件并刷新到磁盘；随后以同卷原子替换方式应用临时文件，同时生成备份。替换前的任意失败都不得改变原 hosts。
- 目标 hosts 不存在时，只有在至少存在一个可写映射的情况下才以临时文件原子移动创建；无映射时不创建空文件。
- 一个 CloudFront 域名无结果时，新块中不包含该域名，从而清理 LLC_BABEL 的旧映射并恢复 DNS。
- 两个 CloudFront 域名都无结果时，移除整个 CloudFront 标记块。
- 测速本身不写 hosts；只有用户点击写入后才应用上述变化。

### 5. ViewModel 与界面

`MainWindowViewModel` 只负责串联候选发现、选择结果和 UI 状态，不再直接组织 AWS CIDR、CFST CSV 和 CIDR 黑名单逻辑。

界面保持现有主流程，但作以下调整：

- 删除“CloudFront 特别措施”复选框以及低于 200 ms 的过滤规则。
- CloudFront 结果分别显示 `www` 与 `notice` 的 IP 和中位耗时。
- 无结果的域名显示“回退 DNS”。
- 日志汇总每个 DNS 来源取得的候选数、两阶段进度和失败分类；详细错误保留可诊断性，但避免逐次请求产生大量重复日志。
- 保持现有取消操作、进度显示、“开始优选”和“写入 hosts”交互。

## 数据流

```text
系统 DNS ─────┐
阿里 DoH ─────┼─> 按域名合并/去重/过滤
DNSPod DoH ───┘
                     ↓
              第一阶段资格探测
                     ↓
              每域名最快 5 个
                     ↓
              第二阶段各测 3 次
                     ↓
        www 结果             notice 结果
             └──────┬──────────┘
                    ↓
          用户确认后逐域名写 hosts
```

## 错误处理与降级

- DNS 来源失败：记录来源、超时或响应错误，继续使用其他来源。
- 单候选失败：记录失败类别，继续测试其他候选，不再淘汰整个 CIDR。
- 单域名失败：该域名无 hosts 条目并回退 DNS，另一个域名不受影响。
- 两域名都失败：CloudFront 无可写结果；若用户仍执行包含其他目标的 hosts 更新，则移除 LLC_BABEL 管理的旧 CloudFront 块。
- 用户取消：传播 `CancellationToken`，立即停止 DNS 和探测任务，不改变 hosts。
- hosts 写入或提权失败：报告明确错误并保持原 hosts；备份和标记块约束继续生效。

## 测试设计

沿用现有控制台测试项目和手写断言，新增可注入的 DNS 来源与探测接口，避免普通自动测试依赖公网。

需要覆盖：

- 三个 DNS 来源并行聚合、单源失败、全源失败、去重、公网 IPv4 过滤和 24 个上限。
- DoH JSON 的 A 记录、CNAME、空 Answer、非零 Status、格式错误、循环及过深链路。
- HTTPS 响应分类和结构化失败类型。
- 第一阶段淘汰、第二阶段前 5、3 次测量、至少 2 次成功、中位耗时排序和确定性平局规则。
- 单次超时、整体超时和用户取消。
- `HostsWriter` 对不同域名写入不同 IP、仅移除失败域名、移除空 CloudFront 块、保留块外内容和写入前备份。
- elevated helper 的逐域名序列化、目标域名白名单校验及错误回传。
- ViewModel 的两个域名都成功、部分成功、全部失败与取消路径。
- 现有 Cloudflare 参数、结果和 hosts 行保持不变。

真实网络检查作为显式手动冒烟测试，不纳入普通自动测试：查询三个 DNS 来源，对当前候选保留正确 SNI/Host 发起请求，并确认两个域名均能选出业务可用地址。外部服务故障不应使自动测试随机失败。

## 验收标准

- CloudFront 主流程不再读取 AWS IP 清单、不再生成 `cloudfront.txt`，也不再调用 CFST 做 CloudFront TCPing。
- 任意一个 DNS 来源失败时仍能使用其余来源完成优选。
- `www` 和 `notice` 独立选择通过真实业务验证的 IPv4，并显示各自中位耗时。
- CloudFront 流程不超过 45 秒且可随时取消。
- 单域名失败后，下一次用户写入 hosts 会清除该域名旧映射并让其恢复 DNS。
- hosts 标记块外内容不变，写入前生成备份，提权辅助进程拒绝非预期域名。
- 现有 Cloudflare 下载测速和写入结果保持不变。
- 自动测试覆盖候选聚合、筛选排序、异常降级、逐域名 hosts 写入及 ViewModel 编排。

## 实施边界

本变更将移除 CloudFront 主流程对 `AwsIpRangeFetcher`、`Ipv4CidrMatcher`、`CloudFrontCandidateSelector` 和 `CfstRunner.RunCloudFrontAsync` 的依赖。仅在这些类型不再被其他功能或测试使用时删除对应死代码；不借此重构无关的 Cloudflare 流程或界面结构。
