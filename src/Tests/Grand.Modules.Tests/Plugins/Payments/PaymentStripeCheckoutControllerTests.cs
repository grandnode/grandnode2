using System.Text;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Domain.Payments;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Payments.StripeCheckout;
using Payments.StripeCheckout.Controllers;
using Payments.StripeCheckout.Services;

namespace Grand.Modules.Tests.Plugins.Payments;

[TestClass]
public class PaymentStripeCheckoutControllerTests
{
    private readonly PaymentStripeCheckoutController _controller;
    private readonly Mock<ILogger<PaymentStripeCheckoutController>> _logger = new();
    private readonly Mock<IStripeCheckoutService> _stripeCheckoutService = new();

    public PaymentStripeCheckoutControllerTests()
    {
        _controller = new PaymentStripeCheckoutController(_logger.Object, Mock.Of<IPaymentTransactionService>(),
            new PaymentSettings(), new StripeCheckoutPaymentSettings(), _stripeCheckoutService.Object);
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["Stripe-Signature"] = "t=1,v1=00";
        httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
    }

    [TestMethod]
    public async Task WebHook_EventFails_LogsTheErrorAndAnswersWithoutItsMessage()
    {
        _stripeCheckoutService.Setup(x => x.WebHookProcessPayment(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("internal details"));

        var result = await _controller.WebHook();

        //Stripe sends the event again on an error answer, which carries nothing of the exception
        Assert.IsInstanceOfType<BadRequestResult>(result);
        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.Is<InvalidOperationException>(e => e.Message == "internal details"),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [TestMethod]
    public async Task WebHook_EventProcessed_AnswersOk()
    {
        _stripeCheckoutService.Setup(x => x.WebHookProcessPayment("t=1,v1=00", "{}")).ReturnsAsync(true);

        var result = await _controller.WebHook();

        Assert.IsInstanceOfType<OkResult>(result);
    }
}
