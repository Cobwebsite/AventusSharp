using AventusSharp.Data.Attributes;
using System.Collections.Generic;
using System.Data;
using System;
using System.Reflection;
using System.Linq;
using System.Collections;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Data.Migrations;

namespace AventusSharp.Data.Storage.Default.TableMember
{
    public interface ITableMemberInfoSqlLink
    {
        public TableInfo? TableLinked { get; set; }
        public Type? TableLinkedType { get; }
    }
    public interface ITableMemberInfoSqlWritable
    {
        public DbType SqlType { get; }
    }
    public interface ITableMemberInfoSizable
    {
        public Size? SizeAttr { get; }
    }
    public interface ITableMemberInfoSqlLinkSingle : ITableMemberInfoSqlLink, ITableMemberInfoSqlWritable
    {

    }
    public interface ITableMemberInfoSqlLinkMultiple : ITableMemberInfoSqlLink
    {
        public string? TableIntermediateName { get; }
        public string? TableIntermediateKey1 { get; }
        public string? TableIntermediateKey2 { get; }
        public DbType LinkFieldType { get; }
        public string LinkTableName { get; }

        public string LinkPrimaryName { get; }

    }
    public abstract class TableMemberInfoSql : TableMemberInfo
    {
        public static bool IsLinkInStorage(ITableMemberInfoSqlLink link, IDBStorage storage)
        {
            if (link.TableLinked == null)
                return false;

            if (link.TableLinked.DM is not IDatabaseDM manager)
                return true;

            if (ReferenceEquals(manager.Storage, storage))
                return true;

            return false;
        }

        public static DbType? GetDbType(Type? type, TableMemberInfoSql? member)
        {
            if (member != null && member.OverrideDBType != null)
            {
                return member.OverrideDBType;
            }
            if (type == null)
                return null;
            type = System.Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(int))
                return DbType.Int32;
            if (type == typeof(short))
                return DbType.Int16;
            if (type == typeof(long))
                return DbType.Int64;
            if (type == typeof(double) || type == typeof(float) || type == typeof(decimal))
                return DbType.Double;
            if (type == typeof(string))
                return DbType.String;
            if (type == typeof(Guid))
                return DbType.String;
            if (type == typeof(char))
                return DbType.String;
            if (type == typeof(bool))
                return DbType.Boolean;
            if (type == typeof(DateTime))
                return DbType.DateTime;
            if (type == typeof(TimeSpan))
                return DbType.Time;
            if (type == typeof(TimeOnly))
                return DbType.Time;
            if (type.IsEnum)
                return DbType.String;
            if (typeof(IStorableGuid).IsAssignableFrom(type))
                return DbType.String;
            if (IsTypeUsable(type))
                return DbType.Int32;
            return null;
        }

        public static bool IsTypeUsable(Type type)
        {
            if (type == null)
            {
                return false;
            }
            return type.GetInterfaces().Contains(typeof(IStorableEntity));
        }
        public static Type? IsListTypeUsable(Type type)
        {
            if (type.IsGenericType && type.GetInterfaces().Contains(typeof(IList)))
            {
                Type typeInList = type.GetGenericArguments()[0];
                if (IsTypeUsable(typeInList))
                {
                    return typeInList;
                }
            }
            return null;
        }
        public static Type? IsDictionaryTypeUsable(Type type)
        {
            if (type.IsGenericType && type.GetInterfaces().Contains(typeof(IDictionary)))
            {
                Type typeIndex = type.GetGenericArguments()[0];
                if (typeIndex == typeof(int))
                {
                    Type typeValue = type.GetGenericArguments()[1];
                    if (IsTypeUsable(typeValue))
                    {
                        return typeValue;
                    }
                }
            }
            return null;
        }

