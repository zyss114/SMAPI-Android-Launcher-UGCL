using Android.App;
using Android.OS;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Org.Json;
using Launcher.Game.Rewriter;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xamarin.Essentials;
using static Launcher.UI.GameCloner;

namespace Launcher.UI;

internal static class GameCloner
{
    public const string ClonerStateFileName = "cloner_state.json";
    public static string ClonerStateFilePath => Path.Combine(FileTool.ExternalFilesDir, ClonerStateFileName);

    public sealed class ClonerState
    {
        // Detect changes in launcher logic, game version, or installed APK source files.
        public int LastLauncherBuildCode { get; set; } = 0;
        public string LastGameVersionString { get; set; } = "0.0.0.0";
        public string LastGameSourceFingerprint { get; set; } = "";

        public void SaveToFile()
        {
            string jsonString = JsonConvert.SerializeObject(this, Formatting.Indented);
            File.WriteAllText(ClonerStateFilePath, jsonString);
            Console.WriteLine("done save ClonerState into file");
        }

        public void MarkCloenGameDone()
        {
            LastLauncherBuildCode = ApkTool.LauncherBuildCode;
            LastGameVersionString = GameApkTool.CurrentGameVersion.ToString();
            LastGameSourceFingerprint = GetGameSourceFingerprint();
        }

        static string GetGameSourceFingerprint()
        {
            var sourcePaths = new[] { GameApkTool.BaseApkPath, GameApkTool.Arm64ApkPath, GameApkTool.ContentApkPath }
                .Where(path => string.IsNullOrWhiteSpace(path) is false)
                .Distinct(StringComparer.Ordinal);

            return string.Join("|", sourcePaths.Select(path =>
            {
                var file = new FileInfo(path);
                return file.Exists
                    ? $"{path}:{file.Length}:{file.LastWriteTimeUtc.Ticks}"
                    : $"{path}:missing";
            }));
        }

        public bool IsNeedToCloneGame()
        {
            Console.WriteLine("last build code: " + LastLauncherBuildCode);

            if (ApkTool.LauncherBuildCode != LastLauncherBuildCode)
                return true;

            if (Version.TryParse(LastGameVersionString, out var lastVersion) is false ||
                GameApkTool.CurrentGameVersion != lastVersion)
                return true;

            // Older state files have no fingerprint; force one safe re-clone after this update.
            if (string.IsNullOrEmpty(LastGameSourceFingerprint))
                return true;

            return !string.Equals(LastGameSourceFingerprint, GetGameSourceFingerprint(), StringComparison.Ordinal);
        }
    }

    public static ClonerState GetClonerState()
    {
        try
        {
            var jsonString = File.ReadAllText(ClonerStateFilePath);
            var clonerState = JsonConvert.DeserializeObject<ClonerState>(jsonString);
            return clonerState ?? new ClonerState();
        }
        catch (Exception)
        {
            return new ClonerState();
        }
    }

    public static void Setup()
    {
        ClonerState clonerState = GetClonerState();
        bool isNeedCloenGame = clonerState.IsNeedToCloneGame();

        TaskTool.NewLine(isNeedCloenGame
            ? "Game files need an update, this may take a minute"
            : "Game files are up to date");

        if (isNeedCloenGame)
        {
            TaskTool.NewLine("Copying game assets");
            GameAssetManager.VerifyAssets();
            TaskTool.NewLine("Copying game assemblies");
            GameAssemblyManager.VerifyAssemblies();
            TaskTool.NewLine("Copying native libraries");
            GameAssemblyManager.VerifyLibs();
        }

        // Load MonoGame.Framework.dll into reference.
        GameAssemblyManager.LoadAssembly(GameAssemblyManager.MonoGameDLLFileName);

        if (isNeedCloenGame)
        {
            TaskTool.NewLine("Patching StardewValley.dll");
            using (var stardewAssemblyStream = File.Open(GameAssemblyManager.StardewValleyFilePath,
                FileMode.Open, FileAccess.ReadWrite))
            {
                var stardewAssemblyDef = StardewGameRewriter.ReadAssembly(stardewAssemblyStream);
                StardewGameRewriter.Rewrite(stardewAssemblyDef);
                StardewAudioRewriter.Rewrite(stardewAssemblyDef);

                TaskTool.NewLine("Saving patched assembly");
                stardewAssemblyDef.Write();
            }
        }

        if (isNeedCloenGame)
        {
            clonerState.MarkCloenGameDone();
            clonerState.SaveToFile();
            TaskTool.NewLine("Game files ready");
        }
    }
}
