using AventusSharp.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace AventusSharp.AspNetCore.Hosting;

public sealed class AventusRequest : IAventusRequest
{
    private readonly HttpRequest request;

    public string Method
    {
        get => request.Method;
        set => request.Method = value;
    }
    public string Path
    {
        get => request.Path.Value ?? string.Empty;
        set => request.Path = value;
    }
    public string RawPath
    {
        get
        {
            var raw = request.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget;
            if (string.IsNullOrEmpty(raw) || raw[0] != '/') return Path;
            int queryIndex = raw.IndexOf('?');
            if (queryIndex >= 0) raw = raw[..queryIndex];
            string pathBase = request.PathBase.ToUriComponent();
            return raw.StartsWith(pathBase + "/", System.StringComparison.OrdinalIgnoreCase)
                ? raw[pathBase.Length..]
                : raw;
        }
    }
    public string QueryString
    {
        get => request.QueryString.Value ?? string.Empty;
        set => request.QueryString = new QueryString(value);
    }
    public string? ContentType
    {
        get => request.ContentType;
        set => request.ContentType = value;
    }
    public long? ContentLength
    {
        get => request.ContentLength;
        set => request.ContentLength = value;
    }
    public Stream Body
    {
        get => request.Body;
        set => request.Body = value;
    }
    public IDictionary<string, string[]> Headers { get; }

    public AventusRequest(HttpRequest request)
    {
        this.request = request;
        Headers = new HeaderDictionary(request.Headers);
    }
}
