using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Permissions;
using Grand.Domain.Tasks;
using Grand.Web.AdminShared.Extensions.Mapping;
using Grand.Web.AdminShared.Models.Tasks;
using Grand.Web.Common.DataSource;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Infrastructure;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Grand.Web.Common.Localization;

namespace Grand.Web.Admin.Controllers;

[PermissionAuthorize(PermissionSystemName.ScheduleTasks)]
public class ScheduleTaskController : BaseAdminController
{
    #region Constructors

    public ScheduleTaskController(
        IScheduleTaskService scheduleTaskService,
        IRequestTranslationService translationService,
        IDateTimeService dateTimeService,
        IStoreService storeService,
        IHostApplicationLifetime applicationLifetime,
        ILogger<ScheduleTaskController> logger,
        ScheduleTaskRunner scheduleTaskRunner)
    {
        _scheduleTaskService = scheduleTaskService;
        _translationService = translationService;
        _dateTimeService = dateTimeService;
        _storeService = storeService;
        _applicationLifetime = applicationLifetime;
        _logger = logger;
        _scheduleTaskRunner = scheduleTaskRunner;
    }

    #endregion

    #region Fields

    private readonly IScheduleTaskService _scheduleTaskService;
    private readonly IRequestTranslationService _translationService;
    private readonly IDateTimeService _dateTimeService;
    private readonly IStoreService _storeService;
    private readonly IHostApplicationLifetime _applicationLifetime;
    private readonly ILogger<ScheduleTaskController> _logger;
    private readonly ScheduleTaskRunner _scheduleTaskRunner;

    #endregion

    #region Utility

    [NonAction]
    protected virtual ScheduleTaskModel PrepareScheduleTaskModel(ScheduleTask task)
    {
        var model = task.ToModel(_dateTimeService);
        return model;
    }

    [NonAction]
    protected virtual async Task<ScheduleTaskModel> PrepareStores(ScheduleTaskModel model)
    {
        model.AvailableStores.Add(new SelectListItem
            { Text = _translationService.GetResource("Admin.Common.Select"), Value = "" });
        foreach (var s in await _storeService.GetAllStores())
            model.AvailableStores.Add(new SelectListItem { Text = s.Shortcut, Value = s.Id });

        return model;
    }

    #endregion

    #region Methods

    public IActionResult Index()
    {
        return RedirectToAction("List");
    }

    public IActionResult List()
    {
        return View();
    }

    [PermissionAuthorizeAction(PermissionActionName.List)]
    [HttpPost]
    public async Task<IActionResult> List(DataSourceRequest command)
    {
        var models = (await _scheduleTaskService.GetAllTasks())
            .Select(PrepareScheduleTaskModel)
            .ToList();
        var gridModel = new DataSourceResult {
            Data = models,
            Total = models.Count
        };
        return Json(gridModel);
    }

    [PermissionAuthorizeAction(PermissionActionName.Preview)]
    [HttpGet]
    public async Task<IActionResult> EditScheduler(string? id)
    {
        var task = await _scheduleTaskService.GetTaskById(id)
            ?? throw new ArgumentException("No task found with the specified id");
        var model = task.ToModel(_dateTimeService);
        model = await PrepareStores(model);
        return View(model);
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    [HttpPost]
    [ArgumentNameFilter(KeyName = "save-continue", Argument = "continueEditing")]
    public async Task<IActionResult> EditScheduler(ScheduleTaskModel model, bool continueEditing)
    {
        var scheduleTask = await _scheduleTaskService.GetTaskById(model.Id)
            ?? throw new ArgumentException("No task found with the specified id");
        if (ModelState.IsValid)
        {
            scheduleTask = model.ToEntity(scheduleTask);
            await _scheduleTaskService.UpdateTask(scheduleTask);
            Success(_translationService.GetResource("Admin.System.ScheduleTasks.Updated"));
            if (continueEditing) return await EditScheduler(model.Id);
            return RedirectToAction("List");
        }

        model.ScheduleTaskName = scheduleTask.ScheduleTaskName;        
        model = await PrepareStores(model);
        Error(ModelState);

        return View(model);
    }

    //a post with the antiforgery token: running a task changes data and sends messages
    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> RunNow(string id)
    {
        try
        {
            var scheduleTask = await _scheduleTaskService.GetTaskById(id);
            if (scheduleTask == null) throw new Exception("Schedule task cannot be loaded");
           
            var task = HttpContext.RequestServices.GetKeyedService<IScheduleTask>(scheduleTask.ScheduleTaskName);
            if (task != null)
            {
                //the scheduler's claimed run: it never overlaps a scheduled run of the task on any instance,
                //runs with the task's store, and records only its result, so an edit of the task saved
                //meanwhile stays. Stopped only when the application stops - not when the browser or a proxy
                //gives up on a long request, which would leave the run half done
                var result = await _scheduleTaskRunner.Run(HttpContext.RequestServices, scheduleTask, task,
                    false, _logger, _applicationLifetime.ApplicationStopping);
                if (!result.Claimed)
                    Warning(_translationService.GetResource("Admin.System.ScheduleTasks.RunNow.Running"));
                else if (result.Succeeded)
                    Success(_translationService.GetResource("Admin.System.ScheduleTasks.RunNow.Done"));
                else if (result.Error != null)
                    Error($"Error while running the {scheduleTask.ScheduleTaskName} schedule task {result.Error.Message}");
                else
                    Warning($"The {scheduleTask.ScheduleTaskName} schedule task stopped before it finished");
            }
            else
            {
                _logger.LogError("The {ScheduleTaskName} schedule task has not been registered",
                    scheduleTask.ScheduleTaskName);
                Error($"Task {scheduleTask.ScheduleTaskName} has not been registered");
            }
        }
        catch (Exception exc)
        {
            Error(exc);
        }

        return RedirectToAction("List");
    }

    #endregion
}