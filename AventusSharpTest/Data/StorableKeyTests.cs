using System.Data;
using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Data.Storage.Default.TableMember;
using NUnit.Framework;

namespace AventusSharpTest.Data;

[TestFixture]
public class StorableKeyTests
{
    [ManualInit]
    private class IntegerModel : Storable<IntegerModel>
    {
    }

    [ManualInit]
    private class UuidModel : IStorable<Guid>
    {
        [Primary]
        public Guid Id { get; set; }

        Guid IStorable<Guid>.Key => Id;
    }

    private class LinkedModel
    {
        public UuidModel? Target { get; set; }
    }

    private class NamedKeyModel
    {
        [Primary]
        public Guid Token { get; set; }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Empty_batches_succeed_without_a_manager(bool useNull)
    {
        List<IntegerModel>? values = useNull ? null : [];

        var created = await IntegerModel.CreateWithError(values);
        var updated = await IntegerModel.UpdateWithError(values);
        var deleted = await IntegerModel.DeleteWithError(values);

        Assert.Multiple(() =>
        {
            Assert.That(created.Success, Is.True);
            Assert.That(created.Result, Is.Empty);
            Assert.That(updated.Success, Is.True);
            Assert.That(updated.Result, Is.Empty);
            Assert.That(deleted.Success, Is.True);
            Assert.That(deleted.Result, Is.Empty);
        });
    }

    [Test]
    public void Integer_key_is_read_from_the_existing_id()
    {
        var model = new IntegerModel { Id = 42 };
        IStorable<int> storable = model;

        Assert.That(storable.Key, Is.EqualTo(42));

        model.Id = 81;

        Assert.That(storable.Key, Is.EqualTo(81));
        Assert.That(storable.UntypedKey, Is.EqualTo(81));
    }

    [Test]
    public void Uuid_primary_member_uses_the_same_text_for_writes_and_queries()
    {
        var table = new TableInfo(typeof(UuidModel));
        var initialized = table.Init();
        Assert.That(initialized.Success, Is.True);
        Assert.That(table.Primary, Is.Not.Null);

        TableMemberInfoSql member = table.Primary!;
        Guid key = Guid.CreateVersion7();
        var model = new UuidModel { Id = key };
        var hydrated = new UuidModel();
        var stored = member.GetValueToSave(model);

        member.ApplySqlValue(hydrated, stored as string);

        Assert.Multiple(() =>
        {
            Assert.That(((IStorableKey)model).UntypedKey, Is.EqualTo(key));
            Assert.That(member.QueryDbType, Is.EqualTo(DbType.String));
            Assert.That(member.IsAutoIncrement, Is.False);
            Assert.That(stored, Is.EqualTo(key.ToString("D")));
            Assert.That(member.TransformQueryValue(key), Is.EqualTo(stored));
            Assert.That(hydrated.Id, Is.EqualTo(key));
        });
    }

    [Test]
    public void Foreign_key_uses_the_type_and_sql_value_of_the_linked_primary_member()
    {
        var targetTable = new TableInfo(typeof(UuidModel));
        Assert.That(targetTable.Init().Success, Is.True);
        var ownerTable = new TableInfo(typeof(LinkedModel));
        var member = new TableMemberInfoSql1N(
            typeof(LinkedModel).GetProperty(nameof(LinkedModel.Target)), ownerTable, true)
        {
            TableLinked = targetTable
        };
        Assert.That(member.PrepareForSQL().Success, Is.True);
        Guid key = Guid.CreateVersion7();
        var owner = new LinkedModel { Target = new UuidModel { Id = key } };

        Assert.Multiple(() =>
        {
            Assert.That(member.SqlType, Is.EqualTo(DbType.String));
            Assert.That(member.GetValueToSave(owner), Is.EqualTo(key.ToString("D")));
            Assert.That(member.GetValueToSave(new LinkedModel()), Is.Null);
        });
    }

    [Test]
    public void Key_predicate_targets_the_declared_member_and_reports_wrong_key_types()
    {
        var table = new TableInfo(typeof(NamedKeyModel));
        Assert.That(table.Init().Success, Is.True);
        Guid key = Guid.CreateVersion7();

        var matchingKey = table.CreateKeyPredicate<NamedKeyModel>(key);
        var wrongType = table.CreateKeyPredicate<NamedKeyModel>(42);
        Assert.That(matchingKey.Success, Is.True);
        var predicate = matchingKey.Result!.Compile();

        Assert.Multiple(() =>
        {
            Assert.That(predicate(new NamedKeyModel { Token = key }), Is.True);
            Assert.That(predicate(new NamedKeyModel()), Is.False);
            Assert.That(wrongType.Errors.OfType<DataError>().Select(error => error.Code),
                Does.Contain(DataErrorCode.WrongType));
        });
    }
}
