using AventusSharp.Data;
using AventusSharp.Data.Attributes;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Tools;
using NUnit.Framework;

namespace AventusSharpTest.Integration;

[SqlName("composite_example_products")]
public sealed class Product : Storable<Product>
{
}

[SqlName("composite_example_product_translations")]
public sealed class ProductTranslation : StorableComposite<ProductTranslation, int, string>
{
    [Primary(Order = 1), Size(16), SqlName("locale")]
    public string Locale { get; set; } = "";

    [Primary(Order = 0), ForeignKey<Product>, SqlName("product_id")]
    public int ProductId { get; set; }

    public string Name { get; set; } = "";
}

[TestFixture]
[NonParallelizable]
public sealed class ProductTranslationCompositeKeyTests
{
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
