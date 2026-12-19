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
        ILogger<ScheduleTaskController> logger)
    {
        _scheduleTaskService = scheduleTaskService;
        _translationService = translationService;
        _dateTimeService = dateTimeService;
        _storeService = storeService;
        _applicationLifetime = applicationLifetime;
        _logger = logger;
    }

    #endregion

    #region Fields

    private readonly IScheduleTaskService _scheduleTaskService;
    private readonly IRequestTranslationService _translationService;
    private readonly IDateTimeService _dateTimeService;
    private readonly IStoreService _storeService;
    private readonly IHostApplicationLifetime _applicationLifetime;
    private readonly ILogger<ScheduleTaskController> _logger;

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

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> RunNow(string id, [FromServices] IServiceScopeFactory scopeFactory)
    {
        try
        {
            var scheduleTask = await _scheduleTaskService.GetTaskById(id);
            if (scheduleTask == null) throw new Exception("Schedule task cannot be loaded");

            var task = HttpContext.RequestServices.GetRequiredKeyedService<IScheduleTask>(scheduleTask.ScheduleTaskName);
            if (task != null)
            {
                //claimed like a scheduled run: refused while a run on any instance holds the lease,
                //and the scheduled runner skips the task until this run ends. The id is new for each
                //run, so two manual runs on one instance never take over each other's lease
                var instanceId = Guid.NewGuid().ToString("N");
                var runStartUtc = DateTime.UtcNow;
                var leasedUntilUtc = runStartUtc.Add(ScheduleTaskLease.Duration);
                if (!await _scheduleTaskService.TryClaimTaskRun(scheduleTask.Id, scheduleTask.LastStartUtc,
                        runStartUtc, leasedUntilUtc, instanceId))
                {
                    Error(_translationService.GetResource("Admin.System.ScheduleTasks.RunNow.AlreadyRunning"));
                    return RedirectToAction("List");
                }

                var succeeded = false;
                //stopped only when the application stops or the lease is lost - not when the browser
                //or a proxy gives up on a long request, which would leave the run half done
                using var leaseCts =
                    CancellationTokenSource.CreateLinkedTokenSource(_applicationLifetime.ApplicationStopping);
                var leaseRenewal = ScheduleTaskLease.Renew(scopeFactory, scheduleTask.Id,
                    scheduleTask.ScheduleTaskName, instanceId, leasedUntilUtc, ScheduleTaskLease.Duration,
                    ScheduleTaskLease.RenewInterval, _logger, leaseCts);
                try
                {
                    await task.Execute(leaseCts.Token);
                    succeeded = true;
                    Success(_translationService.GetResource("Admin.System.ScheduleTasks.RunNow.Done"));
                }
                catch (OperationCanceledException exc) when (leaseCts.IsCancellationRequested)
                {
                    //the application is stopping or the lease was lost - another instance may run the task
                    //now, so this run stopped. Not a task error
                    _logger.LogWarning(exc, "Task {ScheduleTaskName} stopped before it finished",
                        scheduleTask.ScheduleTaskName);
                    Warning(_translationService.GetResource("Admin.System.ScheduleTasks.RunNow.Stopped"));
                }
                catch (Exception exc)
                {
                    _logger.LogError(exc, "Error while running the {ScheduleTaskName} schedule task",
                        scheduleTask.ScheduleTaskName);
                    Error($"Error while running the {scheduleTask.ScheduleTaskName} schedule task {exc.Message}");
                }
                finally
                {
                    await leaseCts.CancelAsync();
                    await leaseRenewal;
                }

                //records the result and releases the lease - only the result fields, so changes
                //saved on the edit screen during the run are kept
                await _scheduleTaskService.CompleteTaskRun(scheduleTask.Id, instanceId, succeeded,
                    DateTime.UtcNow, false);
            }
            else
            {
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