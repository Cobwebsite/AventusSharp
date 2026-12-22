using AventusSharp.Data.Manager;
using AventusSharp.Data.Attributes;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AventusSharp.Tools;
using AventusSharp.Data.Storage.Default.TableMember;
using AventusSharp.Localization;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace AventusSharp.Data.Storage.Default
{
    public class TableInfo
    {
        public readonly static string TypeIdentifierName = "__type";
        public static string GetSQLTableName(Type type)
        {
            return DataMainManager.Config.GetSQLTableName(type);
        }

        /// <summary>
        /// The sql name of the class
        /// </summary>
        public string SqlTableName { get; private set; }

        /// <summary>
        /// The name of the class
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// The class parent, for heritance
        /// </summary>
        public TableInfo? Parent { get; internal set; }

        /// <summary>
        /// The class children, for heritance
        /// </summary>
        public List<TableInfo> Children { get; private set; } = new List<TableInfo>();

        /// <summary>
        /// Is the class abstract ?
        /// </summary>
        public bool IsAbstract { get; private set; }

        /// <summary>
        /// Has the class an infinite loop
        /// </summary>
        /// <remarks>True if the class itself or a field contains a reference on itself</remarks>
        public bool IsInfinite { get; private set; }


        private Dictionary<string, TableMemberInfoSql> _Members = new();
        /// <summary>
        /// List of members for this class only
        /// </summary>
        /// <remarks></remarks>
        public List<TableMemberInfoSql> Members
        {
            get
            {
                List<TableMemberInfoSql> list = _Members.Values.ToList();
                if (TypeMember != null)
                {
                    list.Insert(0, TypeMember);
                }
                return list;
            }
        }



        internal CustomInternalTableMemberInfoSql? TypeMember { get; private set; } = null;

        /// <summary>
        /// List of primaries members for this class only
        /// </summary>
        /// <remarks></remarks>
        public TableMemberInfoSql? Primary { get; set; }

        private static readonly ConcurrentDictionary<Type, Func<IStorableEntity, object>> CompositeKeyReaders = new();
        private IReadOnlyList<TableMemberInfoSql>? compositeKeyMembers;

        public IReadOnlyList<TableMemberInfoSql> KeyMembers => compositeKeyMembers
            ?? (Primary == null ? [] : [Primary]);

        internal VoidWithError SetMigrationKeyMembers()
        {
            VoidWithError result = new();
            var members = _Members.Values.Where(member => member.IsPrimary).ToArray();
            if (members.Length > 1)
            {
                if (members.Any(member => member.IsNullable || member.IsAutoIncrement))
                {
                    result.Errors.Add(new DataError(DataErrorCode.WrongType,
                        $"Composite primary key columns on {Name} must be required and cannot auto-increment."));
                }
                else
                {
                    compositeKeyMembers = members;
                }
            }
            return result;
        }

        internal static object ReadCompositeKey(IStorableEntity item)
        {
            if (CompositeKeyReaders.TryGetValue(item.GetType(), out var readKey))
            {
                return readKey(item);
            }
            throw new InvalidOperationException($"The composite key of {item.GetType().Name} has not been initialized.");
        }

        internal Type? CompositeKeyType => Type.GetInterfaces()
            .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IStorable<>))
            .Select(contract => contract.GetGenericArguments()[0])
            .FirstOrDefault(key => key.IsGenericType && key.GetGenericTypeDefinition() == typeof(ValueTuple<,>));

        public ResultWithError<Expression<Func<T, bool>>> CreateKeyPredicate<T>(object? key)
        {
            if (CompositeKeyType != null)
            {
                return CreateCompositeKeyPredicate<T>(key);
            }
            ResultWithError<Expression<Func<T, bool>>> result = new();
            TableMemberInfoSql? primary = Primary;
            MemberInfo? member = primary?.memberInfo;
            Type type = typeof(T);
            if (member?.DeclaringType?.IsAssignableFrom(type) != true && primary != null)
            {
                member = type.GetMember(primary.Name).FirstOrDefault(candidate => candidate is FieldInfo or PropertyInfo)
                    ?? type.GetInterfaces().SelectMany(contract => contract.GetMember(primary.Name))
                        .FirstOrDefault(candidate => candidate is PropertyInfo);
            }

            if (member is not (FieldInfo or PropertyInfo))
            {
                result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.NameNotFound, primary?.Name ?? Storable.Id, Name)));
                return result;
            }

            ParameterExpression item = Expression.Parameter(type, "item");
            MemberExpression keyMember = Expression.MakeMemberAccess(item, member);
            Type keyType = keyMember.Type;
            if (key == null || key.GetType() != keyType
                || (keyType != typeof(int) && keyType != typeof(Guid) && keyType != typeof(string)))
            {
                result.Errors.Add(new DataError(DataErrorCode.WrongType, AventusTranslations.Get(AventusMessageKeys.Data.CastFailed, key?.GetType().Name ?? "null", keyType.Name)));
                return result;
            }

            result.Result = Expression.Lambda<Func<T, bool>>(
                Expression.Equal(keyMember, Expression.Constant(key, keyType)), item);
            return result;
        }

        private ResultWithError<Expression<Func<T, bool>>> CreateCompositeKeyPredicate<T>(object? key)
        {
            ResultWithError<Expression<Func<T, bool>>> result = new();
            var parameter = Expression.Parameter(typeof(T), "item");
            var members = KeyMembers;
            if (key is not ITuple tuple || key.GetType() != CompositeKeyType || tuple.Length != members.Count)
            {
                result.Errors.Add(new DataError(DataErrorCode.WrongType, AventusTranslations.Get(
                    AventusMessageKeys.Data.CastFailed, key?.GetType().Name ?? "null", CompositeKeyType?.Name)));
                return result;
            }
            Expression? predicate = null;
            for (int i = 0; i < members.Count; i++)
            {
                MemberInfo? member = members[i].memberInfo;
                if (member?.DeclaringType?.IsAssignableFrom(typeof(T)) != true)
                {
                    member = typeof(T).GetMember(members[i].Name).FirstOrDefault(candidate => candidate is FieldInfo or PropertyInfo);
                }
                if (member is not (FieldInfo or PropertyInfo))
                {
                    result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(
                        AventusMessageKeys.Data.NameNotFound, members[i].Name, Name)));
                    return result;
                }
                var access = Expression.MakeMemberAccess(parameter, member);
                if (tuple[i]?.GetType() != access.Type)
                {
                    result.Errors.Add(new DataError(DataErrorCode.WrongType, AventusTranslations.Get(
                        AventusMessageKeys.Data.CastFailed, tuple[i]?.GetType().Name ?? "null", access.Type.Name)));
                    return result;
                }
                var comparison = Expression.Equal(access, Expression.Constant(tuple[i], access.Type));
                predicate = predicate == null ? comparison : Expression.AndAlso(predicate, comparison);
            }
            result.Result = Expression.Lambda<Func<T, bool>>(predicate!, parameter);
            return result;
        }

        internal ResultWithError<Expression<Func<T, bool>>> CreateKeysPredicate<T>(IReadOnlyList<object> keys)
        {
            ResultWithError<Expression<Func<T, bool>>> result = new();
            if (keys.Count == 0)
            {
                result.Result = item => false;
                return result;
            }
            Expression<Func<T, bool>>? first = result.Extract(() => CreateKeyPredicate<T>(keys[0]));
            if (first?.Body is not BinaryExpression comparison)
            {
                return result;
            }
            if (CompositeKeyType != null)
            {
                Expression predicate = first.Body;
                foreach (object key in keys.Skip(1))
                {
                    var next = result.Extract(() => CreateCompositeKeyPredicate<T>(key));
                    if (next == null) return result;
                    predicate = Expression.OrElse(predicate, new ReplaceParameter(next.Parameters[0], first.Parameters[0]).Visit(next.Body));
                }
                result.Result = Expression.Lambda<Func<T, bool>>(predicate, first.Parameters);
                return result;
            }
            Type type = comparison.Left.Type;
            Type listType = typeof(List<>).MakeGenericType(type);
            IList values = (IList)Activator.CreateInstance(listType)!;
            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i]?.GetType() != type)
                {
                    result.Errors.Add(new DataError(DataErrorCode.WrongType, AventusTranslations.Get(AventusMessageKeys.Data.CastFailed, keys[i]?.GetType().Name ?? "null", type.Name)));
                    return result;
                }
                values.Add(keys[i]);
            }
            Expression contains = Expression.Call(Expression.Constant(values), nameof(List<int>.Contains),
                Type.EmptyTypes, comparison.Left);
            result.Result = Expression.Lambda<Func<T, bool>>(contains, first.Parameters);
            return result;
        }

        private sealed class ReplaceParameter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
        {
            protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
        }
        /// <summary>
        /// List of reverse members for this class only
        /// </summary>
        /// <remarks></remarks>
        public List<TableReverseMemberInfo> ReverseMembers { get; private set; } = new List<TableReverseMemberInfo>();

        public Type Type { get; private set; }

        public IGenericDM? DM { get; private set; }

        public List<IScope> Scopes { get; set; } = new();

        public bool IsForceInherit { get; set; } = false;

        public TableInfo(Type type)
        {
            SqlTableName = GetSQLTableName(type);
            Type = type;
            if (type.IsGenericType)
            {
                IsAbstract = true;
            }
            Name = TypeTools.GetReadableName(Type);


            List<Attribute> scopes = type.GetCustomAttributes().Where(p => p is IScope).ToList();
            foreach (Attribute _scope in scopes)
            {
                if (_scope is IScope scope)
                {
                    Scopes.Add(scope);
                }
            }
        }
        public TableInfo(PyramidInfo pyramid) : this(pyramid.type)
        {
            IsForceInherit = pyramid.isForceInherit;
        }



        public VoidWithDataError Init()
        {
            var result = LoadMembers(Type);
            if (result.Success && !IsForceInherit && CompositeKeyType is Type composite)
            {
                var members = _Members.Values.Where(member => member.IsPrimary)
                    .OrderBy(member => member.memberInfo?.GetCustomAttribute<Primary>()?.Order ?? 0)
                    .ToArray();
                Type[] types = composite.GetGenericArguments();
                if (members.Length != types.Length
                    || members.Select(member => member.memberInfo?.GetCustomAttribute<Primary>()?.Order).Distinct().Count() != types.Length
                    || !members.Select(member => member.MemberType).SequenceEqual(types)
                    || members.Any(member => member.IsAutoIncrement || member.IsNullable
                        || member.MemberType != typeof(int) && member.MemberType != typeof(Guid) && member.MemberType != typeof(string)))
                {
                    result.Errors.Add(new DataError(DataErrorCode.WrongType,
                        $"Composite key on {Name} requires two non-nullable int, Guid or string columns with distinct Primary orders matching {composite.Name}."));
                    return result;
                }
                compositeKeyMembers = members;
                var item = Expression.Parameter(typeof(IStorableEntity), "item");
                var entity = Expression.Convert(item, Type);
                var values = members.Select(member => Expression.MakeMemberAccess(entity, member.memberInfo!));
                var key = Expression.New(composite.GetConstructor(types)!, values);
                CompositeKeyReaders.GetOrAdd(Type, _ => Expression.Lambda<Func<IStorableEntity, object>>(
                    Expression.Convert(key, typeof(object)), item).Compile());
            }
            return result;
        }

        public VoidWithError LoadDM()
        {
            VoidWithError result = new VoidWithError();
            ResultWithError<IGenericDM> resultTemp = GenericDM.GetWithError(Type);
            if (resultTemp.Success && resultTemp.Result != null)
            {
                DM = resultTemp.Result;
            }
            else
            {
                result.Errors.AddRange(resultTemp.Errors);
            }
            return result;
        }

        public void AddTypeMember()
        {
            CustomInternalTableMemberInfoSql typeMember = new(TypeIdentifierName, typeof(string), this);
            typeMember.DefineSQLInformation(new SQLInformation()
            {
                SqlName = TypeIdentifierName,
                SqlType = System.Data.DbType.String,
                SqlTypeTxt = "varchar(255)",
            });
            typeMember.DefineGetValue(delegate (object obj)
            {
                return obj.GetType().AssemblyQualifiedName;
            });
            typeMember.IsUpdatable = false;
            TypeMember = typeMember;
        }

        private VoidWithDataError LoadMembers(Type type)
        {
            foreach (FieldInfo field in type.GetFields())
            {
                if (field.DeclaringType == type)
                {
                    TableMemberInfo? temp = TableMemberInfo.Create(field, this);
                    VoidWithDataError result = PrepareMembers(temp);
                    if (!result.Success)
                    {
                        return result;
                    }
                }
            }
            foreach (PropertyInfo property in type.GetProperties())
            {
                if (property.DeclaringType == type)
                {
                    TableMemberInfo? temp = TableMemberInfo.Create(property, this);
                    VoidWithDataError result = PrepareMembers(temp);
                    if (!result.Success)
                    {
                        return result;
                    }
                }
            }
            return new VoidWithDataError();
        }
        internal VoidWithDataError PrepareMembers(TableMemberInfo? temp)
        {

            if (temp is TableMemberInfoSql sqlMember)
            {
                VoidWithDataError result = sqlMember.PrepareForSQL();
                if (!result.Success)
                {
                    return result;
                }
                _Members[sqlMember.Name] = sqlMember;
                if (sqlMember.IsPrimary)
                {
                    Primary = sqlMember;
                }
            }
            else if (temp is TableReverseMemberInfo reverseMember)
            {

                VoidWithDataError result = reverseMember.Prepare();
                if (!result.Success)
                {
                    return result;
                }
                ReverseMembers.Add(reverseMember);
            }
            return new VoidWithDataError();
        }

        public void AddMember(TableMemberInfoSql sqlMember)
        {
            _Members[sqlMember.Name] = sqlMember;
        }
        public void AddMemberFirst(TableMemberInfoSql sqlMember)
        {
            Dictionary<string, TableMemberInfoSql> temp = new();
            temp[sqlMember.Name] = sqlMember;
            foreach (var pair in _Members)
            {
                temp[pair.Key] = pair.Value;
            }
            _Members = temp;
        }
        public void AddMembers(List<TableMemberInfoSql> sqlMembers)
        {
            foreach (var sqlMember in sqlMembers)
                _Members[sqlMember.Name] = sqlMember;
        }
        public void AddMembersFirst(List<TableMemberInfoSql> sqlMembers)
        {
            Dictionary<string, TableMemberInfoSql> temp = new();
            foreach (var sqlMember in sqlMembers)
                temp[sqlMember.Name] = sqlMember;

            foreach (var pair in _Members)
            {
                temp[pair.Key] = pair.Value;
            }
            _Members = temp;
        }
        public bool IsChildOf(object o)
        {
            Type O = o.GetType();
            if (Type.IsGenericType)
            {
                try
                {
                    Type T = Type.MakeGenericType(O);
                    return O.IsSubclassOf(T);
                }
                catch
                {
                    return false;
                }
            }
            return O == Type;
        }
    }
}