        public static CustomTableMember? GetCustomType(MemberInfo memberInfo, TableInfo tableInfo, bool isNullable)
        {
            DataMemberInfo dataMemberInfo = new DataMemberInfo(memberInfo);
            CustomTableMemberType? attr = dataMemberInfo.Type?.GetCustomAttribute<CustomTableMemberType>(true);
            if (attr != null)
            {
                try
                {
                    object? o = Activator.CreateInstance(attr.Type, memberInfo, tableInfo, isNullable);
                    if (o is CustomTableMember customTableMember)
                    {
                        return customTableMember;
                    }
                }
                catch (Exception e)
                {
                    new DataError(DataErrorCode.UnknownError, e).Print();
                }
            }
            return null;
        }

        public static TableMemberInfoSql? CreateSql(MemberInfo memberInfo, TableInfo tableInfo)
        {
            TableMemberInfoSql? result = null;
            Type type = GetMemberInfoType(memberInfo);
            bool isNullable = false;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
            {
                isNullable = true;
                type = type.GetGenericArguments()[0];
            }
            else
            {
                if (memberInfo is PropertyInfo propertyInfo)
                {
                    NullabilityInfo info = new NullabilityInfoContext().Create(propertyInfo);
                    if (info.WriteState == NullabilityState.Nullable || info.ReadState == NullabilityState.Nullable)
                    {
                        isNullable = true;
                    }
                }
                else if (memberInfo is FieldInfo fieldInfo)
                {
                    NullabilityInfo info = new NullabilityInfoContext().Create(fieldInfo);
                    if (info.WriteState == NullabilityState.Nullable || info.ReadState == NullabilityState.Nullable)
                    {
                        isNullable = true;
                    }
                }
            }
            bool isList = type.GetInterfaces().Contains(typeof(IList));
            bool isDico = type.GetInterfaces().Contains(typeof(IDictionary));
            if (memberInfo.GetCustomAttribute<ForeignKey>() != null)
            {
                if (isList && type.GetGenericArguments()[0] == typeof(int))
                {
                    result = new TableMemberInfoSqlNMInt(memberInfo, tableInfo, isNullable);
                    return result;
                }
                if (type == typeof(int) || type == typeof(Guid) || type == typeof(string))
                {
                    return new TableMemberInfoSql1NInt(memberInfo, tableInfo, isNullable);
                }
            }

            if (PrimitiveCollectionTableMember.Supports(type))
            {
                return new PrimitiveCollectionTableMember(memberInfo, tableInfo, isNullable);
            }

            if (isList && IsListTypeUsable(type) != null)
            {
                return new TableMemberInfoSqlNM(memberInfo, tableInfo, isNullable);
            }
            else if (isDico && IsDictionaryTypeUsable(type) != null)
            {
                return new TableMemberInfoSqlNM(memberInfo, tableInfo, isNullable);
            }

            else if (IsTypeUsable(type))
            {
                return new TableMemberInfoSql1N(memberInfo, tableInfo, isNullable);
            }

            else if (GetDbType(type, null) != null)
            {
                return new TableMemberInfoSqlBasic(memberInfo, tableInfo, isNullable);
            }

            return GetCustomType(memberInfo, tableInfo, isNullable);
        }
        private static Type GetMemberInfoType(MemberInfo memberInfo)
        {
            if (memberInfo is FieldInfo fieldInfo)
            {
                return fieldInfo.FieldType;
            }
            else if (memberInfo is PropertyInfo propertyInfo)
            {
                return propertyInfo.PropertyType;
            }
            throw new Exception("No type for field??");
        }


        protected ISqlTransform? SqlTransform { get; set; }
        public bool HasSqlTransform => SqlTransform != null;
        public bool HasQueryTransform => SqlTransform != null || IsDateTimeMember;
        private DateTimeStorageMode? DateTimeStorageModeOverride { get; set; }
        private bool IsDateTimeMember => MemberType == typeof(DateTime)
            || MemberType == typeof(Datetime);
        public DateTimeStorageMode EffectiveDateTimeStorageMode =>
            DateTimeStorageModeOverride ?? DataMainManager.Config.DateTimeStorageMode;

