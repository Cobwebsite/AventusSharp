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

namespace AventusSharp.Data
{
    [NoExport]
    public interface IStorableGuid : IStorable<Guid>, IStorableEntity
    {
        Guid Id { get; set; }

        Guid IStorable<Guid>.Key => Id;
    }

    public interface IStorableTimestampGuid : IStorableGuid
    {
        DateTime CreatedDate { get; set; }
        DateTime UpdatedDate { get; set; }
    }

    [ForceInherit]
    [NoExport]
    public abstract class StorableTimestampGuid<T> : StorableGuid<T>, IStorableTimestampGuid where T : IStorableTimestampGuid
    {
        public DateTime CreatedDate { get; set; }
        public DateTime UpdatedDate { get; set; }
    }

    [ForceInherit]
    [NoExport]
    public abstract class StorableGuid<T> : IStorableGuid where T : IStorableGuid
    {
        [Primary]
        public virtual Guid Id { get; set; } = Guid.CreateVersion7();

        public static T OnlyId(Guid id)
        {
            T el = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
            el.Id = id;
            return el;
        }

        public static async Task<ResultWithError<T>> GetByIdWithError(Guid id)
        {
            ResultWithError<T> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager is IDatabaseDM databaseDM)
            {
                result.Result = await result.ExtractAsync(() => databaseDM.GetByKeyWithError<T, Guid>(id));
            }
            else if (result.Success)
            {
                result.Errors.Add(new DataError(DataErrorCode.DMNotExist, AventusTranslations.Get(AventusMessageKeys.Data.ManagerNotFound, typeof(T).Name)));
            }
            return result;
        }

        public static async Task<T?> GetById(Guid id)
        {
            return (await GetByIdWithError(id)).Result;
        }

        public static async Task<ResultWithError<List<T>>> GetAllWithError()
        {
            ResultWithError<List<T>> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager != null)
            {
                result.Result = await result.ExtractAsync(() => manager.GetAllWithError<T>());
            }
            return result;
        }

        public static async Task<ResultWithError<List<T>>> GetByIdsWithError(List<Guid> ids)
        {
            ResultWithError<List<T>> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager is IDatabaseDM databaseDM)
            {
                result.Result = await result.ExtractAsync(() => databaseDM.GetByKeysWithError<T, Guid>(ids));
            }
            else if (result.Success)
            {
                result.Errors.Add(new DataError(DataErrorCode.DMNotExist, AventusTranslations.Get(AventusMessageKeys.Data.ManagerNotFound, typeof(T).Name)));
            }
            return result;
        }

        public static async Task<ResultWithError<T>> CreateWithError(T value)
        {
            ResultWithError<T> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager != null)
            {
                result.Result = await result.ExtractAsync(() => manager.CreateWithError(value));
            }
            return result;
        }

        public static async Task<ResultWithError<T>> UpdateWithError(T value)
        {
            ResultWithError<T> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager != null)
            {
                result.Result = await result.ExtractAsync(() => manager.UpdateWithError(value));
            }
            return result;
        }

        public static async Task<ResultWithError<T>> DeleteWithError(T value)
        {
            ResultWithError<T> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager != null)
            {
                result.Result = await result.ExtractAsync(() => manager.DeleteWithError(value));
            }
            return result;
        }

        public static async Task<ResultWithError<List<T>>> CreateWithError(List<T> values)
        {
            ResultWithError<List<T>> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager != null)
            {
                result.Result = await result.ExtractAsync(() => manager.CreateWithError(values));
            }
            return result;
        }

        public static async Task<ResultWithError<List<T>>> UpdateWithError(List<T> values)
        {
            ResultWithError<List<T>> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager != null)
            {
                result.Result = await result.ExtractAsync(() => manager.UpdateWithError(values));
            }
            return result;
        }

        public static async Task<ResultWithError<T>> DeleteWithError(Guid id)
        {
            ResultWithError<T> result = new();
            T? item = await result.ExtractAsync(() => GetByIdWithError(id));
            if (item != null)
            {
                result.Result = await result.ExtractAsync(() => DeleteWithError(item));
            }
            return result;
        }

        public static async Task<ResultWithError<List<T>>> DeleteWithError(List<Guid> ids)
        {
            ResultWithError<List<T>> result = new();
            IGenericDM? manager = result.Extract(() => GenericDM.GetWithError<T>());
            if (manager != null)
            {
                List<T>? items = await result.ExtractAsync(() => GetByIdsWithError(ids));
                if (items != null)
                {
                    result.Result = await result.ExtractAsync(() => manager.DeleteWithError(items));
                }
            }
            return result;
        }

        public List<DataError> IsValid(StorableAction action)
        {
            return ValidationRules(action);
        }

        List<DataError> IStorableEntity.ValidateForStorage(StorableAction action) => IsValid(action);

        protected virtual List<DataError> ValidationRules(StorableAction action)
        {
            return new List<DataError>();
        }
    }
}
