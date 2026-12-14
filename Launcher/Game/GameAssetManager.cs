using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using StardewValley;
using System;
using System.IO;
using System.IO.Compression;
using HarmonyLib;

namespace Launcher;

[HarmonyPatch]
static class GameAssetManager
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TitleContainer), nameof(TitleContainer.OpenStream))]
    static bool PrefixOpenStream(ref Stream __result, string name)
    {
        __result = FixOpenStream(name);
        return false;
    }

    public const string StardewAssetFolderName = "Stardew Assets";
    static string _gameAssetDir = null;

    static string GetGameAssetsDir
    {
        get
        {
            if (_gameAssetDir == null)
                _gameAssetDir = Path.Combine(FileTool.ExternalFilesDir, StardewAssetFolderName);
            return _gameAssetDir;
        }
    }

    public delegate Stream OnOpenStreamDelegate(string assetName);
    public static OnOpenStreamDelegate OnOpenStream;

    static Stream FixOpenStream(string assetName)
    {
        // Normalize separators, but do not treat this as a security boundary.
        assetName = FileTool.SafePath(assetName);

        var hookOpenStream = OnOpenStream?.Invoke(assetName);
        if (hookOpenStream != null)
            return hookOpenStream;

        var assetFullPath = FileTool.SafeJoin(GetGameAssetsDir, assetName);
        return File.OpenRead(assetFullPath);
    }

    public static void VerifyAssets()
    {
        var sourceApk = GameApkTool.ContentApkPath;
        if (string.IsNullOrWhiteSpace(sourceApk) || File.Exists(sourceApk) is false)
            throw new FileNotFoundException("Stardew Valley content APK was not found.", sourceApk);

        var externalAssetsDir = Path.Combine(FileTool.ExternalFilesDir, StardewAssetFolderName);

        // A game update can remove or rename assets. Clear the old extraction so stale files
        // cannot survive and be mistaken for assets from the current APK.
        if (Directory.Exists(externalAssetsDir))
            Directory.Delete(externalAssetsDir, recursive: true);
        Directory.CreateDirectory(externalAssetsDir);

        var extractedCount = 0;
        using (var apkFileStream = new FileStream(sourceApk, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var apkArchive = new ZipArchive(apkFileStream, ZipArchiveMode.Read, leaveOpen: false))
        {
            foreach (var entry in apkArchive.Entries)
            {
                const string contentPrefix = "assets/Content/";
                if (entry.FullName.StartsWith(contentPrefix, StringComparison.Ordinal) is false)
                    continue;

                // Directory entries are not assets. SafeJoin rejects traversal and rooted paths.
                if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    continue;

                var relativePath = entry.FullName.Substring("assets/".Length);
                var destFilePath = FileTool.SafeJoin(externalAssetsDir, relativePath);
                var destFolder = Path.GetDirectoryName(destFilePath);
                if (string.IsNullOrEmpty(destFolder))
                    throw new InvalidDataException("Invalid content asset path: " + entry.FullName);

                Directory.CreateDirectory(destFolder);
                using var entryStream = entry.Open();
                using var destFileStream = new FileStream(destFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
                entryStream.CopyTo(destFileStream);
                extractedCount++;
            }
        }

        if (extractedCount == 0)
            throw new InvalidDataException("No assets/Content files were found in " + sourceApk);

        Console.WriteLine($"successfully verified & cloned {extractedCount} content assets");
    }
}
