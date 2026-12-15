using Android.App;
using Android.Content.PM;
using System;
using System.IO;
using System.Linq;

namespace Launcher;

internal static class GameApkTool
{
    public const string GamePlayStorePackageName = "com.chucklefish.stardewvalley";
    public const string GameGalaxyStorePackageName = "com.chucklefish.stardewvalleysamsung";

    static bool IsGameFromPlayStore = false;
    static bool IsGameFromGalaxyStore = false;
    static PackageInfo _currentPackageInfo;

    public static string GameInstalledFromStoreName =>
        IsGameFromPlayStore ? "Play Store" :
        IsGameFromGalaxyStore ? "Galaxy Store" : "Unknown";

    static GameApkTool()
    {
        Console.WriteLine("Initialize Stardew Apk Tool");

        var playStore = ApkTool.GetPackageInfo(GamePlayStorePackageName);
        var samsung = ApkTool.GetPackageInfo(GameGalaxyStorePackageName);

        // Prefer Samsung when both variants are installed (useful for development/testing).
        if (samsung != null)
        {
            _currentPackageInfo = samsung;
            IsGameFromGalaxyStore = true;
            Console.WriteLine("Game installed from Galaxy Store");
        }
        else if (playStore != null)
        {
            _currentPackageInfo = playStore;
            IsGameFromPlayStore = true;
            Console.WriteLine("Game installed from Play Store");
        }
    }

    public static PackageInfo CurrentPackageInfo => _currentPackageInfo;

    static System.Collections.Generic.IList<string> SplitApkPaths =>
        CurrentPackageInfo?.ApplicationInfo?.SplitSourceDirs ?? Array.Empty<string>();

    public static bool IsInstalled =>
        CurrentPackageInfo?.ApplicationInfo != null &&
        !string.IsNullOrEmpty(BaseApkPath) &&
        File.Exists(BaseApkPath);

    public static Android.Content.Context GetContext => Application.Context;

    public static string BaseApkPath =>
        CurrentPackageInfo?.ApplicationInfo?.PublicSourceDir;

    /// <summary>
    /// Returns the ARM64 split when present, or the base APK for single-APK and Samsung installs.
    /// </summary>
    public static string Arm64ApkPath
    {
        get
        {
            if (string.IsNullOrEmpty(BaseApkPath))
                return null;

            if (!IsGameFromPlayStore)
                return BaseApkPath;

            var arm64Split = SplitApkPaths.FirstOrDefault(path =>
                path.IndexOf("split_config.arm64", StringComparison.OrdinalIgnoreCase) >= 0);

            // A single APK (or an install without an ABI split) keeps assemblies in base.apk.
            return !string.IsNullOrEmpty(arm64Split) ? arm64Split : BaseApkPath;
        }
    }

    /// <summary>
    /// Returns the content split when present, or the base APK for single-APK and Samsung installs.
    /// </summary>
    public static string ContentApkPath
    {
        get
        {
            if (string.IsNullOrEmpty(BaseApkPath))
                return null;

            if (!IsGameFromPlayStore)
                return BaseApkPath;

            var contentSplit = SplitApkPaths.FirstOrDefault(path =>
                path.IndexOf("split_content", StringComparison.OrdinalIgnoreCase) >= 0);

            // A single APK stores assets in base.apk.
            return !string.IsNullOrEmpty(contentSplit) ? contentSplit : BaseApkPath;
        }
    }

    public static Version SupportMinimumGameVersion => new Version(1, 6, 15, 3);

    public static Version CurrentGameVersion
    {
        get
        {
            if (CurrentPackageInfo is null)
                return new Version(0, 0, 0, 0);

            return Version.TryParse(CurrentPackageInfo.VersionName, out var version)
                ? version
                : new Version(0, 0, 0, 0);
        }
    }

    public static bool IsGameVersionSupport => CurrentGameVersion >= SupportMinimumGameVersion;
}
