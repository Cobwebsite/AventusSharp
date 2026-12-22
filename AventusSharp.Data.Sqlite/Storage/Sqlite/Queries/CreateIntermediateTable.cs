using AventusSharp.Data.Storage.Default;
using AventusSharp.Data.Storage.Default.TableMember;
using System.Collections.Generic;
using AventusSharp.Data.Storage.Relational;

namespace AventusSharp.Data.Storage.Sqlite.Queries
{
    internal class CreateIntermediateTable
    {
        public static string GetQuery(TableMemberInfoSql memberInfo, SqliteStorage storage)
        {
            if(!(memberInfo is ITableMemberInfoSqlLinkMultiple memberMultiple))
            {
                return "";
            }

            string? intermediateTableName = memberMultiple.TableIntermediateName;
            if (intermediateTableName == null)
            {
                return "";
            }

            if (RelationalLinkKeys.IsComposite(memberMultiple))
                return RelationalLinkKeys.CreateIntermediateTable(memberMultiple, storage);

            TableInfo instance = memberInfo.TableInfo;
            TableInfo? link = memberMultiple.TableLinked;
            bool addLinkConstraint = TableMemberInfoSql.IsLinkInStorage(memberMultiple, storage);
            string linkFieldType = storage.GetSqlColumnType(memberMultiple.LinkFieldType, link?.Primary);
            string linkTableName = memberMultiple.LinkTableName;
            string linkPrimaryName = memberMultiple.LinkPrimaryName;

            
            if (!(instance.Primary is ITableMemberInfoSqlWritable primary))
            {
                return "";
            }

            List<string> schema = new();
            List<string> primaryConstraint = new();
            List<string> foreignConstraint = new();
            string separator = ",\n";

            string intermediateName = storage.QuoteIdentifier(memberMultiple.TableIntermediateKey1 ?? "");
            string schemaProp = "\t" + intermediateName + " " + storage.GetSqlColumnType(primary.SqlType, instance.Primary);
            string constraintName = "FK_" + intermediateTableName + "_" + instance.SqlTableName;

            primaryConstraint.Add(intermediateName);
            schema.Add(schemaProp);
            
            constraintName = Utils.CheckConstraint(constraintName);
            string constraintProp = "\t" + "CONSTRAINT " + storage.QuoteIdentifier(constraintName) + " FOREIGN KEY (" + intermediateName + ") REFERENCES " + storage.QuoteIdentifier(instance.SqlTableName) + " (" + storage.QuoteIdentifier(instance.Primary.SqlName) + ") ON DELETE CASCADE";
            foreignConstraint.Add(constraintProp);



            intermediateName = storage.QuoteIdentifier(memberMultiple.TableIntermediateKey2 ?? "");
            schemaProp = "\t" + intermediateName + " " + linkFieldType;

            primaryConstraint.Add(intermediateName);
            schema.Add(schemaProp);

            if (addLinkConstraint)
            {
                constraintName = "FK_" + intermediateTableName + "_" + linkTableName;
                constraintName = Utils.CheckConstraint(constraintName);
                constraintProp = "\t" + "CONSTRAINT " + storage.QuoteIdentifier(constraintName) + " FOREIGN KEY (" + intermediateName + ") REFERENCES " + storage.QuoteIdentifier(linkTableName) + " (" + storage.QuoteIdentifier(linkPrimaryName) + ") ON DELETE CASCADE";
                foreignConstraint.Add(constraintProp);
            }
            


            string sql = "CREATE TABLE " + storage.QuoteIdentifier(intermediateTableName) + " (\n";
            sql += string.Join(separator, schema);
            if (primaryConstraint.Count > 0)
            {
                sql += separator;
                string joinedPrimary = string.Join(",", primaryConstraint);
                string primaryProp = "\tCONSTRAINT " + storage.QuoteIdentifier("PK_" + intermediateTableName) + " PRIMARY KEY (" + joinedPrimary + ")";
                sql += primaryProp;
            }
            if (foreignConstraint.Count > 0)
            {
                sql += separator;
                sql += string.Join(separator, foreignConstraint);
            }
            sql += ")";

            return sql;
        }
    }
}
