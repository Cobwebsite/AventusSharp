using AventusSharp.Localization;
using AventusSharp.Data.Migrations;
using AventusSharp.Tools;
using System;
using System.Data;
using System.Reflection;

namespace AventusSharp.Data.Storage.Default.TableMember
{
    public class TableMemberInfoSql1N : TableMemberInfoSql, ITableMemberInfoSqlLinkSingle
    {
        public TableInfo? TableLinked { get; set; }
        public Type? TableLinkedType { get; protected set; }
        private DbType sqlType = DbType.Int32;
        public DbType SqlType
        {
            get => TableLinked?.Primary is ITableMemberInfoSqlWritable primary ? primary.SqlType : sqlType;
            protected set => sqlType = value;
        }


        public override bool IsAutoCreate { get; protected set; } = DataMainManager.Config.AutoCreateLink;
        public override bool IsAutoUpdate { get; protected set; } = DataMainManager.Config.AutoUpdateLink;
        public override bool IsAutoDelete { get; protected set; } = DataMainManager.Config.AutoDeleteLink;
        public override bool IsAutoRead { get; protected set; } = DataMainManager.Config.AutoReadLink;

        public TableMemberInfoSql1N(MemberInfo? memberInfo, TableInfo tableInfo, bool isNullable) : base(memberInfo, tableInfo, isNullable)
        {

        }
        public TableMemberInfoSql1N(IMigrationPropertyRef property, TableInfo tableInfo) : base(property, tableInfo)
        {
            TableLinked = new TableInfo(property.Type);
            var member = new TableMemberInfoSqlBasic(new MigrationMemberId(property.Parent, property.Options.KeyName ?? "Id", property.Options.KeyKind), tableInfo, false);
            TableLinked.AddMember(member);
            TableLinked.PrepareMembers(member);
        }


        public override VoidWithDataError PrepareForSQL()
        {
            VoidWithDataError result = new VoidWithDataError();
            if (memberInfo == null)
            {
                result.Errors.Add(new DataError(DataErrorCode.MemberNotFound, AventusTranslations.Get(AventusMessageKeys.Data.MemberMissing)));
                return result;
            }
            TableLinkedType = MemberType;
            SqlName = memberInfo.Name;
            return result;
        }

        public override void SetValue(object obj, object? value)
        {
            if (value is int or Guid or string or System.Runtime.CompilerServices.ITuple)
            {
                SetKeyValueToStorable(obj, value);
                return;
            }
            base.SetValue(obj, value);
        }

        private void SetKeyValueToStorable(object obj, object? value)
        {
            object? temp = GetValue(obj);
            if (temp == null)
            {
                temp = Activator.CreateInstance(MemberType);
                if (temp == null)
                {
                    throw new Exception("Can't create the type " + MemberType.Name);
                }
                SetValue(obj, temp);
            }
            if (value is System.Runtime.CompilerServices.ITuple tuple && TableLinked is { } table)
            {
                for (int i = 0; i < table.KeyMembers.Count; i++) table.KeyMembers[i].SetValue(temp, tuple[i]);
            }
            else
            {
                TableLinked?.Primary?.SetValue(temp, value);
            }
        }

        public override object? GetSqlValue(object obj)
        {
            object? elementRef = GetValue(obj);
            if (TableLinked?.KeyMembers.Count > 1 && elementRef is IStorableKey keyed)
                return keyed.UntypedKey;
            if (elementRef != null && TableLinked?.Primary is TableMemberInfoSql primary
                && primary is ITableMemberInfoSqlWritable)
            {
                return primary.GetSqlValue(elementRef);
            }
            if (elementRef is IStorable storableLink)
            {
                return storableLink.Id;
            }
            return null;
        }

        protected override void SetSqlValue(object obj, string? value)
        {
            // it's link
            if (string.IsNullOrEmpty(value))
            {
                SetValue(obj, null);
            }
        }

        protected override void ParseAttributes()
        {
            IsAutoCreate = false;
            IsAutoDelete = false;
            IsAutoUpdate = false;
            base.ParseAttributes();
        }

    }

    public class TableMemberInfoSqlParent : TableMemberInfoSql1N
    {
        public override object? GetSqlValue(object obj)
        {
            return TableLinked?.Primary is TableMemberInfoSql primary
                ? primary.GetSqlValue(obj)
                : GetValue(obj);
        }

        public TableMemberInfoSqlParent(MemberInfo? memberInfo, TableInfo tableInfo, bool isNullable) : base(memberInfo, tableInfo, isNullable)
        {
            IsAutoIncrement = false;
        }

        protected override void ParseAttributes()
        {
            base.ParseAttributes();
            IsUpdatable = false;
        }
    }
}