        public DateTime NormalizeDateTimeForStorage(DateTime value)
        {
            if (EffectiveDateTimeStorageMode == DateTimeStorageMode.Utc)
            {
                if (value.Kind == DateTimeKind.Unspecified)
                {
                    value = DateTime.SpecifyKind(value, DateTimeKind.Local);
                }
                return value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
            }

            if (value.Kind == DateTimeKind.Unspecified)
            {
                return value;
            }
            DateTime localValue = value.Kind == DateTimeKind.Local
                ? value
                : value.ToLocalTime();
            // SQL date/time columns don't persist DateTime.Kind. In particular,
            // Npgsql rejects Local values as parameters, so send the local wall
            // clock value without a Kind and restore Local when materializing.
            return DateTime.SpecifyKind(localValue, DateTimeKind.Unspecified);
        }

        public DateTime NormalizeDateTimeFromStorage(DateTime value)
        {
            return DateTime.SpecifyKind(value,
                EffectiveDateTimeStorageMode == DateTimeStorageMode.Utc
                    ? DateTimeKind.Utc
                    : DateTimeKind.Local);
        }

        protected object PrepareDateTimeForStorage(DateTime value)
        {
            DateTime normalized = NormalizeDateTimeForStorage(value);
            if (DM is IDatabaseDM database && database.Storage.DateTimeFormat != null)
            {
                return normalized.ToString(
                    database.Storage.DateTimeFormat,
                    System.Globalization.CultureInfo.InvariantCulture);
            }
            return normalized;
        }

        public object? TransformQueryValue(object? value)
        {
            if (SqlTransform != null)
            {
                return SqlTransform.ToSql(value, this);
            }
            if (value is DateTime dateTime && IsDateTimeMember)
            {
                return NormalizeDateTimeForStorage(dateTime);
            }
            if (value is Datetime datetime && IsDateTimeMember)
            {
                return NormalizeDateTimeForStorage(datetime.DateTime);
            }
            if (value is Guid guid)
            {
                return guid.ToString("D");
            }
            return value;
        }

        public DbType? QueryDbType =>
            OverrideDBType ?? (this is ITableMemberInfoSqlLinkSingle link ? link.SqlType : GetDbType(MemberType, null));

        protected DbType? OverrideDBType { get; set; }
        public TableMemberInfoSql(TableInfo tableInfo) : base(tableInfo)
        {
        }
        public TableMemberInfoSql(MemberInfo? memberInfo, TableInfo tableInfo, bool isNullable) : base(memberInfo, tableInfo)
        {
            // prevent ? overriding attribute
            if (!IsNullByAttribute)
            {
                IsNullable = isNullable;
            }
        }
        public TableMemberInfoSql(IMigrationProperty property, TableInfo tableInfo) : base(property, tableInfo) { }

        #region SQL

        public override object? GetValueToSave(object? obj)
        {
            if (obj == null)
            {
                return null;
            }

            return GetSqlValue(obj);
        }
        public abstract object? GetSqlValue(object obj);

        protected abstract void SetSqlValue(object obj, string? value);
        public virtual void ApplySqlValue(object? obj, string? value)
        {
            if (obj == null)
            {
                return;
            }
            SetSqlValue(obj, value);
        }

        public void NormalizeSqlTransformValue(object obj)
        {
            if (SqlTransform == null)
            {
                return;
            }
            object? sqlValue = SqlTransform.ToSql(GetValue(obj), this);
            SetValue(obj, SqlTransform.FromSql(sqlValue?.ToString(), this));
        }


        #region link
        //public TableMemberInfoLink Link { get; protected set; } = TableMemberInfoLink.None;
        //public TableInfo? TableLinked { get; set; }
        //public Type? TableLinkedType { get; protected set; }

