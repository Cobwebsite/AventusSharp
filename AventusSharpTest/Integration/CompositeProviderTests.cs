using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Data.Storage.Default;
using AventusSharpTest.Integration.Containers;
using AventusSharp.Tools;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

public interface IProviderTranslation
{
    int ProductId { get; set; }
    string Locale { get; set; }
    string Name { get; set; }
}

public interface IProviderTranslationSelection<T> where T : IProviderTranslation
{
    T? Featured { get; set; }
    List<T> Translations { get; set; }
}

[TestFixture]
[NonParallelizable]
public sealed class CompositeProviderTests
{
    [TestCase("MySQL")]
    [TestCase("PostgreSQL")]
    [TestCase("SQLServer")]
    public Task Composite_relationships_round_trip_on_the_actual_provider(string provider)
    {
        DatabaseContainers.RequireDocker();
        return provider switch
        {
            "MySQL" => Verify<MySqlTranslationProduct, MySqlProviderTranslation, MySqlProviderTranslationSelection>(),
            "PostgreSQL" => Verify<PostgreSqlTranslationProduct, PostgreSqlProviderTranslation, PostgreSqlProviderTranslationSelection>(),
            _ => Verify<MsSqlTranslationProduct, MsSqlProviderTranslation, MsSqlProviderTranslationSelection>()
        };
    }

    private static async Task Verify<TProduct, TTranslation, TSelection>()
        where TProduct : Storable<TProduct>, new()
        where TTranslation : StorableComposite<TTranslation, int, string>, IProviderTranslation, new()
        where TSelection : Storable<TSelection>, IProviderTranslationSelection<TTranslation>, new()
    {
        var product = Require(await Storable<TProduct>.CreateWithError(new TProduct()));
        var other = Require(await Storable<TProduct>.CreateWithError(new TProduct()));
        var french = Require(await StorableComposite<TTranslation, int, string>.CreateWithError(
            new TTranslation { ProductId = product.Id, Locale = "fr", Name = "Produit" }));
        var english = Require(await StorableComposite<TTranslation, int, string>.CreateWithError(
            new TTranslation { ProductId = product.Id, Locale = "en", Name = "Product" }));
        var otherFrench = Require(await StorableComposite<TTranslation, int, string>.CreateWithError(
            new TTranslation { ProductId = other.Id, Locale = "fr", Name = "Autre" }));
        var missing = new TTranslation { ProductId = product.Id, Locale = "missing" };
        var invalidFeatured = await Storable<TSelection>.CreateWithError(new TSelection { Featured = missing });
        var invalidCollection = await Storable<TSelection>.CreateWithError(new TSelection { Translations = [missing] });
        Assert.That(invalidFeatured.Success, Is.False);
        Assert.That(invalidCollection.Success, Is.False);

        var selection = Require(await Storable<TSelection>.CreateWithError(new TSelection
        {
            Featured = french,
            Translations = [french, english, otherFrench]
        }));

        var query = GenericDM.Get<TSelection>().CreateQuery<TSelection>();
        var loaded = Require(await query.Where(item => item.Id == selection.Id).RunWithError()).Single();
        Assert.That(((IStorable<(int, string)>)loaded.Featured!).Key, Is.EqualTo((product.Id, "fr")));
        Assert.That(loaded.Translations.Select(item => ((IStorable<(int, string)>)item).Key),
            Is.EquivalentTo(new[] { (product.Id, "fr"), (product.Id, "en"), (other.Id, "fr") }));

        loaded.Featured = english;
        loaded.Translations = [english, otherFrench];
        Require(await Storable<TSelection>.UpdateWithError(loaded));
        loaded = Require(await Storable<TSelection>.StartQuery().Where(item => item.Id == selection.Id).RunWithError()).Single();
        Assert.That(((IStorable<(int, string)>)loaded.Featured!).Key, Is.EqualTo((product.Id, "en")));
        Assert.That(loaded.Translations.Select(item => ((IStorable<(int, string)>)item).Key),
            Is.EquivalentTo(new[] { (product.Id, "en"), (other.Id, "fr") }));
        var containingFrench = Require(await Storable<TSelection>.StartQuery()
            .Where(item => item.Id == selection.Id && item.Translations.Contains(french)).RunWithError());
        Assert.That(containingFrench, Is.Empty);

        Require(await Storable<TSelection>.DeleteWithError(loaded));
        Assert.That(await Storable<TSelection>.GetById(selection.Id), Is.Null);
        Assert.That(Require(await StorableComposite<TTranslation, int, string>.GetByKeyWithError((other.Id, "fr"))).Name, Is.EqualTo("Autre"));
    }

    private static T Require<T>(ResultWithError<T> result)
    {
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result, Is.Not.Null);
        return result.Result!;
    }
}

