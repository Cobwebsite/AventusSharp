using AventusSharp.Localization;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Storage.Default.TableMember;
using AventusSharp.Tools;

namespace AventusSharp.Data.Manager.DB;


public abstract class DatabaseSubBuilder
{
    private sealed class KeyParameters<TKey>
    {
        public List<TKey> Keys = new();
    }

    internal static Expression CreateKeyListExpression(Type type)
    {
        Type parametersType = typeof(KeyParameters<>).MakeGenericType(type);
        object parameters = Activator.CreateInstance(parametersType)!;
        return Expression.Field(Expression.Constant(parameters), nameof(KeyParameters<int>.Keys));
    }

    internal static IList CreateKeyList(Type type, IEnumerable<object> keys)
    {
        IList result = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type))!;
        foreach (object key in keys)
        {
            result.Add(key);
        }
        return result;
    }

    internal List<TableMemberInfoSql> ParentMembers { get; } = [];
    public static DatabaseSubBuilder Make(Type typeFrom, Type typeTo)
    {
        Type genericType = typeof(DatabaseSubBuilder<,>).MakeGenericType(typeFrom, typeTo);

        object instance = Activator.CreateInstance(
            genericType,
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            null,
            null)!;

        return (DatabaseSubBuilder)instance;
    }


    public abstract Task<VoidWithError> Run<X>(List<X> items) where X : notnull;

    public abstract VoidWithError PrepareReverseLink(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes);
    public abstract VoidWithError ExtendReverseLink(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes);

    public abstract VoidWithError PrepareExternalStorage(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes);

    public abstract VoidWithError ExtendExternalStorage(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes);

    public abstract VoidWithError Ignore(List<string> names, bool initializeProjection);
    public abstract void SetEvaluationMode(bool enabled);
}
public enum DatabaseSubBuilderKind
{
    NotDefined,
    ReverseLink,
    ExternalStorage
}
public class DatabaseSubBuilder<X, Y> : DatabaseSubBuilder where X : IStorableEntity where Y : IStorableEntity
{
    public override void SetEvaluationMode(bool enabled)
    {
        QueryBuilderPrepared<Y>? query = Kind == DatabaseSubBuilderKind.ReverseLink ? ReverseLinkQuery : ExternalStorageQuery;
        query?.SetEvaluationMode(enabled);
    }

    public override VoidWithError Ignore(List<string> names, bool initializeProjection)
    {
        VoidWithError result = new();
        QueryBuilderPrepared<Y>? query = Kind switch
        {
            DatabaseSubBuilderKind.ReverseLink => ReverseLinkQuery,
            DatabaseSubBuilderKind.ExternalStorage => ExternalStorageQuery,
            _ => null
        };
        if (query == null || names.Count == 0)
        {
            result.Errors.Add(new DataError(DataErrorCode.ValidationError, AventusTranslations.Get(AventusMessageKeys.Data.RelationQueryNotPrepared)));
            return result;
        }
        if (initializeProjection) query.Fields();
        ParameterExpression parameter = Expression.Parameter(typeof(Y), "item");
        Expression body = parameter;
        foreach (string name in names)
            body = Expression.PropertyOrField(body, name);
        query.Ignore(Expression.Lambda(body, parameter));
        return result;
    }



    public DatabaseSubBuilderKind Kind = DatabaseSubBuilderKind.NotDefined;
    public IGenericDM dmX;
    public IGenericDM dmY;

    private DatabaseSubBuilder()
    {
        dmX = GenericDM.Get<X>();
        dmY = GenericDM.Get<Y>();
    }

