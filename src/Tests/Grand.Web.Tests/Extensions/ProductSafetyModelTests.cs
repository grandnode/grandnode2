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
        var brand = new Brand {
            Name = "Acme", Manufacturer = new SafetyContact { PostalAddress = " " },
            ResponsiblePerson = new SafetyContact { Name = "" }
        };

        Assert.IsNull(product.ToProductSafetyModel(brand, "en"));
    }

    [TestMethod]
    public void ManufacturerContact_NamedAfterTheBrand()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand {
            Name = "Acme",
            Manufacturer = new SafetyContact {
                PostalAddress = "1 Main St\nSpringfield", ElectronicAddress = "safety@acme.example"
            }
        };

        var model = product.ToProductSafetyModel(brand, "en");

        Assert.IsNotNull(model);
        Assert.IsNotNull(model.Manufacturer);
        Assert.AreEqual("Acme", model.Manufacturer.Name);
        Assert.AreEqual("1 Main St\nSpringfield", model.Manufacturer.PostalAddress);
        Assert.AreEqual("safety@acme.example", model.Manufacturer.ElectronicAddress);
        Assert.IsNull(model.ResponsiblePerson);
        Assert.IsNull(model.SafetyInformation);
    }

    [TestMethod]
    public void ManufacturerName_OverridesTheBrandName()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand {
            Name = "Acme", Manufacturer = new SafetyContact { Name = "Acme Appliances Ltd", PostalAddress = "1 Main St" }
        };

        var model = product.ToProductSafetyModel(brand, "en");

        Assert.IsNotNull(model?.Manufacturer);
        Assert.AreEqual("Acme Appliances Ltd", model.Manufacturer.Name);
    }

    [TestMethod]
    public void ResponsiblePersonOnly_ShowsTheSection()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand {
            Name = "Acme",
            ResponsiblePerson = new SafetyContact {
                Name = "EU Rep GmbH", PostalAddress = "Hauptstr. 1\nBerlin",
                ElectronicAddress = "https://eurep.example/contact"
            }
        };

        var model = product.ToProductSafetyModel(brand, "en");

        Assert.IsNotNull(model);
        Assert.IsNotNull(model.ResponsiblePerson);
        Assert.AreEqual("EU Rep GmbH", model.ResponsiblePerson.Name);
        Assert.AreEqual("Hauptstr. 1\nBerlin", model.ResponsiblePerson.PostalAddress);
        Assert.AreEqual("https://eurep.example/contact", model.ResponsiblePerson.ElectronicAddress);
        Assert.IsNotNull(model.Manufacturer);
        Assert.AreEqual("Acme", model.Manufacturer.Name);
        Assert.IsNull(model.Manufacturer.PostalAddress);
    }

    [TestMethod]
    public void UnpublishedBrand_StillNamesTheManufacturer()
    {
        var product = new Product { Name = "Kettle" };
        var brand = new Brand {
            Name = "Acme", Published = false, Manufacturer = new SafetyContact { PostalAddress = "1 Main St" }
        };

        var model = product.ToProductSafetyModel(brand, "en");

        Assert.IsNotNull(model?.Manufacturer);
        Assert.AreEqual("Acme", model.Manufacturer.Name);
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
        Assert.IsNull(german.Manufacturer);
        Assert.IsNotNull(english);
        Assert.AreEqual("Hot surface.", english.SafetyInformation);
    }
}
