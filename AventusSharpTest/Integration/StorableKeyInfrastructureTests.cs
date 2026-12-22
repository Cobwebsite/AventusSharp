using System.Globalization;
using System.Reflection;
using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Importer;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Data.Storage.Default.TableMember;
using AventusSharp.Data.Storage.Sqlite;
using AventusSharp.Tools;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

public abstract partial class StorableKeyContractTests<T, TKey>
    where T : class, IStorableEntity, IStorable<TKey>, IKeyContractRecord
    where TKey : notnull
{
    [Test]
    public async Task DefaultDBStorage_create_restores_the_original_key_on_rollback_and_can_retry()
    {
        var manager = (IGenericDM)GenericDM.Get<T>();
        var database = (IDatabaseDM)manager;
        T item = NewRecord(Interlocked.Add(ref nextGroupId, 2), "fr");
        item.Name = "Create and roll back";
        TKey originalKey = item.Key;
        TKey keyAfterInsert = originalKey;
        const string rollbackMessage = "force create rollback";
        var rollback = await database.Storage.RunInsideTransaction(async () =>
        {
            VoidWithError result = new();
            var created = await result.ExtractAsync(() => manager.CreateWithError(item));
            if (created != null)
            {
                keyAfterInsert = created.Key;
                result.Errors.Add(new GenericError(9001, rollbackMessage));
            }
            return result;
        });

        Assert.That(IntegrationEnvironment.ErrorMessages(rollback.Errors), Does.Contain(rollbackMessage));
        Assert.That(item.Key, Is.EqualTo(originalKey));
        if (typeof(TKey) == typeof(int))
            Assert.That(keyAfterInsert, Is.GreaterThan(0));
        else
            Assert.That(keyAfterInsert, Is.EqualTo(originalKey));
        Assert.That((await database.GetByKeyWithError<T, TKey>(keyAfterInsert)).Result, Is.Null);

        var retried = Require(await manager.CreateWithError(item));
        if (typeof(TKey) == typeof(int))
            Assert.That(retried.Key, Is.GreaterThan(0));
        else
            Assert.That(retried.Key, Is.EqualTo(originalKey));
        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(retried.Key)), Is.SameAs(retried));
    }

    [Test]
    public async Task DatabaseDM_batch_lookup_after_cache_eviction_uses_every_key_component()
    {
        var (_, database, first, second, third) = await CreateRecords(withCodes: false);
        database.RemoveRecordsItems(new List<T> { first, second, third });

        var loaded = Require(await database.GetByKeysWithError<T, TKey>([first.Key, third.Key]));

        Assert.That(loaded.Select(item => item.Key), Is.EquivalentTo(new[] { first.Key, third.Key }));
        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(second.Key)).Name, Is.EqualTo(second.Name));
    }

    [Test]
    public async Task LoaderHelper_assigns_the_record_selected_by_its_key()
    {
        var (_, _, first, second, _) = await CreateRecords(withCodes: false);
        var from = new ResultWithError<List<T>> { Result = [first, second] };
        var assigned = new Dictionary<TKey, T>();
        Func<T, TKey> selectKey = item => item.Key.Equals(first.Key) ? second.Key : first.Key;
        Action<T, T> assign = (source, target) => assigned[source.Key] = target;

        MethodInfo method = CloseMethod(typeof(LoaderHelper), nameof(LoaderHelper.LoadObjectFromId),
            [typeof(T), typeof(T)], [typeof(T), typeof(T), typeof(TKey)]);
        var loaded = Require(await (Task<ResultWithError<List<T>>>)method.Invoke(null, [from, selectKey, assign])!);

        Assert.That(loaded.Select(item => item.Key), Is.EquivalentTo(new[] { first.Key, second.Key }));
        Assert.That(assigned[first.Key].Key, Is.EqualTo(second.Key));
        Assert.That(assigned[second.Key].Key, Is.EqualTo(first.Key));
    }

    [Test]
    public async Task Load_dependencies_matches_projections_using_the_full_key()
    {
        var (_, database, first, second, _) = await CreateRecords(withCodes: false);
        T firstReference = NewRecord(0, "fr");
        T secondReference = NewRecord(0, "en");
        var table = database.Storage.GetTableInfo(typeof(T))!;
        foreach (var member in table.KeyMembers)
        {
            member.SetValue(firstReference, member.GetValue(first));
            member.SetValue(secondReference, member.GetValue(second));
        }

        var loaded = await new List<T> { firstReference, secondReference }.Load(item => item.Name);

        Assert.That(loaded.Success, Is.True, IntegrationEnvironment.ErrorMessages(loaded.Errors));
        Assert.That(firstReference.Name, Is.EqualTo(first.Name));
        Assert.That(secondReference.Name, Is.EqualTo(second.Name));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CsvImporter_preserves_the_explicit_key(bool bulk)
    {
        T record = NewRecord(90_000 + Interlocked.Increment(ref nextGroupId), "fr");
        if (record is IStorable numeric)
        {
            numeric.Id = 90_000 + nextGroupId;
        }
        string name = "csv-" + Guid.NewGuid().ToString("N");
        var storage = IntegrationEnvironment.Storage;
        var columns = storage.GetTableInfo(typeof(T))!.KeyMembers;
        string headers = string.Join(",", columns.Select(column => column.Name).Append(nameof(record.Name)));
        string values = string.Join(",", columns.Select(column =>
            System.Convert.ToString(column.GetValue(record), CultureInfo.InvariantCulture)).Append(name));
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, name + ".csv");

        try
        {
            await File.WriteAllLinesAsync(path, [headers, values]);
            string methodName = bulk ? nameof(CSVImporter.BulkImport) : nameof(CSVImporter.Import);
            MethodInfo method = CloseMethod(typeof(CSVImporter), methodName, [typeof(T)]);
            var config = new CSVImporterConfig<T> { WithId = true };
            var result = await (Task<VoidWithError>)method.Invoke(null, [path, config])!;
            Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));

            var database = (IDatabaseDM)GenericDM.Get<T>();
            Assert.That(Require(await database.GetByKeyWithError<T, TKey>(record.Key)).Name, Is.EqualTo(name));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task DefaultDBStorage_loads_forward_and_reverse_links_without_merging_sibling_keys()
    {
        var (manager, database, first, second, third) = await CreateRecords(withCodes: false);
        var product = Require(await Product.CreateWithError(new Product()));
        var other = Require(await Product.CreateWithError(new Product()));
        first.Product = product;
        second.Product = product;
        third.Product = other;
        Require(await manager.UpdateWithError(first));
        Require(await manager.UpdateWithError(second));
        Require(await manager.UpdateWithError(third));
        database.RemoveRecordsItems(new List<T> { first, second, third });

        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(second.Key)).Product?.Id, Is.EqualTo(product.Id));

        var loaded = Require(await Product.StartQuery().Where(item => item.Id == product.Id).RunWithError()).Single();
        var children = typeof(T) == typeof(IntegerKeyContractRecord) ? loaded.IntegerRecords.Cast<T>()
            : typeof(T) == typeof(GuidKeyContractRecord) ? loaded.GuidRecords.Cast<T>()
            : loaded.CompositeRecords.Cast<T>();
        Assert.That(children.Select(item => item.Key), Is.EquivalentTo(new[] { first.Key, second.Key }));
    }

    [Test]
    public async Task DatabaseSubBuilder_filters_products_by_a_linked_record()
    {
        var (manager, _, first, second, _) = await CreateRecords(withCodes: false);
        var product = Require(await Product.CreateWithError(new Product()));
        var other = Require(await Product.CreateWithError(new Product()));
        string marker = "subquery-" + Guid.NewGuid().ToString("N");
        first.Name = marker;
        first.Product = product;
        second.Product = other;
        Require(await manager.UpdateWithError(first));
        Require(await manager.UpdateWithError(second));

        var query = Product.StartQuery();
        if (typeof(T) == typeof(IntegerKeyContractRecord))
            query.Where(item => item.IntegerRecords.Any(record => record.Name == marker));
        else if (typeof(T) == typeof(GuidKeyContractRecord))
            query.Where(item => item.GuidRecords.Any(record => record.Name == marker));
        else
            query.Where(item => item.CompositeRecords.Any(record => record.Name == marker));

        Assert.That(Require(await query.RunWithError()).Select(item => item.Id), Is.EqualTo(new[] { product.Id }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Relationship_ddl_references_every_column_of_the_target_key(bool manyToMany)
    {
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, "relation-" + Guid.NewGuid().ToString("N") + ".db");
        var storage = new SqliteStorage(path);
        try
        {
            var target = new TableInfo(typeof(T));
            var mappedTarget = IntegrationEnvironment.Storage.GetTableInfo(typeof(T))!;
            var owner = new TableInfo(typeof(RelationOwner));
            Assert.That(target.Init().Success, Is.True);
            Assert.That(owner.Init().Success, Is.True);
            target.Primary = mappedTarget.Primary;
            string table = owner.SqlTableName;
            if (manyToMany)
            {
                var member = typeof(RelationFields).GetProperty(nameof(RelationFields.Targets));
                var link = new TableMemberInfoSqlNM(member, owner, false) { TableLinked = target };
                var prepared = link.PrepareForSQL();
                Assert.That(prepared.Success, Is.True, IntegrationEnvironment.ErrorMessages(prepared.Errors));
                owner.AddMember(link);
                table = link.TableIntermediateName!;
            }
            else
            {
                var member = typeof(RelationFields).GetProperty(nameof(RelationFields.Target));
                var link = new TableMemberInfoSql1N(member, owner, false) { TableLinked = target };
                var prepared = link.PrepareForSQL();
                Assert.That(prepared.Success, Is.True, IntegrationEnvironment.ErrorMessages(prepared.Errors));
                owner.AddMember(link);
            }

            var result = await storage.CreateTable(owner);
            Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
            var keys = Require(await storage.Query($"PRAGMA foreign_key_list({storage.QuoteIdentifier(table)})"));

            Assert.That(keys.Where(row => row["table"] == target.SqlTableName).Select(row => row["to"]),
                Is.EquivalentTo(mappedTarget.KeyMembers.Select(column => column.SqlName)));
        }
        finally
        {
            using var connection = (SqliteConnection)storage.GetConnection();
            SqliteConnection.ClearPool(connection);
            File.Delete(path);
        }
    }

    private sealed class RelationOwner
    {
        [Primary]
        public int Id { get; set; }
    }

    private sealed class RelationFields
    {
        public T? Target { get; set; }
        public List<T> Targets { get; set; } = [];
    }

    private static MethodInfo CloseMethod(Type owner, string name, params Type[][] signatures)
    {
        foreach (Type[] types in signatures)
        {
            var candidate = owner.GetMethods().SingleOrDefault(method =>
                method.Name == name && method.IsGenericMethodDefinition &&
                method.GetGenericArguments().Length == types.Length &&
                method.GetParameters().Length == (owner == typeof(LoaderHelper) ? 3 : 2));
            if (candidate == null) continue;
            try
            {
                return candidate.MakeGenericMethod(types);
            }
            catch (ArgumentException)
            {
                // The current API can reject the model at the generic constraint.
            }
        }
        throw new AssertionException($"{owner.Name}.{name} cannot be called for {typeof(T).Name} with key {typeof(TKey).Name}.");
    }
}
