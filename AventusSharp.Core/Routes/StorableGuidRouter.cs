using AventusSharp.Data;
using AventusSharp.Routes.Attributes;
using Path = AventusSharp.Routes.Attributes.Path;
using AventusSharp.Routes.Response;
using AventusSharp.Routes.Request;
using AventusSharp.Tools;
using AventusSharp.Hosting;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using AventusSharp.Tools.Attributes;

namespace AventusSharp.Routes
{
    [NoExport]
    public abstract class StorableGuidRouter<T, U, R, S> : IStorableRouter, IRouter
        where T : IStorableGuid
        where U : Request.Request
        where R : Resource
        where S : Resource
    {
        /// <summary>
        /// Define the name of the object for the url
        /// </summary>
        /// <returns></returns>
        protected virtual string StorableName()
        {
            Type t = typeof(T);
            string name = t.Name;
            if (t.IsInterface)
            {
                if (name.StartsWith("I"))
                {
                    return name.Substring(1);
                }
            }
            return name;
        }


        [Get, Path("/[StorableName]")]
        public virtual async Task<ResultWithError<List<R>>> GetAll(IAventusContext context)
        {
            ResultWithError<List<R>> result = new();
            List<T>? list = await result.ExtractAsync(() => DM_GetAll(context));
            if (list != null)
            {
                result.Result = new();
                foreach (T item in list)
                {
                    result.Result.Add(ConvertResource(context, item));
                }
            }
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_GetAll(IAventusContext context)
        {
            return (await StorableGuid<T>.GetAllWithError()).ToGeneric();
        }

        [Post, Path("/[StorableName]")]
        public virtual async Task<ResultWithError<S>> Create(IAventusContext context, U item)
        {
            T entity = ConvertRequest(context, item);
            ResultWithError<S> result = new ResultWithError<S>();
            T? temp = await result.ExtractAsync(() => DM_Create(context, entity));
            if (temp != null)
            {
                result.Result = ConvertResourceDetails(context, temp);
            }
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Create(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.CreateWithError(item)).ToGeneric();
        }

        [Post, Path("/[StorableName]s")]
        public virtual async Task<ResultWithError<List<S>>> CreateMany(IAventusContext context, List<U> list)
        {
            List<T> _list = new();
            foreach (U item in list)
            {
                _list.Add(ConvertRequest(context, item));
            }
            ResultWithError<List<S>> result = new();
            List<T>? listTemp = await result.ExtractAsync(() => DM_CreateMany(context, _list));
            if (listTemp != null)
            {
                result.Result = new();
                foreach (T item in listTemp)
                {
                    result.Result.Add(ConvertResourceDetails(context, item));
                }
            }

            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_CreateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.CreateWithError(list)).ToGeneric();
        }

        [Get, Path("/[StorableName]/{id}")]
        public virtual async Task<ResultWithError<S>> GetById(IAventusContext context, Guid id)
        {
            ResultWithError<S> result = new();
            T? item = await result.ExtractAsync(() => DM_GetById(context, id));
            if (item != null)
            {
                if (item.Id != id)
                {
                    AventusLogger.Instance.LogError("Impossible " + StorableName() + ": get " + item.Id + " instead of " + id);
                }
                result.Result = ConvertResourceDetails(context, item);
            }
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_GetById(IAventusContext context, Guid id)
        {
            return (await StorableGuid<T>.GetByIdWithError(id)).ToGeneric();
        }

        [Post, Path("/[StorableName]/getbyids")]
        public virtual async Task<ResultWithError<List<S>>> GetByIds(IAventusContext context, List<Guid> ids)
        {
            ResultWithError<List<S>> result = new();
            List<T>? listTemp = await result.ExtractAsync(() => DM_GetByIds(context, ids));
            if (listTemp != null)
            {
                List<S> list = new();
                foreach (T item in listTemp)
                {
                    list.Add(ConvertResourceDetails(context, item));
                }
                result.Result = list;
            }
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_GetByIds(IAventusContext context, List<Guid> ids)
        {
            return (await StorableGuid<T>.GetByIdsWithError(ids)).ToGeneric();
        }

        [Put]
        [Path("/[StorableName]/{id}")]
        public virtual async Task<ResultWithError<S>> Update(IAventusContext context, Guid id, U item)
        {
            ResultWithError<S> result = new();
            T entity = ConvertRequest(context, item);
            entity.Id = id;
            T? temp = await result.ExtractAsync(() => DM_Update(context, entity));
            if (temp != null)
            {
                result.Result = ConvertResourceDetails(context, temp);
            }
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Update(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.UpdateWithError(item)).ToGeneric();
        }

        [Put]
        [Path("/[StorableName]s")]
        public virtual async Task<ResultWithError<List<S>>> UpdateMany(IAventusContext context, List<U> list)
        {
            ResultWithError<List<S>> result = new();
            List<T> _list = new();
            foreach (U item in list)
            {
                _list.Add(ConvertRequest(context, item));
            }
            List<T>? listTemp = await result.ExtractAsync(() => DM_UpdateMany(context, _list));
            if (listTemp != null)
            {
                result.Result = new List<S>();
                foreach (T item in listTemp)
                {
                    result.Result.Add(ConvertResourceDetails(context, item));
                }
            }

            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_UpdateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.UpdateWithError(list)).ToGeneric();
        }

        [Delete, Path("/[StorableName]/{id}")]
        public virtual async Task<ResultWithError<bool>> Delete(IAventusContext context, Guid id)
        {
            ResultWithError<bool> result = new();
            await result.RunAsync(() => DM_Delete(context, id));
            result.Result = result.Success;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Delete(IAventusContext context, Guid id)
        {
            return (await StorableGuid<T>.DeleteWithError(id)).ToGeneric();
        }

        [Delete, Path("/[StorableName]s")]
        public virtual async Task<ResultWithError<bool>> DeleteMany(IAventusContext context, List<Guid> ids)
        {
            ResultWithError<bool> result = new();
            await result.RunAsync(() => DM_DeleteMany(context, ids));
            result.Result = result.Success;
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_DeleteMany(IAventusContext context, List<Guid> ids)
        {
            return (await StorableGuid<T>.DeleteWithError(ids)).ToGeneric();
        }

        protected virtual T ConvertRequest(IAventusContext context, U item)
        {
            return Binder.AutoBind<T>(item);
        }
        protected virtual R ConvertResource(IAventusContext context, T item)
        {
            return Binder.AutoBind<R>(item);
        }
        protected virtual S ConvertResourceDetails(IAventusContext context, T item)
        {
            return Binder.AutoBind<S>(item);
        }

    }

    [NoExport]
    public abstract class StorableGuidRouter<T, U, R> : StorableGuidRouter<T, U, R, R>
       where T : IStorableGuid
       where U : Request.Request
       where R : Resource
    {
        protected override sealed R ConvertResourceDetails(IAventusContext context, T item)
        {
            return ConvertResource(context, item);
        }
    }
    
    [NoExport]
    public abstract class StorableGuidRouter<T> : IStorableRouter, IRouter where T : IStorableGuid
    {
        /// <summary>
        /// Define the name of the object for the url
        /// </summary>
        /// <returns></returns>
        protected virtual string StorableName()
        {
            Type t = typeof(T);
            string name = t.Name;
            if (t.IsInterface)
            {
                if (name.StartsWith("I"))
                {
                    return name.Substring(1);
                }
            }
            return name;
        }


        [Get, Path("/[StorableName]")]
        public virtual async Task<ResultWithError<List<T>>> GetAll(IAventusContext context)
        {
            ResultWithError<List<T>> result = await DM_GetAll(context);
            if (result.Result != null)
            {
                List<T> list = new();
                foreach (T item in result.Result)
                {
                    list.Add(OnSend(context, item));
                }
                result.Result = list;
            }
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_GetAll(IAventusContext context)
        {
            return (await StorableGuid<T>.GetAllWithError()).ToGeneric();
        }

        [Post, Path("/[StorableName]")]
        public virtual async Task<ResultWithError<T>> Create(IAventusContext context, T item)
        {
            item = OnReceive(context, item);
            ResultWithError<T> result = await DM_Create(context, item);
            if (result.Result != null)
            {
                result.Result = OnSend(context, item);
            }
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Create(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.CreateWithError(item)).ToGeneric();
        }

        [Post, Path("/[StorableName]s")]
        public virtual async Task<ResultWithError<List<T>>> CreateMany(IAventusContext context, List<T> list)
        {
            List<T> _list = new();
            foreach (T item in list)
            {
                _list.Add(OnReceive(context, item));
            }
            ResultWithError<List<T>> result = await DM_CreateMany(context, _list);
            if (result.Result != null)
            {
                List<T> listTemp = new();
                foreach (T item in result.Result)
                {
                    listTemp.Add(OnSend(context, item));
                }
                result.Result = listTemp;
            }

            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_CreateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.CreateWithError(list)).ToGeneric();
        }

        [Get, Path("/[StorableName]/{id}")]
        public virtual async Task<ResultWithError<T>> GetById(IAventusContext context, Guid id)
        {
            ResultWithError<T> result = await DM_GetById(context, id);
            if (result.Result != null)
            {
                if (result.Result.Id != id)
                {
                    AventusLogger.Instance.LogError("Impossible " + StorableName() + ": get " + result.Result.Id + " instead of " + id);
                }
                result.Result = OnSend(context, result.Result);
            }
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_GetById(IAventusContext context, Guid id)
        {
            return (await StorableGuid<T>.GetByIdWithError(id)).ToGeneric();
        }

        [Post, Path("/[StorableName]/getbyids")]
        public virtual async Task<ResultWithError<List<T>>> GetByIds(IAventusContext context, List<Guid> ids)
        {
            ResultWithError<List<T>> result = await DM_GetByIds(context, ids);
            if (result.Result != null)
            {
                List<T> list = new();
                foreach (T item in result.Result)
                {
                    list.Add(OnSend(context, item));
                }
                result.Result = list;
            }
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_GetByIds(IAventusContext context, List<Guid> ids)
        {
            return (await StorableGuid<T>.GetByIdsWithError(ids)).ToGeneric();
        }

        [Post, Path("/[StorableName]/search")]
        public virtual async Task<ResultWithError<List<T>>> Search(IAventusContext context, string search, List<string> fields, int limit = -1, int page = 0)
        {
            ResultWithError<List<T>> result = await DM_Search(context, search, fields, limit, page);
            if (result.Result != null)
            {
                List<T> list = new();
                foreach (T item in result.Result)
                {
                    list.Add(OnSend(context, item));
                }
                result.Result = list;
            }
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_Search(IAventusContext context, string search, List<string> fields, int limit, int page)
        {
            ResultWithError<List<T>> result = new();
            var manager = result.Extract(() => AventusSharp.Data.Manager.GenericDM.GetWithError<T>());
            if (manager != null)
            {
                var query = manager.CreateQuery<T>().Where(search, fields).Take(limit, limit * page);
                result.Result = await result.ExtractAsync(query.RunWithError);
            }
            return result;
        }


        [Put]
        [Path("/[StorableName]/{id}")]
        public virtual async Task<ResultWithError<T>> Update(IAventusContext context, Guid id, T item)
        {
            item.Id = id;
            item = OnReceive(context, item);
            ResultWithError<T> result = await DM_Update(context, item);
            if (result.Result != null)
            {
                result.Result = OnSend(context, item);
            }
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Update(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.UpdateWithError(item)).ToGeneric();
        }

        [Put]
        [Path("/[StorableName]s")]
        public virtual async Task<ResultWithError<List<T>>> UpdateMany(IAventusContext context, List<T> list)
        {
            List<T> _list = new();
            foreach (T item in list)
            {
                _list.Add(OnReceive(context, item));
            }
            ResultWithError<List<T>> result = await DM_UpdateMany(context, _list);
            if (result.Result != null)
            {
                List<T> listTemp = new();
                foreach (T item in result.Result)
                {
                    listTemp.Add(OnSend(context, item));
                }
                result.Result = listTemp;
            }

            return result;
        }

        protected virtual async Task<ResultWithError<List<T>>> DM_UpdateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.UpdateWithError(list)).ToGeneric();
        }

        [Delete, Path("/[StorableName]/{id}")]
        public virtual async Task<ResultWithError<bool>> Delete(IAventusContext context, Guid id)
        {
            ResultWithError<bool> result = new();
            await result.RunAsync(() => DM_Delete(context, id));
            result.Result = result.Success;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Delete(IAventusContext context, Guid id)
        {
            return (await StorableGuid<T>.DeleteWithError(id)).ToGeneric();
        }

        [Delete, Path("/[StorableName]s")]
        public virtual async Task<ResultWithError<bool>> DeleteMany(IAventusContext context, List<Guid> ids)
        {
            ResultWithError<bool> result = new();
            await result.RunAsync(() => DM_DeleteMany(context, ids));
            result.Result = result.Success;
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_DeleteMany(IAventusContext context, List<Guid> ids)
        {
            return (await StorableGuid<T>.DeleteWithError(ids)).ToGeneric();
        }

        protected virtual T OnReceive(IAventusContext context, T item)
        {
            return item;
        }
        protected virtual T OnSend(IAventusContext context, T item)
        {
            return item;
        }
    }
}
