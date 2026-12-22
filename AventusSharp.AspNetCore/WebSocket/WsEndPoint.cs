using AventusSharp.Routes;
using AventusSharp.Tools;
using AventusSharp.AspNetCore.Hosting;
using AventusSharp.Tools.Attributes;
using AventusSharp.WebSocket.Event;
using AventusSharp.WebSocket.Request;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Threading;
using Convert = System.Convert;

namespace AventusSharp.WebSocket
{
    public interface IWsEndPoint
    {
        string Path { get; }
        string DefinePath();

        bool Main();
    }

    [NoExport]
    public abstract class WsEndPoint : IWsEndPoint
    {
        internal Dictionary<string, WebSocketRouteInfo> routesInfo = new Dictionary<string, WebSocketRouteInfo>();
        internal readonly ConcurrentDictionary<WebSocketConnection, byte> connections = new();
        private readonly SemaphoreSlim broadcastOrder = new(1, 1);
        private readonly List<Func<WebSocketConnection, string, WebSocketRouterBody, string, Task<bool>>> middlewares = new();
        internal JsonSerializerSettings settings;
        public string Path { get; }

        public WsEndPoint()
        {
            if (settings == null)
            {
                settings = WebSocketMiddleware.config.JSONSettings;
            }
            Path = DefinePath();
        }
        public abstract string DefinePath();

        public virtual bool Main()
        {
            return false;
        }

        protected void setSettings(JsonSerializerSettings settings)
        {
            this.settings = settings;
        }

        /// <summary>
        /// Add action when a request go though this WS instance
        /// </summary>
        /// <param name="action"></param>
        public WsEndPoint Use(Func<WebSocketConnection, string, WebSocketRouterBody, string, Task<bool>> action)
        {
            middlewares.Add(action);
            return this;
        }

        /// <summary>
        /// Authorize the request before accepting the WebSocket handshake.
        /// Return errors to refuse it. The first error code selects the HTTP status
        /// when it is between 400 and 599; other codes use 403.
        /// </summary>
        /// <param name="context"></param>
        /// <returns></returns>
        public virtual VoidWithError CanOpenConnection(HttpContext context)
        {
            return new VoidWithError();
        }

        /// <summary>
        /// Start a new connection WS between server and client
        /// </summary>
        /// <param name="context"></param>
        /// <param name="webSocket"></param>
        /// <returns></returns>
        internal async Task StartNewInstance(HttpContext context, System.Net.WebSockets.WebSocket webSocket)
        {
            WebSocketConnection connection = new(context, webSocket, this);
            connections.TryAdd(connection, 0);
            try
            {
                await OnConnectionOpen(connection);
            }
            catch (Exception ex)
            {
                AventusLogger.Instance.LogError(ex, "Connection with the socket from " + context.Request.Host + " crashed");
            }
            await connection.Start();
        }

        protected virtual Task OnConnectionOpen(WebSocketConnection connection)
        {
            return Task.CompletedTask;
        }
        /// <summary>
        /// Remove connection of WS 
        /// </summary>
        /// <param name="connection"></param>
        public async Task RemoveInstance(WebSocketConnection connection)
        {
            connection.CancelPendingSends();
            try
            {
                if (connections.TryRemove(connection, out _))
                {
                    await OnConnectionClose(connection);
                }
            }
            catch
            {

            }
            try
            {
                connection.GetWebSocket().Dispose();
            }
            catch
            {

            }

        }
        protected virtual Task OnConnectionClose(WebSocketConnection connection)
        {
            return Task.CompletedTask;
        }

        public async Task Stop()
        {
            List<WebSocketConnection> conns = GetConnectionsSnapshot();
            foreach (WebSocketConnection connection in conns)
            {
                await connection.Close();
            }
        }

        /// <summary>
        /// This function is called to route to request to correct route
        /// </summary>
        /// <param name="connection"></param>
        /// <param name="path"></param>
        /// <param name="body"></param>
        /// <param name="uid"></param>
        /// <returns></returns>
        public async Task Route(WebSocketConnection connection, string path, WebSocketRouterBody body, string uid = "")
        {
            ContextAccessor.Current = connection.GetContext();
            RouterMiddleware.AventusContextScope = new AventusContext(connection.GetContext());
            try
            {
                await RouteInternal(connection, path, body, uid);
            }
            catch (Exception exception)
            {
                Exception routeException =
                    exception is System.Reflection.TargetInvocationException
                        invocationException &&
                    invocationException.InnerException is Exception innerException
                        ? innerException
                        : exception;
                WsError error =
                    routeException is AventusException aventusException &&
                    aventusException.Error is WsError wsError
                        ? wsError
                        : new WsError(
                            WsErrorCode.UnknownError,
                            routeException);
                ResultWithWsError<object> result = new();
                result.Errors.Add(error);
                await connection.Send(path, result, uid);
            }
            finally
            {
                AventusSharp.AspNetCore.Hosting.ContextAccessor.Current = null;
                RouterMiddleware.AventusContextScope = null;
            }
        }

