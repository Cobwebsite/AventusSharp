using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Tools;
using AventusSharpTest.Integration.Models;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

[TestFixture]
[NonParallelizable]
public sealed class DataPrimitiveTypeTests
{
    private sealed class UuidCreationRecord : StorableTimestampGuid<UuidCreationRecord>
    {
        public string Name { get; set; } = "original";
    }

    private sealed class UuidSimpleRecord : StorableGuid<UuidSimpleRecord>
    {
        public string Name { get; set; } = "";
    }

    private sealed class UuidLinkOwner : Storable<UuidLinkOwner>
    {
        [AutoCRUD]
        public UuidCreationRecord Target { get; set; } = null!;
    }

    private sealed class UuidCollectionOwner : StorableGuid<UuidCollectionOwner>
    {
        [AutoRead]
        public List<UuidSimpleRecord> Targets { get; set; } = [];
    }

    private PrimitiveRecordManager Manager =>
        (PrimitiveRecordManager)GenericDM.Get<PrimitiveRecord>();

    [SetUp]
    public async Task ClearTable()
    {
        var result = await IntegrationEnvironment.Storage.Execute(
            "DELETE FROM \"primitive_records\";");
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
    }

    [Test]
    public async Task Supported_primitive_types_round_trip_through_the_database()
    {
        var item = new PrimitiveRecord
        {
            SmallNumber = -123,
            LargeNumber = 5_000_000_000,
            SingleNumber = 12.5f,
            DoubleNumber = -98.125,
            DecimalNumber = 12345.625m,
            Letter = 'Z',
            State = PrimitiveRecordState.Ready,
            Duration = new TimeSpan(12, 34, 56),
            StartTime = new TimeOnly(12, 34, 56, 789)
        };

        var creation = await PrimitiveRecord.CreateWithError(item);
        var loaded = await Manager.GetByIdWithErrorNoCache<PrimitiveRecord>(item.Id);

        Assert.That(creation.Success, Is.True,
            IntegrationEnvironment.ErrorMessages(creation.Errors));
        Assert.That(loaded.Success, Is.True,
            IntegrationEnvironment.ErrorMessages(loaded.Errors));
        Assert.Multiple(() =>
        {
            Assert.That(loaded.Result!.SmallNumber, Is.EqualTo(item.SmallNumber));
            Assert.That(loaded.Result.LargeNumber, Is.EqualTo(item.LargeNumber));
            Assert.That(loaded.Result.SingleNumber, Is.EqualTo(item.SingleNumber).Within(0.0001f));
            Assert.That(loaded.Result.DoubleNumber, Is.EqualTo(item.DoubleNumber).Within(0.0000001));
            Assert.That(loaded.Result.DecimalNumber, Is.EqualTo(item.DecimalNumber));
            Assert.That(loaded.Result.Letter, Is.EqualTo(item.Letter));
            Assert.That(loaded.Result.State, Is.EqualTo(item.State));
            Assert.That(loaded.Result.Duration, Is.EqualTo(item.Duration));
            Assert.That(loaded.Result.StartTime, Is.EqualTo(item.StartTime));
        });
    }

    [Test]
    public async Task Uuid_many_to_many_links_round_trip_and_support_contains_and_update()
    {
        var first = new UuidSimpleRecord { Name = "first" };
        var second = new UuidSimpleRecord { Name = "second" };
        var owner = new UuidCollectionOwner { Targets = [first, second] };
        VoidWithError result = new();
        await result.RunAsync(() => UuidSimpleRecord.CreateWithError([first, second]));
        await result.RunAsync(() => UuidCollectionOwner.CreateWithError(owner));
        var manager = (SimpleDatabaseDM<UuidCollectionOwner>)GenericDM.Get<UuidCollectionOwner>();
        Guid key = owner.Id;
        var loaded = await result.ExtractAsync(() => manager.WhereWithErrorNoCache<UuidCollectionOwner>(item => item.Id == key));
        var containing = await result.ExtractAsync(() => manager.WhereWithErrorNoCache<UuidCollectionOwner>(item => item.Targets.Contains(first)));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(loaded!.Single().Targets.Select(item => item.Id), Is.EquivalentTo(new[] { first.Id, second.Id }));
        Assert.That(containing!.Select(item => item.Id), Does.Contain(key));

        owner.Targets = [second];
        await result.RunAsync(() => UuidCollectionOwner.UpdateWithError(owner));
        var updated = await result.ExtractAsync(() => manager.WhereWithErrorNoCache<UuidCollectionOwner>(item => item.Id == key));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(updated!.Single().Targets.Select(item => item.Id), Is.EqualTo(new[] { second.Id }));
        await result.RunAsync(() => UuidCollectionOwner.DeleteWithError(owner));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
    }

