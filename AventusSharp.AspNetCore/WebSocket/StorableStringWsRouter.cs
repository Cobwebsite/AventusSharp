using AventusSharp.Data;
using AventusSharp.Data.Manager;
using AventusSharp.Hosting;
using AventusSharp.Routes;
using AventusSharp.Tools;
using AventusSharp.Tools.Attributes;
using AventusSharp.WebSocket.Attributes;
using AventusSharp.WebSocket.Event;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Path = AventusSharp.WebSocket.Attributes.Path;

namespace AventusSharp.WebSocket;

[NoExport]
public abstract class StorableStringWsRouter<T> : WsRouter, IStorableWsRouter, IEncodedRouteParameters
    where T : IStorableString
{
    private readonly AsyncLocal<bool> broadcasting = new();
    protected IGenericDM<T>? DM { get; }

    protected StorableStringWsRouter()
    {
        DM = GetDM();
        if (DM == null) return;
        DM.OnCreated += result =>
        {
            if (!broadcasting.Value) TriggerEvent(new StorableWsRoute_CreateMany<T>(result, StorableName));
        };
        DM.OnUpdated += result =>
        {
            if (!broadcasting.Value) TriggerEvent(new StorableWsRoute_UpdateMany<T>(result, StorableName));
        };
        DM.OnDeleted += result =>
        {
            if (!broadcasting.Value) TriggerEvent(new StorableWsRoute_DeleteManyString(DeletedKeys(result), StorableName));
        };
    }

    protected abstract IGenericDM<T>? GetDM();

    protected virtual string StorableName() =>
        typeof(T).IsInterface && typeof(T).Name.StartsWith("I") ? typeof(T).Name[1..] : typeof(T).Name;

    [Path("/[StorableName]")]
    public virtual Task<ResultWithError<List<T>>> GetAll(IAventusContext context) =>
        StorableString<T>.GetAllWithError();

    [Path("/[StorableName]/by-id/{id}")]
    public virtual Task<ResultWithError<T>> GetById(IAventusContext context, string id) =>
        StorableString<T>.GetByIdWithError(id);

    [Path("/[StorableName]/getbyids")]
    public virtual Task<ResultWithError<List<T>>> GetByIds(IAventusContext context, List<string> ids) =>
        StorableString<T>.GetByIdsWithError(ids);

    [Path("/[StorableName]/Create"), Broadcast]
    public virtual Task<ResultWithError<T>> Create(IAventusContext context, T request) =>
        BroadcastOnce(() => StorableString<T>.CreateWithError(request));

    [Path("/[StorableName]/CreateMany"), Broadcast]
    public virtual async Task<StorableWsRoute_CreateMany<T>> CreateMany(IAventusContext context, List<T> list) =>
        new(await BroadcastOnce(() => StorableString<T>.CreateWithError(list)), StorableName);

    [Path("/[StorableName]/by-id/{id}/Update"), Broadcast]
    public virtual Task<ResultWithError<T>> Update(IAventusContext context, string id, T request)
    {
        request.Id = id;
        return BroadcastOnce(() => StorableString<T>.UpdateWithError(request));
    }

    [Path("/[StorableName]/UpdateMany"), Broadcast]
    public virtual async Task<StorableWsRoute_UpdateMany<T>> UpdateMany(IAventusContext context, List<T> list) =>
        new(await BroadcastOnce(() => StorableString<T>.UpdateWithError(list)), StorableName);

    [Path("/[StorableName]/by-id/{id}/Delete"), Broadcast]
    public virtual async Task<ResultWithError<string>> Delete(IAventusContext context, string id)
    {
        ResultWithError<string> result = new();
        var deleted = await result.ExtractAsync(() => BroadcastOnce(() => StorableString<T>.DeleteWithError(id)));
        if (deleted != null) result.Result = deleted.Id;
        return result;
    }

    [Path("/[StorableName]/DeleteMany"), Broadcast]
    public virtual async Task<StorableWsRoute_DeleteManyString> DeleteMany(IAventusContext context, List<string> ids) =>
        new(DeletedKeys(await BroadcastOnce(() => StorableString<T>.DeleteWithError(ids))), StorableName);

    private async Task<TResult> BroadcastOnce<TResult>(Func<Task<TResult>> action)
    {
        bool previous = broadcasting.Value;
        broadcasting.Value = true;
        try
        {
            return await action();
        }
        finally
        {
            broadcasting.Value = previous;
        }
    }

    private static ResultWithError<List<string>> DeletedKeys(ResultWithError<List<T>> deleted) =>
        new() { Errors = deleted.Errors, Result = deleted.Result?.Select(item => item.Id).ToList() };
}

[Path("/[StorableName]/DeleteMany")]
public class StorableWsRoute_DeleteManyString : WsEvent<ResultWithError<List<string>>>
{
    private readonly ResultWithError<List<string>> result;
    private readonly Func<string> storableName;

    public StorableWsRoute_DeleteManyString() : this(new(), () => "")
    {
    }

    public StorableWsRoute_DeleteManyString(ResultWithError<List<string>> result, Func<string> storableName)
    {
        this.result = result;
        this.storableName = storableName;
    }

    protected string StorableName() => storableName();

    protected override Task<ResultWithError<List<string>>> Prepare() => Task.FromResult(result);
}
