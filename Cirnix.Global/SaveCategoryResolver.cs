using System;
using System.IO;

namespace Cirnix.Global
{
    public static class SaveCategoryResolver
    {
        public const string DefaultChineseCategory = "未指定";
        public const string DefaultKoreanCategory = "미지정";

        public static bool IsDefaultCategoryName(string physicalName)
        {
            return string.Equals(physicalName, DefaultChineseCategory, StringComparison.Ordinal)
                || string.Equals(physicalName, DefaultKoreanCategory, StringComparison.Ordinal);
        }

        public static string GetDisplayName(string physicalName)
        {
            if (IsDefaultCategoryName(physicalName))
            {
                string localized = Locale.T("Common.Unspecified");
                return string.IsNullOrEmpty(localized) || localized == "Common.Unspecified"
                    ? DefaultChineseCategory
                    : localized;
            }
            return physicalName ?? string.Empty;
        }

        public static string ResolveDefaultPhysicalCategory(string saveRootDir, string persistedHeroType)
        {
            if (!string.IsNullOrEmpty(saveRootDir))
            {
                if (!string.IsNullOrEmpty(persistedHeroType)
                    && Directory.Exists(Path.Combine(saveRootDir, persistedHeroType)))
                {
                    return persistedHeroType;
                }

                bool hasKorean = Directory.Exists(Path.Combine(saveRootDir, DefaultKoreanCategory));
                bool hasChinese = Directory.Exists(Path.Combine(saveRootDir, DefaultChineseCategory));

                // If both physical folders exist, preserve both without merging or overwriting.
                if (hasKorean && hasChinese)
                {
                    return IsDefaultCategoryName(persistedHeroType)
                        ? persistedHeroType
                        : DefaultChineseCategory;
                }

                if (hasKorean) return DefaultKoreanCategory;
                if (hasChinese) return DefaultChineseCategory;
            }

            if (!string.IsNullOrEmpty(persistedHeroType) && IsDefaultCategoryName(persistedHeroType))
                return persistedHeroType;

            return DefaultChineseCategory;
        }
    }
}
