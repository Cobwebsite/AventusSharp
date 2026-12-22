
using AventusSharp.Routes;
using AventusSharp.WebSocket;
using CSharpToTypescript.Container;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using Newtonsoft.Json;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Project = Microsoft.CodeAnalysis.Project;

namespace CSharpToTypescript
{
    internal class ProjectManager
    {
        public static string? CurrentAssemblyName { get; private set; }
        public static bool IsInternalAssembly(IAssemblySymbol? assembly)
        {
            return assembly != null && (assembly.Name == CurrentAssemblyName
                || Config.internalAssemblies.Contains(assembly.Name, StringComparer.OrdinalIgnoreCase));
        }
#pragma warning disable CS8618 // Un champ non-nullable doit contenir une valeur non-null lors de la fermeture du constructeur. Envisagez de déclarer le champ comme nullable.
        public static Compilation Compilation { get; private set; }
        private static readonly Dictionary<SyntaxTree, Compilation> SyntaxTreeCompilations = new();
        private static readonly List<string> SourceProjectDirectories = new();

        public static string? GetSourceProjectDirectory(string sourcePath)
        {
            string fullPath = Path.GetFullPath(sourcePath);
            return SourceProjectDirectories
                .Where(directory => Path.GetRelativePath(directory, fullPath) is var relative
                    && relative != ".."
                    && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    && !Path.IsPathRooted(relative))
                .OrderByDescending(directory => directory.Length)
                .FirstOrDefault();
        }

        public static SemanticModel GetSemanticModel(SyntaxTree syntaxTree)
        {
            if (SyntaxTreeCompilations.TryGetValue(syntaxTree, out Compilation? compilation))
                return compilation.GetSemanticModel(syntaxTree);

            throw new ArgumentException($"No project compilation contains syntax tree '{syntaxTree.FilePath}'.", nameof(syntaxTree));
        }
        public static ProjectConfig Config { get; private set; }
#pragma warning restore CS8618 // Un champ non-nullable doit contenir une valeur non-null lors de la fermeture du constructeur. Envisagez de déclarer le champ comme nullable.

        public static bool CompilingAventusSharp
        {
            get
            {
                return Config.compiledAssembly?.FullName?.StartsWith("AventusSharp,") == true;
            }
        }

        public Dictionary<string, List<BaseContainer>> files = new Dictionary<string, List<BaseContainer>>();

        public ProjectManager()
        {

        }

        public async Task Init(ProjectConfig config)
        {
            Config = config;
            if (!Build())
            {
                Console.WriteLine("Error : Compilation failed");
                Environment.Exit(2);
                return;
            }
            if (!MSBuildLocator.IsRegistered) MSBuildLocator.RegisterDefaults();
            using (var w = MSBuildWorkspace.Create())
            {
                Project proj = await w.OpenProjectAsync(config.csProj);
                Compilation = await proj.GetCompilationAsync() ?? throw new Exception("Can't compile");
                SyntaxTreeCompilations.Clear();
                SourceProjectDirectories.Clear();
                foreach (Project sourceProject in w.CurrentSolution.Projects)
                {
                    if (sourceProject.FilePath != null)
                        SourceProjectDirectories.Add(Path.GetDirectoryName(Path.GetFullPath(sourceProject.FilePath))!);
                    Compilation? sourceCompilation = await sourceProject.GetCompilationAsync();
                    if (sourceCompilation == null) continue;
                    foreach (SyntaxTree tree in sourceCompilation.SyntaxTrees)
                        SyntaxTreeCompilations[tree] = sourceCompilation;
                }

                List<INamedTypeSymbol> result = new();
                string rootNamespaceName = proj.DefaultNamespace ?? proj.Name; // <RootNamespace>AventusSharp</RootNamespace>
                INamespaceSymbol? rootNamespace = Compilation.GlobalNamespace.GetNamespaceMembers().First(p => p.Name == rootNamespaceName);
                if (rootNamespace != null)
                {
                    CurrentAssemblyName = proj.AssemblyName;
                    LoadNamespace(rootNamespace, result);
                }
                FileToWrite.WriteAll();

            }
            // Directory.Delete(Config.outputDir, true);
        }

