using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Cms;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Knowledgebase;
using Grand.Domain.Localization;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.SharedKernel.Attributes;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.Extensions;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Security.Authorization;
using Grand.Web.Common.Startup;
using Grand.Web.Events.Cache;
using Grand.Web.Extensions;
using Grand.Web.Models.Knowledgebase;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Grand.Web.Common.Localization;

namespace Grand.Web.Controllers;

[ApiGroup(SharedKernel.Extensions.ApiConstants.ApiGroupNameV2)]
public class KnowledgebaseController : BasePublicController
{
    private readonly IAclService _aclService;
    private readonly ICacheBase _cacheBase;
    private readonly CaptchaSettings _captchaSettings;
    private readonly CustomerSettings _customerSettings;
    private readonly IDateTimeService _dateTimeService;
    private readonly IKnowledgebaseService _knowledgebaseService;
    private readonly KnowledgebaseSettings _knowledgebaseSettings;
    private readonly LanguageSettings _languageSettings;
    private readonly ICmsMessageProviderService _cmsMessageProviderService;
    private readonly IRequestPermissionService _permissionService;
    private readonly IRequestTranslationService _translationService;
    private readonly IContextAccessor _contextAccessor;
    private readonly AccessControlConfig _accessControlConfig;

    public KnowledgebaseController(
        KnowledgebaseSettings knowledgebaseSettings,
        IKnowledgebaseService knowledgebaseService,
        IContextAccessor contextAccessor,
        ICacheBase cacheBase,
        IAclService aclService,
        IRequestTranslationService translationService,
        ICmsMessageProviderService cmsMessageProviderService,
        IDateTimeService dateTimeService,
        IRequestPermissionService permissionService,
        CustomerSettings customerSettings,
        CaptchaSettings captchaSettings,
        LanguageSettings languageSettings,
        AccessControlConfig accessControlConfig)
    {
        _knowledgebaseSettings = knowledgebaseSettings;
        _knowledgebaseService = knowledgebaseService;
        _contextAccessor = contextAccessor;
        _cacheBase = cacheBase;
        _aclService = aclService;
        _translationService = translationService;
        _captchaSettings = captchaSettings;
        _languageSettings = languageSettings;
        _cmsMessageProviderService = cmsMessageProviderService;
        _dateTimeService = dateTimeService;
        _customerSettings = customerSettings;
        _permissionService = permissionService;
        _accessControlConfig = accessControlConfig;
    }

    [HttpGet]
    public virtual IActionResult List()
    {
        if (!_knowledgebaseSettings.Enabled)
            return RedirectToRoute("HomePage");

        var model = new KnowledgebaseHomePageModel();

        return View("List", model);
    }

