using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Data.Storage.Default;
using AventusSharpTest.Integration.Containers;
using AventusSharp.Tools;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

public sealed class StringKeyRecord : StorableTimestampString<StringKeyRecord>
{
    [Unique]
    public string Name { get; set; } = "";
}

public sealed class StringKeyOwner : Storable<StringKeyOwner>
{
    [AutoRead]
    public StringKeyRecord? Featured { get; set; }

    [AutoRead]
    public List<StringKeyRecord> Records { get; set; } = [];
}

[TestFixture]
[NonParallelizable]
public sealed class StorableStringTests
{
    public interface IProviderStringRecord
    {
        string Name { get; set; }
    }

    [ManualInit]
    public sealed class SqliteStringRecord : StorableString<SqliteStringRecord>, IProviderStringRecord
    {
        public string Name { get; set; } = "";
    }

    [ManualInit]
    public sealed class MySqlStringRecord : StorableString<MySqlStringRecord>, IProviderStringRecord
    {
        public string Name { get; set; } = "";
    }

    [ManualInit]
    public sealed class PostgreSqlStringRecord : StorableString<PostgreSqlStringRecord>, IProviderStringRecord
    {
        public string Name { get; set; } = "";
    }

    [ManualInit]
    public sealed class SqlServerStringRecord : StorableString<SqlServerStringRecord>, IProviderStringRecord
    {
        public string Name { get; set; } = "";
    }

    [TestCase("SQLite")]
    [TestCase("MySQL")]
    [TestCase("PostgreSQL")]
    [TestCase("SQLServer")]
    public Task Assigned_string_keys_round_trip_on_each_provider(string provider)
    {
        if (provider != "SQLite") DatabaseContainers.RequireDocker();
        return provider switch
        {
            "MySQL" => Verify<MySqlStringRecord>(DatabaseContainers.MySql),
            "PostgreSQL" => Verify<PostgreSqlStringRecord>(DatabaseContainers.PostgreSql),
            "SQLServer" => Verify<SqlServerStringRecord>(DatabaseContainers.MsSql),
            _ => Verify<SqliteStringRecord>(IntegrationEnvironment.Storage)
        };
    }

    private static async Task Verify<T>(IDBStorage storage) where T : class, IStorableString, IProviderStringRecord, new()
    {
        var pyramid = new PyramidInfo(typeof(StorableString<T>), [])
        {
            isForceInherit = true,
            children = [new PyramidInfo(typeof(T), [])]
        };
        var manager = new SimpleDatabaseDM<T>();
        Require(await manager.SetConfiguration(pyramid, new DataManagerConfig
        {
            DefaultStorage = storage,
            PreferLocalCache = true
        }));
        Require(await storage.CreateTable(pyramid, true));
        string id = "sku/east-" + Guid.NewGuid().ToString("N") + "'-01";
        var record = new T { Id = id, Name = "Initial" };

        Assert.That(Require(await manager.CreateWithError(record)).Id, Is.EqualTo(id));
        var second = new T { Id = id + "-second", Name = "Second" };
        Require(await manager.BulkCreateWithError([second]));
        manager.RemoveRecordsItems(new List<T> { record, second });
        var loaded = Require(await manager.GetByKeysWithError<T, string>([id, second.Id]));
        Assert.That(loaded.Select(item => item.Id), Is.EquivalentTo(new[] { id, second.Id }));

        record = loaded.Single(item => item.Id == id);
        record.Name = "Updated";
        Require(await manager.UpdateWithError(record));
        Assert.That(Require(await manager.CreateQuery<T>().Where(item => item.Id == id).RunWithError())
            .Single().Name, Is.EqualTo("Updated"));

        Require(await manager.DeleteWithError(record));
        Assert.That((await manager.GetByKeyWithError<T, string>(id)).Result, Is.Null);
        Assert.That(Require(await manager.GetByKeyWithError<T, string>(second.Id)).Name, Is.EqualTo("Second"));
    }

    [Test]
    public async Task Timestamped_string_keys_support_the_static_api_and_relations()
    {
        string prefix = Guid.NewGuid().ToString("N");
        var first = Require(await StringKeyRecord.CreateWithError(new StringKeyRecord
            { Id = prefix + "/shop's-fr", Name = prefix + "-first" }));
        var second = Require(await StringKeyRecord.CreateWithError(new StringKeyRecord
            { Id = prefix + "/shop-en", Name = prefix + "-second" }));
        Assert.That(first.CreatedDate, Is.Not.EqualTo(default(DateTime)));
        Assert.That(first.UpdatedDate, Is.Not.EqualTo(default(DateTime)));
        Assert.That(await StringKeyRecord.GetById(first.Id), Is.SameAs(first));
        Assert.That(StringKeyRecord.OnlyId(first.Id).Id, Is.EqualTo(first.Id));

        var owner = Require(await StringKeyOwner.CreateWithError(new StringKeyOwner
            { Featured = first, Records = [first, second] }));
        var loaded = Require(await StringKeyOwner.StartQuery()
            .Where(item => item.Id == owner.Id && item.Records.Contains(first)).RunWithError()).Single();
        Assert.That(loaded.Featured?.Id, Is.EqualTo(first.Id));
        Assert.That(loaded.Records.Select(record => record.Id), Is.EquivalentTo(new[] { first.Id, second.Id }));

        var duplicate = await StringKeyRecord.CreateWithError(new StringKeyRecord
            { Id = first.Id, Name = prefix + "-duplicate" });
        Assert.That(duplicate.Success, Is.False);
        var missingKey = await StringKeyRecord.CreateWithError(new StringKeyRecord { Name = prefix + "-missing" });
        Assert.That(missingKey.Errors.OfType<DataError>().Select(error => error.Code),
            Does.Contain(DataErrorCode.ValidationError));

        Require(await StringKeyOwner.DeleteWithError(loaded));
        Require(await StringKeyRecord.DeleteWithError(new List<string> { first.Id, second.Id }));
        Assert.That(await StringKeyRecord.GetById(first.Id), Is.Null);
    }

    private static void Require(VoidWithError result) =>
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));

    private static T Require<T>(ResultWithError<T> result)
    {
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result, Is.Not.Null);
        return result.Result!;
    }
}