    public override Task<VoidWithError> Run<T>(List<T> items)
    {
        List<object> parents = items.Cast<object>().ToList();
        foreach (TableMemberInfoSql member in ParentMembers)
        {
            List<object> next = [];
            foreach (object parent in parents)
            {
                object? value = member.GetValue(parent);
                if (value is IEnumerable collection && value is not IStorableEntity)
                {
                    foreach (object child in collection)
                    {
                        next.Add(child);
                    }
                }
                else if (value != null)
                {
                    next.Add(value);
                }
            }
            parents = next;
        }
        return Run(parents.OfType<X>().Distinct().ToList());
    }
    public async Task<VoidWithError> Run(List<X> items)
    {
        VoidWithError result = new VoidWithError();
        if (Kind == DatabaseSubBuilderKind.ReverseLink)
        {
            await result.RunAsync(() => RunReverseLink(items));
        }
        else if (Kind == DatabaseSubBuilderKind.ExternalStorage)
        {
            await result.RunAsync(() => RunExternalStorage(items));
        }
        return result;
    }

    #region Revers Link
    private QueryBuilderPrepared<Y>? ReverseLinkQuery;
    private DataMemberInfo? ReverseLinkMemberX;
    private DataMemberInfo? ReverseLinkReverseMember;
    private Type ReverseLinkKeyType = typeof(int);
    private async Task<VoidWithError> RunReverseLink(List<X> items)
    {
        VoidWithError result = new VoidWithError();
        if (ReverseLinkQuery == null || ReverseLinkMemberX == null || ReverseLinkReverseMember == null)
        {
            result.Errors.Add(new DataError(DataErrorCode.ReverseLinkNotPrepared, AventusTranslations.Get(AventusMessageKeys.Data.ReverseLinkNotPrepared)));
            return result;
        }
        Dictionary<object, List<X>> elements = new();
        foreach (X item in items)
        {
            object key = item.UntypedKey;
            if (!elements.ContainsKey(key))
            {
                elements[key] = new();
            }
            elements[key].Add(item);
        }

        var query = ReverseLinkQuery.New();
        query.Prepare(CreateKeyList(ReverseLinkKeyType, elements.Keys.Select(key =>
            key is System.Runtime.CompilerServices.ITuple tuple ? tuple[0]! : key).Distinct()));

        List<Y>? linkedElement = await result.ExtractAsync(query.RunWithError);
        if (linkedElement == null) return result;
        DataMemberInfo memberX = ReverseLinkMemberX;
        DataMemberInfo reverseMember = ReverseLinkReverseMember;

        foreach (X parent in items)
        {
            if (memberX.GetValue(parent) is IList existingList)
                existingList.Clear();
            else
                memberX.SetValue(parent, null);
        }


        foreach (Y item in linkedElement)
        {
            object? reverseItem = reverseMember.GetValue(item);
            List<X> elementList = new();
            if (reverseItem is int or Guid or string)
            {
                if (elements.ContainsKey(reverseItem))
                    elementList = elements[reverseItem];
            }
            else if (reverseItem is IStorableEntity reverseEntity)
            {
                if (elements.ContainsKey(reverseEntity.UntypedKey))
                    elementList = elements[reverseEntity.UntypedKey];
            }
            foreach (X element in elementList)
            {
                object? list = memberX.GetValue(element);
                if (list is null)
                {
                    bool isList = memberX.Type?.GetInterfaces().Contains(typeof(IList)) ?? false;
                    if (isList)
                    {
                        list = Activator.CreateInstance(memberX.Type!);
                        memberX.SetValue(element, list);
                    }
                }
                if (list is IList Ilist)
                {
                    Ilist.Add(item);
                }
                else
                {
                    try
                    {
                        memberX.SetValue(element, item);
                    }
                    catch (Exception e)
                    {
                        result.Errors.Add(new DataError(DataErrorCode.UnknownError, e));
                    }
                }
                if (reverseItem is IStorableEntity)
                    reverseMember.SetValue(item, element);
            }
        }
        return result;

    }
    public override VoidWithError PrepareReverseLink(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes)
    {
        Kind = DatabaseSubBuilderKind.ReverseLink;
        string name = names[0];
        VoidWithError result = new VoidWithError();
        ResultWithError<DataMemberInfo> memberXQuery = dmX.GetMemberInfo<X>(name);
        if (memberXQuery.Result != null && memberXQuery.Success)
        {
            ReverseLinkMemberX = memberXQuery.Result;
            ReverseLink? reverseLinkAttr = memberXQuery.Result.GetCustomAttribute<ReverseLink>();
            if (reverseLinkAttr == null)
            {
                result.Errors.Add(new DataError(DataErrorCode.ReverseLinkNotExist, AventusTranslations.Get(AventusMessageKeys.Data.FieldNotReverseLink, memberXQuery.Result.Name)));
                return result;
            }

            string? reverseName = reverseLinkAttr.field;
            DataMemberInfo? reverseMember = null;
            if (reverseName != null)
            {
                ResultWithError<DataMemberInfo> memberYQuery = dmY.GetMemberInfo<Y>(reverseName);

                if (memberYQuery.Result != null && memberYQuery.Success)
                {
                    reverseMember = memberYQuery.Result;
                }
                else
                {
                    result.Errors.AddRange(memberYQuery.Errors);
                    result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.NameNotFound, reverseName, TypeTools.GetReadableName(typeof(Y)))));
                }
            }
            else
            {
                ResultWithError<List<DataMemberInfo>> membersYQuery = dmY.GetMembersInfo<Y, X>();
                if (membersYQuery.Result != null)
                {
                    membersYQuery.Result = membersYQuery.Result.Where(p => p.GetCustomAttribute<NotInDB>() == null).ToList();
                }
                if (membersYQuery.Result != null && membersYQuery.Success)
                {
                    if (membersYQuery.Result.Count > 1)
                    {
                        result.Errors.Add(
                            new DataError(
                                DataErrorCode.TooMuchMemberFound,
                                AventusTranslations.Get(AventusMessageKeys.Data.AmbiguousMember, TypeTools.GetReadableName(typeof(X)), TypeTools.GetReadableName(typeof(Y)), string.Join(", ", membersYQuery.Result.Select(s => s.Name)))
                            )
                        );
                    }
                    else if (membersYQuery.Result.Count == 0)
                    {
                        membersYQuery = dmY.GetMembersInfo<Y, int>();
                        if (membersYQuery.Result != null && membersYQuery.Success)
                        {
                            membersYQuery.Result = membersYQuery.Result.Where(p => p.GetCustomAttribute<ForeignKey<X>>() != null).ToList();
                            if (membersYQuery.Result.Count > 1)
                            {
                                result.Errors.Add(
                                    new DataError(
                                        DataErrorCode.TooMuchMemberFound,
                                        AventusTranslations.Get(AventusMessageKeys.Data.AmbiguousMember, TypeTools.GetReadableName(typeof(X)), TypeTools.GetReadableName(typeof(Y)), string.Join(", ", membersYQuery.Result.Select(s => s.Name)))
                                    )
                                );
                            }
                            else if (membersYQuery.Result.Count == 0)
                            {
                                result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.MemberTypeNotFound, TypeTools.GetReadableName(typeof(X)), TypeTools.GetReadableName(typeof(Y)))));
                            }
                            else
                            {
                                reverseMember = membersYQuery.Result[0];
                            }
                        }
                        else
                        {
                            result.Errors.AddRange(membersYQuery.Errors);
                        }
                    }
                    else
                    {
                        reverseMember = membersYQuery.Result[0];
                    }
                }
                else
                {
                    result.Errors.AddRange(membersYQuery.Errors);
                }
            }

            if (reverseMember != null)
            {
                ReverseLinkReverseMember = reverseMember;
                var reverseSqlMember = (dmY as IDatabaseDM)?.Storage.GetTableInfo(typeof(Y))
                    ?.Members.FirstOrDefault(member => member.Name == reverseMember.Name);
                var keyMembers = (reverseSqlMember as ITableMemberInfoSqlLinkSingle)?.TableLinked?.KeyMembers;
                ParameterExpression argParam = Expression.Parameter(typeof(Y), "t");
                Expression nameProperty;
                if (TypeTools.IsPrimitiveType(reverseMember.Type))
                {
                    nameProperty = Expression.PropertyOrField(argParam, reverseMember.Name);
                }
                else
                {
                    Expression temp = Expression.PropertyOrField(argParam, reverseMember.Name);
                    nameProperty = Expression.PropertyOrField(temp, keyMembers?.FirstOrDefault()?.Name ?? Storable.Id);
                }
                ReverseLinkKeyType = nameProperty.Type;
                Expression body = CreateKeyListExpression(ReverseLinkKeyType);

                Expression e1 = Expression.Call(body, "Contains", Type.EmptyTypes, nameProperty);
                Expression<Func<Y, bool>> lambda = (Expression<Func<Y, bool>>)Expression.Lambda(e1, argParam);

                IQueryBuilder<Y> query = dmY.CreateQuery<Y>();
                if (fields != null && names.Count == 1)
                {
                    // do it only if its the last elements
                    ParameterExpression argParamReverse = Expression.Parameter(typeof(Y), "t");
                    Expression namePropertyReverse = Expression.PropertyOrField(argParamReverse, reverseMember.Name);
                    if (keyMembers?.Count > 1)
                    {
                        foreach (var key in keyMembers)
                            query.Field(Expression.Lambda(Expression.PropertyOrField(namePropertyReverse, key.Name), argParamReverse));
                    }
                    else
                    {
                        if (!TypeTools.IsPrimitiveType(reverseMember.Type))
                            namePropertyReverse = Expression.PropertyOrField(namePropertyReverse, keyMembers?.FirstOrDefault()?.Name ?? Storable.Id);
                        query.Field(Expression.Lambda(namePropertyReverse, argParamReverse));
                    }

                    foreach (Expression<Func<Y, object?>> field in fields)
                    {
                        query.Field(field);
                    }
                }
                else if (fields == null && names.Count == 1 && !TypeTools.IsPrimitiveType(reverseMember.Type))
                {
                    ParameterExpression argParamReverse = Expression.Parameter(typeof(Y), "t");
                    Expression namePropertyReverse = Expression.PropertyOrField(argParamReverse, reverseMember.Name);
                    if (keyMembers?.Count > 0)
                    {
                        foreach (var key in keyMembers)
                            query.Field(Expression.Lambda(Expression.PropertyOrField(namePropertyReverse, key.Name), argParamReverse));
                    }
                    else
                    {
                        query.Field(Expression.Lambda(Expression.PropertyOrField(namePropertyReverse, Storable.Id), argParamReverse));
                    }
                }
                if (names.Count > 1)
                {
                    ParameterExpression argParamReverse = Expression.Parameter(typeof(Y), "t");
                    Expression namePropertyReverse = Expression.PropertyOrField(argParamReverse, reverseMember.Name);
                    LambdaExpression lambdaReverse = Expression.Lambda(namePropertyReverse, argParamReverse);
                    query.Field(lambdaReverse);

                    ParameterExpression argParam2 = Expression.Parameter(typeof(Y), "t");
                    Expression nameProperty2 = Expression.PropertyOrField(argParam2, names[1]);
                    for (int i = 2; i < names.Count; i++)
                    {
                        nameProperty2 = Expression.PropertyOrField(nameProperty2, names[i]);
                    }
                    LambdaExpression lambda3 = Expression.Lambda(nameProperty2, argParam2);
                    query.Field(lambda3);
                    if (scopes != null)
                    {
                        query.IncludeWithScope(lambda3, scopes, fields);
                    }
                    else
                    {
                        query.Include(lambda3, fields);
                    }
                }

                if (scopes != null)
                {
                    List<Scope<Y>> realScopes = new();
                    foreach (var scope in scopes)
                    {
                        if (scope is Scope<Y> realScope)
                        {
                            realScopes.Add(realScope);
                        }
                    }
                    if (realScopes.Count > 0)
                    {
                        foreach (var realScope in realScopes)
                        {
                            query.WithScope(realScope);
                        }
                    }
                    else
                    {
                        query.WithoutScope();
                    }
                }

                ReverseLinkQuery = query.WhereWithParameters(lambda);

            }
        }
        else
        {
            result.Errors.AddRange(memberXQuery.Errors);
        }

        return result;
    }
    public override VoidWithError ExtendReverseLink(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes)
    {
        VoidWithError result = new VoidWithError();
        if (ReverseLinkQuery == null || ReverseLinkMemberX == null || ReverseLinkReverseMember == null)
        {
            result.Errors.Add(new DataError(DataErrorCode.ReverseLinkNotPrepared, AventusTranslations.Get(AventusMessageKeys.Data.ReverseLinkNotPrepared)));
            return result;
        }

        if (names.Count > 1)
        {
            ParameterExpression argParam2 = Expression.Parameter(typeof(Y), "t");
            Expression nameProperty2 = Expression.PropertyOrField(argParam2, names[1]);
            for (int i = 2; i < names.Count; i++)
            {
                nameProperty2 = Expression.PropertyOrField(nameProperty2, names[i]);
            }
            LambdaExpression lambda3 = Expression.Lambda(nameProperty2, argParam2);
            ReverseLinkQuery.Field(lambda3);

            if (scopes != null)
            {
                ReverseLinkQuery.IncludeWithScope(lambda3, scopes, fields);
            }
            else
            {
                ReverseLinkQuery.Include(lambda3, fields);

            }

        }


        return result;
    }
    #endregion

    #region  External Link
    private QueryBuilderPrepared<Y>? ExternalStorageQuery;
    private DataMemberInfo? ExternalStorageMemberX;
    private Type ExternalStorageKeyType = typeof(int);
    private string[] ExternalStorageKeyMembers = [Storable.Id];
    public async Task<VoidWithError> RunExternalStorage(List<X> items)
    {
        VoidWithError result = new VoidWithError();
        if (ExternalStorageMemberX == null || ExternalStorageQuery == null)
        {
            result.Errors.Add(new DataError(DataErrorCode.ExternalStorageNotPrepared, AventusTranslations.Get(AventusMessageKeys.Data.ExternalStorageNotPrepared)));
            return result;
        }

        HashSet<object> keys = new();
        foreach (X item in items)
        {
            object? value = ExternalStorageMemberX.GetValue(item);
            if (value is IStorableEntity storable)
            {
                keys.Add(storable.UntypedKey);
            }
            else if (value is IList list)
            {
                foreach (object o in list)
                {
                    if (o is IStorableEntity linked)
                    {
                        keys.Add(linked.UntypedKey);
                    }
                }
            }
        }

        if (keys.Count > 0)
        {
            QueryBuilderPreparedInstance<Y> query = ExternalStorageQuery.New();
            query.Prepare(CreateKeyList(ExternalStorageKeyType, keys.Select(key =>
                key is System.Runtime.CompilerServices.ITuple tuple ? tuple[0]! : key).Distinct()));

            List<Y>? resultTemp = await result.ExtractAsync(query.RunWithError);
            if (resultTemp == null) return result;

            Dictionary<object, Y> linkedById = resultTemp.ToDictionary(linked => linked.UntypedKey);
            foreach (X item in items)
            {
                object? value = ExternalStorageMemberX.GetValue(item);
                if (value is IStorableEntity linked)
                {
                    ExternalStorageMemberX.SetValue(item, linkedById.GetValueOrDefault(linked.UntypedKey));
                }
                else if (value is IList list)
                {
                    List<Y> linkedItems = new();
                    foreach (object o in list)
                    {
                        if (o is IStorableEntity reference && linkedById.TryGetValue(reference.UntypedKey, out Y? loaded))
                        {
                            linkedItems.Add(loaded);
                        }
                    }
                    ExternalStorageMemberX.SetValue(item, linkedItems);
                }
            }
        }

        return result;
    }
    public override VoidWithError PrepareExternalStorage(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes)
    {
        VoidWithError result = new VoidWithError();
        Kind = DatabaseSubBuilderKind.ExternalStorage;

        string name = names[0];
        DataMemberInfo? memberX = result.Extract(() => dmX.GetMemberInfo<X>(name));
        if (memberX == null) return result;
        ExternalStorageMemberX = memberX;

        ReverseLink? reverseLinkAttr = memberX.GetCustomAttribute<ReverseLink>();
        if (reverseLinkAttr != null)
        {
            result.Errors.Add(new DataError(DataErrorCode.ReverseLinkExist, AventusTranslations.Get(AventusMessageKeys.Data.FieldIsReverseLink, memberX.Name)));
            return result;
        }

        ParameterExpression argParam = Expression.Parameter(typeof(Y), "t");
        ExternalStorageKeyMembers = (dmY as IDatabaseDM)?.Storage.GetTableInfo(typeof(Y))?
            .KeyMembers.Select(key => key.Name).ToArray() ?? [Storable.Id];
        Expression nameProperty = Expression.PropertyOrField(argParam, ExternalStorageKeyMembers[0]);
        ExternalStorageKeyType = nameProperty.Type;
        Expression body = CreateKeyListExpression(ExternalStorageKeyType);
        Expression e1 = Expression.Call(body, "Contains", Type.EmptyTypes, nameProperty);
        Expression<Func<Y, bool>> lambda = (Expression<Func<Y, bool>>)Expression.Lambda(e1, argParam);

        IQueryBuilder<Y> query = dmY.CreateQuery<Y>();
        if (fields != null && names.Count == 1)
        {
            ParameterExpression argParam2 = Expression.Parameter(typeof(Y), "t");
            foreach (string key in ExternalStorageKeyMembers)
                query.Field(Expression.Lambda(Expression.PropertyOrField(argParam2, key), argParam2));

            foreach (Expression<Func<Y, object?>> field in fields)
            {
                query.Field(field);
            }
        }
        if (names.Count > 1)
        {
            ParameterExpression argParam2 = Expression.Parameter(typeof(Y), "t");
            foreach (string key in ExternalStorageKeyMembers)
                query.Field(Expression.Lambda(Expression.PropertyOrField(argParam2, key), argParam2));
            Expression nameProperty2 = Expression.PropertyOrField(argParam2, names[1]);
            for (int i = 2; i < names.Count; i++)
            {
                nameProperty2 = Expression.PropertyOrField(nameProperty2, names[i]);
            }
            LambdaExpression lambda3 = Expression.Lambda(nameProperty2, argParam2);
            query.Field(lambda3);

            if (scopes != null)
            {
                query.IncludeWithScope(lambda3, scopes, fields);
            }
            else
            {
                query.Include(lambda3, fields);
            }
        }


        ExternalStorageQuery = query.WhereWithParameters(lambda);
        return result;
    }
    public override VoidWithError ExtendExternalStorage(List<string> names, List<LambdaExpression>? fields, List<IScope>? scopes)
    {
        VoidWithError result = new VoidWithError();
        if (ExternalStorageMemberX == null || ExternalStorageQuery == null)
        {
            result.Errors.Add(new DataError(DataErrorCode.ExternalStorageNotPrepared, AventusTranslations.Get(AventusMessageKeys.Data.ExternalStorageNotPrepared)));
            return result;
        }

        if (names.Count > 1)
        {
            ParameterExpression argParam2 = Expression.Parameter(typeof(Y), "t");
            foreach (string key in ExternalStorageKeyMembers)
                ExternalStorageQuery.Field(Expression.Lambda(Expression.PropertyOrField(argParam2, key), argParam2));
            Expression nameProperty2 = Expression.PropertyOrField(argParam2, names[1]);
            for (int i = 2; i < names.Count; i++)
            {
                nameProperty2 = Expression.PropertyOrField(nameProperty2, names[i]);
            }
            LambdaExpression lambda3 = Expression.Lambda(nameProperty2, argParam2);
            ExternalStorageQuery.Field(lambda3);

            if (scopes != null)
            {
                ExternalStorageQuery.IncludeWithScope(lambda3, scopes, fields);
            }
            else
            {
                ExternalStorageQuery.Include(lambda3, fields);
            }
        }


        return result;
    }


    #endregion

}