    [HttpGet]
    public virtual async Task<IActionResult> ArticlesByCategory(string categoryId)
    {
        if (!_knowledgebaseSettings.Enabled)
            return RedirectToRoute("HomePage");

        var category = await _knowledgebaseService.GetPublicKnowledgebaseCategory(categoryId,
            _contextAccessor.CatalogAccess());
        if (category == null)
        {
            //Check whether the current user has a "Manage knowledgebase" permission
            //It allows him to preview a category before publishing
            var hidden = await _knowledgebaseService.GetKnowledgebaseCategory(categoryId);
            if (hidden is { Published: false } &&
                _aclService.Authorize(hidden, _contextAccessor.WorkContext.CurrentCustomer) &&
                _aclService.Authorize(hidden, _contextAccessor.StoreContext.CurrentStore.Id) &&
                await _permissionService.Authorize(StandardPermission.ManageAccessAdminPanel) &&
                await _permissionService.Authorize(StandardPermission.ManageKnowledgebase))
                category = hidden;
            else
                return RedirectToAction("List");
        }

        var model = new KnowledgebaseHomePageModel();
        var articles = await _knowledgebaseService.GetPublicKnowledgebaseArticlesByCategory(categoryId,
            _contextAccessor.CatalogAccess());
        articles.ForEach(x => model.Items.Add(new KnowledgebaseItemModel {
            Name = x.GetTranslation(y => y.Name, _contextAccessor.WorkContext.WorkingLanguage.Id),
            Id = x.Id,
            SeName = x.GetTranslation(y => y.SeName, _contextAccessor.WorkContext.WorkingLanguage.Id),
            IsArticle = true
        }));

        //display "edit" (manage) link
        if (await _permissionService.Authorize(StandardPermission.ManageAccessAdminPanel) &&
            await _permissionService.Authorize(StandardPermission.ManageKnowledgebase))
            DisplayEditLink(Url.Action("EditCategory", "Knowledgebase", new { id = categoryId, area = "Admin" }));

        model.CurrentCategoryId = categoryId;

        model.CurrentCategoryDescription = category.GetTranslation(y => y.Description, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.CurrentCategoryMetaDescription =
            category.GetTranslation(y => y.MetaDescription, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.CurrentCategoryMetaKeywords =
            category.GetTranslation(y => y.MetaKeywords, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.CurrentCategoryMetaTitle = category.GetTranslation(y => y.MetaTitle, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.CurrentCategoryName = category.GetTranslation(y => y.Name, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.CurrentCategorySeName = category.GetTranslation(y => y.SeName, _contextAccessor.WorkContext.WorkingLanguage.Id);

        var breadcrumbCacheKey = string.Format(CacheKeyConst.KNOWLEDGEBASE_CATEGORY_BREADCRUMB_KEY, category.Id,
            _accessControlConfig.GetCustomerGroupsCacheKey(_contextAccessor.WorkContext.CurrentCustomer),
            _contextAccessor.StoreContext.CurrentStore.Id,
            _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.CategoryBreadcrumb = await _cacheBase.GetAsync(breadcrumbCacheKey, async () =>
            (await GetCategoryBreadCrumb(category))
            .Select(catBr => new KnowledgebaseCategoryModel {
                Id = catBr.Id,
                Name = catBr.GetTranslation(x => x.Name, _contextAccessor.WorkContext.WorkingLanguage.Id),
                SeName = catBr.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id)
            })
            .ToList()
        );

        return View("List", model);
    }

    [HttpGet]
    public virtual async Task<IActionResult> ItemsByKeyword(string keyword)
    {
        if (!_knowledgebaseSettings.Enabled)
            return RedirectToRoute("HomePage");

        var model = new KnowledgebaseHomePageModel();

        if (!string.IsNullOrEmpty(keyword))
        {
            var access = _contextAccessor.CatalogAccess();
            var categories = await _knowledgebaseService.GetPublicKnowledgebaseCategoriesByKeyword(keyword, access);
            var allCategories = await _knowledgebaseService.GetPublicKnowledgebaseCategories(access);
            categories.ForEach(x => model.Items.Add(new KnowledgebaseItemModel {
                Name = x.GetTranslation(y => y.Name, _contextAccessor.WorkContext.WorkingLanguage.Id),
                Id = x.Id,
                SeName = x.GetTranslation(y => y.SeName, _contextAccessor.WorkContext.WorkingLanguage.Id),
                IsArticle = false,
                FormattedBreadcrumbs = x.GetFormattedBreadCrumb(allCategories, ">")
            }));

            var articles = await _knowledgebaseService.GetPublicKnowledgebaseArticlesByKeyword(keyword, access);
            foreach (var item in articles)
            {
                var kbm = new KnowledgebaseItemModel {
                    Name = item.GetTranslation(y => y.Name, _contextAccessor.WorkContext.WorkingLanguage.Id),
                    Id = item.Id,
                    SeName = item.GetTranslation(y => y.SeName, _contextAccessor.WorkContext.WorkingLanguage.Id),
                    IsArticle = true,
                    FormattedBreadcrumbs =
                        allCategories.FirstOrDefault(x => x.Id == item.ParentCategoryId)
                            ?.GetFormattedBreadCrumb(allCategories, ">") +
                        " > " + item.GetTranslation(y => y.Name, _contextAccessor.WorkContext.WorkingLanguage.Id)
                };
                model.Items.Add(kbm);
            }
        }

        model.CurrentCategoryId = "[NONE]";
        model.SearchKeyword = keyword;

        return View("List", model);
    }

    [HttpGet]
    public virtual async Task<IActionResult> KnowledgebaseArticle(string articleId,
        [FromServices] ICustomerService customerService)
    {
        if (!_knowledgebaseSettings.Enabled)
            return RedirectToRoute("HomePage");

        var customer = _contextAccessor.WorkContext.CurrentCustomer;
        var article = await _knowledgebaseService.GetKnowledgebaseArticle(articleId);
        if (article == null)
            return RedirectToAction("List");

        //an unpublished article is answered like a missing one, unless the current user has
        //a "Manage knowledgebase" permission: it allows him to preview an article before publishing
        if (!article.Published &&
            !(await _permissionService.Authorize(StandardPermission.ManageAccessAdminPanel) &&
              await _permissionService.Authorize(StandardPermission.ManageKnowledgebase)))
            return RedirectToAction("List");

        //ACL (access control list)
        if (!_aclService.Authorize(article, customer))
            return NotFound();

        //Store acl
        if (!_aclService.Authorize(article, _contextAccessor.StoreContext.CurrentStore.Id))
            return NotFound();

        //display "edit" (manage) link
        if (await _permissionService.Authorize(StandardPermission.ManageAccessAdminPanel) &&
            await _permissionService.Authorize(StandardPermission.ManageKnowledgebase))
            DisplayEditLink(Url.Action("EditArticle", "Knowledgebase", new { id = article.Id, area = "Admin" }));

        var model = new KnowledgebaseArticleModel();

        await PrepareKnowledgebaseArticleModel(model, article, customerService);
        return View("Article", model);
    }

    private async Task PrepareKnowledgebaseArticleModel(KnowledgebaseArticleModel model, KnowledgebaseArticle article,
        ICustomerService customerService)
    {
        model.Content = article.GetTranslation(y => y.Content, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.Name = article.GetTranslation(y => y.Name, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.Id = article.Id;
        model.ParentCategoryId = article.ParentCategoryId;
        model.SeName = article.GetTranslation(y => y.SeName, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.AllowComments = article.AllowComments;
        model.AddNewComment.DisplayCaptcha = _captchaSettings.Enabled && _captchaSettings.ShowOnArticleCommentPage;

        model.MetaTitle = article.GetTranslation(y => y.MetaTitle, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.MetaDescription = article.GetTranslation(y => y.MetaDescription, _contextAccessor.WorkContext.WorkingLanguage.Id);
        model.MetaKeywords = article.GetTranslation(y => y.MetaKeywords, _contextAccessor.WorkContext.WorkingLanguage.Id);

        var articleComments = await _knowledgebaseService.GetArticleCommentsByArticleId(article.Id);
        foreach (var ac in articleComments)
        {
            var customer = await customerService.GetCustomerById(ac.CustomerId);
            var commentModel = new KnowledgebaseArticleCommentModel {
                Id = ac.Id,
                CustomerId = ac.CustomerId,
                CustomerName = customer.FormatUserName(_customerSettings.CustomerNameFormat),
                CommentText = ac.CommentText,
                CreatedOn = _dateTimeService.ConvertToUserTime(ac.CreatedOnUtc, DateTimeKind.Utc)
            };
            model.Comments.Add(commentModel);
        }

        foreach (var id in article.RelatedArticles)
        {
            var a = await _knowledgebaseService.GetPublicKnowledgebaseArticle(id, _contextAccessor.CatalogAccess());
            if (a != null)
                model.RelatedArticles.Add(new KnowledgebaseArticleModel {
                    SeName = a.SeName,
                    Id = a.Id,
                    Name = a.Name
                });
        }

        var category = await _knowledgebaseService.GetKnowledgebaseCategory(article.ParentCategoryId);
        if (category != null)
        {
            var breadcrumbCacheKey = string.Format(CacheKeyConst.KNOWLEDGEBASE_CATEGORY_BREADCRUMB_KEY,
                article.ParentCategoryId,
                _accessControlConfig.GetCustomerGroupsCacheKey(_contextAccessor.WorkContext.CurrentCustomer),
                _contextAccessor.StoreContext.CurrentStore.Id,
                _contextAccessor.WorkContext.WorkingLanguage.Id);
            model.CategoryBreadcrumb = await _cacheBase.GetAsync(breadcrumbCacheKey, async () =>
                (await GetCategoryBreadCrumb(category))
                .Select(catBr => new KnowledgebaseCategoryModel {
                    Id = catBr.Id,
                    Name = catBr.GetTranslation(x => x.Name, _contextAccessor.WorkContext.WorkingLanguage.Id),
                    SeName = catBr.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id)
                })
                .ToList()
            );
        }
    }

    [EnableRateLimiting(GrandCommonStartup.StorefrontFormRateLimitPolicy)]
    [HttpPost]
    [DenySystemAccount]
    public virtual async Task<IActionResult> ArticleCommentAdd(KnowledgebaseArticleModel model,
        [FromServices] ICustomerService customerService)
    {
        if (!_knowledgebaseSettings.Enabled)
            return RedirectToRoute("HomePage");

        var article = await _knowledgebaseService.GetPublicKnowledgebaseArticle(model.ArticleId,
            _contextAccessor.CatalogAccess());
        if (article is not { AllowComments: true })
            return RedirectToRoute("HomePage");

        if (ModelState.IsValid)
        {
            var customer = _contextAccessor.WorkContext.CurrentCustomer;
            var comment = new KnowledgebaseArticleComment {
                ArticleId = article.Id,
                CustomerId = customer.Id,
                CommentText = model.AddNewComment.CommentText,
                ArticleTitle = article.Name
            };
            await _knowledgebaseService.InsertArticleComment(comment);

            if (!customer.HasContributions) await customerService.UpdateContributions(customer);

            //notify a store owner
            if (_knowledgebaseSettings.NotifyAboutNewArticleComments)
                await _cmsMessageProviderService.SendArticleCommentMessage(article, comment,
                    _languageSettings.DefaultAdminLanguageId, host: _contextAccessor.StoreContext.CurrentHost);

            //The text boxes should be cleared after a comment has been posted
            //That' why we reload the page
            TempData["Grand.knowledgebase.addarticlecomment.result"] =
                _translationService.GetResource("Knowledgebase.Article.Comments.SuccessfullyAdded");
            return RedirectToRoute("KnowledgebaseArticle",
                new { SeName = article.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id) });
        }

        //If we got this far, something failed, redisplay form
        await PrepareKnowledgebaseArticleModel(model, article, customerService);
        return View("Article", model);
    }

    private async Task<IList<KnowledgebaseCategory>> GetCategoryBreadCrumb(KnowledgebaseCategory category, bool showHidden = false)
    {
        ArgumentNullException.ThrowIfNull(category);

        var result = new List<KnowledgebaseCategory>();

        //used to prevent circular references
        var alreadyProcessedCategoryIds = new List<string>();

        KnowledgebaseCategory? current = category;
        while (current != null && //not null                
               (showHidden || current.Published) && //published
               (showHidden || _aclService.Authorize(current, _contextAccessor.WorkContext.CurrentCustomer)) && //ACL
               (showHidden || _aclService.Authorize(current, _contextAccessor.StoreContext.CurrentStore.Id)) && //Store acl
               !alreadyProcessedCategoryIds.Contains(current.Id)) //prevent circular references
        {
            result.Add(current);

            alreadyProcessedCategoryIds.Add(current.Id);

            current = await _knowledgebaseService.GetKnowledgebaseCategory(current.ParentCategoryId);
        }

        result.Reverse();
        return result;
    }
}