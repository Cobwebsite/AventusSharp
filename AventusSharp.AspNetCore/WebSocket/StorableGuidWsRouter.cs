using AventusSharp.Data;
using AventusSharp.Data.Manager;
using AventusSharp.Tools;
using AventusSharp.Tools.Attributes;
using AventusSharp.WebSocket.Attributes;
using Path = AventusSharp.WebSocket.Attributes.Path;
using AventusSharp.WebSocket.Event;
using AventusSharp.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AventusSharp.WebSocket
{
    [NoExport]
    public abstract class StorableGuidWsRouter<T, U, R, S> : WsRouter, IStorableWsRouter
        where T : IStorableGuid
        where U : Routes.Request.Request
        where R : Routes.Response.Resource
        where S : Routes.Response.Resource
    {

        protected IGenericDM<T>? DM;
        protected bool PreventEmitCreated { get; set; } = false;
        protected bool PreventEmitUpdated { get; set; } = false;
        protected bool PreventEmitDeleted { get; set; } = false;
        public StorableGuidWsRouter()
        {
            this.DM = GetDM();
            BindEvents();
        }

        protected void BindEvents()
        {
            if (DM != null)
            {
                DM.OnCreated += DM_OnCreated;
                DM.OnUpdated += DM_OnUpdated;
                DM.OnDeleted += DM_OnDeleted;
            }
        }

        private void DM_OnCreated(ResultWithError<List<T>> result)
        {
            if (!PreventEmitCreated)
            {
                StorableWsRoute_CreateMany<T> @event = new StorableWsRoute_CreateMany<T>(result, StorableName);
                TriggerEvent(@event);
            }
        }
        private void DM_OnUpdated(ResultWithError<List<T>> result)
        {
            if (!PreventEmitUpdated)
            {
                StorableWsRoute_UpdateMany<T> @event = new StorableWsRoute_UpdateMany<T>(result, StorableName);
                TriggerEvent(@event);
            }
        }
        private void DM_OnDeleted(ResultWithError<List<T>> result)
        {
            if (!PreventEmitDeleted)
            {
                StorableWsRoute_DeleteManyGuid @event = new StorableWsRoute_DeleteManyGuid<T>(result, StorableName);
                TriggerEvent(@event);
            }
        }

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


        protected abstract IGenericDM<T>? GetDM();

        [Path("/[StorableName]")]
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

        [Path("/[StorableName]/Create"), Broadcast]
        public virtual async Task<ResultWithError<S>> Create(IAventusContext context, U request)
        {
            T item = ConvertRequest(context, request);
            PreventEmitCreated = true;
            ResultWithError<S> result = new ResultWithError<S>();
            T? temp = await result.ExtractAsync(() => DM_Create(context, item));
            if (temp != null)
            {
                result.Result = ConvertResourceDetails(context, temp);
            }
            PreventEmitCreated = false;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Create(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.CreateWithError(item)).ToGeneric();
        }

        [Path("/[StorableName]/CreateMany"), Broadcast]
        public virtual async Task<StorableWsRoute_CreateMany<S>> CreateMany(IAventusContext context, List<U> list)
        {
            PreventEmitCreated = true;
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
            PreventEmitCreated = false;
            return new StorableWsRoute_CreateMany<S>(result, StorableName);
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_CreateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.CreateWithError(list)).ToGeneric();
        }

        [Path("/[StorableName]/{id}")]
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

        [Path("/[StorableName]/getbyids")]
        public virtual async Task<ResultWithError<List<S>>> GetByIds(IAventusContext context, List<Guid> ids)
        {
            ResultWithError<List<S>> result = new();
            List<T>? listTemp = await result.ExtractAsync(() => DM_GetByIds(context, ids));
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
        protected virtual async Task<ResultWithError<List<T>>> DM_GetByIds(IAventusContext context, List<Guid> ids)
        {
            return (await StorableGuid<T>.GetByIdsWithError(ids)).ToGeneric();
        }



        [Path("/[StorableName]/{id}/Update"), Broadcast]
        public virtual async Task<ResultWithError<S>> Update(IAventusContext context, Guid id, U request)
        {
            PreventEmitUpdated = true;
            ResultWithError<S> result = new();
            T item = ConvertRequest(context, request);
            item.Id = id;
            T? temp = await result.ExtractAsync(() => DM_Update(context, item));
            if (temp != null)
            {
                result.Result = ConvertResourceDetails(context, temp);
            }
            PreventEmitUpdated = false;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Update(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.UpdateWithError(item)).ToGeneric();
        }

        [Path("/[StorableName]/UpdateMany"), Broadcast]
        public virtual async Task<StorableWsRoute_UpdateMany<S>> UpdateMany(IAventusContext context, List<U> list)
        {
            PreventEmitUpdated = true;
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
            PreventEmitUpdated = false;
            return new StorableWsRoute_UpdateMany<S>(result, StorableName);
        }

        protected virtual async Task<ResultWithError<List<T>>> DM_UpdateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.UpdateWithError(list)).ToGeneric();
        }

        [Path("/[StorableName]/{id}/Delete"), Broadcast]
        public virtual async Task<ResultWithError<Guid>> Delete(IAventusContext context, Guid id)
        {
            PreventEmitDeleted = true;
            ResultWithError<Guid> result = new();
            await result.RunAsync(() => DM_Delete(context, id));
            result.Result = id;
            PreventEmitDeleted = false;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Delete(IAventusContext context, Guid id)
        {
            return (await StorableGuid<T>.DeleteWithError(id)).ToGeneric();
        }

        [Path("/[StorableName]/DeleteMany"), Broadcast]
        public virtual async Task<StorableWsRoute_DeleteManyGuid> DeleteMany(IAventusContext context, List<Guid> ids)
        {
            PreventEmitDeleted = true;
            ResultWithError<List<Guid>> result = new();
            List<T>? listTemp = await result.ExtractAsync(() => DM_DeleteMany(context, ids));
            if (listTemp != null)
            {
                result.Result = new();
                foreach (T item in listTemp)
                {
                    result.Result.Add(item.Id);
                }
            }
            PreventEmitDeleted = false;
            return new StorableWsRoute_DeleteManyGuid(result, StorableName);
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
    public abstract class StorableGuidWsRouter<T, U, R> : StorableGuidWsRouter<T, U, R, R>
       where T : IStorableGuid
       where U : Routes.Request.Request
       where R : Routes.Response.Resource
    {
        protected override sealed R ConvertResourceDetails(IAventusContext context, T item)
        {
            return ConvertResource(context, item);
        }
    }

    [NoExport]
    public abstract class StorableGuidWsRouter<T> : WsRouter, IStorableWsRouter where T : IStorableGuid
    {

        protected IGenericDM<T>? DM;
        protected bool PreventEmitCreated { get; set; } = false;
        protected bool PreventEmitUpdated { get; set; } = false;
        protected bool PreventEmitDeleted { get; set; } = false;
        public StorableGuidWsRouter()
        {
            this.DM = GetDM();
            BindEvents();
        }

        protected void BindEvents()
        {
            if (DM != null)
            {
                DM.OnCreated += DM_OnCreated;
                DM.OnUpdated += DM_OnUpdated;
                DM.OnDeleted += DM_OnDeleted;
            }
        }

        private void DM_OnCreated(ResultWithError<List<T>> result)
        {
            if (!PreventEmitCreated)
            {
                StorableWsRoute_CreateMany<T> @event = new StorableWsRoute_CreateMany<T>(result, StorableName);
                TriggerEvent(@event);
            }
        }
        private void DM_OnUpdated(ResultWithError<List<T>> result)
        {
            if (!PreventEmitUpdated)
            {
                StorableWsRoute_UpdateMany<T> @event = new StorableWsRoute_UpdateMany<T>(result, StorableName);
                TriggerEvent(@event);
            }
        }
        private void DM_OnDeleted(ResultWithError<List<T>> result)
        {
            if (!PreventEmitDeleted)
            {
                StorableWsRoute_DeleteManyGuid<T> @event = new StorableWsRoute_DeleteManyGuid<T>(result, StorableName);
                TriggerEvent(@event);
            }
        }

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


        protected abstract IGenericDM<T>? GetDM();

        [Path("/[StorableName]")]
        public virtual async Task<ResultWithError<List<T>>> GetAll(IAventusContext context)
        {
            ResultWithError<List<T>> result = await DM_GetAll(context);
            if (result.Result != null)
            {
                List<T> list = new();
                foreach (T item in result.Result)
                {
                    list.Add(OnSend(item));
                }
                result.Result = list;
            }
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_GetAll(IAventusContext context)
        {
            return (await StorableGuid<T>.GetAllWithError()).ToGeneric();
        }

        [Path("/[StorableName]/Create"), Broadcast]
        public virtual async Task<ResultWithError<T>> Create(IAventusContext context, T request)
        {
            PreventEmitCreated = true;
            T item = OnReceive(request);
            ResultWithError<T> result = await DM_Create(context, item);
            if (result.Result != null)
            {
                result.Result = OnSend(item);
            }
            PreventEmitCreated = false;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Create(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.CreateWithError(item)).ToGeneric();
        }

        [Path("/[StorableName]/CreateMany"), Broadcast]
        public virtual async Task<StorableWsRoute_CreateMany<T>> CreateMany(IAventusContext context, List<T> list)
        {
            PreventEmitCreated = true;
            List<T> _list = new();
            foreach (T item in list)
            {
                _list.Add(OnReceive(item));
            }
            ResultWithError<List<T>> result = await DM_CreateMany(context, _list);
            if (result.Result != null)
            {
                List<T> listTemp = new();
                foreach (T item in result.Result)
                {
                    listTemp.Add(OnSend(item));
                }
                result.Result = listTemp;
            }
            PreventEmitCreated = false;
            return new StorableWsRoute_CreateMany<T>(result, StorableName);
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_CreateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.CreateWithError(list)).ToGeneric();
        }

        [Path("/[StorableName]/{id}")]
        public virtual async Task<ResultWithError<T>> GetById(IAventusContext context, Guid id)
        {
            ResultWithError<T> result = await DM_GetById(context, id);
            if (result.Result != null)
            {
                result.Result = OnSend(result.Result);
            }
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_GetById(IAventusContext context, Guid id)
        {
            return (await StorableGuid<T>.GetByIdWithError(id)).ToGeneric();
        }

        [Path("/[StorableName]/getbyids")]
        public virtual async Task<ResultWithError<List<T>>> GetByIds(IAventusContext context, List<Guid> ids)
        {
            ResultWithError<List<T>> result = await DM_GetByIds(context, ids);
            if (result.Result != null)
            {
                List<T> list = new();
                foreach (T item in result.Result)
                {
                    list.Add(OnSend(item));
                }
                result.Result = list;
            }
            return result;
        }
        protected virtual async Task<ResultWithError<List<T>>> DM_GetByIds(IAventusContext context, List<Guid> ids)
        {
            return (await StorableGuid<T>.GetByIdsWithError(ids)).ToGeneric();
        }



        [Path("/[StorableName]/{id}/Update"), Broadcast]
        public virtual async Task<ResultWithError<T>> Update(IAventusContext context, Guid id, T request)
        {
            PreventEmitUpdated = true;
            request.Id = id;
            T item = OnReceive(request);
            ResultWithError<T> result = await DM_Update(context, item);
            if (result.Result != null)
            {
                result.Result = OnSend(item);
            }
            PreventEmitUpdated = false;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Update(IAventusContext context, T item)
        {
            return (await StorableGuid<T>.UpdateWithError(item)).ToGeneric();
        }

        [Path("/[StorableName]/UpdateMany"), Broadcast]
        public virtual async Task<StorableWsRoute_UpdateMany<T>> UpdateMany(IAventusContext context, List<T> list)
        {
            PreventEmitUpdated = true;
            List<T> _list = new();
            foreach (T item in list)
            {
                _list.Add(OnReceive(item));
            }
            ResultWithError<List<T>> result = await DM_UpdateMany(context, _list);
            if (result.Result != null)
            {
                List<T> listTemp = new();
                foreach (T item in result.Result)
                {
                    listTemp.Add(OnSend(item));
                }
                result.Result = listTemp;
            }
            PreventEmitUpdated = false;
            return new StorableWsRoute_UpdateMany<T>(result, StorableName);
        }

        protected virtual async Task<ResultWithError<List<T>>> DM_UpdateMany(IAventusContext context, List<T> list)
        {
            return (await StorableGuid<T>.UpdateWithError(list)).ToGeneric();
        }

        [Path("/[StorableName]/{id}/Delete"), Broadcast]
        public virtual async Task<ResultWithError<Guid>> Delete(IAventusContext context, Guid id)
        {
            PreventEmitDeleted = true;
            ResultWithError<Guid> result = new();
            await result.RunAsync(() => DM_Delete(context, id));
            result.Result = id;
            PreventEmitDeleted = false;
            return result;
        }
        protected virtual async Task<ResultWithError<T>> DM_Delete(IAventusContext context, Guid id)
        {
            return (await StorableGuid<T>.DeleteWithError(id)).ToGeneric();
        }

        [Path("/[StorableName]/DeleteMany"), Broadcast]
        public virtual async Task<StorableWsRoute_DeleteManyGuid<T>> DeleteMany(IAventusContext context, List<Guid> ids)
        {
            PreventEmitDeleted = true;
            ResultWithError<List<T>> result = await DM_DeleteMany(context, ids);
            if (result.Result != null)
            {
                List<T> listTemp = new();
                foreach (T item in result.Result)
                {
                    listTemp.Add(OnSend(item));
                }
                result.Result = listTemp;
            }
            PreventEmitDeleted = false;
            return new StorableWsRoute_DeleteManyGuid<T>(result, StorableName);
        }

        protected virtual async Task<ResultWithError<List<T>>> DM_DeleteMany(IAventusContext context, List<Guid> ids)
        {
            return (await StorableGuid<T>.DeleteWithError(ids)).ToGeneric();
        }


        protected virtual T OnReceive(T item)
        {
            return item;
        }
        protected virtual T OnSend(T item)
        {
            return item;
        }
    }

    [Path("/[StorableName]/DeleteMany")]
    public class StorableWsRoute_DeleteManyGuid : WsEvent<ResultWithError<List<Guid>>>
    {
        protected ResultWithError<List<Guid>> result;
        protected Func<string>? _StorableName;
        public StorableWsRoute_DeleteManyGuid()
        {
            result = new();
        }
        public StorableWsRoute_DeleteManyGuid(ResultWithError<List<Guid>> result, Func<string> storableName)
        {
            this.result = result;
            _StorableName = storableName;
        }


        protected override Task<ResultWithError<List<Guid>>> Prepare()
        {
            return Task.FromResult(result);
        }

        protected virtual string StorableName()
        {
            return _StorableName != null ? _StorableName() : "";
        }

    }

    [NoExport]
    public class StorableWsRoute_DeleteManyGuid<T> : StorableWsRoute_DeleteManyGuid where T : IStorableGuid
    {

        public StorableWsRoute_DeleteManyGuid(ResultWithError<List<T>> result, Func<string> storableName)
        {
            _StorableName = storableName;
            this.result.Run(() => result);
            if (result.Success && result.Result != null)
            {
                this.result.Result = new List<Guid>();
                foreach (var item in result.Result)
                {
                    this.result.Result.Add(item.Id);
                }
            }
        }
    }

}