[SqlName("mysql_translation_product")]
public sealed class MySqlTranslationProduct : Storable<MySqlTranslationProduct>
{
}

public sealed class MySqlTranslationProductManager :
    DatabaseDM<MySqlTranslationProductManager, MySqlTranslationProduct>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.MySql;
}

[SqlName("mysql_translation_probe")]
public sealed class MySqlProviderTranslation :
    StorableComposite<MySqlProviderTranslation, int, string>, IProviderTranslation
{
    [Primary(Order = 0), ForeignKey<MySqlTranslationProduct>]
    public int ProductId { get; set; }

    [Primary(Order = 1), Size(16)]
    public string Locale { get; set; } = "";

    public string Name { get; set; } = "";
}

public sealed class MySqlProviderTranslationManager :
    DatabaseDM<MySqlProviderTranslationManager, MySqlProviderTranslation>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.MySql;
}

[SqlName("mysql_translation_sel")]
public sealed class MySqlProviderTranslationSelection :
    Storable<MySqlProviderTranslationSelection>, IProviderTranslationSelection<MySqlProviderTranslation>
{
    [AutoRead]
    public MySqlProviderTranslation? Featured { get; set; }

    [AutoRead]
    public List<MySqlProviderTranslation> Translations { get; set; } = [];
}

public sealed class MySqlProviderTranslationSelectionManager :
    DatabaseDM<MySqlProviderTranslationSelectionManager, MySqlProviderTranslationSelection>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.MySql;
}

[SqlName("pg_translation_product")]
public sealed class PostgreSqlTranslationProduct : Storable<PostgreSqlTranslationProduct>
{
}

public sealed class PostgreSqlTranslationProductManager :
    DatabaseDM<PostgreSqlTranslationProductManager, PostgreSqlTranslationProduct>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.PostgreSql;
}

[SqlName("pg_translation_probe")]
public sealed class PostgreSqlProviderTranslation :
    StorableComposite<PostgreSqlProviderTranslation, int, string>, IProviderTranslation
{
    [Primary(Order = 0), ForeignKey<PostgreSqlTranslationProduct>]
    public int ProductId { get; set; }

    [Primary(Order = 1), Size(16)]
    public string Locale { get; set; } = "";

    public string Name { get; set; } = "";
}

public sealed class PostgreSqlProviderTranslationManager :
    DatabaseDM<PostgreSqlProviderTranslationManager, PostgreSqlProviderTranslation>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.PostgreSql;
}

[SqlName("pg_translation_sel")]
public sealed class PostgreSqlProviderTranslationSelection :
    Storable<PostgreSqlProviderTranslationSelection>, IProviderTranslationSelection<PostgreSqlProviderTranslation>
{
    [AutoRead]
    public PostgreSqlProviderTranslation? Featured { get; set; }

    [AutoRead]
    public List<PostgreSqlProviderTranslation> Translations { get; set; } = [];
}

public sealed class PostgreSqlProviderTranslationSelectionManager :
    DatabaseDM<PostgreSqlProviderTranslationSelectionManager, PostgreSqlProviderTranslationSelection>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.PostgreSql;
}

[SqlName("mssql_translation_product")]
public sealed class MsSqlTranslationProduct : Storable<MsSqlTranslationProduct>
{
}

public sealed class MsSqlTranslationProductManager :
    DatabaseDM<MsSqlTranslationProductManager, MsSqlTranslationProduct>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.MsSql;
}

[SqlName("mssql_translation_probe")]
public sealed class MsSqlProviderTranslation :
    StorableComposite<MsSqlProviderTranslation, int, string>, IProviderTranslation
{
    [Primary(Order = 0), ForeignKey<MsSqlTranslationProduct>]
    public int ProductId { get; set; }

    [Primary(Order = 1), Size(16)]
    public string Locale { get; set; } = "";

    public string Name { get; set; } = "";
}

public sealed class MsSqlProviderTranslationManager :
    DatabaseDM<MsSqlProviderTranslationManager, MsSqlProviderTranslation>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.MsSql;
}

[SqlName("mssql_translation_sel")]
public sealed class MsSqlProviderTranslationSelection :
    Storable<MsSqlProviderTranslationSelection>, IProviderTranslationSelection<MsSqlProviderTranslation>
{
    [AutoRead]
    public MsSqlProviderTranslation? Featured { get; set; }

    [AutoRead]
    public List<MsSqlProviderTranslation> Translations { get; set; } = [];
}

public sealed class MsSqlProviderTranslationSelectionManager :
    DatabaseDM<MsSqlProviderTranslationSelectionManager, MsSqlProviderTranslationSelection>
{
    protected override IDBStorage? DefineStorage() => DatabaseContainers.MsSql;
}
