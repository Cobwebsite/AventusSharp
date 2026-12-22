using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;
using CSharpExport.Container;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CSharpExport;

internal sealed class ProjectManager
{
    private static readonly Dictionary<SyntaxTree, Compilation> SyntaxTreeCompilations = new();

    internal static SemanticModel? GetSemanticModel(SyntaxTree syntaxTree)
        => SyntaxTreeCompilations.TryGetValue(syntaxTree, out var compilation)
            ? compilation.GetSemanticModel(syntaxTree) : null;

    public async Task<int> Init(ProjectConfig config)
    {
        MSBuildLocator.RegisterDefaults();
        using var workspace = MSBuildWorkspace.Create();
        var project = await workspace.OpenProjectAsync(config.CsProj);
        var compilation = await project.GetCompilationAsync()
            ?? throw new InvalidOperationException("Compilation Roslyn indisponible.");
        SyntaxTreeCompilations.Clear();
        foreach (var sourceProject in workspace.CurrentSolution.Projects)
        {
            var sourceCompilation = await sourceProject.GetCompilationAsync();
            if (sourceCompilation == null) continue;
            foreach (var tree in sourceCompilation.SyntaxTrees)
                SyntaxTreeCompilations[tree] = sourceCompilation;
        }
        var storable = compilation.GetTypeByMetadataName("AventusSharp.Data.IStorableEntity")
            ?? compilation.GetTypeByMetadataName("AventusSharp.Data.IStorable")
            ?? throw new InvalidOperationException("IStorable est introuvable dans le projet source.");
        var noExport = compilation.GetTypeByMetadataName("AventusSharp.Tools.Attributes.NoExport");
        var export = compilation.GetTypeByMetadataName("AventusSharp.Tools.Attributes.Export");
        var genericError = compilation.GetTypeByMetadataName("AventusSharp.Tools.IGenericError");
        var withError = compilation.GetTypeByMetadataName("AventusSharp.Tools.IWithError");
        var router = compilation.GetTypeByMetadataName("AventusSharp.Routes.IRouter");
        var sseEndPoint = compilation.GetTypeByMetadataName("AventusSharp.SSE.ISSEEndPoint");
        var sseEvent = compilation.GetTypeByMetadataName("AventusSharp.SSE.Event.ISSEEvent");
        var wsEndPoint = compilation.GetTypeByMetadataName("AventusSharp.WebSocket.IWsEndPoint");
        var wsRouter = compilation.GetTypeByMetadataName("AventusSharp.WebSocket.IWsRouter");
        var wsEvent = compilation.GetTypeByMetadataName("AventusSharp.WebSocket.Event.IWebSocketEvent");
        var selectedSseEndPoints = new List<INamedTypeSymbol>();
        var selectedWsEndPoints = new List<INamedTypeSymbol>();
        var ssePayloads = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var visitedSsePayloads = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        void RegisterSsePayload(ITypeSymbol payload)
        {
            if (!visitedSsePayloads.Add(payload)) return;
            if (payload is IArrayTypeSymbol array)
            {
                RegisterSsePayload(array.ElementType);
                return;
            }
            if (payload is not INamedTypeSymbol named) return;
            foreach (var argument in named.TypeArguments) RegisterSsePayload(argument);
            if (!SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, compilation.Assembly) ||
                !named.Locations.Any(location => location.IsInSource)) return;
            if (HasAttribute(named, noExport))
                throw new InvalidOperationException($"Le corps SSE {named} porte [NoExport].");
            ssePayloads.Add(named.OriginalDefinition);
            foreach (var property in named.GetMembers().OfType<IPropertySymbol>())
                if (property.DeclaredAccessibility == Accessibility.Public && !HasAttribute(property, noExport))
                    RegisterSsePayload(property.Type);
        }
        foreach (var document in project.Documents)
        {
            if (await document.GetSyntaxRootAsync() is not CompilationUnitSyntax scanRoot) continue;
            var scanModel = compilation.GetSemanticModel(scanRoot.SyntaxTree);
            foreach (var declaration in scanRoot.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (scanModel.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol) continue;
                if (Implements(symbol, sseEndPoint) && !symbol.IsAbstract && !HasAttribute(symbol, noExport) &&
                    (config.ExportSseEndPointByDefault || HasAttribute(symbol, export)))
                    selectedSseEndPoints.Add(symbol);
                if (Implements(symbol, wsEndPoint) && !symbol.IsAbstract && !HasAttribute(symbol, noExport) &&
                    (config.ExportWsEndPointByDefault || HasAttribute(symbol, export)))
                    selectedWsEndPoints.Add(symbol);
                if (Implements(symbol, sseEvent) && !HasAttribute(symbol, noExport) &&
                    (config.ExportSseEventByDefault || HasAttribute(symbol, export)) &&
                    SseEventContainer.FindPayloadType(symbol) is { } payload)
                {
                    RegisterSsePayload(payload);
                }
                if (Implements(symbol, wsEvent) && !HasAttribute(symbol, noExport) &&
                    (config.ExportWsEventByDefault || HasAttribute(symbol, export)) &&
                    WsEventContainer.FindPayloadType(symbol) is { } wsPayload)
                    RegisterSsePayload(wsPayload);
            }
        }
        List<CompiledHttpRoute>? compiledRoutes = null;
        List<CompiledWsRoute>? compiledWsRoutes = null;
        Task<string>? exportInfo = null;
        var files = new FileToWrite(config);
        foreach (var document in project.Documents)
        {
            if (await document.GetSyntaxRootAsync() is not CompilationUnitSyntax root) continue;
            var model = compilation.GetSemanticModel(root.SyntaxTree);
            foreach (var declaration in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol) continue;
                if (HasAttribute(symbol, noExport)) continue;
                if (Implements(symbol, wsEndPoint) &&
                    (config.ExportWsEndPointByDefault || HasAttribute(symbol, export)))
                    files.RegisterType(new WsEndPointContainer(symbol, declaration, root, model, noExport,
                        config.Ws, compilation));
                else if (Implements(symbol, wsRouter) &&
                    (config.ExportWsRouteByDefault || HasAttribute(symbol, export)))
                {
                    compiledWsRoutes ??= LoadCompiledWsRoutes(await (exportInfo ??= RunExportInfo(config)));
                    files.RegisterType(new WsRouterContainer(symbol, declaration, root, model, noExport,
                        config.Ws, compiledWsRoutes.Where(r => r.ClassName == symbol.ToDisplayString()).ToList()));
                }
                else if (Implements(symbol, wsEvent) &&
                    (config.ExportWsEventByDefault || HasAttribute(symbol, export)))
                    files.RegisterType(new WsEventContainer(symbol, declaration, root, model, noExport,
                        selectedWsEndPoints, compilation));
                else if (Implements(symbol, sseEndPoint) &&
                    (config.ExportSseEndPointByDefault || HasAttribute(symbol, export)))
                    files.RegisterType(new SseEndPointContainer(symbol, declaration, root, model, noExport,
                        config.Sse, compilation));
                else if (Implements(symbol, sseEvent) &&
                    (config.ExportSseEventByDefault || HasAttribute(symbol, export)))
                    files.RegisterType(new SseEventContainer(symbol, declaration, root, model, noExport,
                        compilation, selectedSseEndPoints));
                else if (Implements(symbol, router) &&
                    (config.ExportHttpRouteByDefault || HasAttribute(symbol, export)))
                {
                    compiledRoutes ??= LoadCompiledRoutes(await (exportInfo ??= RunExportInfo(config)));
                    files.RegisterType(new HttpRouterContainer(symbol, declaration, root, model, noExport,
                        config.HttpRouter, compiledRoutes.Where(r => r.ClassName == symbol.ToDisplayString()).ToList()));
                }
                else if (Implements(symbol, storable))
                    files.RegisterType(new StorableContainer(symbol, declaration, root, model, noExport));
                else if (Implements(symbol, genericError) &&
                    (config.ExportErrorsByDefault || HasAttribute(symbol, export)))
                    files.RegisterType(new GenericErrorContainer(symbol, declaration, root, model, noExport));
                else if (Implements(symbol, withError) &&
                    (config.ExportErrorsByDefault || HasAttribute(symbol, export)))
                    files.RegisterType(new WithErrorContainer(symbol, declaration, root, model, noExport));
                else if (HasAttribute(symbol, export) || ssePayloads.Contains(symbol))
                    files.RegisterType(new NormalClassContainer(symbol, declaration, root, model, noExport));
            }
            foreach (var declaration in root.DescendantNodes().OfType<EnumDeclarationSyntax>())
            {
                if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol) continue;
                if (!HasAttribute(symbol, noExport) && (config.ExportEnumByDefault || HasAttribute(symbol, export) ||
                    ssePayloads.Contains(symbol)))
                    files.RegisterType(new EnumContainer(symbol, declaration, root, model, noExport));
            }
        }
        return await files.WriteAll();
    }

    private static bool HasAttribute(ISymbol symbol, INamedTypeSymbol? attribute) => attribute != null &&
        symbol.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute));

    private static bool Implements(INamedTypeSymbol type, INamedTypeSymbol? contract) => contract != null &&
        type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, contract));

    private static async Task<string> RunExportInfo(ProjectConfig config)
    {
        ProcessStartInfo startInfo = new("dotnet")
        {
            ArgumentList = { "run", "--project", config.CsProj, "--framework", config.TargetFramework!, "--", "--export-info" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.Environment.Remove("MSBUILD_EXE_PATH");
        startInfo.Environment.Remove("MSBuildExtensionsPath");
        startInfo.Environment.Remove("MSBuildSDKsPath");
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Impossible de lancer le projet source.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Export des routes compilées impossible : " + await output + Environment.NewLine + await error);
        return await output;
    }

    private static List<CompiledHttpRoute> LoadCompiledRoutes(string text)
    {
        var match = Regex.Match(text, @"--- Routes HTTP ---\s*(.*?)\s*-------------------", RegexOptions.Singleline);
        if (!match.Success)
            throw new InvalidOperationException("Le projet source doit appeler UseAventusExport() apres l enregistrement des routes HTTP.");
        return JsonSerializer.Deserialize<List<CompiledHttpRoute>>(match.Groups[1].Value,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
    }

    private static List<CompiledWsRoute> LoadCompiledWsRoutes(string text)
    {
        var match = Regex.Match(text, @"--- Routes WS ---\s*(.*?)\s*-------------------",
            RegexOptions.Singleline);
        if (!match.Success)
            throw new InvalidOperationException("Le projet source doit appeler UseAventusExport() après UseAventusWebsocket().");
        return JsonSerializer.Deserialize<List<CompiledWsRoute>>(match.Groups[1].Value,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
    }
}
