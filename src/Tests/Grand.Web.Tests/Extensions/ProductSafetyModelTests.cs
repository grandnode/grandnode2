using Grand.Domain.Catalog;
using Grand.Domain.Localization;
using Grand.Web.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Tests.Extensions;

[TestClass]
public class ProductSafetyModelTests
{
    [TestMethod]
    public void NothingFilledIn_NoSection()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand { Name = "Acme" };

        Assert.IsNull(product.ToProductSafetyModel(brand, "en"));
    }

    [TestMethod]
    public void NoBrand_NoSafetyInformation_NoSection()
    {
        Assert.IsNull(new Product { Name = "Kettle" }.ToProductSafetyModel(null, "en"));
    }

    [TestMethod]
    public void WhitespaceOnly_NoSection()
    {
        var product = new Product { Name = "Kettle", SafetyInformation = "  \r\n " };
        var brand = new Brand { Name = "Acme", PostalAddress = " ", ResponsiblePersonName = "" };

        Assert.IsNull(product.ToProductSafetyModel(brand, "en"));
    }

    [TestMethod]
    public void BrandContact_FillsTheMaker()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand {
            Name = "Acme", PostalAddress = "1 Main St\nSpringfield", ElectronicAddress = "safety@acme.example"
        };

        var model = product.ToProductSafetyModel(brand, "en");

        Assert.IsNotNull(model);
        Assert.AreEqual("Acme", model.BrandName);
        Assert.AreEqual("1 Main St\nSpringfield", model.PostalAddress);
        Assert.AreEqual("safety@acme.example", model.ElectronicAddress);
        Assert.IsTrue(model.HasBrandContact);
        Assert.IsFalse(model.HasResponsiblePerson);
        Assert.IsNull(model.SafetyInformation);
    }

    [TestMethod]
    public void ResponsiblePersonOnly_ShowsTheSection()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand {
            Name = "Acme", ResponsiblePersonName = "EU Rep GmbH",
            ResponsiblePersonPostalAddress = "Hauptstr. 1\nBerlin",
            ResponsiblePersonElectronicAddress = "https://eurep.example/contact"
        };

        var model = product.ToProductSafetyModel(brand, "en");

        Assert.IsNotNull(model);
        Assert.IsTrue(model.HasResponsiblePerson);
        Assert.IsFalse(model.HasBrandContact);
        Assert.AreEqual("EU Rep GmbH", model.ResponsiblePersonName);
        Assert.AreEqual("Hauptstr. 1\nBerlin", model.ResponsiblePersonPostalAddress);
        Assert.AreEqual("https://eurep.example/contact", model.ResponsiblePersonElectronicAddress);
    }

    [TestMethod]
    public void UnpublishedBrand_StillNamesTheMaker()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand { Name = "Acme", Published = false, PostalAddress = "1 Main St" };

        var model = product.ToProductSafetyModel(brand, "en");

        Assert.IsNotNull(model);
        Assert.AreEqual("Acme", model.BrandName);
    }

    [TestMethod]
    public void SafetyInformation_InTheWorkingLanguage()
    {
        var product = new Product {
            Name = "Kettle",
            SafetyInformation = "Hot surface.",
            Locales = [new TranslationEntity { LanguageId = "de", LocaleKey = "SafetyInformation", LocaleValue = "Heiße Oberfläche." }]
        };

        var german = product.ToProductSafetyModel(null, "de");
        var english = product.ToProductSafetyModel(null, "en");

        Assert.IsNotNull(german);
        Assert.AreEqual("Heiße Oberfläche.", german.SafetyInformation);
        Assert.IsNull(german.BrandName);
        Assert.IsNotNull(english);
        Assert.AreEqual("Hot surface.", english.SafetyInformation);
    }
}
