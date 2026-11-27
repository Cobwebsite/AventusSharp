using AventusSharp.Routes;
using AventusSharp.WebSocket;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CSharpToTypescript
{
    internal class ProjectConfig
    {
        public string csProj = @"D:\Aventus\AventusSharp\AventusSharp\AventusSharp.csproj";
        public string outputPath = @"D:\Aventus\AventusSharp\AventusSharp\AventusJs\src";
        public bool exportEnumByDefault = false;
        public bool exportStorableByDefault = true;
        public bool exportHttpRouteByDefault = true;
        public bool exportWsEndPointByDefault = true;
        public bool exportWsEventByDefault = true;
        public bool exportSseEndPointByDefault = true;
        public bool exportSseEventByDefault = true;
        public bool exportWsRouteByDefault = true;
        public bool exportErrorsByDefault = true;

        public List<string> packagesExport = new();
        public List<string> internalAssemblies = new();

        private string? _basedir;
        public Assembly? compiledAssembly;
        public string outputDir = "";
        public Dictionary<string, List<RouteExposeHttp>> routesHttp = new();
        public Dictionary<string, List<WsExpose>> routesWs = new();
        public string baseDir
        {
            get
            {
                _basedir ??= Path.GetDirectoryName(csProj) ?? "";
                return _basedir;
            }
        }
        public bool useNamespace = true;
        private string configPathDir = "";

        public ProjectConfigReplacer replacer = new ProjectConfigReplacer();
        public ProjectConfigHttpRouter httpRouter = new ProjectConfigHttpRouter();
        public ProjectConfigWsEndpoint wsEndpoint = new ProjectConfigWsEndpoint();
        public ProjectConfigSseEndpoint sseEndpoint = new();

        public ProjectConfig()
        {
        }


        public void Prepare(string configPath)
        {
            string? configPathDir = Path.GetDirectoryName(configPath);
            if (configPathDir != null)
            {
                this.configPathDir = configPathDir;
                csProj = AbsoluteUrl(csProj);
                outputPath = AbsoluteUrl(outputPath);
            }
        }

        public string AbsoluteUrl(string url)
        {
            if (url.StartsWith("."))
            {
                return Path.GetFullPath(Path.Combine(configPathDir, url));
            }
            return url;
        }

    }

    #region http

    public class ProjectConfigHttpRouter
    {
        public bool useCompiledDll = false;
        public bool createRouter = false;
        public bool cacheByDefault = false;
        public bool clearCacheFct = false;
        public string routerName = "GeneratedRouter";
        public string uri = "";
        public string? host;
        public string parent = "Aventus.HttpRouter";
        public string? parentFile;
        [JsonProperty("namespace")]
        public string? _namespace = "Routes";
        public bool addFormData = false;

        public DefaultUrlConfig defaultUrl = new();
    }

    public class ProjectConfigWsEndpoint
    {
        public bool useCompiledDll = false;
        public string prefix = "";
        public string? host;
        public int? port;
        public bool? useHttps;
        public string parent = "AventusSharp.WebSocket.EndPoint";
        public string? parentFile;
    }
    public class ProjectConfigSseEndpoint
    {
        public string? host;
        public int? port;
        public bool? useHttps;
        public bool? withCredentials;
        public bool listenOnBoot = false;
        public string parent = "AventusSharp.SSE.EndPoint";
    }
    #endregion


    #region replacer

    public class ProjectConfigReplacer
    {
        public ProjectConfigReplacerPart all = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart genericError = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart httpRouter = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart normalClass = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart storable = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart withError = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart wsEndPoint = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart wsEvent = new ProjectConfigReplacerPart();
        public ProjectConfigReplacerPart sseEndPoint = new();
        public ProjectConfigReplacerPart sseEvent = new();
        public ProjectConfigReplacerPart wsRouter = new ProjectConfigReplacerPart();

    }

    public class ProjectConfigReplacerPart
    {
        public Dictionary<string, ProjectConfigReplacerInfo> type = new Dictionary<string, ProjectConfigReplacerInfo>();
        public Dictionary<string, ProjectConfigReplacerInfo> result = new Dictionary<string, ProjectConfigReplacerInfo>();
    }

    public class ProjectConfigReplacerInfo
    {
        public string result = "";
        public string file = "";
        public bool useTypeImport = false;
    }

    #endregion
}
