using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Tools;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

[SqlName("composite_example_products")]
public sealed class Product : Storable<Product>
{
    [ReverseLink(nameof(IntegerKeyContractRecord.Product)), AutoRead]
    public List<IntegerKeyContractRecord> IntegerRecords { get; set; } = [];

    [ReverseLink(nameof(GuidKeyContractRecord.Product)), AutoRead]
    public List<GuidKeyContractRecord> GuidRecords { get; set; } = [];

    [ReverseLink(nameof(CompositeKeyContractRecord.Product)), AutoRead]
    public List<CompositeKeyContractRecord> CompositeRecords { get; set; } = [];
}

[SqlName("composite_example_product_translations")]
public sealed class ProductTranslation : StorableComposite<ProductTranslation, int, string>
{
    [Primary(Order = 1), Size(16), SqlName("locale")]
    public string Locale { get; set; } = "";

    [Primary(Order = 0), ForeignKey<Product>, SqlName("product_id")]
    public int ProductId { get; set; }

    public string Name { get; set; } = "";

    [ReverseLink(nameof(ProductTranslationSelection.Featured)), AutoRead]
    public List<ProductTranslationSelection> FeaturedIn { get; set; } = [];
}

public sealed class ProductTranslationSelection : Storable<ProductTranslationSelection>
{
    [AutoRead]
    public ProductTranslation? Featured { get; set; }

    [AutoRead]
    public List<ProductTranslation> Translations { get; set; } = [];
}

public sealed class CompositeProductSelection : StorableComposite<CompositeProductSelection, int, string>
{
    [Primary(Order = 0)]
    public int ProductGroup { get; set; }

    [Primary(Order = 1), Size(16)]
    public string Locale { get; set; } = "";

    [AutoRead]
    public List<Product> Products { get; set; } = [];
}

[TestFixture]
[NonParallelizable]
public sealed class ProductTranslationCompositeKeyTests
{
    [Test]
    public async Task StartDelete_filters_composite_records_by_product()
    {
        var product = Require(await Product.CreateWithError(new Product()));
        var other = Require(await Product.CreateWithError(new Product()));
        Require(await ProductTranslation.CreateWithError(new List<ProductTranslation>
        {
            new() { ProductId = product.Id, Locale = "fr", Name = "Produit" },
            new() { ProductId = product.Id, Locale = "en", Name = "Product" },
            new() { ProductId = other.Id, Locale = "fr", Name = "Autre" }
        }));

        var deleted = Require(await ProductTranslation.StartDelete()
            .Where(item => item.ProductId == product.Id)
            .RunWithError());

        Assert.That(deleted.Select(item => item.Locale), Is.EquivalentTo(new[] { "fr", "en" }));
        Assert.That(await ProductTranslation.Exist(item => item.ProductId == product.Id), Is.False);
        Assert.That((await ProductTranslation.Single(item => item.ProductId == other.Id))?.Name, Is.EqualTo("Autre"));
    }

    [Test]
    public async Task Many_to_many_updates_identify_the_composite_owner_by_both_columns()
    {
        var product = Require(await Product.CreateWithError(new Product()));
        var french = Require(await CompositeProductSelection.CreateWithError(
            new CompositeProductSelection { ProductGroup = product.Id, Locale = "fr", Products = [product] }));
        Require(await CompositeProductSelection.CreateWithError(
            new CompositeProductSelection { ProductGroup = product.Id, Locale = "en", Products = [product] }));

        french.Products = [];
        Require(await CompositeProductSelection.UpdateWithError(french));
        var loaded = Require(await CompositeProductSelection.StartQuery()
            .Where(item => item.ProductGroup == product.Id).RunWithError());
        Assert.That(loaded.Single(item => item.Locale == "fr").Products, Is.Empty);
        Assert.That(loaded.Single(item => item.Locale == "en").Products.Single().Id, Is.EqualTo(product.Id));

        Require(await CompositeProductSelection.DeleteWithError((product.Id, "fr")));
        Assert.That(Require(await CompositeProductSelection.GetByKeyWithError((product.Id, "en"))).Products.Single().Id,
            Is.EqualTo(product.Id));
    }

