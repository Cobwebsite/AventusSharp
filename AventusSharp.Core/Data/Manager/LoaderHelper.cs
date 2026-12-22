using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Data.Storage.Default.TableMember;
using AventusSharp.Tools;

namespace AventusSharp.Data.Manager;


public class LoaderHelper
{
    public static Task<ResultWithError<List<Y>>> LoadObjectFromId<X, Y, TKey>(
        ResultWithError<List<X>> from, Func<X, TKey> key, Action<X, Y> set)
        where X : IStorableEntity
        where Y : IStorableEntity, IStorable<TKey>
        where TKey : notnull
    {
        return LoadObjectsFromKeys<X, Y, TKey>(from, item => new[] { key(item) }, set);
    }

    public static async Task<ResultWithError<List<Y>>> LoadObjectsFromKeys<X, Y, TKey>(
        ResultWithError<List<X>> from, Func<X, IEnumerable<TKey>> keys, Action<X, Y> set)
        where X : IStorableEntity 
        where Y : IStorableEntity, IStorable<TKey> 
        where TKey : notnull
    {
        ResultWithError<List<Y>> result = new();
        result.Errors.AddRange(from.Errors);
        if (!result.Success || from.Result == null) return result;

        var requests = from.Result.Select(item => (Item: item, Keys: keys(item).ToArray())).ToList();
        var requestedKeys = requests.SelectMany(request => request.Keys).Distinct().ToList();
        if (requestedKeys.Count == 0) return result;
        var manager = result.Extract(() => GenericDM.GetWithError<Y>());
        if (manager is not IDatabaseDM database)
        {
            if (result.Success)
                result.Errors.Add(new DataError(DataErrorCode.DMNotExist, typeof(Y).Name));
            return result;
        }

        var loaded = await result.ExtractAsync(() => database.GetByKeysWithError<Y, TKey>(requestedKeys));
        result.Result = loaded;
        if (loaded != null)
        {
            var byKey = loaded.ToDictionary(item => item.Key);
            foreach (var request in requests)
                foreach (TKey key in request.Keys)
                    if (byKey.TryGetValue(key, out var item)) set(request.Item, item);
        }
        return result;
    }

    #region Load object from Id
    public static async Task<ResultWithError<List<Y>>> LoadObjectFromId<X, Y>(ResultWithError<List<X>> from, Func<X, int> fct, Action<X, Y> set) where X : IStorable where Y : IStorable
    {
        ResultWithError<List<Y>> result = new ResultWithError<List<Y>>();
        if (!from.Success || from.Result == null)
        {
            result.Errors = from.Errors;
        }
        else
        {
            List<int> ids = new List<int>();
            foreach (X recolte in from.Result)
            {
                int id = fct(recolte);
                if (!ids.Contains(id))
                {
                    ids.Add(id);
                }
            }

            if (ids.Count > 0)
            {
                result = await GenericDM.Get<Y>().WhereWithError<Y>(p => ids.Contains(p.Id));
                if (result.Success && result.Result != null)
                {
                    Dictionary<int, Y> dico = result.Result.ToDictionary(p => p.Id, p => p);
                    foreach (X recolte in from.Result)
                    {
                        int id = fct(recolte);
                        if (dico.ContainsKey(id))
                        {
                            set(recolte, dico[id]);
                        }
                        else
                        {
                            // result.Errors.Add(new )
                        }
                    }
                }
            }

        }

        return result;
    }

