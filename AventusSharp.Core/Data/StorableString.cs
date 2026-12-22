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
public abstract class StorableString<T> : IStorableString where T : IStorableString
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

    public static IQueryBuilder<T> StartQuery() => GenericDM.Get<T>().CreateQuery<T>();

    public static Task<ResultWithError<T>> GetByIdWithError(string id) =>
        WithDatabase<T>(database => database.GetByKeyWithError<T, string>(id));

    public static async Task<T?> GetById(string id) => (await GetByIdWithError(id)).Result;

    public static Task<ResultWithError<List<T>>> GetByIdsWithError(List<string> ids) =>
        WithDatabase<List<T>>(database => database.GetByKeysWithError<T, string>(ids));

    public static Task<ResultWithError<List<T>>> GetAllWithError() =>
        WithManager<List<T>>(manager => manager.GetAllWithError<T>());

    public static Task<ResultWithError<T>> CreateWithError(T value) =>
        WithManager<T>(manager => manager.CreateWithError(value));

    public static Task<ResultWithError<List<T>>> CreateWithError(List<T> values) =>
        WithManager<List<T>>(manager => manager.CreateWithError(values));

    public static async Task<VoidWithError> BulkCreateWithError(List<T> values, BulkCreateOptions? options = null)
    {
        VoidWithError result = new();
        var manager = result.Extract(() => GenericDM.GetWithError<T>());
        if (manager != null) await result.RunAsync(() => manager.BulkCreateWithError(values, options));
        return result;
    }

    public static Task<ResultWithError<T>> UpdateWithError(T value) =>
        WithManager<T>(manager => manager.UpdateWithError(value));

    public static Task<ResultWithError<List<T>>> UpdateWithError(List<T> values) =>
        WithManager<List<T>>(manager => manager.UpdateWithError(values));

    public static Task<ResultWithError<T>> DeleteWithError(T value) =>
        WithManager<T>(manager => manager.DeleteWithError(value));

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

    private static async Task<ResultWithError<TResult>> WithManager<TResult>(
        Func<IGenericDM, Task<ResultWithError<TResult>>> action)
    {
        ResultWithError<TResult> result = new();
        var manager = result.Extract(() => GenericDM.GetWithError<T>());
        if (manager != null) result.Result = await result.ExtractAsync(() => action(manager));
        return result;
    }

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
