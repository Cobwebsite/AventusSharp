using AventusSharp.Localization;
using AventusSharp.Data.Manager.DB.Builders;
using AventusSharp.Data.Migrations;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Data.Storage.Default.TableMember;
using AventusSharp.Tools;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AventusSharp.Data.Manager.DB
{
    internal interface IKeyedLinkManager
    {
        Task<VoidWithError> PersistLinkWithError(IStorableEntity item, bool autoCreate, bool autoUpdate);
        Task<ResultWithError<object>> LoadLinkWithError(object key);
        Task<ResultWithError<List<IStorableEntity>>> LoadLinksWithError(List<object> keys);
    }

    public interface IDatabaseDM
    {
        public bool NeedLocalCache { get; }
        public Task<ResultWithError<X>> GetByKeyWithError<X, TKey>(TKey key)
            where X : IStorableEntity, IStorable<TKey> where TKey : notnull;
        public Task<ResultWithError<List<X>>> GetByKeysWithError<X, TKey>(List<TKey> keys)
            where X : IStorableEntity, IStorable<TKey> where TKey : notnull;
        public X CanonicalizeQueryItem<X>(X item, IEnumerable<TableMemberInfo> selectedMembers) where X : IStorableEntity;
        public bool IsShortLink(string path);
        public IDBStorage Storage { get; }
        public List<X> RemoveRecordsItems<X>(List<int> ids) where X : IStorableEntity;
        public List<X> RemoveRecordsItems<X>(List<X> items) where X : IStorableEntity;
        public void SynchronizeDeleteSetNull(TableMemberInfoSql member, IReadOnlySet<int> deletedIds);
        public void SynchronizeDeleteSetNullKeys(TableMemberInfoSql member, IReadOnlySet<object> deletedKeys);
        public bool IsSameStorage(IGenericDM? dm);
    }

    public class SimpleDatabaseDM<U> : DatabaseDM<SimpleDatabaseDM<U>, U> where U : IStorableEntity
    {
    }
    public class DatabaseDM<T, U> : GenericDatabaseDM<T, U> where T : IGenericDM<U>, new() where U : IStorableEntity
    {
        public override sealed Task<VoidWithError> SetConfiguration(PyramidInfo pyramid, DataManagerConfig config)
        {
            return base.SetConfiguration(pyramid, config);
        }

        public override sealed IDeleteBuilder<X> CreateDelete<X>()
        {
            return base.CreateDelete<X>();
        }

        public override sealed IQueryBuilder<X> CreateQuery<X>()
        {
            return base.CreateQuery<X>();
        }
        public override sealed IUpdateBuilder<X> CreateUpdate<X>()
        {
            return base.CreateUpdate<X>();
        }
        protected override sealed Task<ResultWithError<List<X>>> CreateLogic<X>(List<X> values)
        {
            return base.CreateLogic(values);
        }

        protected override sealed Task<ResultWithError<List<X>>> DeleteLogic<X>(List<X> values)
        {
            return base.DeleteLogic(values);
        }

        protected override sealed Task<ResultWithError<List<X>>> GetAllLogic<X>()
        {
            return base.GetAllLogic<X>();
        }
        protected override sealed Task<ResultWithError<List<X>>> GetByIdsLogic<X>(List<int> ids)
        {
            return base.GetByIdsLogic<X>(ids);
        }
        protected override sealed Task<ResultWithError<X>> GetByIdLogic<X>(int id)
        {
            return base.GetByIdLogic<X>(id);
        }

        protected override sealed Task<ResultWithError<List<X>>> UpdateLogic<X>(List<X> values)
        {
            return base.UpdateLogic(values);
        }

        protected override sealed Task<ResultWithError<List<X>>> WhereLogic<X>(Expression<Func<X, bool>> func, bool isSingle)
        {
            return base.WhereLogic(func, isSingle);
        }
    }
    public class GenericDatabaseDM<T, U> : GenericDM<T, U>, IDatabaseDM, IKeyedLinkManager where T : IGenericDM<U>, new() where U : IStorableEntity
    {

        private readonly ConcurrentDictionary<object, U> Records = new();

        public bool NeedLocalCache { get; private set; } = false;
        public bool NeedShortLink { get; private set; } = false;
        public List<string>? ShortLinks { get; private set; } = null;

        private IDBStorage? storage;
        protected ConcurrentDictionary<Type, byte> GetAllDone { get; } = new();


        public IDBStorage Storage
        {
            get
            {
                if (storage != null)
                {
                    return storage;
                }
                throw new DataError(DataErrorCode.StorageNotFound, AventusTranslations.Get(AventusMessageKeys.Data.ManagerStorageRequired, GetType().Name)).GetException();
            }
        }

        public bool IsSameStorage(IGenericDM? dm)
        {
            if (dm is IDatabaseDM databaseDM)
            {
                return databaseDM.Storage == Storage;
            }
            return false;
        }

        #region Config
        protected virtual IDBStorage? DefineStorage()
        {
            return null;
        }
        protected virtual IDBStorage? SearchAttributeStorage()
        {
            Attributes.Storage? attr = typeof(U).GetCustomAttribute<Attributes.Storage>();
            if (attr != null)
            {
                Type type = attr.type;
                if (!DBStorage.listStorage.ContainsKey(type))
                {
                    IDBStorage storage = (IDBStorage)TypeTools.CreateNewObj(type);
                    if (!DBStorage.listStorage.ContainsKey(type))
                    {
                        DBStorage.listStorage.Add(type, storage);
                    }
                }
                return DBStorage.listStorage[type];
            }
            return null;
        }
        protected virtual bool? UseLocalCache()
        {
            return null;
        }
        protected virtual bool? UseShortLink()
        {
            return null;
        }
        protected void ShortLink<X>(Expression<Func<X, IStorable>> fct) where X : U
        {
            ShortLinks ??= new List<string>();
            ShortLinks.Add(LambdaToPath.Translate(fct));
        }
        /// <summary>
        /// Call the metho ShortLink to define which table will be in shortlink (only id inside object)
        /// </summary>
        /// <typeparam name="X"></typeparam>
        protected virtual void DefineShortLinks<X>() where X : U
        {
        }

        public bool IsShortLink(string path)
        {
            if (ShortLinks == null)
            {
                return NeedShortLink;
            }
            return ShortLinks.Contains(path);
        }
        public override async Task<VoidWithError> SetConfiguration(PyramidInfo pyramid, DataManagerConfig config)
        {
            VoidWithError result = new VoidWithError();
            storage = DefineStorage();
            storage ??= SearchAttributeStorage();
            storage ??= config.DefaultStorage;
            if (storage == null)
            {
                result.Errors.Add(new DataError(DataErrorCode.StorageNotFound, AventusTranslations.Get(AventusMessageKeys.Data.StorageNotFound, Name)));
                return result;
            }
            bool? localCacheTemp = UseLocalCache();
            if (localCacheTemp == null)
            {
                NeedLocalCache = config.PreferLocalCache;
            }
            else
            {
                NeedLocalCache = (bool)localCacheTemp;
            }
            DefineShortLinks<U>();
            bool? shortLinkTemp = UseShortLink();
            if (shortLinkTemp == null)
            {
                NeedShortLink = config.PreferShortLink;
            }
            else
            {
                NeedShortLink = (bool)shortLinkTemp;
            }
            if (!storage.IsConnectedOneTime)
            {
                VoidWithError resultTemp = await storage.ConnectWithError();
                if (!resultTemp.Success)
                {
                    return resultTemp;
                }
            }
            storage.AddPyramid(pyramid);
            return await base.SetConfiguration(pyramid, config);

        }
        protected override async Task<VoidWithError> Initialize()
        {
            VoidWithError result = new VoidWithError();
            if (storage != null)
            {
                result = storage.CreateLinks();
                if (!result.Success) return result;
                bool force = Config != null && Config.AutoCreateModel;
                result = await storage.CreateTable(PyramidInfo, force);

                return result;
            }
            result.Errors.Add(new DataError(DataErrorCode.StorageNotFound, AventusTranslations.Get(AventusMessageKeys.Data.ManagerStorageRequired, GetType().Name)));
            return result;
        }
        internal override IMigrationProvider GetMigrationProvider()
        {
            return Storage.GetMigrationProvider();
        }
        #endregion

        #region Get
        private static bool HasAssignedKey(object key)
        {
            return key switch
            {
                int id => id > 0,
                Guid uuid => uuid != Guid.Empty,
                string text => text.Length > 0,
                _ => true
            };
        }

        public override Task OnItemLoaded<X>(X item)
        {
            object key = item.UntypedKey;
            if (NeedLocalCache && HasAssignedKey(key) && item is U cachedItem)
            {
                if (Records.TryAdd(key, cachedItem))
                {
                    getTransactionScope()?.OnRollback(() =>
                    {
                        if (Records.TryGetValue(key, out U? current) && ReferenceEquals(current, cachedItem))
                            Records.TryRemove(key, out _);
                        return Task.FromResult(new VoidWithError());
                    });
                }
            }
            return Task.CompletedTask;
        }

        public X CanonicalizeQueryItem<X>(X item, IEnumerable<TableMemberInfo> selectedMembers) where X : IStorableEntity
        {
            object key = item.UntypedKey;
            if (!NeedLocalCache || !HasAssignedKey(key) || item is not U cachedItem)
                return item;

            U canonical = Records.GetOrAdd(key, cachedItem);
            if (ReferenceEquals(canonical, item) || canonical is not X typedCanonical)
                return item;

            List<(TableMemberInfo Member, object? Previous)> previousValues = [];
            foreach (TableMemberInfo member in selectedMembers.Distinct())
            {
                if (!member.TableInfo.Type.IsInstanceOfType(canonical)) continue;

                previousValues.Add((member, member.GetValue(canonical)));
                member.SetValue(canonical, member.GetValue(item));
            }
            if (previousValues.Count > 0)
            {
                getTransactionScope()?.OnRollback(() =>
                {
                    foreach ((TableMemberInfo member, object? previous) in previousValues)
                        member.SetValue(canonical, previous);

                    return Task.FromResult(new VoidWithError());
                });
            }
            return typedCanonical;
        }

        public override IQueryBuilder<X> CreateQuery<X>()
        {
            return new DatabaseQueryBuilder<X>(Storage, this)
            {
                UseShortObject = false,
                UseCanonicalCache = true
            };
        }

        // private readonly Dictionary<Type, object> savedGetAllQuery = new();
        protected override Task<ResultWithError<List<X>>> GetAllLogic<X>()
        {
            if (NeedLocalCache)
            {
                return GetAllWithErrorCache<X>();
            }
            return GetAllWithErrorNoCache<X>();
        }
        protected async Task<ResultWithError<List<X>>> GetAllWithErrorCache<X>() where X : U
        {
            Type type = typeof(X);
            Type rootType = typeof(U);
            if (GetAllDone.ContainsKey(rootType) || GetAllDone.ContainsKey(type))
            {
                ResultWithError<List<X>> result = new()
                {
                    Result = new List<X>()
                };
                foreach (KeyValuePair<object, U> record in Records)
                {
                    if (record.Value is X casted)
                    {
                        result.Result.Add(casted);
                    }
                }
                return result;
            }
            ResultWithError<List<X>> resultNoCache = await GetAllWithErrorNoCache<X>();
            if (resultNoCache.Success && resultNoCache.Result != null)
            {
                List<X> finalResult = new List<X>();
                foreach (X newRecord in resultNoCache.Result)
                {
                    U canonical = Records.GetOrAdd(newRecord.UntypedKey, newRecord);
                    if (canonical is X casted)
                    {
                        finalResult.Add(casted);
                    }
                }
                resultNoCache.Result = finalResult;
                GetAllDone.TryAdd(type, 0);
            }
            return resultNoCache;
        }
        protected Task<ResultWithError<List<X>>> GetAllWithErrorNoCache<X>() where X : U
        {
            return new DatabaseQueryBuilder<X>(Storage, this).RunWithError();
        }

        protected override Task<ResultWithError<X>> GetByIdLogic<X>(int id)
        {
            if (NeedLocalCache)
            {
                return GetByIdWithErrorCache<X>(id);
            }
            return GetByIdWithErrorNoCache<X>(id);
        }

        public Task<ResultWithError<X>> GetByIdWithErrorCache<X>(int id) where X : U
        {
            return GetByKeyWithErrorCache<X>(id);
        }

        public Task<ResultWithError<X>> GetByKeyWithError<X, TKey>(TKey key)
            where X : IStorableEntity, IStorable<TKey> where TKey : notnull
        {
            return NeedLocalCache
                ? GetByKeyWithErrorCache<X>(key)
                : GetByKeyWithErrorNoCache<X>(key);
        }

        private async Task<ResultWithError<X>> GetByKeyWithErrorCache<X>(object key) where X : IStorableEntity
        {
            if (Records.TryGetValue(key, out U? existing) && existing is X casted)
            {
                ResultWithError<X> result = new()
                {
                    Result = casted
                };
                return result;
            }
            ResultWithError<X> resultNoCache = await GetByKeyWithErrorNoCache<X>(key);
            if (resultNoCache.Success && resultNoCache.Result is U loaded)
            {
                U canonical = Records.GetOrAdd(
                    loaded.UntypedKey,
                    loaded);
                if (canonical is X canonicalResult)
                {
                    resultNoCache.Result = canonicalResult;
                }
            }
            return resultNoCache;
        }
        public Task<ResultWithError<X>> GetByIdWithErrorNoCache<X>(int id) where X : U
        {
            return GetByKeyWithErrorNoCache<X>(id);
        }

        private ResultWithError<Expression<Func<X, bool>>> CreateKeyPredicate<X>(Type type, object key)
        {
            TableInfo? table = Storage.GetTableInfo(type);
            if (table != null)
            {
                return table.CreateKeyPredicate<X>(key);
            }

            ResultWithError<Expression<Func<X, bool>>> result = new();
            result.Errors.Add(new DataError(DataErrorCode.TypeNotExistInsideStorage, AventusTranslations.Get(AventusMessageKeys.Data.StorageTypeMissing, type.Name)));
            return result;
        }

        private async Task<ResultWithError<X>> GetByKeyWithErrorNoCache<X>(object key) where X : IStorableEntity
        {
            ResultWithError<X> result = new();
            Expression<Func<X, bool>>? predicate = result.Extract(() => CreateKeyPredicate<X>(typeof(X), key));
            if (predicate == null)
            {
                return result;
            }

            List<X>? items = await result.ExtractAsync(() => new DatabaseQueryBuilder<X>(Storage, this)
                .Where(predicate)
                .RunWithError());
            if (result.Success)
            {
                if (items?.Count == 1)
                    result.Result = items[0];
                else
                    result.Errors.Add(new DataError(DataErrorCode.ItemNoExistInsideStorage, AventusTranslations.Get(AventusMessageKeys.Data.ItemNotFound, key)));
            }
            return result;
        }

        async Task<VoidWithError> IKeyedLinkManager.PersistLinkWithError(IStorableEntity item, bool autoCreate, bool autoUpdate)
        {
            VoidWithError result = new();
            if (item is not U linked)
            {
                result.Errors.Add(new DataError(DataErrorCode.NoItemProvided, AventusTranslations.Get(AventusMessageKeys.Data.CreateItemRequired)));
                return result;
            }

            if (!HasAssignedKey(linked.UntypedKey))
            {
                if (autoCreate)
                {
                    await result.RunAsync(() => CreateWithError(linked));
                }
                return result;
            }

            ResultWithError<U> loaded = await GetByKeyWithErrorNoCache<U>(linked.UntypedKey);
            if (loaded.Success)
            {
                if (autoUpdate)
                {
                    await result.RunAsync(() => UpdateWithError(linked));
                }
            }
            else if (loaded.Errors.Count == 1 && loaded.Errors[0] is DataError { Code: DataErrorCode.ItemNoExistInsideStorage })
            {
                if (autoCreate)
                {
                    await result.RunAsync(() => CreateWithError(linked));
                }
            }
            else
            {
                result.Run(() => loaded);
            }
            return result;
        }

        async Task<ResultWithError<object>> IKeyedLinkManager.LoadLinkWithError(object key)
        {
            ResultWithError<object> result = new();
            result.Result = await result.ExtractAsync(() => NeedLocalCache
                ? GetByKeyWithErrorCache<U>(key)
                : GetByKeyWithErrorNoCache<U>(key));
            return result;
        }

        async Task<ResultWithError<List<IStorableEntity>>> IKeyedLinkManager.LoadLinksWithError(List<object> keys)
        {
            ResultWithError<List<IStorableEntity>> result = new();
            List<U>? loaded = await result.ExtractAsync(() => NeedLocalCache
                ? GetByKeysWithErrorCache<U>(keys)
                : GetByKeysWithErrorNoCache<U>(keys));
            if (loaded != null)
            {
                result.Result = loaded.Cast<IStorableEntity>().ToList();
            }
            return result;
        }

        // private readonly Dictionary<Type, object> savedGetByIdsQuery = new();
        protected override Task<ResultWithError<List<X>>> GetByIdsLogic<X>(List<int> ids)
        {
            if (NeedLocalCache)
            {
                return GetByIdsWithErrorCache<X>(ids);
            }
            return GetByIdsWithErrorNoCache<X>(ids);
        }

        public Task<ResultWithError<List<X>>> GetByIdsWithErrorCache<X>(List<int> ids) where X : U
        {
            return GetByKeysWithErrorCache<X>(ids.Cast<object>().ToList());
        }

        public Task<ResultWithError<List<X>>> GetByKeysWithError<X, TKey>(List<TKey> keys)
            where X : IStorableEntity, IStorable<TKey> where TKey : notnull
        {
            List<object> untypedKeys = keys.Cast<object>().ToList();
            return NeedLocalCache
                ? GetByKeysWithErrorCache<X>(untypedKeys)
                : GetByKeysWithErrorNoCache<X>(untypedKeys);
        }

        private async Task<ResultWithError<List<X>>> GetByKeysWithErrorCache<X>(List<object> keys) where X : IStorableEntity
        {
            ResultWithError<List<X>> result = new()
            {
                Result = new List<X>()
            };
            List<object> missingKeys = new();
            foreach (object key in keys)
            {
                if (Records.TryGetValue(key, out U? cached))
                {
                    if (cached is X casted)
                    {
                        result.Result.Add(casted);
                    }
                }
                else
                {
                    missingKeys.Add(key);
                }
            }
            if (missingKeys.Count > 0)
            {
                List<X>? loaded = await result.ExtractAsync(() => GetByKeysWithErrorNoCache<X>(missingKeys));
                if (loaded != null)
                {
                    foreach (X item in loaded)
                    {
                        if (item is U typed && Records.GetOrAdd(item.UntypedKey, typed) is X casted)
                        {
                            result.Result.Add(casted);
                        }
                    }
                }
                else
                {
                    result.Result.Clear();
                }
            }
            return result;
        }
        public Task<ResultWithError<List<X>>> GetByIdsWithErrorNoCache<X>(List<int> ids) where X : U
        {
            return GetByKeysWithErrorNoCache<X>(ids.Cast<object>().ToList());
        }

        private async Task<ResultWithError<List<X>>> GetByKeysWithErrorNoCache<X>(List<object> keys) where X : IStorableEntity
        {
            ResultWithError<List<X>> result = new();
            TableInfo? table = Storage.GetTableInfo(typeof(X));
            if (table == null)
            {
                result.Errors.Add(new DataError(DataErrorCode.TypeNotExistInsideStorage, AventusTranslations.Get(AventusMessageKeys.Data.StorageTypeMissing, typeof(X).Name)));
                return result;
            }
            Expression<Func<X, bool>>? predicate = result.Extract(() => table.CreateKeysPredicate<X>(keys));
            if (predicate != null)
            {
                result.Result = await result.ExtractAsync(() =>
                    new DatabaseQueryBuilder<X>(Storage, this).Where(predicate).RunWithError());
            }
            return result;
        }


        protected override Task<ResultWithError<List<X>>> WhereLogic<X>(Expression<Func<X, bool>> func, bool isSingle)
        {
            if (NeedLocalCache)
            {
                return WhereWithErrorCache(func);
            }
            return WhereWithErrorNoCache(func, isSingle);
        }

        public async Task<ResultWithError<List<X>>> WhereWithErrorCache<X>(Expression<Func<X, bool>> func) where X : U
        {
            ResultWithError<List<X>> allRecords = await GetAllWithErrorCache<X>();
            ResultWithError<List<X>> result = new()
            {
                Result = new List<X>(),
                Errors = allRecords.Errors.ToList()
            };
            if (!allRecords.Success || allRecords.Result == null)
            {
                return result;
            }

            try
            {
                Func<X, bool> filter = func.Compile();
                foreach (X record in allRecords.Result)
                {
                    try
                    {
                        if (filter(record))
                        {
                            result.Result.Add(record);
                        }
                    }
                    catch (Exception e)
                    {
                        result.Errors.Add(new DataError(DataErrorCode.UnknownError, e));
                    }
                }
            }
            catch (Exception e)
            {
                result.Errors.Add(new DataError(DataErrorCode.UnknownError, e));
            }

            return result;
        }

        public Task<ResultWithError<List<X>>> WhereWithErrorNoCache<X>(Expression<Func<X, bool>> func) where X : U
        {
            return WhereWithErrorNoCache(func, false);
        }

        internal Task<ResultWithError<List<X>>> WhereWithErrorNoCache<X>(Expression<Func<X, bool>> func, bool isSingle) where X : U
        {
            DatabaseQueryBuilder<X> queryBuilder = new(Storage, this);
            queryBuilder.Where(func);
            if (isSingle)
            {
                queryBuilder.Take(1);
            }
            return queryBuilder.RunWithError();
        }

        #endregion

        #region Exist
        protected override async Task<ResultWithError<bool>> ExistLogic<X>(
            Expression<Func<X, bool>> func)
        {
            if (!NeedLocalCache)
            {
                return await base.ExistLogic(func);
            }

            ResultWithError<List<X>> records = await WhereWithErrorCache(func);
            return new ResultWithError<bool>
            {
                Result = records.Success && records.Result is { Count: > 0 },
                Errors = records.Errors.ToList()
            };
        }

        public override IExistBuilder<X> CreateExist<X>()
        {
            return new DatabaseExistBuilder<X>(Storage, this);
        }

        #endregion

        #region Create
        public override ICreateBuilder<X> CreateCreate<X>()
        {
            return new DatabaseCreateBuilder<X>(Storage, this);
        }
        // private readonly Dictionary<Type, object> savedCreateQuery = new();
        protected override Task<ResultWithError<List<X>>> CreateLogic<X>(List<X> values)
        {
            return RunInsideTransaction(new List<X>(), async delegate ()
            {
                ResultWithError<List<X>> result = new()
                {
                    Result = new List<X>()
                };

                foreach (X value in values)
                {
                    // Type type = value.GetType();
                    // if (!savedCreateQuery.ContainsKey(type))
                    // {
                    //     DatabaseCreateBuilder<X> query = new(Storage, this, type);
                    //     savedCreateQuery[type] = query;
                    // }

                    // ResultWithError<X> resultTemp = ((DatabaseCreateBuilder<X>)savedCreateQuery[type]).RunWithError(value);
                    ResultWithError<X> resultTemp = await new DatabaseCreateBuilder<X>(Storage, this, value.GetType()).RunWithError(value);
                    if (resultTemp.Success && resultTemp.Result != null)
                    {
                        if (NeedLocalCache)
                        {
                            object createdKey = resultTemp.Result.UntypedKey;
                            Records[createdKey] = resultTemp.Result;
                            U createdItem = resultTemp.Result;
                            getTransactionScope()?.OnRollback(() =>
                            {
                                if (Records.TryGetValue(createdKey, out U? cached)
                                    && ReferenceEquals(cached, createdItem))
                                {
                                    Records.TryRemove(createdKey, out _);
                                }
                                return Task.FromResult(new VoidWithError());
                            });
                        }
                        result.Result.Add(resultTemp.Result);
                    }
                    else
                    {
                        result.Errors.AddRange(resultTemp.Errors);
                        break;
                    }
                }

                return result;
            });
        }

        protected override Task<VoidWithError> BulkCreateLogic<X>(List<X> values, BulkCreateOptions options)
        {
            bool withId = options.WithId;
            return RunInsideTransaction(async delegate ()
            {
                VoidWithError result = new();
                try
                {
                    if (values.Count == 0) return new();
                    X value = values[0];
                    DatabaseCreateBuilder<X> builder = new DatabaseCreateBuilder<X>(Storage, this, value.GetType());
                    result = await builder.RunBulkWithError(values, options);
                    if (result.Success && NeedLocalCache)
                    {
                        if (withId || builder.HasGeneratedIds || builder.TableInfo.Primary?.IsAutoIncrement == false)
                        {
                            foreach (X item in values)
                            {
                                object createdKey = item.UntypedKey;
                                if (!HasAssignedKey(createdKey))
                                {
                                    continue;
                                }
                                List<TableMemberInfoSql> members = new();
                                List<(TableMemberInfoSql Member, object? Value)>
                                    valuesBeforeCanonicalization = new();
                                TableInfo? table = Storage.GetTableInfo(item.GetType());
                                while (table != null)
                                {
                                    foreach (TableMemberInfoSql member in table.Members)
                                    {
                                        members.Add(member);
                                        if (member.HasSqlTransform)
                                        {
                                            valuesBeforeCanonicalization.Add(
                                                (member, member.GetValue(item)));
                                        }
                                    }
                                    table = table.Parent;
                                }
                                U createdItem = item;
                                getTransactionScope()?.OnRollback(() =>
                                {
                                    if (Records.TryGetValue(createdKey, out U? cached)
                                        && ReferenceEquals(cached, createdItem))
                                    {
                                        Records.TryRemove(createdKey, out _);
                                    }
                                    foreach ((TableMemberInfoSql member, object? value)
                                        in valuesBeforeCanonicalization)
                                    {
                                        member.SetValue(createdItem, value);
                                    }
                                    return Task.FromResult(new VoidWithError());
                                });
                                foreach (TableMemberInfoSql member in members)
                                {
                                    member.NormalizeSqlTransformValue(item);
                                    object? valueToCanonicalize = member.GetValue(item);
                                    if (valueToCanonicalize is IStorable storable
                                        && storable.Id > 0)
                                    {
                                        valuesBeforeCanonicalization.Add(
                                            (member, valueToCanonicalize));
                                        object? canonical = await GenericDM
                                            .Get(storable.GetType())
                                            .GetById(storable.Id);
                                        if (canonical != null)
                                        {
                                            member.SetValue(item, canonical);
                                        }
                                    }
                                }
                                Records[createdKey] = item;
                            }
                        }
                        // Bulk insertion does not necessarily return the generated ids.
                        // Invalidate the "complete" marker so the next cached read
                        // reloads the rows and registers them with their database ids.
                        GetAllDone.TryRemove(typeof(X), out _);
                        GetAllDone.TryRemove(typeof(U), out _);
                    }
                }
                catch (Exception e)
                {
                    result.Errors.Add(new DataError(DataErrorCode.UnknownError, e));
                }
                return result;
            });
        }


        #endregion

        #region Update
        public override IUpdateBuilder<X> CreateUpdate<X>()
        {
            return new DatabaseUpdateBuilder<X>(Storage, this, NeedLocalCache);
        }
        // private readonly Dictionary<Type, object> savedUpdateQuery = new();
        protected override Task<ResultWithError<List<X>>> UpdateLogic<X>(List<X> values)
        {
            return RunInsideTransaction(new List<X>(), async delegate ()
            {
                ResultWithError<List<X>> result = new()
                {
                    Result = new List<X>()
                };
                foreach (X value in values)
                {
                    object key = value.UntypedKey;
                    Type type = value.GetType();
                    Expression<Func<X, bool>>? predicate = result.Extract(() => CreateKeyPredicate<X>(type, key));
                    if (predicate == null)
                    {
                        break;
                    }
                    X? valueBeforeUpdate = default;
                    if (NeedLocalCache && getTransactionScope() != null)
                    {
                        ResultWithError<X> snapshot = await GetByKeyWithErrorNoCache<X>(key);
                        if (!snapshot.Success || snapshot.Result == null)
                        {
                            result.Errors.AddRange(snapshot.Errors);
                            break;
                        }
                        valueBeforeUpdate = snapshot.Result;
                    }
                    ResultWithError<X> resultTemp = await new DatabaseUpdateBuilder<X>(Storage, this, NeedLocalCache, type)
                                                            .Where(predicate)
                                                            .SingleWithError(value);

                    if (resultTemp.Success && resultTemp.Result != null)
                    {
                        if (valueBeforeUpdate != null)
                        {
                            X snapshot = valueBeforeUpdate;
                            getTransactionScope()?.OnRollback(async () =>
                            {
                                await RestorePersistentValues(value, snapshot);
                                return new VoidWithError();
                            });
                        }
                        result.Result.Add(resultTemp.Result);
                    }
                    else
                    {
                        result.Errors.AddRange(resultTemp.Errors);
                        if (valueBeforeUpdate != null)
                        {
                            await RestorePersistentValues(value, valueBeforeUpdate);
                        }
                        break;
                    }
                }

                return result;
            });
        }
        #endregion

        #region Delete
        public override IDeleteBuilder<X> CreateDelete<X>()
        {
            return new DatabaseDeleteBuilder<X>(Storage, this, NeedLocalCache);
        }
        // private readonly Dictionary<Type, object> savedDeleteQuery = new();
        protected override Task<ResultWithError<List<X>>> DeleteLogic<X>(List<X> values)
        {
            return RunInsideTransaction(new List<X>(), async delegate ()
            {
                ResultWithError<List<X>> result = new()
                {
                    Result = new List<X>()
                };
                foreach (X value in values)
                {
                    Type type = value.GetType();
                    Expression<Func<X, bool>>? predicate = result.Extract(() => CreateKeyPredicate<X>(type, value.UntypedKey));
                    if (predicate == null)
                    {
                        break;
                    }
                    ResultWithError<List<X>> resultTemp = await new DatabaseDeleteBuilder<X>(Storage, this, NeedLocalCache, type)
                                                                .Where(predicate)
                                                                .RunWithError();
                    if (resultTemp.Success && resultTemp.Result?.Count > 0)
                    {
                        result.Result.Add(resultTemp.Result[0]);
                    }
                    else
                    {
                        result.Errors.AddRange(resultTemp.Errors);
                        break;
                    }
                }

                return result;
            });
        }

        public List<X> RemoveRecordsItems<X>(List<int> ids) where X : IStorableEntity
        {
            List<X> result = new();
            foreach (int id in ids)
            {
                if (Records.TryGetValue(id, out U? cached) && cached is X casted)
                {
                    result.Add(casted);
                    Records.TryRemove(id, out _);
                    getTransactionScope()?.OnRollback(() =>
                    {
                        if (casted is U item)
                        {
                            Records[id] = item;
                        }
                        return Task.FromResult(new VoidWithError());
                    });
                }
            }
            return result;
        }
        public void SynchronizeDeleteSetNull(TableMemberInfoSql member, IReadOnlySet<int> deletedIds)
        {
            SynchronizeDeleteSetNullKeys(member, deletedIds.Cast<object>().ToHashSet());
        }

        public void SynchronizeDeleteSetNullKeys(TableMemberInfoSql member, IReadOnlySet<object> deletedKeys)
        {
            if (!NeedLocalCache || deletedKeys.Count == 0) return;

            foreach (U cached in Records.Values)
            {
                if (member.TableInfo.Type.IsInstanceOfType(cached)
                    && member.GetValue(cached) is IStorableEntity linked
                    && deletedKeys.Contains(linked.UntypedKey))
                {
                    member.SetValue(cached, null);
                    getTransactionScope()?.OnRollback(() =>
                    {
                        member.SetValue(cached, linked);
                        return Task.FromResult(new VoidWithError());
                    });
                }
            }
        }
        public List<X> RemoveRecordsItems<X>(List<X> items) where X : IStorableEntity
        {
            List<X> result = new();
            foreach (X item in items)
            {
                object key = item.UntypedKey;
                if (item is U
                    && Records.TryGetValue(key, out U? cachedItem)
                    && cachedItem is X casted)
                {
                    result.Add(casted);
                    Records.TryRemove(key, out _);
                    getTransactionScope()?.OnRollback(() =>
                    {
                        if (casted is U cached)
                        {
                            Records[key] = cached;
                        }
                        return Task.FromResult(new VoidWithError());
                    });
                }
            }
            return result;
        }

        private async Task RestorePersistentValues<X>(X target, X snapshot) where X : IStorableEntity
        {
            TableInfo? table = Storage.GetTableInfo(target.GetType());
            while (table != null)
            {
                foreach (TableMemberInfoSql member in table.Members)
                {
                    object? value = member.GetValue(snapshot);
                    if (value is IStorable storable && storable.Id > 0)
                    {
                        object? canonical = await GenericDM
                            .Get(storable.GetType())
                            .GetById(storable.Id);
                        value = canonical ?? value;
                    }
                    member.SetValue(target, value);
                }
                table = table.Parent;
            }
        }


        #endregion

        #region Transaction

        protected override TransactionContext? getTransactionScope()
        {
            return Storage.getTransactionScope();
        }
        protected override void setTransactionScope(TransactionContext? context)
        {
            Storage.setTransactionScope(context);
        }
        protected override async Task<ResultWithError<TransactionContext>> BeginTransactionScope()
        {
            ResultWithError<TransactionContext> result = new();
            DbConnection connection = Storage.GetConnection();
            try
            {
                await connection.OpenAsync();
            }
            catch
            {
                result.Errors.Add(new DataError(DataErrorCode.StorageDisconnected, AventusTranslations.Get(AventusMessageKeys.Data.StorageConnectionFailed, GetType().Name, ToString())));
                return result;
            }
            DbTransaction transaction = await connection.BeginTransactionAsync();
            result.Result = new DbTransactionContext(transaction, EndTransaction);
            return result;
        }
        protected override async Task EndTransactionScope()
        {
            if (getTransactionScope() is DbTransactionContext dbTransactionContext)
            {
                DbConnection connection = dbTransactionContext.Connection;
                await dbTransactionContext.transaction.DisposeAsync();
                await connection.DisposeAsync();
            }
        }
        #endregion
    }
}
