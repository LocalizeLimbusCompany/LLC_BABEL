namespace LLC_BABEL.Models
{
    /// <summary>
    /// 一个 CDN 分组：固定的域名集合 + hosts 文件里的标记块名。
    /// </summary>
    public sealed class CdnTarget
    {
        /// <summary>分组显示名（CF / AMAZON）。</summary>
        public required string Name { get; init; }

        /// <summary>hosts 标记块标识，对应 # START-OF-LLC-BABEL-{Tag} / # END-OF-LLC-BABEL-{Tag}。</summary>
        public required string Tag { get; init; }

        /// <summary>该分组下固定的域名列表。</summary>
        public required string[] Domains { get; init; }

        public string StartMarker => $"# START-OF-LLC-BABEL-{Tag}";
        public string EndMarker => $"# END-OF-LLC-BABEL-{Tag}";

        /// <summary>Cloudflare：下载类 CDN，三个域名。</summary>
        public static readonly CdnTarget Cloudflare = new()
        {
            Name = "Cloudflare",
            Tag = "CF",
            Domains = new[]
            {
                "download.limbuscompanycdn.org",
                "downloadcommon.limbuscompanycdn.org",
                "downloadfmod.limbuscompanycdn.org",
            },
        };

        /// <summary>CloudFront（Amazon）：API 类，两个域名。</summary>
        public static readonly CdnTarget CloudFront = new()
        {
            Name = "CloudFront",
            Tag = "AMAZON",
            Domains = new[]
            {
                "www.limbuscompanyapi.com",
                "notice.limbuscompanyapi.com",
            },
        };
    }
}
