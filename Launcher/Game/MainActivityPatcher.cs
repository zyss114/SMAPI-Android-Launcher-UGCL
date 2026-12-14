using HarmonyLib;
using StardewValley;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Launcher;

internal class MainActivityPatcher
{
    public static bool PrefixCheckStorageMigration(ref bool __result)
    {
        Console.WriteLine("bypass CheckStorageMigration");
        __result = false;
        return false;
    }

    internal static void Apply()
    {
        var harmony = new Harmony("Launcher");
        var PrefixCheckStorageMigration = AccessTools.Method(
            typeof(MainActivityPatcher), nameof(MainActivityPatcher.PrefixCheckStorageMigration));
        var CheckStorageMigration = AccessTools.Method(
            typeof(MainActivity), nameof(MainActivity.CheckStorageMigration));
        if (CheckStorageMigration is null)
            throw new MissingMethodException(typeof(MainActivity).FullName, nameof(MainActivity.CheckStorageMigration));
        if (PrefixCheckStorageMigration is null)
            throw new MissingMethodException(typeof(MainActivityPatcher).FullName, nameof(PrefixCheckStorageMigration));

        harmony.Patch(CheckStorageMigration, prefix: PrefixCheckStorageMigration);
        Console.WriteLine("Done MainActivityPatcher.Apply()");
    }
}
