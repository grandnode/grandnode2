using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Messages.Commands;
using Grand.Business.Messages.Services;
using Grand.Domain.Common;
using Grand.Domain.Localization;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Mediator;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Messages.Tests.Services;

/// <summary>
///     The calendar file of an order's reservations, attached to the order placed e-mail of the customer
/// </summary>
[TestClass]
public class OrderMessageProviderServiceCalendarTests
{
    private readonly Mock<IMediator> _mediatorMock;
    private readonly List<QueuedEmail> _queued = [];
    private readonly OrderMessageProviderService _service;

    private readonly Order _order = new() {
        Id = "o1", StoreId = "store1", OrderNumber = 7, CustomerLanguageId = "en",
        BillingAddress = new Address { Email = "customer@example.com" }
    };

    public OrderMessageProviderServiceCalendarTests()
    {
        var messageTemplateServiceMock = new Mock<IMessageTemplateService>();
        messageTemplateServiceMock.Setup(x => x.GetMessageTemplateByName(It.IsAny<string>(), "store1"))
            .ReturnsAsync(new MessageTemplate { IsActive = true, Subject = "Order", Body = "Body" });
        var queuedEmailService = new Mock<IQueuedEmailService>();
        queuedEmailService.Setup(x => x.InsertQueuedEmail(It.IsAny<QueuedEmail>())).Callback<QueuedEmail>(_queued.Add);
        var languageService = new Mock<ILanguageService>();
        languageService.Setup(x => x.GetLanguageById(It.IsAny<string>()))
            .ReturnsAsync(new Language { Id = "en", Published = true });
        var emailAccountService = new Mock<IEmailAccountService>();
        emailAccountService.Setup(x => x.GetEmailAccountById(It.IsAny<string>()))
            .ReturnsAsync(new EmailAccount { Id = "ea", Email = "shop@example.com", DisplayName = "Shop" });
        var storeService = new Mock<IStoreService>();
        storeService.Setup(x => x.GetStoreById("store1"))
            .ReturnsAsync(new Store { Id = "store1", Url = "https://store.example/" });
        _mediatorMock = new Mock<IMediator>();

        var lookup = new MessageLookupService(messageTemplateServiceMock.Object, languageService.Object,
            emailAccountService.Object, storeService.Object, new EmailAccountSettings());
        _service = new OrderMessageProviderService(lookup, new MessageProviderService(queuedEmailService.Object),
            new Mock<IDownloadService>().Object, _mediatorMock.Object,
            NullLogger<OrderMessageProviderService>.Instance);
    }

    [TestMethod]
    public async Task SendOrderPlaced_Reservations_CalendarAttached()
    {
        var calendar = new EmailAttachment
            { FileName = "reservations.ics", ContentType = "text/calendar", Content = [1] };
        _mediatorMock.Setup(x => x.Send(It.Is<GetReservationCalendarCommand>(c =>
                c.Order == _order && c.Store.Id == "store1" && c.Language.Id == "en"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(calendar);

        var result = await _service.SendOrderPlacedCustomerMessage(_order, null, "en");

        Assert.AreEqual(1, result);
        Assert.AreSame(calendar, _queued.Single().AttachedFiles.Single());
    }

    [TestMethod]
    public async Task SendOrderPlaced_NoReservation_NoCalendar()
    {
        _mediatorMock.Setup(x => x.Send(It.IsAny<GetReservationCalendarCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailAttachment?)null);

        await _service.SendOrderPlacedCustomerMessage(_order, null, "en");

        Assert.IsEmpty(_queued.Single().AttachedFiles);
    }

    [TestMethod]
    public async Task SendOrderPlaced_CalendarFails_EmailSentWithoutIt()
    {
        _mediatorMock.Setup(x => x.Send(It.IsAny<GetReservationCalendarCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());

        var result = await _service.SendOrderPlacedCustomerMessage(_order, null, "en");

        Assert.AreEqual(1, result);
        Assert.IsEmpty(_queued.Single().AttachedFiles);
    }

    [TestMethod]
    public async Task SendOrderPlaced_NoBillingEmail_CalendarNotMade()
    {
        _order.BillingAddress!.Email = "";

        var result = await _service.SendOrderPlacedCustomerMessage(_order, null, "en");

        Assert.AreEqual(0, result);
        _mediatorMock.Verify(x => x.Send(It.IsAny<GetReservationCalendarCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task SendOrderPaid_NoCalendar()
    {
        await _service.SendOrderPaidCustomerMessage(_order, null, "en");

        Assert.IsEmpty(_queued.Single().AttachedFiles);
        _mediatorMock.Verify(x => x.Send(It.IsAny<GetReservationCalendarCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