    public static async Task<ResultWithError<List<Y>>> LoadObjectsFromIds<X, Y>(ResultWithError<List<X>> from, Func<X, List<int>> fct, Action<X, Y> set) where X : IStorable where Y : IStorable
    {
        ResultWithError<List<Y>> result = new ResultWithError<List<Y>>();
        if (!from.Success || from.Result == null)
        {
            result.Errors = from.Errors;
        }
        else
        {
            List<int> ids = new List<int>();
            foreach (X recolte in from.Result)
            {
                List<int> idTemps = fct(recolte);
                foreach (int id in idTemps)
                {
                    if (!ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
            }

            if (ids.Count > 0)
            {
                result = await GenericDM.Get<Y>().WhereWithError<Y>(p => ids.Contains(p.Id));
                if (result.Success && result.Result != null)
                {
                    Dictionary<int, Y> dico = result.Result.ToDictionary(p => p.Id, p => p);
                    foreach (X recolte in from.Result)
                    {
                        List<int> idTemps = fct(recolte);
                        foreach (int id in idTemps)
                        {
                            if (dico.ContainsKey(id))
                            {
                                set(recolte, dico[id]);
                            }
                            else
                            {
                                // result.Errors.Add(new )
                            }
                        }
                    }
                }
            }

        }

        return result;
    }

    #endregion

    #region Load
    internal static async Task<VoidWithError> LoadInternal<X>(ResultWithError<List<X>> from, List<Expression<Func<X, object?>>> expressions) where X : IStorableEntity
    {
        VoidWithError result = new VoidWithError();
        if (!from.Success || from.Result == null)
        {
            result.Errors = from.Errors;
            return result;
        }
        if (expressions.Count == 0) return result;

        try
        {
            IGenericDM dmX = GenericDM.Get<X>();
            var elements = from.Result.ToDictionary(item => item.UntypedKey);
            var keys = elements.Keys.ToList();

            if (keys.Count > 0)
            {
                var query = dmX.CreateQuery<X>();
                var table = (dmX as IDatabaseDM)?.Storage.GetTableInfo(typeof(X));
                if (table == null && typeof(IStorable).IsAssignableFrom(typeof(X)))
                {
                    var ids = keys.Cast<int>().ToList();
                    query.Field(item => ((IStorable)item).Id);
                    query.Where(item => ids.Contains(((IStorable)item).Id));
                }
                else if (table != null)
                {
                    var itemParameter = Expression.Parameter(typeof(X), "item");
                    foreach (var primary in table.KeyMembers)
                        query.Field(Expression.Lambda(Expression.PropertyOrField(itemParameter, primary.Name), itemParameter));
                    var predicate = result.Extract(() => table.CreateKeysPredicate<X>(keys));
                    if (predicate == null) return result;
                    query.Where(predicate);
                }
                else
                {
                    result.Errors.Add(new DataError(DataErrorCode.DMNotExist, typeof(X).Name));
                    return result;
                }

                List<List<DataMemberInfo>> fields = new();
                foreach (var exp in expressions)
                {
                    fields.Add(LambdaTranslator.ExtractMembers(exp));
                    query.Field(exp);
                }
                List<X>? resultTemp = await result.ExtractAsync(query.RunWithError);
                if (resultTemp == null) return result;

                foreach (X itemTemp in resultTemp)
                {
                    if (!elements.TryGetValue(itemTemp.UntypedKey, out X? realItem)) continue;

                    foreach (List<DataMemberInfo> fieldStep in fields)
                    {
                        object? o1 = realItem;
                        object? o2 = itemTemp;
                        for (int i = 0; i < fieldStep.Count; i++)
                        {
                            DataMemberInfo field = fieldStep[i];
                            o2 = field.GetValue(o2);
                            if (o2 == null) break;

                            object? o1Temp = field.GetValue(o1);
                            if (o1Temp == null || i == fieldStep.Count - 1)
                            {
                                field.SetValue(o1, o2);
                                if (o1 is IStorableEntity parent && dmX is IDatabaseDM databaseDM)
                                {
                                    TableReverseMemberInfo? reverse = databaseDM.Storage.GetTableInfo(parent.GetType())?.ReverseMembers.FirstOrDefault(member => member.Name == field.Name);
                                    if (reverse?.reverseMember != null && !TypeTools.IsPrimitiveType(reverse.reverseMember.MemberType))
                                    {
                                        if (o2 is IEnumerable children)
                                        {
                                            foreach (object child in children)
                                            {
                                                reverse.reverseMember.SetValue(child, parent);
                                            }
                                        }
                                        else if (o2 is IStorableEntity)
                                        {
                                            reverse.reverseMember.SetValue(o2, parent);
                                        }
                                    }
                                }
                                break;
                            }
                            o1 = o1Temp;
                        }
                    }
                }
            }
        }
        catch (Exception e)
        {
            result.Errors.Add(new DataError(DataErrorCode.UnknownError, e));
        }

        return result;
    }

    #endregion

}
