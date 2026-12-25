using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Domain.Directory;
using Grand.Domain.Tasks;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Grand.Module.ScheduledTasks.BackgroundServices;

/// <summary>
///     Represents a task for updating exchange rates
/// </summary>
public class UpdateExchangeRateScheduleTask : ScheduleTask, IScheduleTask
{
    private readonly ICurrencyService _currencyService;
    private readonly CurrencySettings _currencySettings;
    private readonly IExchangeRateService _exchangeRateService;
    private readonly ILogger<UpdateExchangeRateScheduleTask> _logger;

    public UpdateExchangeRateScheduleTask(
        ICurrencyService currencyService,
        IExchangeRateService exchangeRateService,
        CurrencySettings currencySettings,
        ILogger<UpdateExchangeRateScheduleTask> logger)
    {
        _currencyService = currencyService;
        _exchangeRateService = exchangeRateService;
        _currencySettings = currencySettings;
        _logger = logger;
    }

    /// <summary>
    ///     Executes a task
    /// </summary>
    public async Task Execute(CancellationToken cancellationToken)
    {
        if (!_currencySettings.AutoUpdateEnabled)
            return;

        var primaryCurrency = await _currencyService.GetPrimaryExchangeRateCurrency() ??
                              throw new GrandException("The primary exchange rate currency is not set");
        var primaryCurrencyCode = primaryCurrency.CurrencyCode;
        var exchangeRates = await _exchangeRateService.GetCurrencyLiveRates(primaryCurrencyCode, cancellationToken);

        foreach (var exchangeRate in exchangeRates)
        {
            var currency = await _currencyService.GetCurrencyByCode(exchangeRate.CurrencyCode);
            if (currency == null) continue;
            //a rate of 0 or less, NaN or Infinity would be copied into every new order
            if (!double.IsFinite(exchangeRate.Rate) || exchangeRate.Rate <= 0)
            {
                _logger.LogWarning("UpdateExchangeRateScheduleTask - skipped the rate {Rate} the provider returned for {CurrencyCode}",
                    exchangeRate.Rate, exchangeRate.CurrencyCode);
                continue;
            }
            currency.Rate = exchangeRate.Rate;
            await _currencyService.UpdateCurrency(currency);
        }
    }
}