using System;
using System.Linq;
using Mono.Cecil;
using System.IO;
using Android.App;

namespace Launcher.Game.Rewriter;

internal static class StardewGameRewriter
{
    public static TypeReference FindType(ModuleDefinition moduleDefinition, Type type)
    {
        return moduleDefinition.Types.First(t => t.FullName == type.FullName);
    }
    public static ReaderParameters MonoCecilReaderConfig = new()
    {
        AssemblyResolver = StardewAssembliesResolver.Instance,
    };
    public static ModuleDefinition ReadModule(Stream stream)
    {
        return ModuleDefinition.ReadModule(stream, MonoCecilReaderConfig);
    }
    public static AssemblyDefinition ReadAssembly(Stream stream)
    {
        return AssemblyDefinition.ReadAssembly(stream, MonoCecilReaderConfig);
    }

    public static AssemblyDefinition ReadAssembly(string path)
    {
        var readerParameters = new ReaderParameters
        {
            AssemblyResolver = StardewAssembliesResolver.Instance,
            InMemory = true,
        };
        return AssemblyDefinition.ReadAssembly(path, readerParameters);
    }
    public static void Rewrite(AssemblyDefinition assemblyDefinition)
    {
        try
        {
            StardewRewriterTool.Init(assemblyDefinition);
            var stardewModule = assemblyDefinition.MainModule;
            var mainActivityTypeDef = stardewModule.Types.FirstOrDefault(t => t.Name == "MainActivity");
            if (mainActivityTypeDef is null)
                throw new InvalidDataException("The game assembly does not contain the expected MainActivity type.");

            var instanceField = mainActivityTypeDef.Fields.FirstOrDefault(f => f.Name == "instance");
            if (instanceField is null || !instanceField.IsStatic || !instanceField.IsPublic)
                throw new InvalidDataException("MainActivity.instance is missing or does not match the expected public static field.");

            // Redirect MainActivity.instance to the launcher's activity implementation.
            instanceField.FieldType = stardewModule.ImportReference(typeof(SMAPIActivity));
            TaskTool.NewLine("Redirected MainActivity to SMAPIActivity");

            Console.WriteLine("done Rewrite assembly: " + assemblyDefinition.FullName);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            ErrorDialogTool.Show(ex);
            throw;
        }
    }
}