        private async Task RouteInternal(WebSocketConnection connection, string path, WebSocketRouterBody body, string uid)
        {
            foreach (Func<WebSocketConnection, string, WebSocketRouterBody, string, Task<bool>> middleware in middlewares)
            {
                if (!await middleware(connection, path, body, uid))
                {
                    AventusSharp.AspNetCore.Hosting.ContextAccessor.Current = null;
                    RouterMiddleware.AventusContextScope = null;
                    return;
                }
            }
            foreach (KeyValuePair<string, WebSocketRouteInfo> infoTemp in routesInfo)
            {
                WebSocketRouteInfo routeInfo = infoTemp.Value;
                string url = path.ToLower();
                Match match = routeInfo.pattern.Match(url);
                if (match.Success)
                {
                    if (WebSocketMiddleware.config.PrintTrigger)
                    {
                        AventusLogger.Instance.LogInformation("trigger " + routeInfo.ToString());
                        AventusLogger.Instance.LogInformation("with body " + body.ToString());
                    }

                    object?[] param = new object[routeInfo.nbParamsFunction];
                    Dictionary<Type, object> wellKnowned = new Dictionary<Type, object>()
                    {
                        {  typeof(WebSocketConnection), connection },
                        {  typeof(WsEndPoint), this },
                        {  typeof(HttpContext), connection.GetContext() },
                        {  typeof(AventusSharp.Hosting.IAventusContext), new AventusSharp.AspNetCore.Hosting.AventusContext(connection.GetContext()) },
                        {  typeof(System.Net.WebSockets.WebSocket), connection.GetWebSocket() },
                    };
                    foreach (WebSocketRouterParameterInfo parameter in routeInfo.parameters.Values)
                    {
                        if (parameter.positionCSharp != -1)
                        {
                            if (parameter.positionUrl == -1)
                            {
                                if (wellKnowned.ContainsKey(parameter.type))
                                {
                                    param[parameter.positionCSharp] = wellKnowned[parameter.type];
                                }
                                else
                                {
                                    object? value = null;
                                    // check if dependancies injection
                                    if (WebSocketMiddleware.injected.ContainsKey(parameter.type))
                                    {
                                        value = WebSocketMiddleware.injected[parameter.type];
                                    }
                                    // check if body
                                    else
                                    {
                                        value = connection.GetContext().RequestServices.GetService(parameter.type);
                                        if (value == null)
                                        {
                                            value = WebSocketMiddleware._externalResolve(parameter.type, connection);
                                            if (value == null)
                                            {
                                                ResultWithWsError<object> bodyPart = body.GetData(parameter.type, parameter.name, parameter.optional);
                                                if (!bodyPart.Success)
                                                {
                                                    await connection.Send(path, bodyPart, uid);
                                                    AventusSharp.AspNetCore.Hosting.ContextAccessor.Current = null;
                                                    RouterMiddleware.AventusContextScope = null;
                                                    return;
                                                }
                                                value = bodyPart.Result;
                                            }
                                        }
                                    }

                                    // error
                                    if (value == null && !parameter.optional)
                                    {
                                        AventusLogger.Instance.LogError("Can't find the parameter " + parameter.name + " for ws request " + url);
                                    }
                                    param[parameter.positionCSharp] = value;
                                }
                            }
                            else
                            {
                                var capture = match.Groups[parameter.positionUrl + 1];
                                bool encodedParameters = routeInfo.router is AventusSharp.Routes.IEncodedRouteParameters
                                    && parameter.type == typeof(string);
                                string value = encodedParameters ? path.Substring(capture.Index, capture.Length) : capture.Value;
                                try
                                {
                                    if (encodedParameters)
                                        param[parameter.positionCSharp] = Uri.UnescapeDataString(value);
                                    else
                                        param[parameter.positionCSharp] = parameter.type == typeof(Guid) && Guid.TryParseExact(value, "D", out Guid guid)
                                            ? guid
                                            : Convert.ChangeType(value, parameter.type);
                                }
                                catch (Exception)
                                {
                                    param[parameter.positionCSharp] = Routes.Form.Tools.DefaultValue(parameter.type);
                                }

                            }
                        }
                    }
                    WebSocketEvent? _event = null;
                    if (routeInfo.action.ReturnType == typeof(void))
                    {
                        routeInfo.action.Invoke(routeInfo.router, param);
                        _event = new EmptyEvent();
                    }
                    else
                    {
                        object? o = routeInfo.action.Invoke(routeInfo.router, param);
                        if (o is Task task)
                        {
                            await (dynamic)task;
                            if (!o.GetType().IsGenericType)
                            {
                                _event = new EmptyEvent();
                            }
                            else
                            {
                                o = ((dynamic)task).Result;
                            }
                        }
                        if (_event == null)
                        {
                            if (o is WebSocketEvent response)
                            {
                                _event = response;
                            }
                            else
                            {
                                _event = new JsonEvent(o);
                            }
                        }
                    }
                    _event.Configure(path, this, connection, uid, routeInfo.eventType, routeInfo.CustomFct);
                    await _event._Emit();
                }
            }
            AventusSharp.AspNetCore.Hosting.ContextAccessor.Current = null;
            RouterMiddleware.AventusContextScope = null;
        }



