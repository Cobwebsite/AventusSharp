using AventusSharp.Localization;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Tools;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace AventusSharp.Data.Storage.Default.TableMember
{

    public class TableMemberInfoSqlNM : TableMemberInfoSql, ITableMemberInfoSqlLinkMultiple
    {
        public TableInfo? TableLinked { get; set; }
        public Type? TableLinkedType { get; protected set; }

        public string? TableIntermediateName
        {
            get
            {
                if (TableLinkedType == null)
                {
                    return null;
                }
                if (TableLinked == null)
                {
                    return TableInfo.SqlTableName + "_" + TableInfo.GetSQLTableName(TableLinkedType);
                }
                return TableInfo.SqlTableName + "_" + TableLinked.SqlTableName;
            }
        }
        public string? TableIntermediateKey1
        {
            get
            {
                string? result = TableInfo.Primary == null ? null : TableInfo.SqlTableName + "_" + TableInfo.Primary.SqlName;
                if (result != null)
                {
                    result = result.Replace(".", "_");
                }
                return result;
            }
        }

        public string? TableIntermediateKey2
        {
            get
            {
                if (TableLinkedType == null)
                {
                    return null;
                }
                if (TableLinked == null || TableLinked.Primary == null)
                {
                    return TableInfo.GetSQLTableName(TableLinkedType) + "_Id".Replace(".", "_");
                }
                return (TableLinked.SqlTableName + "_" + TableLinked.Primary.SqlName).Replace(".", "_");
            }
        }

        public DbType LinkFieldType
        {
            get
            {
                if (TableLinkedType == null)
                {
                    return DbType.Int32;
                }
                if (TableLinked?.Primary is ITableMemberInfoSqlWritable linkPrimary)
                {
                    return linkPrimary.SqlType;
                }
                return DbType.Int32;
            }
        }

        public string LinkTableName
        {
            get
            {
                if (TableLinkedType == null)
                {
                    return "";
                }
                if (TableLinked == null)
                {
                    return TableInfo.GetSQLTableName(TableLinkedType);
                }
                return TableLinked.SqlTableName;
            }
        }

        public string LinkPrimaryName
        {
            get
            {
                if (TableLinkedType == null)
                {
                    return "";
                }
                if (TableLinked == null || TableLinked.Primary == null)
                {
                    return "Id";
                }
                return TableLinked.Primary.SqlName;
            }
        }

        private IGenericDM? LinkDM;
        private MethodInfo? GetByIds;

        public override bool IsAutoCreate { get; protected set; } = DataMainManager.Config.AutoCreateLink;
        public override bool IsAutoUpdate { get; protected set; } = DataMainManager.Config.AutoUpdateLink;
        public override bool IsAutoDelete { get; protected set; } = DataMainManager.Config.AutoDeleteLink;
        public override bool IsAutoRead { get; protected set; } = DataMainManager.Config.AutoReadLink;

        public TableMemberInfoSqlNM(MemberInfo? memberInfo, TableInfo tableInfo, bool isNullable) : base(memberInfo, tableInfo, isNullable)
        {
            
        }

        public override VoidWithDataError PrepareForSQL()
        {
            VoidWithDataError result = new VoidWithDataError();
            if (memberInfo == null)
            {
                result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.MemberMissing)));
                return result;
            }
            SqlName = memberInfo.Name;

            if (MemberType.GetInterfaces().Contains(typeof(IList)))
            {
                Type? refType = IsListTypeUsable(MemberType);
                if (refType != null)
                {
                    TableLinkedType = refType;
                }
                else
                {
                    result.Errors.Add(new DataError(DataErrorCode.TypeNotStorable, AventusTranslations.Get(AventusMessageKeys.Data.NotStorable)));
                    return result;
                }
            }
            else if (MemberType.GetInterfaces().Contains(typeof(IDictionary)))
            {
                Type? refType = IsDictionaryTypeUsable(MemberType);
                if (refType != null)
                {
                    TableLinkedType = refType;
                }
                else
                {
                    result.Errors.Add(new DataError(DataErrorCode.TypeNotStorable, AventusTranslations.Get(AventusMessageKeys.Data.NotStorable)));
                    return result;
                }
            }
            else
            {
                result.Errors.Add(new DataError(DataErrorCode.TypeNotStorable, AventusTranslations.Get(AventusMessageKeys.Data.NotStorable)));
                return result;
            }

            LinkDM = GenericDM.Get(TableLinkedType);
            GetByIds = LinkDM.GetType().GetMethods().Where(p => p.Name == nameof(LinkDM.GetByIds) && p.IsGenericMethod).FirstOrDefault();
            if (GetByIds != null)
            {
                GetByIds = GetByIds.MakeGenericMethod(TableLinkedType);
            }
            return result;
        }

        public override object? GetSqlValue(object obj)
        {
            return GetValue(obj);
        }

        internal void SetLoadedCollection(object owner, IEnumerable<IStorableEntity> items)
        {
            IList values = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(TableLinkedType!))!;
            foreach (var item in items) values.Add(item);
            SetValue(owner, values);
        }

        protected override void SetSqlValue(object obj, string? value)
        {
            List<int> ids = new();
            string[] splitted = value?.Split(",") ?? Array.Empty<string>();
            foreach (string s in splitted)
            {
                int id;
                if (int.TryParse(s, out id))
                {
                    ids.Add(id);
                }
            }

            if (
                LinkDM is IDatabaseDM linkedManager &&
                TableInfo.DM is IDatabaseDM ownerManager &&
                !ReferenceEquals(linkedManager.Storage, ownerManager.Storage) &&
                TableLinkedType != null
            )
            {
                IList references = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(TableLinkedType))!;
                foreach (int id in ids)
                {
                    IStorable reference = (IStorable)Activator.CreateInstance(TableLinkedType)!;
                    reference.Id = id;
                    references.Add(reference);
                }
                SetValue(obj, references);
                return;
            }

            object? objItem = GetByIds?.Invoke(LinkDM, new object[] { ids });
            if (objItem is Task task)
            {
                task.Wait();
                objItem = objItem.GetType().GetProperty("Result")?.GetValue(objItem);
            }
            SetValue(obj, objItem);
        }

        internal async Task<VoidWithError> ApplyKeysWithError(object obj, string? value)
        {
            VoidWithError result = new();
            if (TableLinked?.Primary is not TableMemberInfoSql primary || TableLinkedType == null)
            {
                result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.MemberMissing)));
                return result;
            }
            if (primary.MemberType == typeof(int))
            {
                ApplySqlValue(obj, value);
                return result;
            }
            List<object> keys = new();
            foreach (string text in value?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>())
            {
                if (primary.MemberType == typeof(Guid) && Guid.TryParseExact(text, "D", out Guid key))
                {
                    keys.Add(key);
                }
                else if (primary.MemberType == typeof(string))
                {
                    keys.Add(text);
                }
                else
                {
                    result.Errors.Add(new DataError(DataErrorCode.WrongType, AventusTranslations.Get(AventusMessageKeys.Data.CastFailed, text, primary.MemberType.Name)));
                    return result;
                }
            }

            IList references = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(TableLinkedType))!;
            if (LinkDM is IDatabaseDM linkedManager && TableInfo.DM is IDatabaseDM ownerManager
                && !ReferenceEquals(linkedManager.Storage, ownerManager.Storage))
            {
                foreach (object key in keys)
                {
                    object reference = TypeTools.CreateNewObj(TableLinkedType);
                    primary.SetValue(reference, key);
                    references.Add(reference);
                }
            }
            else if (LinkDM is IKeyedLinkManager keyedManager)
            {
                List<IStorableEntity>? linked = await result.ExtractAsync(() => keyedManager.LoadLinksWithError(keys));
                if (linked != null)
                {
                    foreach (IStorableEntity item in linked)
                    {
                        if (TableLinkedType.IsInstanceOfType(item))
                        {
                            references.Add(item);
                        }
                    }
                }
            }
            else
            {
                result.Errors.Add(new DataError(DataErrorCode.DMNotExist, AventusTranslations.Get(AventusMessageKeys.Data.ManagerNotFound, TableLinkedType.Name)));
            }
            if (result.Success)
            {
                SetValue(obj, references);
            }
            return result;
        }

        protected override void ParseAttributes()
        {
            IsAutoCreate = false;
            IsAutoDelete = false;
            IsAutoUpdate = false;
            base.ParseAttributes();
        }
    }
}
