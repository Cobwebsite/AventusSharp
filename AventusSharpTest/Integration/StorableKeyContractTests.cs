using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Tools;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

public interface IKeyContractRecord
{
    const string DuplicateCode = "This code is already in use.";
    string? Code { get; set; }
    string Name { get; set; }
    Product? Product { get; set; }
}

public sealed class IntegerKeyContractRecord : Storable<IntegerKeyContractRecord>, IKeyContractRecord
{
    [Unique(IKeyContractRecord.DuplicateCode)]
    public string? Code { get; set; }
    public string Name { get; set; } = "";
    [AutoRead]
    public Product? Product { get; set; }
}

public sealed class GuidKeyContractRecord : StorableGuid<GuidKeyContractRecord>, IKeyContractRecord
{
    [Unique(IKeyContractRecord.DuplicateCode)]
    public string? Code { get; set; }
    public string Name { get; set; } = "";
    [AutoRead]
    public Product? Product { get; set; }
}

public sealed class CompositeKeyContractRecord :
    StorableComposite<CompositeKeyContractRecord, int, string>, IKeyContractRecord
{
    [Primary(Order = 0)]
    public int GroupId { get; set; }

    [Primary(Order = 1), Size(16)]
    public string Locale { get; set; } = "";

    [Unique(IKeyContractRecord.DuplicateCode)]
    public string? Code { get; set; }
    public string Name { get; set; } = "";
    [AutoRead]
    public Product? Product { get; set; }
}

[NonParallelizable]
public abstract partial class StorableKeyContractTests<T, TKey>
    where T : class, IStorableEntity, IStorable<TKey>, IKeyContractRecord
    where TKey : notnull
{
    private static int nextGroupId;

    protected abstract T NewRecord(int groupId, string locale);

    [Test]
    public async Task Crud_preserves_distinct_cached_entities()
    {
        var (manager, database, first, second, third) = await CreateRecords(withCodes: false);

        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(first.Key)), Is.SameAs(first));
        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(second.Key)), Is.SameAs(second));
        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(third.Key)), Is.SameAs(third));

        first.Name = "Updated first";
        Require(await manager.UpdateWithError(first));
        var updated = Require(await manager.CreateQuery<T>().RunWithError())
            .Where(item => item.Key.Equals(first.Key) || item.Key.Equals(second.Key) || item.Key.Equals(third.Key));
        Assert.That(updated.Select(item => item.Name), Is.EquivalentTo(new[] { "Updated first", "Second", "Third" }));

        Require(await manager.DeleteWithError(first));
        Assert.That((await database.GetByKeyWithError<T, TKey>(first.Key)).Result, Is.Null);
        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(second.Key)), Is.SameAs(second));
        Assert.That(Require(await database.GetByKeyWithError<T, TKey>(third.Key)), Is.SameAs(third));
    }

    [Test]
    public async Task Unique_allows_an_update_that_keeps_the_same_code()
    {
        var (manager, _, first, _, _) = await CreateRecords();

        first.Name = "Updated without changing the code";

        Require(await manager.UpdateWithError(first));
    }

    [Test]
    public async Task Unique_rejects_an_update_to_a_code_owned_by_another_key()
    {
        var (manager, _, first, second, _) = await CreateRecords();
        string? originalCode = second.Code;
        second.Code = first.Code;

        var duplicate = await manager.UpdateWithError(second);

        Assert.That(duplicate.Success, Is.False);
        Assert.That(IntegrationEnvironment.ErrorMessages(duplicate.Errors), Does.Contain(IKeyContractRecord.DuplicateCode));
        var reloaded = Require(await manager.CreateQuery<T>().Where(item => item.Code == originalCode).RunWithError());
        Assert.That(reloaded.Single().Key, Is.EqualTo(second.Key));
    }

    private async Task<(IGenericDM Manager, IDatabaseDM Database, T First, T Second, T Third)> CreateRecords(bool withCodes = true)
    {
        var manager = (IGenericDM)GenericDM.Get<T>();
        int groupId = Interlocked.Add(ref nextGroupId, 2);
        var first = NewRecord(groupId, "fr");
        var second = NewRecord(groupId, "en");
        var third = NewRecord(groupId + 1, "fr");
        if (withCodes)
        {
            string run = Guid.NewGuid().ToString("N");
            first.Code = run + "-first";
            second.Code = run + "-second";
            third.Code = run + "-third";
        }
        first.Name = "First";
        second.Name = "Second";
        third.Name = "Third";
        return (manager, (IDatabaseDM)manager,
            Require(await manager.CreateWithError(first)),
            Require(await manager.CreateWithError(second)),
            Require(await manager.CreateWithError(third)));
    }

    private static TResult Require<TResult>(ResultWithError<TResult> result)
    {
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result, Is.Not.Null);
        return result.Result!;
    }
}

[TestFixture]
public sealed class IntegerStorableKeyContractTests : StorableKeyContractTests<IntegerKeyContractRecord, int>
{
    protected override IntegerKeyContractRecord NewRecord(int groupId, string locale) => new();
}

[TestFixture]
public sealed class GuidStorableKeyContractTests : StorableKeyContractTests<GuidKeyContractRecord, Guid>
{
    protected override GuidKeyContractRecord NewRecord(int groupId, string locale) => new();
}

[TestFixture]
public sealed class CompositeStorableKeyContractTests :
    StorableKeyContractTests<CompositeKeyContractRecord, (int, string)>
{
    protected override CompositeKeyContractRecord NewRecord(int groupId, string locale) =>
        new() { GroupId = groupId, Locale = locale };
}
