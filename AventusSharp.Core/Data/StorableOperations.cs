using AventusSharp.Data.Manager;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Tools;
using AventusSharp.Tools.Attributes;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace AventusSharp.Data;

[NoExport]
public abstract class StorableOperations<T> where T : IStorableEntity
{
    public static void EnableDebug()
    {
        var st = DBStorage.GetFrom<T>();
        if (st != null)
        {
            st.Debug = true;
        }
    }
    public static void DisableDebug()
    {
        var st = DBStorage.GetFrom<T>();
        if (st != null)
        {
            st.Debug = false;
        }
    }
    public static IQueryBuilder<T> StartQuery()
    {
        return GenericDM.Get<T>().StartQuery<T>();
    }

    public static ICreateBuilder<T> StartCreate()
    {
        return GenericDM.Get<T>().StartCreate<T>();
    }

    public static IUpdateBuilder<T> StartUpdate()
    {
        return GenericDM.Get<T>().StartUpdate<T>();
    }

    public static IDeleteBuilder<T> StartDelete()
    {
        return GenericDM.Get<T>().StartDelete<T>();
    }

    public static IExistBuilder<T> StartExist()
    {
        return GenericDM.Get<T>().StartExist<T>();
    }

    public static Task<List<T>> GetAll()
    {
        return GenericDM.Get<T>().GetAll<T>();
    }

    public static Task<ResultWithError<List<T>>> GetAllWithError()
    {
        return WithManager<List<T>>(manager => manager.GetAllWithError<T>());
    }

    public static Task<List<T>> Where(Expression<Func<T, bool>> func)
    {
        return GenericDM.Get<T>().Where(func);
    }

    public static Task<ResultWithError<List<T>>> WhereWithError(Expression<Func<T, bool>> func)
    {
        return WithManager<List<T>>(manager => manager.WhereWithError(func));
    }

    public static Task<T?> Single(Expression<Func<T, bool>> func)
    {
        return GenericDM.Get<T>().Single(func);
    }

    public static Task<ResultWithError<T>> SingleWithError(Expression<Func<T, bool>> func)
    {
        return WithManager<T>(manager => manager.SingleWithError(func));
    }

    public static Task<bool> Exist(Expression<Func<T, bool>> func)
    {
        return GenericDM.Get<T>().Exist(func);
    }

    public static Task<ResultWithError<bool>> ExistWithError(Expression<Func<T, bool>> func)
    {
        return WithManager<bool>(manager => manager.ExistWithError(func));
    }

    public static Task<T?> Create(T? value)
    {
        if (value == null)
        {
            return Task.FromResult<T?>(default);
        }
        return GenericDM.Get<T>().Create(value);
    }

    public static Task<List<T>> Create(List<T>? values)
    {
        if (values == null || values.Count == 0)
        {
            return Task.FromResult(new List<T>());
        }
        return GenericDM.Get<T>().Create(values);
    }

    public static Task<ResultWithError<T>> CreateWithError(T value)
    {
        return WithManager<T>(manager => manager.CreateWithError(value));
    }

    public static Task<ResultWithError<List<T>>> CreateWithError(List<T>? values)
    {
        if (values == null || values.Count == 0)
        {
            return Task.FromResult(new ResultWithError<List<T>> { Result = [] });
        }
        return WithManager<List<T>>(manager => manager.CreateWithError(values));
    }

    public static async Task<bool> BulkCreate(List<T> values, BulkCreateOptions? options = null)
    {
        return (await BulkCreateWithError(values, options)).Success;
    }

    public static async Task<VoidWithError> BulkCreateWithError(List<T> values, BulkCreateOptions? options = null)
    {
        VoidWithError result = new();
        var manager = result.Extract(() => GenericDM.GetWithError<T>());
        if (manager != null) await result.RunAsync(() => manager.BulkCreateWithError(values, options));
        return result;
    }

    public static async Task<T?> Update(T? value)
    {
        if (value == null)
        {
            return default;
        }
        return await GenericDM.Get<T>().Update(value);
    }

    public static Task<List<T>> Update(List<T>? values)
    {
        if (values == null || values.Count == 0)
        {
            return Task.FromResult(new List<T>());
        }
        return GenericDM.Get<T>().Update(values);
    }

    public static Task<ResultWithError<T>> UpdateWithError(T value)
    {
        return WithManager<T>(manager => manager.UpdateWithError(value));
    }

    public static Task<ResultWithError<List<T>>> UpdateWithError(List<T>? values)
    {
        if (values == null || values.Count == 0)
        {
            return Task.FromResult(new ResultWithError<List<T>> { Result = [] });
        }
        return WithManager<List<T>>(manager => manager.UpdateWithError(values));
    }

    public static async Task<T?> Delete(T? value)
    {
        if (value == null)
        {
            return default;
        }
        return await GenericDM.Get<T>().Delete(value);
    }

    public static Task<List<T>> Delete(List<T>? values)
    {
        if (values == null || values.Count == 0)
        {
            return Task.FromResult(new List<T>());
        }
        return GenericDM.Get<T>().Delete(values);
    }

    public static Task<ResultWithError<T>> DeleteWithError(T value)
    {
        return WithManager<T>(manager => manager.DeleteWithError(value));
    }

    public static Task<ResultWithError<List<T>>> DeleteWithError(List<T>? values)
    {
        if (values == null || values.Count == 0)
        {
            return Task.FromResult(new ResultWithError<List<T>> { Result = [] });
        }
        return WithManager<List<T>>(manager => manager.DeleteWithError(values));
    }

    protected static async Task<ResultWithError<TResult>> WithManager<TResult>(
        Func<IGenericDM, Task<ResultWithError<TResult>>> action)
    {
        ResultWithError<TResult> result = new();
        var manager = result.Extract(() => GenericDM.GetWithError<T>());
        if (manager != null) result.Result = await result.ExtractAsync(() => action(manager));
        return result;
    }
}
