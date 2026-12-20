using System;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Cirnix.Global
{
    public sealed class AppVersion : IComparable<AppVersion>, IEquatable<AppVersion>
    {
        private static readonly Regex TagRegex = new Regex(
            @"^v?(?<major>0|[1-9][0-9]*)\.(?<minor>[0-9]{1,2})(?:-(?<stage>alpha|beta|rc)(?<number>[1-9][0-9]*))?(?:\+[0-9A-Za-z.-]+)?$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Lazy<AppVersion> LazyCurrent = new Lazy<AppVersion>(ResolveCurrentVersion);

        public int Major { get; }
        public int Minor { get; }
        public int Revision { get; }
        public string PrereleaseStage { get; }
        public int PrereleaseNumber { get; }
        public bool IsPrerelease => PrereleaseStage != null;
        public string RawTag { get; }

        public static AppVersion Current => LazyCurrent.Value;

        public AppVersion(int major, int minor, int revision = 0, string prereleaseStage = null, int prereleaseNumber = 0, string rawTag = null)
        {
            if (major < 0) throw new ArgumentOutOfRangeException(nameof(major));
            if (minor < 0) throw new ArgumentOutOfRangeException(nameof(minor));
            if (revision < 0) throw new ArgumentOutOfRangeException(nameof(revision));
            if (prereleaseStage != null)
            {
                if (GetStageRank(prereleaseStage) == 4)
                    throw new ArgumentException($"Unsupported prerelease stage: {prereleaseStage}", nameof(prereleaseStage));
                if (prereleaseNumber < 1)
                    throw new ArgumentOutOfRangeException(nameof(prereleaseNumber));
            }
            else if (prereleaseNumber != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(prereleaseNumber), "Stable versions must have PrereleaseNumber = 0.");
            }

            Major = major;
            Minor = minor;
            Revision = revision;
            PrereleaseStage = prereleaseStage;
            PrereleaseNumber = prereleaseNumber;
            RawTag = rawTag ?? FormatDisplay(major, minor, prereleaseStage, prereleaseNumber, true);
        }

        private static AppVersion ResolveCurrentVersion()
        {
            Assembly asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            return ResolveFromAssembly(asm);
        }

        private static AppVersion ResolveFromAssembly(Assembly asm)
        {
            if (asm == null) return new AppVersion(0, 0);

            Version asmVer = asm.GetName().Version;
            int rev = (asmVer != null && asmVer.Revision > 0) ? asmVer.Revision : 0;

            try
            {
                object[] attrs = asm.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
                if (attrs != null && attrs.Length > 0 && attrs[0] is AssemblyInformationalVersionAttribute infoAttr)
                {
                    if (TryParse(infoAttr.InformationalVersion, out AppVersion parsed))
                    {
                        if (rev > 0 && parsed.Revision == 0)
                        {
                            return new AppVersion(
                                parsed.Major,
                                parsed.Minor,
                                rev,
                                parsed.PrereleaseStage,
                                parsed.PrereleaseNumber,
                                parsed.RawTag);
                        }
                        return parsed;
                    }
                }
            }
            catch
            {
                // Fall back to AssemblyName.Version below.
            }

            if (asmVer != null)
            {
                return new AppVersion(
                    Math.Max(0, asmVer.Major),
                    Math.Max(0, asmVer.Minor),
                    rev,
                    null,
                    0,
                    FormatDisplay(Math.Max(0, asmVer.Major), Math.Max(0, asmVer.Minor), null, 0, true));
            }

            return new AppVersion(0, 0);
        }

        public static bool TryParse(string tag, out AppVersion version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(tag)) return false;

            string trimmed = tag.Trim();
            Match m = TagRegex.Match(trimmed);
            if (!m.Success) return false;

            if (!int.TryParse(m.Groups["major"].Value, out int major)) return false;
            if (!int.TryParse(m.Groups["minor"].Value, out int minor)) return false;

            string stage = null;
            int number = 0;
            Group stageGroup = m.Groups["stage"];
            if (stageGroup.Success)
            {
                stage = stageGroup.Value;
                if (!int.TryParse(m.Groups["number"].Value, out number) || number < 1)
                    return false;
            }

            version = new AppVersion(major, minor, 0, stage, number, trimmed);
            return true;
        }

        private static int GetStageRank(string stage)
        {
            if (stage == null) return 4;
            switch (stage)
            {
                case "alpha": return 1;
                case "beta":  return 2;
                case "rc":    return 3;
                default:      return 4;
            }
        }

        private static string FormatDisplay(int major, int minor, string stage, int number, bool includePrefixV)
        {
            string prefix = includePrefixV ? "v" : string.Empty;
            if (stage != null)
                return $"{prefix}{major}.{minor:D2}-{stage}{number}";
            return $"{prefix}{major}.{minor:D2}";
        }

        public string ToDisplayString(bool includePrefixV = true)
            => FormatDisplay(Major, Minor, PrereleaseStage, PrereleaseNumber, includePrefixV);

        public string ToTitleVersionString()
        {
            string display = ToDisplayString(true);
            return Revision > 0 ? $"{display} Rev.{Revision}" : display;
        }

        public int CompareTo(AppVersion other)
        {
            if (ReferenceEquals(other, null)) return 1;
            int cmp = Major.CompareTo(other.Major);
            if (cmp != 0) return cmp;
            cmp = Minor.CompareTo(other.Minor);
            if (cmp != 0) return cmp;
            cmp = GetStageRank(PrereleaseStage).CompareTo(GetStageRank(other.PrereleaseStage));
            if (cmp != 0) return cmp;
            return PrereleaseNumber.CompareTo(other.PrereleaseNumber);
        }

        public bool Equals(AppVersion other)
        {
            if (ReferenceEquals(other, null)) return false;
            if (ReferenceEquals(this, other)) return true;
            return CompareTo(other) == 0;
        }

        public override bool Equals(object obj) => obj is AppVersion other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Major;
                hash = (hash * 397) ^ Minor;
                hash = (hash * 397) ^ GetStageRank(PrereleaseStage);
                hash = (hash * 397) ^ PrereleaseNumber;
                return hash;
            }
        }

        public override string ToString() => ToDisplayString(true);

        public static bool operator ==(AppVersion left, AppVersion right)
            => ReferenceEquals(left, null) ? ReferenceEquals(right, null) : left.Equals(right);

        public static bool operator !=(AppVersion left, AppVersion right) => !(left == right);

        public static bool operator <(AppVersion left, AppVersion right)
            => ReferenceEquals(left, null) ? !ReferenceEquals(right, null) : left.CompareTo(right) < 0;

        public static bool operator <=(AppVersion left, AppVersion right)
            => ReferenceEquals(left, null) || left.CompareTo(right) <= 0;

        public static bool operator >(AppVersion left, AppVersion right)
            => !ReferenceEquals(left, null) && left.CompareTo(right) > 0;

        public static bool operator >=(AppVersion left, AppVersion right)
            => ReferenceEquals(left, null) ? ReferenceEquals(right, null) : left.CompareTo(right) >= 0;
    }
}