        private (string targetFrameworkArg, string extraArgs) Parsecsproj()
        {
            string targetFrameworkArg = "";
            string extraArgs = "";
            string detectedFramework = "";

            try
            {
                var doc = XDocument.Load(Config.csProj);
                var allFrameworksRaw = doc.Descendants("TargetFrameworks")
                              .Concat(doc.Descendants("TargetFramework"))
                              .Select(el => el.Value)
                              .ToList();

                List<string> frameworks = new();
                foreach (var raw in allFrameworksRaw)
                {
                    var parts = raw.Split(';')
                                   .Select(f => f.Replace("$(TargetFrameworks)", "").Trim(';', ' ', '\r', '\n'))
                                   .Where(f => !string.IsNullOrEmpty(f) && !f.StartsWith("$")); // On exclut les expressions MSBuild complexes

                    frameworks.AddRange(parts);
                }

                if (frameworks.Any())
                {
                    bool isWindowsOS = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

                    if (isWindowsOS && frameworks.Any(f => f.Contains("windows")))
                    {
                        detectedFramework = frameworks.First(f => f.Contains("windows"));
                    }
                    else if (frameworks.Any(f => f.Contains("android")))
                    {
                        detectedFramework = frameworks.First(f => f.Contains("android"));
                        extraArgs += " -p:AndroidBuildApplication=false -p:EmbedAssembliesIntoApk=false";
                    }
                    else
                    {
                        detectedFramework = frameworks.First();
                    }

                    targetFrameworkArg = $" -f {detectedFramework}";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Warning: Impossible de parser le csproj ({ex.Message}). Compilation par défaut lancée.");
            }
            return (targetFrameworkArg, extraArgs);
        }

        private bool Build()
        {
            CleanupOldBuildDirectories();
            string tempOutputDir = Path.Combine(Path.GetTempPath(), "AventusBuild_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempOutputDir);

            // Start the child process.
            Process p = new Process();
            // Redirect the output stream of the child process.
            p.StartInfo.UseShellExecute = false;
            p.StartInfo.RedirectStandardOutput = true;
            p.StartInfo.CreateNoWindow = true;

            (string targetFrameworkArg, string extraArgs) = Parsecsproj();

            string cmd = $"build \"{Config.csProj}\"{targetFrameworkArg} -v m -o \"{tempOutputDir}\" -nologo -p:CopyLocalLockFileAssemblies=true -p:CreatePackagePerPlatform=false{extraArgs}";
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                p.StartInfo.FileName = "cmd.exe";
                p.StartInfo.Arguments = "/C dotnet " + cmd;
            }
            else
            {
                p.StartInfo.FileName = "dotnet";
                p.StartInfo.Arguments = cmd;
            }
            p.Start();
            // Read the output stream first and then wait.
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();

            if (p.ExitCode != 0)
            {
                Console.WriteLine(output);
                return false;
            }
            string assemblyName = Path.GetFileNameWithoutExtension(Config.csProj) + ".dll";
            string outputPath = Path.Combine(tempOutputDir, assemblyName);

            if (!File.Exists(outputPath))
            {
                Console.WriteLine(output);
                return false;
            }

            if (Config.httpRouter.useCompiledDll || Config.wsEndpoint.useCompiledDll)
            {
                LoadHttpRoute(outputPath, IsMauiProject());
            }
            Config.outputDir = tempOutputDir;
            Config.compiledAssembly = Assembly.LoadFrom(outputPath);
            return true;
        }

        private static void CleanupOldBuildDirectories()
        {
            try
            {
                DateTime cutoff = DateTime.UtcNow.AddHours(-1);
                foreach (string path in Directory.EnumerateDirectories(Path.GetTempPath(), "AventusBuild_*", SearchOption.TopDirectoryOnly))
                {
                    string name = Path.GetFileName(path);
                    if (!Regex.IsMatch(name, @"\AAventusBuild_[0-9a-fA-F]{32}\z")) continue;

                    try
                    {
                        if (Directory.GetCreationTimeUtc(path) < cutoff)
                            Directory.Delete(path, recursive: true);
                    }
                    catch //(Exception ex)
                    {
                        //Console.WriteLine($"Warning: Unable to remove old build directory '{path}': {ex.Message}");
                    }
                }
            }
            catch //(Exception ex)
            {
                //Console.WriteLine($"Warning: Unable to clean old build directories: {ex.Message}");
            }
        }

        private bool IsMauiProject()
        {
            return XDocument.Load(Config.csProj)
                .Descendants("UseMaui")
                .Any(value => string.Equals(value.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));
        }

        private void LoadHttpRoute(string dll, bool isMaui)
        {
            Process p = new Process();
            p.StartInfo.WorkingDirectory = Path.GetDirectoryName(dll)!;
            p.StartInfo.UseShellExecute = false;
            p.StartInfo.RedirectStandardOutput = true;
            p.StartInfo.RedirectStandardError = true;
            p.StartInfo.CreateNoWindow = true;

            string cmd = isMaui
                ? $"\"{Assembly.GetExecutingAssembly().Location}\" --maui-export \"{dll}\" --export-info"
                : $"\"{dll}\" --export-info";
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                p.StartInfo.FileName = "cmd.exe";
                p.StartInfo.Arguments = "/C dotnet " + cmd;
            }
            else
            {
                p.StartInfo.FileName = "dotnet";
                p.StartInfo.Arguments = cmd;
            }

            p.Start();
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();

            if (p.ExitCode != 0)
            {
                Console.WriteLine(p.StandardError.ReadToEnd());
                Console.WriteLine(output);
                throw new InvalidOperationException($"Route export failed (exit code {p.ExitCode}):{Environment.NewLine}{p.StandardError.ReadToEnd()}{output}");
            }

            string patternHttp = @"(?<=--- Routes HTTP ---\s+)(.*?)(?=\s+-------------------)";

            Match matchHttp = Regex.Match(output, patternHttp, RegexOptions.Singleline);

            if (matchHttp.Success)
            {
                string jsonClean = matchHttp.Value.Trim();
                try
                {
                    List<RouteExposeHttp>? result = JsonConvert.DeserializeObject<List<RouteExposeHttp>>(jsonClean);
                    if (result != null)
                    {
                        Dictionary<string, List<RouteExposeHttp>> routesHttp = new Dictionary<string, List<RouteExposeHttp>>();
                        foreach (RouteExposeHttp routeExpose in result)
                        {
                            if (!routesHttp.ContainsKey(routeExpose.ClassName))
                            {
                                routesHttp[routeExpose.ClassName] = new();
                            }
                            routesHttp[routeExpose.ClassName].Add(routeExpose);
                        }
                        Config.routesHttp = routesHttp;
                    }
                }
                catch (JsonException ex)
                {
                    Console.WriteLine($"Parsing error for http route : {ex.Message}");
                }
            }

            string patternWs = @"(?<=--- Routes HTTP ---\s+)(.*?)(?=\s+-------------------)";

            Match matchWs = Regex.Match(output, patternWs, RegexOptions.Singleline);

            if (matchWs.Success)
            {
                string jsonClean = matchWs.Value.Trim();
                try
                {
                    List<WsExpose>? result = JsonConvert.DeserializeObject<List<WsExpose>>(jsonClean);
                    if (result != null)
                    {
                        Dictionary<string, List<WsExpose>> routesWs = new Dictionary<string, List<WsExpose>>();
                        foreach (WsExpose routeExpose in result)
                        {
                            if (!routesWs.ContainsKey(routeExpose.ClassName))
                            {
                                routesWs[routeExpose.ClassName] = new();
                            }
                            routesWs[routeExpose.ClassName].Add(routeExpose);
                        }
                        Config.routesWs = routesWs;
                    }
                }
                catch (JsonException ex)
                {
                    Console.WriteLine($"Parsing error for ws route : {ex.Message}");
                }
            }

        }

        private void LoadNamespace(INamespaceSymbol @namespace, List<INamedTypeSymbol> result)
        {
            List<INamedTypeSymbol> resultTemp = @namespace.GetTypeMembers().ToList();
            foreach (INamedTypeSymbol type in resultTemp)
            {
                result.Add(type);
                FileToWrite.RegisterType(type);
            }

            var subNamesapce = @namespace.GetNamespaceMembers();

            foreach (INamespaceSymbol symbol in subNamesapce)
            {
                LoadNamespace(symbol, result);
            }
        }

    }
}
