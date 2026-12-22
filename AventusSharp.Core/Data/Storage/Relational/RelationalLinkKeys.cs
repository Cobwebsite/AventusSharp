using System.Collections.Generic;
using System.Linq;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Data.Storage.Default.TableMember;
using AventusSharp.Data.Manager.DB;

namespace AventusSharp.Data.Storage.Relational;

public static class RelationalLinkKeys
{
    public static bool IsComposite(ITableMemberInfoSqlLink link) =>
        link.TableLinked?.KeyMembers.Count > 1 ||
        link is ITableMemberInfoSqlLinkMultiple && ((TableMemberInfoSql)link).TableInfo.KeyMembers.Count > 1;

    public static string Column(TableMemberInfoSql link, TableMemberInfoSql key) => link.SqlName + "_" + key.SqlName;

    public static string IntermediateColumn(ITableMemberInfoSqlLinkMultiple link, TableMemberInfoSql key, bool owner)
    {
        var table = owner ? ((TableMemberInfoSql)link).TableInfo : link.TableLinked!;
        if (table.KeyMembers.Count == 1)
            return (owner ? link.TableIntermediateKey1 : link.TableIntermediateKey2)!;
        return (owner ? "owner_" : "target_") + key.SqlName;
    }

    public static bool AddForeignKey<T>(TableMemberInfoSql member, DefaultDBStorage<T> storage,
        List<string> columns, List<string> foreignKeys) where T : IDBStorage
    {
        if (member is not ITableMemberInfoSqlLinkSingle link || !IsComposite(link))
            return false;

        var target = link.TableLinked!;
        foreach (var key in target.KeyMembers)
        {
            columns.Add("\t" + storage.QuoteIdentifier(Column(member, key)) + " "
                + storage.GetSqlColumnType(((ITableMemberInfoSqlWritable)key).SqlType, key)
                + (member.IsNullable ? "" : " NOT NULL"));
        }
        if (TableMemberInfoSql.IsLinkInStorage(link, storage))
        {
            foreignKeys.Add(ForeignKey(storage, target, target.KeyMembers.Select(key => Column(member, key)),
                member.IsDeleteOnCascade ? " ON DELETE CASCADE" : member.IsDeleteSetNull ? " ON DELETE SET NULL" : ""));
        }
        return true;
    }

    public static string CreateIntermediateTable<T>(ITableMemberInfoSqlLinkMultiple link, DefaultDBStorage<T> storage)
        where T : IDBStorage
    {
        var owner = ((TableMemberInfoSql)link).TableInfo;
        var target = link.TableLinked!;
        var columns = new List<string>();
        var ownerColumns = AddColumns(owner, true);
        var targetColumns = AddColumns(target, false);
        columns.Add("PRIMARY KEY (" + QuoteColumns(storage, ownerColumns.Concat(targetColumns)) + ")");
        columns.Add(ForeignKey(storage, owner, ownerColumns, " ON DELETE CASCADE"));
        if (TableMemberInfoSql.IsLinkInStorage(link, storage))
            columns.Add(ForeignKey(storage, target, targetColumns, " ON DELETE CASCADE"));
        return "CREATE TABLE " + storage.QuoteIdentifier(link.TableIntermediateName!) + " ("
            + string.Join(", ", columns) + ")";

        string[] AddColumns(TableInfo table, bool isOwner)
        {
            var names = new List<string>();
            foreach (var key in table.KeyMembers)
            {
                string name = IntermediateColumn(link, key, isOwner);
                names.Add(name);
                columns.Add(storage.QuoteIdentifier(name) + " "
                    + storage.GetSqlColumnType(((ITableMemberInfoSqlWritable)key).SqlType, key) + " NOT NULL");
            }
            return names.ToArray();
        }
    }

    private static string ForeignKey(IDBStorage storage, TableInfo target, IEnumerable<string> columns, string onDelete)
        => "FOREIGN KEY (" + QuoteColumns(storage, columns) + ") REFERENCES " + storage.QuoteIdentifier(target.SqlTableName)
            + " (" + QuoteColumns(storage, target.KeyMembers.Select(key => key.SqlName)) + ")" + onDelete;

    private static string QuoteColumns(IDBStorage storage, IEnumerable<string> columns)
        => string.Join(", ", columns.Select(storage.QuoteIdentifier));

    public static string Join(IDBStorage storage, TableMemberInfoSql member, TableInfo target,
        string ownerAlias, string targetAlias)
    {
        return string.Join(" AND ", target.KeyMembers.Select(key =>
            ownerAlias + "." + storage.QuoteIdentifier(target.KeyMembers.Count == 1 ? member.SqlName : Column(member, key))
            + "=" + targetAlias + "." + storage.QuoteIdentifier(key.SqlName)));
    }

    public static bool AddProjection(IDBStorage storage, TableMemberInfoSql member, string alias, List<string> fields)
    {
        if (member is not ITableMemberInfoSqlLink link || !IsComposite(link)) return false;
        if (link is ITableMemberInfoSqlLinkSingle)
        {
            foreach (var key in link.TableLinked!.KeyMembers)
            {
                string name = Column(member, key);
                fields.Add(alias + "." + storage.QuoteIdentifier(name) + " " + storage.QuoteIdentifier(alias + "*" + name));
            }
        }
        else
        {
            foreach (var key in member.TableInfo.KeyMembers)
                fields.Add(alias + "." + storage.QuoteIdentifier(key.SqlName) + " "
                    + storage.QuoteIdentifier(alias + "*" + key.SqlName));
            fields.Add("NULL " + storage.QuoteIdentifier(alias + "*" + member.SqlName));
        }
        return true;
    }

    public static IEnumerable<ParamsInfo> ForeignKeyParameters(TableMemberInfoSql member, string prefix,
        IEnumerable<TableMemberInfoSql> path)
    {
        var link = (ITableMemberInfoSqlLinkSingle)member;
        foreach (var key in link.TableLinked!.KeyMembers)
        {
            string name = Column(member, key);
            var component = new CustomInternalTableMemberInfoSql(name, key.MemberType, member.TableInfo);
            component.DefineSQLInformation(new SQLInformation { SqlName = name, SqlType = ((ITableMemberInfoSqlWritable)key).SqlType });
            component.DefineGetValue(item => member.GetValue(item) is object target ? key.GetSqlValue(target) : null);
            yield return new ParamsInfo
            {
                Name = prefix + name,
                DbType = component.SqlType,
                TypeLvl0 = member.TableInfo.Type,
                MembersList = path.Append(component).ToList()
            };
        }
    }
}
