using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.AspNetCore.Hosting;
using AventusSharp.Hosting;
using AventusSharpTest.Integration.Models;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

[TestFixture]
[NonParallelizable]
public sealed class DataScopeTests
{
    [SetUp]
    public async Task SetUp()
    {
        var reset = await IntegrationEnvironment.Storage.Execute(
            "DELETE FROM \"scoped_records\";" +
            "INSERT INTO \"scoped_records\" (\"Name\", \"Value\", \"IsVisible\") VALUES " +
            "('Visible low', 10, 1)," +
            "('Visible high', 70, 1)," +
            "('Hidden high', 90, 0);");
        Assert.That(reset.Success, Is.True, IntegrationEnvironment.ErrorMessages(reset.Errors));
    }

    [Test]
    public async Task Unique_validation_reuses_the_query_with_the_current_club()
    {
        var previous = AventusContextAccessorBase.Current;
        var context = new AventusContext(new DefaultHttpContext());
        AventusContextAccessorBase.Current = context;
        try
        {
            context.Items[nameof(ClubScopedRecord.ClubId)] = 1;
            var first = await ClubScopedRecord.CreateWithError(new ClubScopedRecord { ClubId = 1, Name = "Terms" });
            Assert.That(first.Success, Is.True, IntegrationEnvironment.ErrorMessages(first.Errors));
            var second = await ClubScopedRecord.CreateWithError(new ClubScopedRecord { ClubId = 1, Name = "Privacy" });
            Assert.That(second.Success, Is.True, IntegrationEnvironment.ErrorMessages(second.Errors));

            int minimumId = 0;
            var prepared = ClubScopedRecord.StartQuery().WhereWithParameters(item => item.Id > minimumId);
            var firstClubRows = await prepared.New().Prepare(0).RunWithError();
            Assert.That(firstClubRows.Success, Is.True, IntegrationEnvironment.ErrorMessages(firstClubRows.Errors));
            Assert.That(firstClubRows.Result!.Select(item => item.Name), Is.EquivalentTo(new[] { "Terms", "Privacy" }));

            context.Items[nameof(ClubScopedRecord.ClubId)] = 2;
            var otherClub = await ClubScopedRecord.CreateWithError(new ClubScopedRecord { ClubId = 2, Name = "Marketing" });
            Assert.That(otherClub.Success, Is.True, IntegrationEnvironment.ErrorMessages(otherClub.Errors));

            var secondClubRows = await prepared.New().Prepare(0).RunWithError();
            Assert.That(secondClubRows.Success, Is.True, IntegrationEnvironment.ErrorMessages(secondClubRows.Errors));
            Assert.That(secondClubRows.Result!.Select(item => item.Name), Is.EqualTo(new[] { "Marketing" }));

            var duplicate = await ClubScopedRecord.CreateWithError(new ClubScopedRecord { ClubId = 2, Name = "Marketing" });
            Assert.That(duplicate.Success, Is.False);
            Assert.That(duplicate.Errors.Select(error => error.Message),
                Does.Contain("The field must be unique"));
        }
        finally
        {
            AventusContextAccessorBase.Current = previous;
        }
    }

    [Test]
    public async Task Declared_scope_is_applied_to_queries_by_default()
    {
        var result = await ScopedRecord.StartQuery()
            .Sort(item => item.Value, Sort.ASC)
            .RunWithError();

        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result!.Select(item => item.Name),
            Is.EqualTo(new[] { "Visible low", "Visible high" }));
    }

    [Test]
    public async Task WithoutScope_returns_rows_hidden_by_the_declared_scope()
    {
        var result = await ScopedRecord.StartQuery()
            .WithoutScope()
            .Sort(item => item.Value, Sort.ASC)
            .RunWithError();

        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result!.Select(item => item.Name),
            Is.EqualTo(new[] { "Visible low", "Visible high", "Hidden high" }));
    }

    [Test]
    public async Task Manual_scope_replaces_the_declared_scope()
    {
        var result = await ScopedRecord.StartQuery()
            .WithScope<HighValueScopedRecord>()
            .Sort(item => item.Value, Sort.ASC)
            .RunWithError();

        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result!.Select(item => item.Name),
            Is.EqualTo(new[] { "Visible high", "Hidden high" }));
    }

    [Test]
    public async Task Update_builder_never_updates_rows_outside_the_active_scope()
    {
        var update = await ScopedRecord.StartUpdate()
            .Field(item => item.Value)
            .Where(item => item.Id > 0)
            .RunWithError(new ScopedRecord { Value = 42 });
        var rows = await ScopedRecord.StartQuery()
            .WithoutScope()
            .Sort(item => item.Name, Sort.ASC)
            .RunWithError();

        Assert.That(update.Success, Is.True, IntegrationEnvironment.ErrorMessages(update.Errors));
        Assert.That(rows.Success, Is.True, IntegrationEnvironment.ErrorMessages(rows.Errors));
        Assert.That(rows.Result!.Single(item => item.Name == "Visible low").Value, Is.EqualTo(42));
        Assert.That(rows.Result!.Single(item => item.Name == "Visible high").Value, Is.EqualTo(42));
        Assert.That(rows.Result!.Single(item => item.Name == "Hidden high").Value, Is.EqualTo(90));
    }

    [Test]
    public async Task Delete_builder_never_deletes_rows_outside_the_active_scope()
    {
        var deletion = await ScopedRecord.StartDelete()
            .Where(item => item.Id > 0)
            .RunWithError();
        var remaining = await ScopedRecord.StartQuery()
            .WithoutScope()
            .RunWithError();

        Assert.That(deletion.Success, Is.True, IntegrationEnvironment.ErrorMessages(deletion.Errors));
        Assert.That(remaining.Success, Is.True, IntegrationEnvironment.ErrorMessages(remaining.Errors));
        Assert.That(remaining.Result!.Select(item => item.Name),
            Is.EqualTo(new[] { "Hidden high" }));
    }

    [Test]
    public async Task Scope_is_anded_with_the_complete_Where_OrWhere_group()
    {
        var result = await ScopedRecord.StartQuery()
            .Where(item => item.Value == 10)
            .OrWhere(item => item.Value == 90)
            .RunWithError();

        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result!.Select(item => item.Name),
            Is.EqualTo(new[] { "Visible low" }),
            "The scope must apply to both branches of the user filter.");
    }
}
