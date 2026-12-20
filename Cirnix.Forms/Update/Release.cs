using System;
using System.Collections.Generic;
using System.Threading;
using Cirnix.Global;
using Newtonsoft.Json;

namespace Cirnix.Forms.Update
{
    public sealed class Release
    {
        private sealed class CachedVersion
        {
            public readonly string Tag;
            public readonly AppVersion Version;

            public CachedVersion(string tag, AppVersion version)
            {
                Tag = tag;
                Version = version;
            }
        }

        private CachedVersion _cachedVersion;

        public string url { get; set; }
        public string html_url { get; set; }
        public string assets_url { get; set; }
        public string upload_url { get; set; }
        public string tarball_url { get; set; }
        public string zipball_url { get; set; }
        public long id { get; set; }
        public string node_id { get; set; }
        public string tag_name { get; set; }
        public string target_commitish { get; set; }
        public string name { get; set; }
        public string body { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public DateTime? created_at { get; set; }
        public DateTime? published_at { get; set; }
        public Author author { get; set; }

        [JsonIgnore]
        public AppVersion ParsedVersion
        {
            get
            {
                string tag = tag_name;
                CachedVersion cached = Volatile.Read(ref _cachedVersion);
                if (cached != null && string.Equals(cached.Tag, tag, StringComparison.Ordinal))
                    return cached.Version;

                AppVersion.TryParse(tag, out AppVersion parsed);
                Volatile.Write(ref _cachedVersion, new CachedVersion(tag, parsed));
                return parsed;
            }
        }

        public Asset FindExecutableAsset()
        {
            if (assets == null) return null;
            for (int i = 0; i < assets.Count; i++)
            {
                Asset asset = assets[i];
                if (asset != null
                    && string.Equals(asset.name, "Cirnix.exe", StringComparison.OrdinalIgnoreCase))
                {
                    return asset;
                }
            }
            return null;
        }

        public Asset FindChecksumAsset()
        {
            if (assets == null) return null;
            for (int i = 0; i < assets.Count; i++)
            {
                Asset asset = assets[i];
                if (asset != null
                    && string.Equals(asset.name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                {
                    return asset;
                }
            }
            return null;
        }

        public sealed class Author
        {
            public string login { get; set; }
            public long id { get; set; }
            public string node_id { get; set; }
            public string avatar_url { get; set; }
            public string gravatar_id { get; set; }
            public string url { get; set; }
            public string html_url { get; set; }
            public string followers_url { get; set; }
            public string following_url { get; set; }
            public string gists_url { get; set; }
            public string starred_url { get; set; }
            public string subscriptions_url { get; set; }
            public string organizations_url { get; set; }
            public string repos_url { get; set; }
            public string events_url { get; set; }
            public string received_events_url { get; set; }
            public string type { get; set; }
            public bool site_admin { get; set; }
        }

        public List<Asset> assets { get; set; }

        public sealed class Asset
        {
            public string url { get; set; }
            public string browser_download_url { get; set; }
            public long id { get; set; }
            public string node_id { get; set; }
            public string name { get; set; }
            public string label { get; set; }
            public string state { get; set; }
            public string content_type { get; set; }
            public long size { get; set; }
            public long download_count { get; set; }
            public DateTime? created_at { get; set; }
            public DateTime? updated_at { get; set; }
            public Uploader uploader { get; set; }

            public sealed class Uploader
            {
                public string login { get; set; }
                public long id { get; set; }
                public string node_id { get; set; }
                public string avatar_url { get; set; }
                public string gravatar_id { get; set; }
                public string url { get; set; }
                public string html_url { get; set; }
                public string followers_url { get; set; }
                public string following_url { get; set; }
                public string gists_url { get; set; }
                public string starred_url { get; set; }
                public string subscriptions_url { get; set; }
                public string organizations_url { get; set; }
                public string repos_url { get; set; }
                public string events_url { get; set; }
                public string received_events_url { get; set; }
                public string type { get; set; }
                public bool site_admin { get; set; }
            }
        }
    }
}