        //public string? TableIntermediateName
        //{
        //    get
        //    {
        //        if (TableLinked == null)
        //        {
        //            return null;
        //        }
        //        return TableInfo.SqlTableName + "_" + TableLinked.SqlTableName;
        //    }
        //}
        //public string? TableIntermediateKey1
        //{
        //    get
        //    {
        //        return TableInfo.Primary == null ? null : TableInfo.SqlTableName + "_" + TableInfo.Primary.SqlName;
        //    }
        //}

        //public string? TableIntermediateKey2
        //{
        //    get
        //    {
        //        return TableLinked?.Primary == null ? null : TableLinked.SqlTableName + "_" + TableLinked.Primary.SqlName;
        //    }
        //}


        #endregion

        public abstract VoidWithDataError PrepareForSQL();


        #endregion

        #region attributes
        public bool IsPrimary { get; protected set; }
        public bool IsAutoIncrement { get; protected set; }
        public bool IsNullable { get; protected set; }
        public bool IsDeleteOnCascade { get; protected set; }
        public bool IsDeleteSetNull { get; protected set; }
        public bool IsUpdatable { get; internal set; } = true;
        public bool IsUnique { get; internal set; }
        public bool IsIndex { get; protected set; }
        public object? DefaultValue { get; protected set; }

        private string _sqlName = "";
        public string SqlName
        {
            get
            {
                return _sqlName;
            }
            protected set
            {
                if (_sqlName == "")
                {
                    _sqlName = value;
                }
            }
        }

        protected bool IsNullByAttribute { get; set; } = false;


        protected override void ParseAttributes()
        {
            if (!IsNullable)
            {
                IsNullable = DataMainManager.Config?.NullByDefault ?? false;
            }
            base.ParseAttributes();
        }

        protected override bool ParseAttribute(Attribute attribute)
        {

            bool result = base.ParseAttribute(attribute);
            if (result)
            {
                return true;
            }
            if (attribute is Primary)
            {
                IsPrimary = true;
                IsUpdatable = false;
                return true;
            }
            if (attribute is AutoIncrement autoIncrement)
            {
                IsAutoIncrement = autoIncrement.Value;
                return true;
            }
            if (attribute is ISqlTransform sqlTransform)
            {
                SqlTransform = sqlTransform;
                OverrideDBType = sqlTransform.GetDbType(this);
            }
            if (attribute is UTCAttribute)
            {
                DateTimeStorageModeOverride = DateTimeStorageMode.Utc;
                return true;
            }
            if (attribute is LocalAttribute)
            {
                DateTimeStorageModeOverride = DateTimeStorageMode.Local;
                return true;
            }
            // if (attribute.GetType().FullName == "System.Runtime.CompilerServices.NullableAttribute")
            // {
            //     // use it to handle null on string
            //     // by default a string can be null so the compiler won't change the type but add an attribute
            //     IsNullable = true;
            //     IsNullByAttribute = true;
            //     return true;
            // }
            if (attribute is Attributes.Nullable)
            {
                IsNullable = true;
                IsNullByAttribute = true;
                return true;
            }
            if (attribute is NotNullable notNullable)
            {
                IsNullable = false;
                IsNullByAttribute = true;
                return true;
            }
            if (attribute is DeleteOnCascade)
            {
                IsDeleteOnCascade = true;
                return true;
            }
            if (attribute is DeleteSetNull)
            {
                IsDeleteSetNull = true;
                return true;
            }
            if (attribute is Unique)
            {
                IsUnique = true;
                return true;
            }
            if (attribute is SqlName attrSqlName)
            {
                SqlName = attrSqlName.Name;
                return true;
            }
            if (attribute is Attributes.Index)
            {
                IsIndex = true;
                return true;
            }
            if (attribute is Attributes.Default df)
            {
                DefaultValue = df.Value;
            }
            return false;
        }

        #endregion

    }
}
