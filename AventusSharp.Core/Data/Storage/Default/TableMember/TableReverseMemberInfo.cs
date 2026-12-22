using AventusSharp.Localization;
using AventusSharp.Data.Attributes;
using AventusSharp.Tools;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Data;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace AventusSharp.Data.Storage.Default.TableMember
{
    public class TableReverseMemberInfo : TableMemberInfo
    {
        public TableReverseMemberInfo(TableInfo tableInfo) : base(tableInfo)
        {
        }

        public TableReverseMemberInfo(FieldInfo fieldInfo, TableInfo tableInfo) : base(fieldInfo, tableInfo)
        {
        }

        public TableReverseMemberInfo(PropertyInfo propertyInfo, TableInfo tableInfo) : base(propertyInfo, tableInfo)
        {
        }

        public TableReverseMemberInfo(MemberInfo? memberInfo, TableInfo tableInfo) : base(memberInfo, tableInfo)
        {
        }


        public Func<List<int>, Task<ResultWithDataError<List<IStorable>>>>? reverseQueryBuilder;
        private Func<List<object>, Task<ResultWithDataError<List<IStorableEntity>>>>? reverseKeyQueryBuilder;
        private static readonly MethodInfo CompositeReverseQuery = typeof(TableReverseMemberInfo).GetMethod(
            nameof(QueryCompositeReverseLink), BindingFlags.Instance | BindingFlags.NonPublic)!;
        public TableMemberInfoSql? reverseMember;
        public Type? ReverseLinkType;
        public bool isSingle = false;
        private ReverseLink? ReverseLinkAttr;
        public TableInfo? TableLinked;
        public VoidWithDataError Prepare()
        {
            VoidWithDataError result = new();
            if (memberInfo != null)
            {
                Type? type = TableMemberInfoSql.IsListTypeUsable(MemberType);
                if (type == null)
                {
                    type = TableMemberInfoSql.IsDictionaryTypeUsable(MemberType);
                    if (type == null)
                    {
                        type = MemberType;
                        isSingle = true;
                    }
                }
                ReverseLinkType = type;
            }
            else
            {
                result.Errors.Add(new DataError(DataErrorCode.UnknownError, AventusTranslations.Get(AventusMessageKeys.Data.UnexpectedCase)));
            }
            return result;
        }
        public VoidWithDataError PrepareReverseLink(TableInfo tableInfo)
        {
            VoidWithDataError result = new();
            TableLinked = tableInfo;

            if (ReverseLinkAttr?.field != null)
            {
                TableMemberInfoSql? reversInfo = null;
                TableInfo? el = tableInfo;
                while (el != null)
                {
                    reversInfo = tableInfo.Members.Find(m => m.Name == ReverseLinkAttr.field);
                    if (reversInfo == null)
                    {
                        el = el.Parent;
                        continue;
                    }
                    break;
                }
                if (reversInfo == null)
                {
                    result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.NameNotFound, ReverseLinkAttr.field, tableInfo.Name)));
                }
                else
                {
                    reverseMember = reversInfo;
                }
            }
            else
            {
                List<TableMemberInfoSql> reversInfo = new List<TableMemberInfoSql>();
                TableInfo? el = tableInfo;
                while (el != null)
                {
                    reversInfo.AddRange(tableInfo.Members.Where(m => m is ITableMemberInfoSqlLink link && link.TableLinkedType == TableInfo.Type).ToList());
                    el = el.Parent;
                }
                if (reversInfo.Count > 1)
                {
                    result.Errors.Add(
                        new DataError(
                            DataErrorCode.TooMuchMemberFound,
                            AventusTranslations.Get(AventusMessageKeys.Data.AmbiguousMember, TableInfo.Type, tableInfo.Name, string.Join(", ", reversInfo.Select(s => s.Name)))
                        )
                    );
                }
                else if (reversInfo.Count == 0)
                {
                    result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.MemberTypeNotFound, TableInfo.Type, tableInfo.Name)));
                }
                else
                {
                    reverseMember = reversInfo[0];
                }
            }
            return result;
        }

        public Task<ResultWithDataError<List<IStorable>>> ReverseQuery(int id)
        {
            return ReverseQuery(new List<int> { id });
        }

        public async Task<ResultWithDataError<List<IStorable>>> ReverseQuery(List<int> ids)
        {
            ResultWithDataError<List<IStorable>> result = new();
            if (reverseQueryBuilder != null)
            {
                return await reverseQueryBuilder(ids);
            }
            List<IStorableEntity>? items = await result.ExtractAsync<List<IStorableEntity>>(
                async () => await ReverseQueryKeys(ids.Cast<object>().ToList()));
            if (items != null)
            {
                result.Result = items.OfType<IStorable>().ToList();
            }
            return result;
        }

        internal async Task<ResultWithDataError<List<IStorableEntity>>> ReverseQueryKeys(List<object> keys)
        {
            ResultWithDataError<List<IStorableEntity>> result = new();
            try
            {
                if (keys.Count == 0)
                {
                    result.Result = new List<IStorableEntity>();
                    return result;
                }

                if (reverseQueryBuilder != null && keys.All(key => key is int))
                {
                    List<IStorable>? legacyItems = await result.ExtractAsync<List<IStorable>>(
                        async () => await reverseQueryBuilder(keys.Cast<int>().ToList()));
                    if (legacyItems != null)
                    {
                        result.Result = legacyItems.Cast<IStorableEntity>()
                            .GroupBy(item => item.UntypedKey).Select(group => group.Last()).ToList();
                    }
                    return result;
                }

                if (reverseKeyQueryBuilder == null)
                {
                    if (ReverseLinkType == null || reverseMember == null)
                    {
                        result.Errors.Add(new DataError(DataErrorCode.ReverseLinkNotExist, AventusTranslations.Get(AventusMessageKeys.Data.ReverseLinkNotInitialized, Name)));
                        return result;
                    }

                    if (reverseMember is TableMemberInfoSql1N { TableLinked: { } target } && target.KeyMembers.Count > 1)
                    {
                        var method = CompositeReverseQuery.MakeGenericMethod(ReverseLinkType, reverseMember.MemberType);
                        return await (Task<ResultWithDataError<List<IStorableEntity>>>)method.Invoke(this, [keys, target])!;
                    }

                    ParameterExpression argParam = Expression.Parameter(ReverseLinkType, "t");
                    Expression nameProperty;
                    if (TypeTools.IsPrimitiveType(reverseMember.MemberType))
                    {
                        nameProperty = Expression.PropertyOrField(argParam, reverseMember.Name);
                    }
                    else
                    {
                        Expression temp = Expression.PropertyOrField(argParam, reverseMember.Name);
                        string primary = (reverseMember as TableMemberInfoSql1N)?.TableLinked?.Primary?.Name ?? Storable.Id;
                        nameProperty = Expression.PropertyOrField(temp, primary);
                    }
                    Type keyType = nameProperty.Type;
                    Expression keyList = DatabaseSubBuilder.CreateKeyListExpression(keyType);
                    Expression e1 = Expression.Call(keyList, "Contains", Type.EmptyTypes, nameProperty);
                    LambdaExpression lambda = Expression.Lambda(e1, argParam);

                    IGenericDM dm = GenericDM.Get(ReverseLinkType);
                    Type t = reverseMember.TableInfo.Type.ContainsGenericParameters ? dm.GetMainType() : reverseMember.TableInfo.Type;
                    object? query = dm.GetType().GetMethod("CreateQuery")?.MakeGenericMethod(t).Invoke(dm, null);
                    if (query == null)
                    {
                        result.Errors.Add(new DataError(DataErrorCode.ErrorCreatingReverseQuery, AventusTranslations.Get(AventusMessageKeys.Data.QueryCreationFailed)));
                        return result;
                    }
                    MethodInfo? whereWithParam = query.GetType().GetMethod("WhereWithParameters");
                    if (whereWithParam == null)
                    {
                        result.Errors.Add(new DataError(DataErrorCode.ErrorCreatingReverseQuery, AventusTranslations.Get(AventusMessageKeys.Data.WhereWithParamMissing)));
                        return result;
                    }

                    var prepared = whereWithParam.Invoke(query, new object[] { lambda });
                    IQueryBuilderPrepared preparedQuery;
                    if (prepared is IQueryBuilderPrepared _preparedQuery)
                    {
                        preparedQuery = _preparedQuery;
                    }
                    else
                    {
                        result.Errors.Add(new DataError(DataErrorCode.ErrorCreatingReverseQuery, AventusTranslations.Get(AventusMessageKeys.Data.RunWithErrorMissing)));
                        return result;
                    }

                    reverseKeyQueryBuilder = async delegate (List<object> queryKeys)
                    {
                        ResultWithDataError<List<IStorableEntity>> result = new();
                        IResultWithError? resultWithError = await _preparedQuery.New().SetVariables((define) =>
                        {
                            define("Keys", DatabaseSubBuilder.CreateKeyList(keyType, queryKeys));
                        }).RunWithError();
                        if (resultWithError != null)
                        {
                            foreach (GenericError error in resultWithError.Errors)
                            {
                                if (error is DataError dataError)
                                {
                                    result.Errors.Add(dataError);
                                }
                            }
                            result.Result = new List<IStorableEntity>();
                            if (resultWithError.Result is IList list)
                            {
                                foreach (object item in list)
                                {
                                    if (item is IStorableEntity storable)
                                    {
                                        result.Result.Add(storable);
                                    }
                                }
                            }
                        }
                        return result;
                    };
                }
                result = await reverseKeyQueryBuilder(keys.Distinct().ToList());
                if (result.Result != null)
                {
                    result.Result = result.Result.GroupBy(item => item.UntypedKey).Select(group => group.Last()).ToList();
                }
            }
            catch (Exception e)
            {
                result.Errors.Add(new DataError(DataErrorCode.UnknownError, e));
            }
            return result;
        }

        public void SetReverseId(object o, int id)
        {
            SetReverseKey(o, id);
        }

        private async Task<ResultWithDataError<List<IStorableEntity>>> QueryCompositeReverseLink<TSource, TTarget>(
            List<object> keys, TableInfo target)
            where TSource : IStorableEntity where TTarget : IStorableEntity
        {
            ResultWithDataError<List<IStorableEntity>> result = new();
            var predicate = target.CreateKeysPredicate<TTarget>(keys);
            result.Errors.AddRange(predicate.Errors.OfType<DataError>());
            if (!predicate.Success || predicate.Result == null) return result;

            var source = Expression.Parameter(typeof(TSource), "source");
            var linked = Expression.PropertyOrField(source, reverseMember!.Name);
            var body = new ReplaceLinkParameter(predicate.Result.Parameters[0], linked).Visit(predicate.Result.Body);
            var loaded = await GenericDM.Get<TSource>().CreateQuery<TSource>()
                .Where(Expression.Lambda<Func<TSource, bool>>(body, source)).RunWithError();
            result.Errors.AddRange(loaded.Errors.Select(error => error as DataError
                ?? new DataError(DataErrorCode.UnknownError, error.Message)));
            result.Result = loaded.Result?.Cast<IStorableEntity>().ToList();
            return result;
        }

        private sealed class ReplaceLinkParameter(ParameterExpression parameter, Expression link) : ExpressionVisitor
        {
            protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? link : node;
        }

        internal void SetReverseKey(object o, object key)
        {
            if (reverseMember == null)
            {
                return;
            }

            if (reverseMember is TableMemberInfoSql1N relation)
            {
                object el = TypeTools.CreateNewObj(reverseMember.MemberType);
                if (relation.TableLinked is { } target && key is System.Runtime.CompilerServices.ITuple tuple)
                {
                    for (int i = 0; i < target.KeyMembers.Count; i++)
                        target.KeyMembers[i].SetValue(el, tuple[i]);
                }
                else
                {
                    relation.TableLinked?.Primary?.SetValue(el, key);
                }
                reverseMember.SetValue(o, el);
            }
            else
            {
                reverseMember.SetValue(o, key);
            }
        }


        protected override void ParseAttributes()
        {
            IsAutoRead = false;
            IsAutoCreate = false;
            IsAutoDelete = false;
            IsAutoUpdate = false;
            base.ParseAttributes();
        }
        protected override bool ParseAttribute(Attribute attribute)
        {
            if (base.ParseAttribute(attribute))
            {
                return true;
            }

            if (attribute is ReverseLink reverseLinkAttr)
            {
                ReverseLinkAttr = reverseLinkAttr;
                return true;
            }
            return false;
        }
    }
}
