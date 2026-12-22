using AventusSharp.Data.Attributes;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Localization;
using AventusSharp.Tools;
using AventusSharp.Tools.Attributes;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AventusSharp.Data;

/// <summary>
/// A storable identified by two assigned columns. Declare both columns with
/// <see cref="Attributes.Primary"/> and set their order to match the tuple.
/// </summary>
[ForceInherit]
[NoExport]
public abstract class StorableComposite<T, TFirst, TSecond> : IStorableEntity, IStorable<(TFirst, TSecond)>
    where T : StorableComposite<T, TFirst, TSecond>
    where TFirst : notnull
    where TSecond : notnull
{
    (TFirst, TSecond) IStorable<(TFirst, TSecond)>.Key => ((TFirst, TSecond))TableInfo.ReadCompositeKey(this);

    public static IQueryBuilder<T> StartQuery() => GenericDM.Get<T>().CreateQuery<T>();

    public static async Task<ResultWithError<T>> GetByKeyWithError((TFirst, TSecond) key)
    {
        ResultWithError<T> result = new();
        var manager = result.Extract(() => GenericDM.GetWithError<T>());
        if (manager is IDatabaseDM database)
        {
            result.Result = await result.ExtractAsync(() => database.GetByKeyWithError<T, (TFirst, TSecond)>(key));
        }
        else if (result.Success)
        {
            result.Errors.Add(new DataError(DataErrorCode.DMNotExist,
                AventusTranslations.Get(AventusMessageKeys.Data.ManagerNotFound, typeof(T).Name)));
        }
        return result;
    }

    public static Task<ResultWithError<T>> CreateWithError(T item) => GenericDM.Get<T>().CreateWithError(item);
    public static Task<ResultWithError<T>> UpdateWithError(T item) => GenericDM.Get<T>().UpdateWithError(item);

    public static async Task<ResultWithError<T>> DeleteWithError((TFirst, TSecond) key)
    {
        ResultWithError<T> result = new();
        T? item = await result.ExtractAsync(() => GetByKeyWithError(key));
        if (item != null)
        {
            result.Result = await result.ExtractAsync(() => GenericDM.Get<T>().DeleteWithError(item));
        }
        return result;
    }

    List<DataError> IStorableEntity.ValidateForStorage(StorableAction action) => ValidationRules(action);

    protected virtual List<DataError> ValidationRules(StorableAction action) => new();
}
