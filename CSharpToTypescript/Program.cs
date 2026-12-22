// See https://aka.ms/new-console-template for more information
using System.Diagnostics;
using CSharpToTypescript;
using Newtonsoft.Json;

if (args.Length >= 2 && args[0] == "--maui-export")
{
    Environment.ExitCode = MauiExport.Run(args[1]);
    return;
}

string? configPath;
if (args.Length >= 1)
{
    configPath = args[0];
}
else
{
    configPath = "aventus.sharp.avt";
}


if (configPath != null)
{
    ProjectConfig? config = JsonConvert.DeserializeObject<ProjectConfig>(File.ReadAllText(configPath));
    if (config != null)
    {
        config.Prepare(configPath);
        await new ProjectManager().Init(config);
    }
    else
    {
        Console.WriteLine("Error : Can't load the config file");
        Environment.Exit(1);
    }
}
else
{
    Console.WriteLine("Error : Can't load the config file");
    Environment.Exit(1);
    return;
}

Console.WriteLine("Done");