    [Test]
    public async Task Relations_to_composite_keys_round_trip_and_replace_the_selected_pair()
    {
        var product = Require(await Product.CreateWithError(new Product()));
        var french = Require(await ProductTranslation.CreateWithError(
            new ProductTranslation { ProductId = product.Id, Locale = "fr", Name = "Produit" }));
        var english = Require(await ProductTranslation.CreateWithError(
            new ProductTranslation { ProductId = product.Id, Locale = "en", Name = "Product" }));
        var selection = Require(await ProductTranslationSelection.CreateWithError(new ProductTranslationSelection
        {
            Featured = french,
            Translations = [french, english]
        }));

        async Task<ProductTranslationSelection> ReadSelection() =>
            Require(await ProductTranslationSelection.StartQuery().Where(item => item.Id == selection.Id).RunWithError()).Single();

        var loaded = await ReadSelection();
        Assert.That(loaded.Featured?.Locale, Is.EqualTo("fr"));
        Assert.That(loaded.Translations.Select(item => item.Locale), Is.EquivalentTo(new[] { "fr", "en" }));
        var featuredFrench = Require(await ProductTranslationSelection.StartQuery()
            .Where(item => item.Featured == french).RunWithError());
        Assert.That(featuredFrench.Select(item => item.Id), Does.Contain(selection.Id));
        var withFrench = Require(await ProductTranslationSelection.StartQuery()
            .Where(item => item.Translations.Contains(french)).RunWithError());
        Assert.That(withFrench.Select(item => item.Id), Does.Contain(selection.Id));

        loaded.Featured = english;
        loaded.Translations = [english];
        Require(await ProductTranslationSelection.UpdateWithError(loaded));
        var updated = await ReadSelection();
        Assert.That(updated.Featured?.Locale, Is.EqualTo("en"));
        Assert.That(updated.Translations.Single().Locale, Is.EqualTo("en"));
        var withoutFrench = Require(await ProductTranslationSelection.StartQuery()
            .Where(item => item.Id == selection.Id && item.Translations.Contains(french)).RunWithError());
        Assert.That(withoutFrench, Is.Empty);

        var translations = Require(await ProductTranslation.StartQuery()
            .Where(item => item.ProductId == product.Id).RunWithError());
        Assert.That(translations.Single(item => item.Locale == "fr").FeaturedIn, Is.Empty);
        Assert.That(translations.Single(item => item.Locale == "en").FeaturedIn.Select(item => item.Id),
            Is.EqualTo(new[] { selection.Id }));

        updated.Featured = null;
        Require(await ProductTranslationSelection.UpdateWithError(updated));
        var unfeatured = Require(await ProductTranslationSelection.StartQuery()
            .Where(item => item.Id == selection.Id && item.Featured == null).RunWithError()).Single();
        Assert.That(unfeatured.Featured, Is.Null);

        Require(await ProductTranslationSelection.DeleteWithError(updated));
        Assert.That(await ProductTranslationSelection.GetById(selection.Id), Is.Null);
        Assert.That(Require(await ProductTranslation.GetByKeyWithError((product.Id, "fr"))).Name, Is.EqualTo("Produit"));
    }

    [ManualInit]
    private sealed class TranslationWithoutPrimaryOrder : StorableComposite<TranslationWithoutPrimaryOrder, int, string>
    {
        [Primary]
        public int ProductId { get; set; }

        [Primary]
        public string Locale { get; set; } = "";
    }

    [Test]
    public void Composite_mapping_rejects_duplicate_primary_orders()
    {
        var result = new TableInfo(typeof(TranslationWithoutPrimaryOrder)).Init();
        Assert.That(result.Success, Is.False);
        Assert.That(IntegrationEnvironment.ErrorMessages(result.Errors), Does.Contain("distinct Primary orders"));
    }

    [Test]
    public async Task Storable_crud_uses_product_and_locale_as_the_key()
    {
        var product = Require(await Product.CreateWithError(new Product()));
        var otherProduct = Require(await Product.CreateWithError(new Product()));

        var french = Require(await ProductTranslation.CreateWithError(
            new ProductTranslation { ProductId = product.Id, Locale = "fr", Name = "Produit" }));
        var english = Require(await ProductTranslation.CreateWithError(
            new ProductTranslation { ProductId = product.Id, Locale = "en", Name = "Product" }));
        Assert.That(((IStorable<(int, string)>)french).Key, Is.EqualTo((product.Id, "fr")));
        Require(await ProductTranslation.CreateWithError(
            new ProductTranslation { ProductId = otherProduct.Id, Locale = "fr", Name = "Autre produit" }));

        var duplicate = await ProductTranslation.CreateWithError(
            new ProductTranslation { ProductId = product.Id, Locale = "fr", Name = "Duplicate" });
        Assert.That(duplicate.Success, Is.False);
        Assert.That(IntegrationEnvironment.ErrorMessages(duplicate.Errors), Does.Contain("UNIQUE constraint failed"));

        var orphan = await ProductTranslation.CreateWithError(
            new ProductTranslation { ProductId = -1, Locale = "fr", Name = "Orphan" });
        Assert.That(orphan.Success, Is.False);
        Assert.That(IntegrationEnvironment.ErrorMessages(orphan.Errors), Does.Contain("FOREIGN KEY constraint failed"));

        async Task<List<ProductTranslation>> LoadProductTranslations() =>
            Require(await ProductTranslation.StartQuery()
                .Where(translation => translation.ProductId == product.Id)
                .RunWithError());

        var translations = await LoadProductTranslations();
        Assert.That(translations.Select(translation => translation.Locale), Is.EquivalentTo(new[] { "fr", "en" }));
        Assert.That(Require(await ProductTranslation.GetByKeyWithError((product.Id, "fr"))), Is.SameAs(french));
        Assert.That(Require(await ProductTranslation.GetByKeyWithError((product.Id, "en"))), Is.SameAs(english));

        Require(await ProductTranslation.UpdateWithError(
            new ProductTranslation { ProductId = product.Id, Locale = "fr", Name = "Produit modifié" }));
        Assert.That((await LoadProductTranslations()).Select(translation => (translation.Locale, translation.Name)),
            Is.EquivalentTo(new[] { ("fr", "Produit modifié"), ("en", "Product") }));

        Require(await ProductTranslation.DeleteWithError((product.Id, "fr")));
        Assert.That((await ProductTranslation.GetByKeyWithError((product.Id, "fr"))).Result, Is.Null);
        Assert.That((await LoadProductTranslations()).Single(), Is.SameAs(english));
        Assert.That(Require(await ProductTranslation.GetByKeyWithError((otherProduct.Id, "fr"))).Name,
            Is.EqualTo("Autre produit"));
    }

    private static T Require<T>(ResultWithError<T> result)
    {
        Assert.That(result.Success, Is.True, IntegrationEnvironment.ErrorMessages(result.Errors));
        Assert.That(result.Result, Is.Not.Null);
        return result.Result!;
    }
}
