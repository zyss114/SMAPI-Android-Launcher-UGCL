using Android.App;
using MonoGame.Framework.Utilities;
using Launcher.Game;
using Launcher.UI;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Xamarin.Android.AssemblyStore;

namespace Launcher;

internal class GameAssemblyManager
{
    public const string AssembliesDirName = "Stardew Assemblies";
    public static string AssembliesDirPath => Path.Combine(FileTool.ExternalFilesDir, AssembliesDirName);
    public const string StardewDllName = "StardewValley.dll";
    public const string MonoGameDLLFileName = "MonoGame.Framework.dll";
    public static string StardewValleyFilePath => Path.Combine(AssembliesDirPath, StardewDllName);

    public static void VerifyAssemblies()
    {
        Console.WriteLine("Verify Assemblies");

        var baseApkPath = GameApkTool.BaseApkPath;
        if (string.IsNullOrWhiteSpace(baseApkPath) || File.Exists(baseApkPath) is false)
            throw new FileNotFoundException("Stardew Valley base APK was not found.", baseApkPath);

        // Remove previous extracted DLLs before reading a new APK source. MakeSureDirectory
        // only creates the directory; it does not clear its contents.
        if (Directory.Exists(AssembliesDirPath))
            Directory.Delete(AssembliesDirPath, recursive: true);
        Directory.CreateDirectory(AssembliesDirPath);

        Console.WriteLine("try clone stardew assemblies");

        var candidateApkPaths = new[] { baseApkPath, GameApkTool.Arm64ApkPath }
            .Where(path => string.IsNullOrWhiteSpace(path) is false && File.Exists(path))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var extractedGameAssemblyCount = 0;
        foreach (var apkPath in candidateApkPaths)
        {
            Console.WriteLine("Reading game assemblies from " + apkPath);
            var store = new AssemblyStoreExplorer(apkPath, keepStoreInMemory: true);
            if (store.HasErrors)
                throw new InvalidDataException($"AssemblyStore validation failed for {apkPath}.");
            if (store.Assemblies.Count == 0)
                continue;

            foreach (var asm in store.Assemblies)
                asm.ExtractImage(AssembliesDirPath);

            extractedGameAssemblyCount = store.Assemblies.Count;
            if (File.Exists(StardewValleyFilePath))
                break;
        }

        if (extractedGameAssemblyCount == 0 || File.Exists(StardewValleyFilePath) is false)
            throw new InvalidDataException("StardewValley.dll was not found in the base APK or ARM64 split.");

        Console.WriteLine($"done clone {extractedGameAssemblyCount} Stardew game assemblies");

        Console.WriteLine("try clone SMAPI Game Loader Assemblies");
        var appInfo = Application.Context.ApplicationInfo;
        if (string.IsNullOrWhiteSpace(appInfo?.PublicSourceDir) || File.Exists(appInfo.PublicSourceDir) is false)
            throw new FileNotFoundException("Launcher APK was not found.", appInfo?.PublicSourceDir);

        var launcherStore = new AssemblyStoreExplorer(appInfo.PublicSourceDir, keepStoreInMemory: true);
        if (launcherStore.HasErrors)
            throw new InvalidDataException("Launcher AssemblyStore validation failed.");
        if (launcherStore.Assemblies.Count == 0)
            throw new InvalidDataException("No launcher assemblies were found in the launcher APK.");

        foreach (var asm in launcherStore.Assemblies)
            asm.ExtractImage(AssembliesDirPath);

        Console.WriteLine("done clone SMAPI Game Loader Assemblies");
    }

    public static Assembly LoadAssembly(string dllFileName)
    {
        return Assembly.LoadFrom(Path.Combine(AssembliesDirPath, dllFileName));
    }

    static string LibDirPath => Path.Combine(FileTool.ExternalFilesDir, "lib");

    internal static void VerifyLibs()
    {
        Console.WriteLine("try setup libs");
        Console.WriteLine("clean up lib dir");
        if (Directory.Exists(LibDirPath))
            Directory.Delete(LibDirPath, true);
        Console.WriteLine("done setup libs");
    }
}
