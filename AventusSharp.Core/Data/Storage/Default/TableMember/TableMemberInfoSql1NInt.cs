using AventusSharp.Localization;
using AventusSharp.Data.Attributes;
using System;
using System.Data;
using System.Reflection;

namespace AventusSharp.Data.Storage.Default.TableMember
{
    public class TableMemberInfoSql1NInt : TableMemberInfoSqlBasic, ITableMemberInfoSqlLinkSingle
    {
        public TableInfo? TableLinked { get; set; }
        public Type? TableLinkedType { get; protected set; }

        public TableMemberInfoSql1NInt(MemberInfo? memberInfo, TableInfo tableInfo, bool isNullable) : base(memberInfo, tableInfo, isNullable)
        {
        }

        protected override void ParseAttributes()
        {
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

            if (attribute is ForeignKey foreignKeyAttr)
            {
                TableLinkedType = foreignKeyAttr.Type;
                return true;
            }
            return false;
        }

    }
}
