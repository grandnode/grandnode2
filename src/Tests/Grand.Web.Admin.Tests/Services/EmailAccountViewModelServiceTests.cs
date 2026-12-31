using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class EmailAccountViewModelServiceTests
{
    [TestMethod]
    public async Task PrepareEmailAccountModel_NewAccount_ValidatesTheServerCertificate()
    {
        var storeService = new Mock<IStoreService>();
        storeService.Setup(x => x.GetAllStores()).ReturnsAsync([]);
        var service = new EmailAccountViewModelService(Mock.Of<IEmailAccountService>(), Mock.Of<IEmailSender>(),
            storeService.Object, Mock.Of<IRequestTranslationService>());

        var model = await service.PrepareEmailAccountModel();

        Assert.IsTrue(model.UseServerCertificateValidation);
    }
}