        /// <summary>
        /// Dispatch a message to all active connections
        /// </summary>
        /// <param name="eventName"></param>
        /// <param name="data"></param>
        /// <param name="uid"></param>
        /// <param name="connections"></param>
        /// <param name="omit"></param>
        /// <returns></returns>
        private async Task Broadcast(string eventName, string data, string? uid = null, List<WebSocketConnection>? connections = null, List<WebSocketConnection>? omit = null)
        {
            try
            {
                JObject toSend = new()
                {
                    { "channel", eventName },
                    { "data", data }
                };
                if (!string.IsNullOrEmpty(uid))
                {
                    toSend.Add("uid", uid);
                }
                byte[] dataToSend = Encoding.UTF8.GetBytes(toSend.ToString(Formatting.None));
                await Broadcast(dataToSend, connections, omit);
            }
            catch (Exception e)
            {
                AventusLogger.Instance.LogError(e, "Can't send the event " + eventName + " though the websocket");
            }
        }

        /// <summary>
        /// Dispatch a message to all active connections
        /// </summary>
        /// <param name="eventName"></param>
        /// <param name="o"></param>
        /// <param name="uid"></param>
        /// <param name="connections"></param>
        /// <param name="omit"></param>
        /// <returns></returns>
        private async Task Broadcast(string eventName, JObject o, string? uid = null, List<WebSocketConnection>? connections = null, List<WebSocketConnection>? omit = null)
        {
            try
            {
                string data = o.ToString(Formatting.None);
                await Broadcast(eventName, data, uid, connections, omit);
            }
            catch (Exception e)
            {
                AventusLogger.Instance.LogError(e, "Can't send the event " + eventName + " though the websocket");
            }
        }

        /// <summary>
        /// Dispatch a message to all active connections
        /// </summary>
        /// <param name="dataToSend"></param>
        /// <param name="connections"></param>
        /// <param name="omit"></param>
        /// <returns></returns>
        private async Task Broadcast(byte[] dataToSend, List<WebSocketConnection>? connections = null, List<WebSocketConnection>? omit = null)
        {
            try
            {
                if (omit == null)
                {
                    omit = new();
                }

                if (connections == null)
                {
                    connections = GetConnectionsSnapshot();
                }

                HashSet<WebSocketConnection> excluded = new(omit);
                await broadcastOrder.WaitAsync();
                try
                {
                    await ConcurrentBroadcast.Send(
                        connections.ToList().Where(conn => !excluded.Contains(conn)),
                        async conn =>
                        {
                            if (conn.GetWebSocket().State != System.Net.WebSockets.WebSocketState.Open)
                            {
                                await RemoveInstance(conn);
                            }
                            else
                            {
                                await conn.Send(dataToSend);
                            }
                        },
                        error => AventusLogger.Instance.LogError(error, "Can't send data though the websocket")
                    );
                }
                finally { broadcastOrder.Release(); }
            }
            catch (Exception e)
            {
                AventusLogger.Instance.LogError(e, "Can't send data though the websocket");
            }
        }


        /// <summary>
        /// Dispatch a message to all active connections
        /// </summary>
        /// <param name="eventName"></param>
        /// <param name="obj"></param>
        /// <param name="uid"></param>
        /// <param name="connections"></param>
        /// <param name="omit"></param>
        /// <returns></returns>
        public async Task Broadcast(string eventName, object? obj = null, string? uid = null, List<WebSocketConnection>? connections = null, List<WebSocketConnection>? omit = null)
        {
            try
            {
                if (obj != null)
                {
                    string json = JsonConvert.SerializeObject(obj, settings);
                    await Broadcast(eventName, json, uid, connections, omit);
                }
                else
                {
                    await Broadcast(eventName, new JObject(), uid, connections, omit);
                }

            }
            catch (Exception e)
            {
                AventusLogger.Instance.LogError(e, "Can't send the event " + eventName + " though the websocket");
            }
        }

        internal List<WebSocketConnection> GetConnectionsSnapshot()
        {
            return connections.Keys.ToList();
        }

        internal bool TrackConnection(WebSocketConnection connection)
        {
            return connections.TryAdd(connection, 0);
        }

    }

    [NoExport]
    public sealed class DefaultWsEndPoint : WsEndPoint
    {
        public override string DefinePath()
        {
            return "/ws";
        }
    }
}
