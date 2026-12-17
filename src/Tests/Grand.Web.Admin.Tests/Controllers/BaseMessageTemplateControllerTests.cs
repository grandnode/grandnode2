using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain;
using Grand.Domain.Media;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Infrastructure;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Mapper;
using Grand.Web.AdminShared.Models.Messages;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Grand.Web.Common.Localization;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class BaseMessageTemplateControllerTests
{
    private Mock<IMessageTemplateService> _messageTemplateService;
    private Mock<IEmailAccountService> _emailAccountService;
    private Mock<ILanguageService> _languageService;
    private Mock<IRequestTranslationService> _translationService;
    private Mock<IMessageTokenProvider> _messageTokenProvider;
    private Mock<IDownloadService> _downloadService;
    private Mock<IAdminDataScope<MessageTemplate>> _scope;
    private EmailAccountSettings _emailAccountSettings;

    private class TestableMessageTemplateController(
        IMessageTemplateService messageTemplateService,
        IEmailAccountService emailAccountService,
        ILanguageService languageService,
        IRequestTranslationService translationService,
        IMessageTokenProvider messageTokenProvider,
        IDownloadService downloadService,
        IAdminDataScope<MessageTemplate> scope,
        EmailAccountSettings emailAccountSettings)
        : BaseMessageTemplateController(messageTemplateService, emailAccountService, languageService,
            translationService, messageTokenProvider, downloadService, scope, emailAccountSettings);

    private TestableMessageTemplateController CreateController()
    {
        var controller = new TestableMessageTemplateController(_messageTemplateService.Object, _emailAccountService.Object,
            _languageService.Object, _translationService.Object, _messageTokenProvider.Object, _downloadService.Object,
            _scope.Object, _emailAccountSettings);

        var httpContext = new DefaultHttpContext();
        var loggerFactoryMock = new Mock<ILoggerFactory>();
        loggerFactoryMock.Setup(l => l.CreateLogger(It.IsAny<string>())).Returns(new Mock<ILogger>().Object);
        var urlHelperFactoryMock = new Mock<IUrlHelperFactory>();
        urlHelperFactoryMock.Setup(f => f.GetUrlHelper(It.IsAny<ActionContext>())).Returns(new Mock<IUrlHelper>().Object);
        var requestServicesMock = new Mock<IServiceProvider>();
        requestServicesMock.Setup(s => s.GetService(typeof(ILoggerFactory))).Returns(loggerFactoryMock.Object);
        requestServicesMock.Setup(s => s.GetService(typeof(IUrlHelperFactory))).Returns(urlHelperFactoryMock.Object);
        httpContext.RequestServices = requestServicesMock.Object;
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);

        return controller;
    }

    public BaseMessageTemplateControllerTests()
    {
        var mapperConfig = new MapperConfiguration(cfg => cfg.AddProfile<MessageTemplateProfile>());
        AutoMapperConfig.Init(mapperConfig);

        _messageTemplateService = new Mock<IMessageTemplateService>();
        _emailAccountService = new Mock<IEmailAccountService>();
        _languageService = new Mock<ILanguageService>();
        _translationService = new Mock<IRequestTranslationService>();
        _messageTokenProvider = new Mock<IMessageTokenProvider>();
        _downloadService = new Mock<IDownloadService>();
        _scope = new Mock<IAdminDataScope<MessageTemplate>>();
        _emailAccountSettings = new EmailAccountSettings { DefaultEmailAccountId = "default-ea" };

        _messageTokenProvider.Setup(s => s.GetListOfAllowedTokens()).Returns(Array.Empty<string>());
        _emailAccountService.Setup(s => s.GetAllEmailAccounts(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Grand.Domain.Messages.EmailAccount>(new List<Grand.Domain.Messages.EmailAccount>(), 0, int.MaxValue));
        _translationService.Setup(s => s.GetResource(It.IsAny<string>())).Returns((string k) => k);
        _languageService.Setup(s => s.GetAllLanguages(It.IsAny<bool>(), It.IsAny<string>())).ReturnsAsync(new List<Grand.Domain.Localization.Language>());
    }

    [TestMethod]
    public async Task EditGet_NotFound_RedirectsToList()
    {
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("missing")).ReturnsAsync((MessageTemplate?)null);

        var result = await CreateController().Edit("missing") as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("List", result.ActionName);
    }

    [TestMethod]
    public async Task EditGet_CanViewFalse_RedirectsToList()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-2"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.CanView(template)).ReturnsAsync(false);

        var result = await CreateController().Edit("mt-1") as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("List", result.ActionName);
    }

    [TestMethod]
    public async Task EditGet_GlobalTemplate_Store_IsReadOnlyTrue_CanCopyTrue()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = false, Stores = [] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.CanView(template)).ReturnsAsync(true);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(false);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");

        var result = await CreateController().Edit("mt-1") as ViewResult;
        var model = result?.Model as MessageTemplateModel;

        Assert.IsNotNull(model);
        Assert.IsTrue(model.IsReadOnly);
        Assert.IsTrue(model.CanCopy);
    }

    [TestMethod]
    public async Task EditGet_OwnStoreTemplate_Store_IsReadOnlyFalse_CanCopyFalse()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-1"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.CanView(template)).ReturnsAsync(true);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");

        var result = await CreateController().Edit("mt-1") as ViewResult;
        var model = result?.Model as MessageTemplateModel;

        Assert.IsNotNull(model);
        Assert.IsFalse(model.IsReadOnly);
        Assert.IsFalse(model.CanCopy);
    }

    [TestMethod]
    public async Task EditGet_OtherStoreSharedTemplate_Store_IsReadOnlyTrue_CanCopyFalse()
    {
        // Regression test alongside CopyTemplate_Store_OtherStoreExclusiveTemplate_Denied: a
        // template shared with (or exclusively owned by) a DIFFERENT store has HasAccess ==
        // false, same as a fully global template — but unlike global, it must NOT be
        // copyable. CanView allows opening it read-only (multi-store-shared case), but
        // CanCopy must stay false since CopyTemplate itself denies it server-side.
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-1", "store-2"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.CanView(template)).ReturnsAsync(true);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(false);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-3");

        var result = await CreateController().Edit("mt-1") as ViewResult;
        var model = result?.Model as MessageTemplateModel;

        Assert.IsNotNull(model);
        Assert.IsTrue(model.IsReadOnly);
        Assert.IsFalse(model.CanCopy);
    }

    [TestMethod]
    public async Task EditGet_Admin_AlwaysNotReadOnly_AlwaysCanCopy()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-2"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.CanView(template)).ReturnsAsync(true);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);
        _scope.Setup(s => s.DefaultStoreId).Returns((string?)null);

        var result = await CreateController().Edit("mt-1") as ViewResult;
        var model = result?.Model as MessageTemplateModel;

        Assert.IsNotNull(model);
        Assert.IsFalse(model.IsReadOnly);
        Assert.IsTrue(model.CanCopy);
    }

    [TestMethod]
    public async Task EditGet_Admin_EmptyLocaleEmailAccountId_FallsBackToDefaultEmailAccount()
    {
        // Regression test restoring Admin's original Edit(GET) fallback (6deba9db9), dropped
        // silently by the consolidation: when a language has no per-language EmailAccountId
        // translation, Admin must preselect EmailAccountSettings.DefaultEmailAccountId rather
        // than leaving the dropdown empty.
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = false, Stores = [] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.CanView(template)).ReturnsAsync(true);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);
        _scope.Setup(s => s.DefaultStoreId).Returns((string?)null);
        _languageService.Setup(s => s.GetAllLanguages(It.IsAny<bool>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Grand.Domain.Localization.Language> { new() { Id = "lang-1" } });

        var result = await CreateController().Edit("mt-1") as ViewResult;
        var model = result?.Model as MessageTemplateModel;

        Assert.IsNotNull(model);
        Assert.AreEqual(1, model.Locales.Count);
        Assert.AreEqual("default-ea", model.Locales[0].EmailAccountId);
    }

    [TestMethod]
    public async Task EditGet_Store_EmptyLocaleEmailAccountId_StaysEmpty_NoFallback()
    {
        // Store's original Edit(GET) never had the default-email-account fallback; the fix
        // for the Admin regression must not introduce it for Store.
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-1"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.CanView(template)).ReturnsAsync(true);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");
        _languageService.Setup(s => s.GetAllLanguages(It.IsAny<bool>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Grand.Domain.Localization.Language> { new() { Id = "lang-1" } });

        var result = await CreateController().Edit("mt-1") as ViewResult;
        var model = result?.Model as MessageTemplateModel;

        Assert.IsNotNull(model);
        Assert.AreEqual(1, model.Locales.Count);
        Assert.IsTrue(string.IsNullOrEmpty(model.Locales[0].EmailAccountId));
    }

    [TestMethod]
    public async Task EditPost_HasAccessFalse_RedirectsToListWithoutSaving()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-2"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(false);

        var result = await CreateController().Edit(new MessageTemplateModel { Id = "mt-1" }, false) as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("List", result.ActionName);
        _messageTemplateService.Verify(s => s.UpdateMessageTemplate(It.IsAny<MessageTemplate>()), Times.Never);
    }

    [TestMethod]
    public async Task EditPost_InvalidModel_Admin_CanCopy()
    {
        var template = new MessageTemplate { Id = "mt-1", Name = "N", LimitedToStores = true, Stores = ["store-1"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);

        var controller = CreateController();
        controller.ModelState.AddModelError("Subject", "required");
        var result = await controller.Edit(new MessageTemplateModel { Id = "mt-1" }, false) as ViewResult;

        Assert.IsNotNull(result);
        Assert.IsTrue(Assert.IsInstanceOfType<MessageTemplateModel>(result.Model).CanCopy);
    }

    [TestMethod]
    public async Task EditPost_InvalidModel_Store_OwnTemplate_CannotCopy()
    {
        var template = new MessageTemplate { Id = "mt-1", Name = "N", LimitedToStores = true, Stores = ["store-1"] };
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);

        var controller = CreateController();
        controller.ModelState.AddModelError("Subject", "required");
        var result = await controller.Edit(new MessageTemplateModel { Id = "mt-1" }, false) as ViewResult;

        Assert.IsNotNull(result);
        Assert.IsFalse(Assert.IsInstanceOfType<MessageTemplateModel>(result.Model).CanCopy);
    }

    [TestMethod]
    public async Task EditPost_Store_ForcesLimitedToStoresRegardlessOfSubmittedModel()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-1"], Name = "N" };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");

        MessageTemplate? saved = null;
        _messageTemplateService.Setup(s => s.UpdateMessageTemplate(It.IsAny<MessageTemplate>()))
            .Callback<MessageTemplate>(t => saved = t)
            .Returns(Task.CompletedTask);

        var model = new MessageTemplateModel { Id = "mt-1", Name = "N", Stores = [] };
        await CreateController().Edit(model, false);

        Assert.IsNotNull(saved);
        Assert.IsTrue(saved.LimitedToStores);
        CollectionAssert.AreEqual(new[] { "store-1" }, saved.Stores.ToArray());
    }

    [TestMethod]
    public async Task EditPost_Admin_DoesNotForceLimitedToStores()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = false, Stores = [], Name = "N" };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);
        _scope.Setup(s => s.DefaultStoreId).Returns((string?)null);

        MessageTemplate? saved = null;
        _messageTemplateService.Setup(s => s.UpdateMessageTemplate(It.IsAny<MessageTemplate>()))
            .Callback<MessageTemplate>(t => saved = t)
            .Returns(Task.CompletedTask);

        var model = new MessageTemplateModel { Id = "mt-1", Name = "N" };
        await CreateController().Edit(model, false);

        Assert.IsNotNull(saved);
        Assert.IsFalse(saved.LimitedToStores);
    }

    [TestMethod]
    public async Task EditPost_KeepsStoredNameRegardlessOfSubmittedModel()
    {
        var template = new MessageTemplate { Id = "mt-1", Name = "OrderPlaced.CustomerNotification" };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);

        MessageTemplate? saved = null;
        _messageTemplateService.Setup(s => s.UpdateMessageTemplate(It.IsAny<MessageTemplate>()))
            .Callback<MessageTemplate>(t => saved = t)
            .Returns(Task.CompletedTask);

        var model = new MessageTemplateModel { Id = "mt-1", Name = "Customer.PasswordRecovery" };
        await CreateController().Edit(model, false);

        Assert.IsNotNull(saved);
        Assert.AreEqual("OrderPlaced.CustomerNotification", saved.Name);
    }

    [TestMethod]
    public async Task EditPost_InvalidModel_KeepsSubmittedAttachmentSwitch()
    {
        var template = new MessageTemplate { Id = "mt-1", Name = "N", AttachedDownloadId = "dl-1" };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);

        var controller = CreateController();
        controller.ModelState.AddModelError("Subject", "required");
        var model = new MessageTemplateModel { Id = "mt-1", AttachedDownloadId = "dl-1", HasAttachedDownload = false };
        var result = await controller.Edit(model, false) as ViewResult;

        Assert.IsNotNull(result);
        Assert.IsFalse(Assert.IsInstanceOfType<MessageTemplateModel>(result.Model).HasAttachedDownload);
    }

    private Download StoredDownload(string id, string referenceId, string customerId = "staff")
    {
        var download = new Download {
            Id = id, DownloadType = DownloadType.MessageTemplate, ReferenceId = referenceId, CustomerId = customerId
        };
        _downloadService.Setup(s => s.GetDownloadById(id, false)).ReturnsAsync(download);
        return download;
    }

    private static IContextAccessor StaffContext()
    {
        var workContext = new Mock<IWorkContext>();
        workContext.Setup(w => w.CurrentCustomer).Returns(new Customer { Id = "staff" });
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.WorkContext).Returns(workContext.Object);
        return contextAccessor.Object;
    }

    private MessageTemplate SetUpEditedTemplate(string attachedDownloadId)
    {
        var template = new MessageTemplate { Id = "mt-1", Name = "N", AttachedDownloadId = attachedDownloadId };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);
        return template;
    }

    [TestMethod]
    public async Task EditPost_ForeignAttachment_KeepsTheStoredOneAndDeletesNothing()
    {
        var template = SetUpEditedTemplate("own");
        StoredDownload("own", "mt-1");
        StoredDownload("foreign", "mt-2");

        await CreateController().Edit(
            new MessageTemplateModel { Id = "mt-1", AttachedDownloadId = "foreign", HasAttachedDownload = true }, false);

        Assert.AreEqual("own", template.AttachedDownloadId);
        _downloadService.Verify(s => s.DeleteDownload(It.IsAny<Download>()), Times.Never);
    }

    [TestMethod]
    public async Task EditPost_RemovedAttachment_DeletesTheTemplatesOwn()
    {
        SetUpEditedTemplate("own");
        var own = StoredDownload("own", "mt-1");

        await CreateController().Edit(new MessageTemplateModel { Id = "mt-1", HasAttachedDownload = false }, false);

        _downloadService.Verify(s => s.DeleteDownload(own), Times.Once);
    }

    [TestMethod]
    public async Task EditPost_RemovedAttachmentOfAnotherRecord_IsNotDeleted()
    {
        SetUpEditedTemplate("foreign");
        StoredDownload("foreign", "mt-2");

        await CreateController().Edit(new MessageTemplateModel { Id = "mt-1", HasAttachedDownload = false }, false);

        _downloadService.Verify(s => s.DeleteDownload(It.IsAny<Download>()), Times.Never);
    }

    [TestMethod]
    public async Task CreatePost_ForeignAttachment_IsNotTaken()
    {
        StoredDownload("foreign", "mt-2");
        MessageTemplate? saved = null;
        _messageTemplateService.Setup(s => s.InsertMessageTemplate(It.IsAny<MessageTemplate>()))
            .Callback<MessageTemplate>(t => saved = t)
            .Returns(Task.CompletedTask);

        await CreateController().Create(
            new MessageTemplateModel { Name = "N", AttachedDownloadId = "foreign", HasAttachedDownload = true }, false,
            StaffContext());

        Assert.IsNotNull(saved);
        Assert.IsTrue(string.IsNullOrEmpty(saved.AttachedDownloadId));
    }

    [TestMethod]
    public async Task CreatePost_UploadOfTheNewForm_IsTakenAndTiedToTheTemplate()
    {
        var upload = StoredDownload("up", "");
        MessageTemplate? saved = null;
        _messageTemplateService.Setup(s => s.InsertMessageTemplate(It.IsAny<MessageTemplate>()))
            .Callback<MessageTemplate>(t => saved = t)
            .Returns(Task.CompletedTask);

        await CreateController().Create(
            new MessageTemplateModel { Name = "N", AttachedDownloadId = "up", HasAttachedDownload = true }, false,
            StaffContext());

        Assert.IsNotNull(saved);
        Assert.AreEqual("up", saved.AttachedDownloadId);
        Assert.AreEqual(saved.Id, upload.ReferenceId);
    }

    [TestMethod]
    public async Task CreatePost_UnreferencedFileUploadedByAnotherCustomer_IsNotTaken()
    {
        var other = StoredDownload("other", "", "anotherStaff");
        MessageTemplate? saved = null;
        _messageTemplateService.Setup(s => s.InsertMessageTemplate(It.IsAny<MessageTemplate>()))
            .Callback<MessageTemplate>(t => saved = t)
            .Returns(Task.CompletedTask);

        await CreateController().Create(
            new MessageTemplateModel { Name = "N", AttachedDownloadId = "other", HasAttachedDownload = true }, false,
            StaffContext());

        Assert.IsNotNull(saved);
        Assert.IsTrue(string.IsNullOrEmpty(saved.AttachedDownloadId));
        Assert.AreEqual("", other.ReferenceId);
    }

    [TestMethod]
    public async Task Delete_TemplateOwnsTheAttachment_DeletesIt()
    {
        var template = SetUpEditedTemplate("own");
        var own = StoredDownload("own", "mt-1");
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);

        await CreateController().Delete("mt-1");

        _downloadService.Verify(s => s.DeleteDownload(own), Times.Once);
    }

    [TestMethod]
    public async Task Delete_CopyOfATemplate_KeepsTheAttachmentItShares()
    {
        //a copy keeps the attachment id of the template it was copied from
        SetUpEditedTemplate("shared");
        StoredDownload("shared", "mt-original");

        await CreateController().Delete("mt-1");

        _downloadService.Verify(s => s.DeleteDownload(It.IsAny<Download>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_HasAccessFalse_DoesNotDelete()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-2"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(false);

        var result = await CreateController().Delete("mt-1") as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("List", result.ActionName);
        _messageTemplateService.Verify(s => s.DeleteMessageTemplate(It.IsAny<MessageTemplate>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_HasAccessTrue_Deletes()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-1"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(true);

        var result = await CreateController().Delete("mt-1") as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("List", result.ActionName);
        _messageTemplateService.Verify(s => s.DeleteMessageTemplate(template), Times.Once);
    }

    [TestMethod]
    public async Task CopyTemplate_Store_OwnTemplate_Denied()
    {
        var template = new MessageTemplate { Id = "mt-1", LimitedToStores = true, Stores = ["store-1"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");

        var result = await CreateController().CopyTemplate(new MessageTemplateModel { Id = "mt-1" }) as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("List", result.ActionName);
        _messageTemplateService.Verify(s => s.CopyMessageTemplate(It.IsAny<MessageTemplate>()), Times.Never);
    }

    [TestMethod]
    public async Task CopyTemplate_Store_OtherStoreExclusiveTemplate_Denied()
    {
        // Regression test for a real Critical found via live smoke test: a template owned
        // exclusively by ANOTHER store (HasAccess == false, but also LimitedToStores == true)
        // must be denied, not copied. The bug: an earlier version of the guard checked
        // scope.HasAccess(messageTemplate) instead of messageTemplate.LimitedToStores, which
        // let store1 successfully copy store2's exclusive template's content.
        var template = new MessageTemplate { Id = "mt-1", Name = "N", LimitedToStores = true, Stores = ["store-2"] };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(false);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");

        var result = await CreateController().CopyTemplate(new MessageTemplateModel { Id = "mt-1" }) as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("List", result.ActionName);
        _messageTemplateService.Verify(s => s.CopyMessageTemplate(It.IsAny<MessageTemplate>()), Times.Never);
    }

    [TestMethod]
    public async Task CopyTemplate_Store_GlobalTemplate_CopiesAndAssignsToCurrentStore()
    {
        var template = new MessageTemplate { Id = "mt-1", Name = "N", LimitedToStores = false, Stores = [] };
        var copy = new MessageTemplate { Id = "mt-2", Name = "N" };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.HasAccess(template)).ReturnsAsync(false);
        _scope.Setup(s => s.DefaultStoreId).Returns("store-1");
        _messageTemplateService.Setup(s => s.GetAllMessageTemplates("", "N", 0, int.MaxValue)).ReturnsAsync(new PagedList<MessageTemplate>(new List<MessageTemplate>(), 0, int.MaxValue));
        _messageTemplateService.Setup(s => s.CopyMessageTemplate(template)).ReturnsAsync(copy);

        MessageTemplate? updated = null;
        _messageTemplateService.Setup(s => s.UpdateMessageTemplate(It.IsAny<MessageTemplate>()))
            .Callback<MessageTemplate>(t => updated = t)
            .Returns(Task.CompletedTask);

        var result = await CreateController().CopyTemplate(new MessageTemplateModel { Id = "mt-1" }) as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("Edit", result.ActionName);
        Assert.IsNotNull(updated);
        Assert.IsTrue(updated.LimitedToStores);
        CollectionAssert.AreEqual(new[] { "store-1" }, updated.Stores.ToArray());
    }

    [TestMethod]
    public async Task CopyTemplate_Admin_Unrestricted()
    {
        var template = new MessageTemplate { Id = "mt-1", Name = "N", LimitedToStores = true, Stores = ["store-1"] };
        var copy = new MessageTemplate { Id = "mt-2", Name = "N" };
        _messageTemplateService.Setup(s => s.GetMessageTemplateById("mt-1")).ReturnsAsync(template);
        _scope.Setup(s => s.DefaultStoreId).Returns((string?)null);
        _messageTemplateService.Setup(s => s.CopyMessageTemplate(template)).ReturnsAsync(copy);

        var result = await CreateController().CopyTemplate(new MessageTemplateModel { Id = "mt-1" }) as RedirectToActionResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("Edit", result.ActionName);
        _messageTemplateService.Verify(s => s.UpdateMessageTemplate(It.IsAny<MessageTemplate>()), Times.Never);
    }
}