    [Test]
    public async Task Guid_storable_uses_the_standard_static_crud_methods()
    {
        var item = new UuidSimpleRecord { Name = "initial" };
        Guid id = item.Id;
        VoidWithError result = new();
        var created = await result.ExtractAsync(() => UuidSimpleRecord.CreateWithError(item));
        var loaded = await result.ExtractAsync(() => UuidSimpleRecord.GetByIdWithError(id));
        item.Name = "updated";
        var updated = await result.ExtractAsync(() => UuidSimpleRecord.UpdateWithError(item));
        var deleted = await result.ExtractAsync(() => UuidSimpleRecord.DeleteWithError(item));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.Multiple(() =>
        {
            Assert.That(id.Version, Is.EqualTo(7));
            Assert.That(created, Is.SameAs(item));
            Assert.That(loaded, Is.SameAs(item));
            Assert.That(updated, Is.SameAs(item));
            Assert.That(deleted, Is.SameAs(item));
        });
    }

    [Test]
    public async Task Uuid_primary_keys_round_trip_through_the_default_manager()
    {
        var storage = IntegrationEnvironment.Storage;
        var manager = (SimpleDatabaseDM<UuidCreationRecord>)GenericDM.Get<UuidCreationRecord>();
        var single = new UuidCreationRecord();
        var batch = new UuidCreationRecord();
        var secondBatchItem = new UuidCreationRecord();
        Guid singleId = single.Id;
        Guid batchId = batch.Id;
        Guid secondBatchId = secondBatchItem.Id;
        var rolledBack = await storage.RunInsideTransaction(async () =>
        {
            VoidWithError rollback = new();
            var inserted = await rollback.ExtractAsync(() => manager.CreateWithError(single));
            if (inserted != null)
            {
                rollback.Errors.Add(new GenericError(9001, "force rollback"));
            }
            return rollback;
        });
        Assert.That(IntegrationEnvironment.ErrorMessages(rolledBack.Errors), Does.Contain("force rollback"));
        Assert.That(single.Id, Is.EqualTo(singleId));
        var missingAfterRollback = await manager.GetByKeyWithError<UuidCreationRecord, Guid>(singleId);
        Assert.That(missingAfterRollback.Errors.OfType<DataError>().Select(error => error.Code),
            Does.Contain(DataErrorCode.ItemNoExistInsideStorage));

        VoidWithError result = new();
        await result.RunAsync(() => manager.BulkCreateWithError([batch, secondBatchItem]));
        var created = await result.ExtractAsync(() => manager.CreateWithError(single));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));

        var loaded = await result.ExtractAsync(() => manager.GetByKeyWithError<UuidCreationRecord, Guid>(singleId));
        var loadedBatch = await result.ExtractAsync(() => manager.GetByKeyWithError<UuidCreationRecord, Guid>(batchId));
        var loadedSecondBatchItem = await result.ExtractAsync(() => manager.GetByKeyWithError<UuidCreationRecord, Guid>(secondBatchId));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));

        var rows = await manager.GetAllWithError();
        Assert.That(rows.Success, Is.True, IntegrationEnvironment.ErrorMessages(rows.Errors));
        Assert.Multiple(() =>
        {
            Assert.That(created, Is.SameAs(single));
            Assert.That(single.Id, Is.EqualTo(singleId));
            Assert.That(batch.Id, Is.EqualTo(batchId));
            Assert.That(single.CreatedDate, Is.Not.EqualTo(default(DateTime)));
            Assert.That(single.UpdatedDate, Is.Not.EqualTo(default(DateTime)));
            Assert.That(batch.CreatedDate, Is.Not.EqualTo(default(DateTime)));
            Assert.That(batch.UpdatedDate, Is.Not.EqualTo(default(DateTime)));
            Assert.That(loaded, Is.SameAs(single));
            Assert.That(loadedBatch, Is.SameAs(batch));
            Assert.That(loadedSecondBatchItem, Is.SameAs(secondBatchItem));
            Assert.That(rows.Result!.Select(row => row.Id), Does.Contain(singleId).And.Contain(batchId).And.Contain(secondBatchId));
        });

        single.Name = "updated";
        var updated = await result.ExtractAsync(() => manager.UpdateWithError(single));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(updated, Is.SameAs(single));
        var persisted = await result.ExtractAsync(() => manager.WhereWithErrorNoCache<UuidCreationRecord>(item => item.Id == singleId));
        Assert.That(persisted?.Select(row => (row.Id, row.Name)), Is.EqualTo(new[] { (singleId, "updated") }));

        var deleted = await result.ExtractAsync(() => manager.DeleteWithError(single));
        var remaining = await result.ExtractAsync(() => manager.GetAllWithError());
        var missingAfterDelete = await manager.GetByKeyWithError<UuidCreationRecord, Guid>(singleId);
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.Multiple(() =>
        {
            Assert.That(deleted, Is.SameAs(single));
            Assert.That(remaining?.Select(row => (row.Id, row.Name)), Does.Contain((batchId, "original")));
            Assert.That(missingAfterDelete.Errors.OfType<DataError>().Select(error => error.Code),
                Does.Contain(DataErrorCode.ItemNoExistInsideStorage));
        });
    }

    [Test]
    public async Task Automatic_create_retries_a_link_with_an_assigned_uuid_after_rollback()
    {
        var storage = IntegrationEnvironment.Storage;
        var targetManager = (SimpleDatabaseDM<UuidCreationRecord>)GenericDM.Get<UuidCreationRecord>();
        var target = new UuidCreationRecord();
        Guid key = target.Id;
        var owner = new UuidLinkOwner { Target = target };

        var rolledBack = await storage.RunInsideTransaction(async () =>
        {
            VoidWithError rollback = new();
            var created = await rollback.ExtractAsync(() => UuidLinkOwner.CreateWithError(owner));
            if (created != null)
            {
                rollback.Errors.Add(new GenericError(9001, "force rollback after linked creation"));
            }
            return rollback;
        });

        Assert.That(IntegrationEnvironment.ErrorMessages(rolledBack.Errors),
            Does.Contain("force rollback after linked creation"));
        Assert.That(owner.Id, Is.Zero);
        Assert.That(target.Id, Is.EqualTo(key));
        var missing = await targetManager.GetByKeyWithError<UuidCreationRecord, Guid>(key);
        Assert.That(missing.Errors.OfType<DataError>().Select(error => error.Code),
            Does.Contain(DataErrorCode.ItemNoExistInsideStorage));

        VoidWithError result = new();
        var retried = await result.ExtractAsync(() => UuidLinkOwner.CreateWithError(owner));
        var linked = await result.ExtractAsync(() => targetManager.GetByKeyWithError<UuidCreationRecord, Guid>(key));
        var ownerManager = (SimpleDatabaseDM<UuidLinkOwner>)GenericDM.Get<UuidLinkOwner>();
        var reloadedOwner = await result.ExtractAsync(() => ownerManager.GetByIdWithErrorNoCache<UuidLinkOwner>(owner.Id));
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(retried?.Id, Is.Positive);
        Assert.That(linked, Is.SameAs(target));
        Assert.That(reloadedOwner?.Target.Id, Is.EqualTo(key));
    }

    [Test]
    public async Task Uuid_values_round_trip_and_can_be_used_in_a_query()
    {
        Guid key = Guid.CreateVersion7();
        var record = new PrimitiveRecord { Uuid = key };

        var created = await PrimitiveRecord.CreateWithError(record);
        Assert.That(created.Success, Is.True, IntegrationEnvironment.ErrorMessages(created.Errors));

        var loaded = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(item => item.Uuid == key);
        Assert.That(loaded.Success, Is.True, IntegrationEnvironment.ErrorMessages(loaded.Errors));
        Assert.That(loaded.Result, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(loaded.Result![0].Id, Is.EqualTo(record.Id));
            Assert.That(loaded.Result[0].Uuid, Is.EqualTo(key));
        });
    }

    [Test]
    public async Task Create_can_be_retried_after_the_generated_key_is_rolled_back()
    {
        var record = new PrimitiveRecord { Uuid = Guid.CreateVersion7() };
        int generatedId = 0;
        var rolledBack = await IntegrationEnvironment.Storage.RunInsideTransaction(async () =>
        {
            VoidWithError result = new();
            var created = await result.ExtractAsync(() => PrimitiveRecord.CreateWithError(record));
            if (created != null)
            {
                generatedId = created.Id;
                result.Errors.Add(new GenericError(9001, "force rollback"));
            }
            return result;
        });

        Assert.That(rolledBack.Success, Is.False);
        Assert.That(generatedId, Is.Positive);
        Assert.That(record.Id, Is.Zero);

        var missing = await PrimitiveRecord.GetById(generatedId);
        Assert.That(missing, Is.Null);

        var retried = await PrimitiveRecord.CreateWithError(record);
        Assert.That(retried.Success, Is.True, IntegrationEnvironment.ErrorMessages(retried.Errors));
        Assert.That(record.Id, Is.Positive);
    }

    [Test]
    public async Task Primitive_values_can_be_used_by_lambda_queries()
    {
        await PrimitiveRecord.Create(new PrimitiveRecord
        {
            SmallNumber = 2,
            LargeNumber = 20,
            SingleNumber = 2.5f,
            DoubleNumber = 20.5,
            DecimalNumber = 200.25m,
            Letter = 'A',
            State = PrimitiveRecordState.Ready,
            Duration = new TimeSpan(1, 2, 3),
            StartTime = new TimeOnly(8, 15, 30)
        });
        await PrimitiveRecord.Create(new PrimitiveRecord
        {
            SmallNumber = 3,
            LargeNumber = 30,
            SingleNumber = 3.5f,
            DoubleNumber = 30.5,
            DecimalNumber = 300.25m,
            Letter = 'B',
            State = PrimitiveRecordState.Disabled,
            Duration = new TimeSpan(4, 5, 6),
            StartTime = new TimeOnly(16, 45, 15, 125)
        });

        var small = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.SmallNumber == 3);
        var large = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.LargeNumber >= 30);
        var single = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.SingleNumber > 3);
        var @double = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.DoubleNumber < 31 && item.DoubleNumber > 30);
        var @decimal = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.DecimalNumber == 300.25m);
        var expectedLetter = 'B';
        var character = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.Letter == expectedLetter);
        var state = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.State == PrimitiveRecordState.Disabled);
        var expectedDuration = new TimeSpan(4, 5, 6);
        var duration = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.Duration == expectedDuration);
        var expectedStartTime = new TimeOnly(16, 45, 15, 125);
        var startTime = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.StartTime == expectedStartTime);

        Assert.Multiple(() =>
        {
            Assert.That(small.Result, Has.Count.EqualTo(1), "short");
            Assert.That(large.Result, Has.Count.EqualTo(1), "long");
            Assert.That(single.Result, Has.Count.EqualTo(1), "float");
            Assert.That(@double.Result, Has.Count.EqualTo(1), "double");
            Assert.That(@decimal.Result, Has.Count.EqualTo(1), "decimal");
            Assert.That(character.Result, Has.Count.EqualTo(1), "char");
            Assert.That(state.Result, Has.Count.EqualTo(1), "enum");
            Assert.That(duration.Result, Has.Count.EqualTo(1), "TimeSpan");
            Assert.That(startTime.Result, Has.Count.EqualTo(1), "TimeOnly variable");
        });
    }

    [Test]
    public async Task Inline_char_literal_is_translated_as_a_string()
    {
        await PrimitiveRecord.Create(new PrimitiveRecord { Letter = 'B' });

        var result = await Manager.WhereWithErrorNoCache<PrimitiveRecord>(
            item => item.Letter == 'B');

        Assert.That(result.Success, Is.True,
            IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result, Has.Count.EqualTo(1));
    }
}
