using AventusSharp.Data;
using AventusSharp.Hosting;
using AventusSharp.Routes.Attributes;
using AventusSharp.Tools;
using AventusSharp.Tools.Attributes;
using System.Collections.Generic;
using System.Threading.Tasks;
using Path = AventusSharp.Routes.Attributes.Path;

namespace AventusSharp.Routes;

[NoExport]
public abstract class StorableStringRouter<T> : IStorableRouter, IRouter, IEncodedRouteParameters
    where T : IStorableString
{
    protected virtual string StorableName() =>
        typeof(T).IsInterface && typeof(T).Name.StartsWith("I") ? typeof(T).Name[1..] : typeof(T).Name;

    [Get, Path("/[StorableName]")]
    public virtual Task<ResultWithError<List<T>>> GetAll(IAventusContext context) =>
        StorableString<T>.GetAllWithError();

    [Get, Path("/[StorableName]/by-id/{id}")]
    public virtual Task<ResultWithError<T>> GetById(IAventusContext context, string id) =>
        StorableString<T>.GetByIdWithError(id);

    [Post, Path("/[StorableName]/getbyids")]
    public virtual Task<ResultWithError<List<T>>> GetByIds(IAventusContext context, List<string> ids) =>
        StorableString<T>.GetByIdsWithError(ids);

    [Post, Path("/[StorableName]")]
    public virtual Task<ResultWithError<T>> Create(IAventusContext context, T item) =>
        StorableString<T>.CreateWithError(item);

    [Post, Path("/[StorableName]s")]
    public virtual Task<ResultWithError<List<T>>> CreateMany(IAventusContext context, List<T> list) =>
        StorableString<T>.CreateWithError(list);

    [Put, Path("/[StorableName]/by-id/{id}")]
    public virtual Task<ResultWithError<T>> Update(IAventusContext context, string id, T item)
    {
        item.Id = id;
        return StorableString<T>.UpdateWithError(item);
    }

    [Put, Path("/[StorableName]s")]
    public virtual Task<ResultWithError<List<T>>> UpdateMany(IAventusContext context, List<T> list) =>
        StorableString<T>.UpdateWithError(list);

    [Delete, Path("/[StorableName]/by-id/{id}")]
    public virtual async Task<ResultWithError<bool>> Delete(IAventusContext context, string id)
    {
        ResultWithError<bool> result = new();
        await result.RunAsync(() => StorableString<T>.DeleteWithError(id));
        result.Result = result.Success;
        return result;
    }

    [Delete, Path("/[StorableName]s")]
    public virtual async Task<ResultWithError<bool>> DeleteMany(IAventusContext context, List<string> ids)
    {
        ResultWithError<bool> result = new();
        await result.RunAsync(() => StorableString<T>.DeleteWithError(ids));
        result.Result = result.Success;
        return result;
    }
}
