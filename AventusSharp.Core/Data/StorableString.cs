using AventusSharp.Data.Attributes;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Localization;
using AventusSharp.Tools;
using AventusSharp.Tools.Attributes;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace AventusSharp.Data;

[NoExport]
public interface IStorableString : IStorable<string>, IStorableEntity
{
    string Id { get; set; }

    string IStorable<string>.Key => Id;
}

public interface IStorableTimestampString : IStorableString
{
    DateTime CreatedDate { get; set; }
    DateTime UpdatedDate { get; set; }
}

[ForceInherit]
[NoExport]
public abstract class StorableTimestampString<T> : StorableString<T>, IStorableTimestampString
    where T : IStorableTimestampString
{
    public DateTime CreatedDate { get; set; }
    public DateTime UpdatedDate { get; set; }
}

[ForceInherit]
[NoExport]
public abstract class StorableString<T> : StorableOperations<T>, IStorableString where T : IStorableString
{
    /// <summary>A key supplied by the caller before creation.</summary>
    [Primary, NotNullable, Size(1, 255)]
    public virtual string Id { get; set; } = "";

    public static T OnlyId(string id)
    {
        T item = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        item.Id = id;
        return item;
    }

    public static Task<ResultWithError<T>> GetByIdWithError(string id) =>
        WithDatabase<T>(database => database.GetByKeyWithError<T, string>(id));

    public static async Task<T?> GetById(string id) => (await GetByIdWithError(id)).Result;

    public static Task<ResultWithError<List<T>>> GetByIdsWithError(List<string> ids) =>
        WithDatabase<List<T>>(database => database.GetByKeysWithError<T, string>(ids));

    public static async Task<ResultWithError<T>> DeleteWithError(string id)
    {
        ResultWithError<T> result = new();
        T? item = await result.ExtractAsync(() => GetByIdWithError(id));
        if (item != null) result.Result = await result.ExtractAsync(() => DeleteWithError(item));
        return result;
    }

    public static async Task<ResultWithError<List<T>>> DeleteWithError(List<string> ids)
    {
        ResultWithError<List<T>> result = new();
        var items = await result.ExtractAsync(() => GetByIdsWithError(ids));
        if (items != null)
        {
            result.Result = await result.ExtractAsync(() => WithManager<List<T>>(manager => manager.DeleteWithError(items)));
        }
        return result;
    }

    public List<DataError> IsValid(StorableAction action) => ValidationRules(action);

    List<DataError> IStorableEntity.ValidateForStorage(StorableAction action) => IsValid(action);

    protected virtual List<DataError> ValidationRules(StorableAction action) => new();

    private static Task<ResultWithError<TResult>> WithDatabase<TResult>(
        Func<IDatabaseDM, Task<ResultWithError<TResult>>> action) =>
        WithManager<TResult>(manager => manager is IDatabaseDM database
            ? action(database)
            : Task.FromResult(new ResultWithError<TResult>
            {
                Errors = [new DataError(DataErrorCode.DMNotExist,
                    AventusTranslations.Get(AventusMessageKeys.Data.ManagerNotFound, typeof(T).Name))]
            }));
}
