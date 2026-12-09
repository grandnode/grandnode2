using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Domain.Directory;
using Grand.Module.ScheduledTasks.BackgroundServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.BackgroundService;

[TestClass]
public class UpdateExchangeRateScheduleTaskTests
{
    private Mock<ICurrencyService> _currencyServiceMock;
    private Mock<IExchangeRateService> _exchangeRateServiceMock;
    private CurrencySettings _settings;
    private UpdateExchangeRateScheduleTask _task;

    public UpdateExchangeRateScheduleTaskTests()
    {
        _currencyServiceMock = new Mock<ICurrencyService>();
        _exchangeRateServiceMock = new Mock<IExchangeRateService>();
        _settings = new CurrencySettings();
        _task = new UpdateExchangeRateScheduleTask(_currencyServiceMock.Object, _exchangeRateServiceMock.Object,
            _settings);
    }

    [TestMethod]
    public async Task Execute_InvokeExpectedMethods()
    {
        _settings.AutoUpdateEnabled = true;
        _currencyServiceMock.Setup(c => c.GetPrimaryExchangeRateCurrency())
            .ReturnsAsync(new Currency { CurrencyCode = "EU" });
        _exchangeRateServiceMock.Setup(c => c.GetCurrencyLiveRates(It.IsAny<string>()))
            .ReturnsAsync(new List<Grand.Domain.Directory.ExchangeRate> { new() { CurrencyCode = "PL", Rate = 10 } });
        _currencyServiceMock.Setup(c => c.GetCurrencyByCode(It.IsAny<string>()))
            .ReturnsAsync(new Currency { Rate = 10 });
        await _task.Execute(CancellationToken.None);

        _currencyServiceMock.Verify(c => c.UpdateCurrency(It.IsAny<Currency>()), Times.Once);
    }

    [TestMethod]
    public async Task Execute_RateNotPositive_LeavesTheCurrency()
    {
        _settings.AutoUpdateEnabled = true;
        _currencyServiceMock.Setup(c => c.GetPrimaryExchangeRateCurrency())
            .ReturnsAsync(new Currency { CurrencyCode = "EU" });
        _exchangeRateServiceMock.Setup(c => c.GetCurrencyLiveRates(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Grand.Domain.Directory.ExchangeRate> {
                new() { CurrencyCode = "PL", Rate = 0 }, new() { CurrencyCode = "US", Rate = -1 }
            });
        _currencyServiceMock.Setup(c => c.GetCurrencyByCode(It.IsAny<string>()))
            .ReturnsAsync(new Currency { Rate = 10 });
        await _task.Execute(CancellationToken.None);

        _currencyServiceMock.Verify(c => c.UpdateCurrency(It.IsAny<Currency>()), Times.Never);
    }

    [TestMethod]
    public async Task Execute_AutoUpdateNotEnable_NotInvokeMethods()
    {
        _settings.AutoUpdateEnabled = false;
        await _task.Execute(CancellationToken.None);
        _currencyServiceMock.Verify(c => c.GetPrimaryExchangeRateCurrency(), Times.Never);
        _exchangeRateServiceMock.Verify(c => c.GetCurrencyLiveRates(It.IsAny<string>()), Times.Never);
        _currencyServiceMock.Verify(c => c.UpdateCurrency(It.IsAny<Currency>()), Times.Never);
    }
}