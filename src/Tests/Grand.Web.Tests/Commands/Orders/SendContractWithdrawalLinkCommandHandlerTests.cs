using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Infrastructure.Caching;
using Grand.Web.Commands.Handler.Orders;
using Grand.Web.Commands.Models.Orders;
using Grand.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Commands.Orders;

/// <summary>
///     The link to confirm a withdrawal goes to the order's address the visitor named, at most once a while per order
/// </summary>
[TestClass]
public class SendContractWithdrawalLinkCommandHandlerTests
{
    private readonly SendContractWithdrawalLinkCommandHandler _handler;
    private readonly ContractWithdrawalLinkService _links = new(new EphemeralDataProtectionProvider());
    private readonly Mock<IOrderMessageProviderService> _messages;
    private readonly Order _order = new() { Id = "o1", StoreId = "s1" };
    private string? _sentTo;
    private string? _sentToken;
    private int _queued = 1;

    public SendContractWithdrawalLinkCommandHandlerTests()
    {
        _messages = new Mock<IOrderMessageProviderService>();
        _messages.Setup(x => x.SendContractWithdrawalLinkCustomerMessage(It.IsAny<Order>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<DomainHost>()))
            .Callback<Order, string, string, DomainHost>((_, email, token, _) =>
            {
                _sentTo = email;
                _sentToken = token;
            })
            .ReturnsAsync(() => _queued);

        //the cache runs what it is asked to acquire once per key, as within its expiry
        var seen = new HashSet<string>();
        var cache = new Mock<ICacheBase>();
        cache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<Func<Task<bool>>>(), It.IsAny<int>()))
            .Returns<string, Func<Task<bool>>, int>(async (key, acquire, _) => !seen.Add(key) || await acquire());
        cache.Setup(x => x.RemoveAsync(It.IsAny<string>(), It.IsAny<bool>()))
            .Callback<string, bool>((key, _) => seen.Remove(key))
            .Returns(Task.CompletedTask);

        _handler = new SendContractWithdrawalLinkCommandHandler(_links, _messages.Object, cache.Object,
            NullLogger<SendContractWithdrawalLinkCommandHandler>.Instance);
    }

    private Task<bool> Send()
    {
        return _handler.Handle(new SendContractWithdrawalLinkCommand {
            Order = _order, Name = " Ann Smith ", Email = " ann@example.com ", Host = new DomainHost()
        }, CancellationToken.None);
    }

    [TestMethod]
    public async Task Handle_SentToTheNamedAddressWithTheWithdrawalInTheToken()
    {
        Assert.IsTrue(await Send());

        Assert.AreEqual("ann@example.com", _sentTo);
        Assert.AreEqual(new ContractWithdrawalLink("o1", "Ann Smith", "ann@example.com"), _links.Read(_sentToken, "s1"));
    }

    [TestMethod]
    public async Task Handle_AskedAgainSoon_NoSecondMail()
    {
        await Send();

        Assert.IsFalse(await Send());

        _messages.Verify(x => x.SendContractWithdrawalLinkCustomerMessage(It.IsAny<Order>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<DomainHost>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_NotQueued_FreeToAskAgain()
    {
        //e.g. the store deactivated the template
        _queued = 0;
        Assert.IsFalse(await Send());

        _queued = 1;
        Assert.IsTrue(await Send());
    }

    [TestMethod]
    public async Task Handle_SendingFails_FalseWithoutThrowing()
    {
        _messages.Setup(x => x.SendContractWithdrawalLinkCustomerMessage(It.IsAny<Order>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<DomainHost>()))
            .ThrowsAsync(new InvalidOperationException("smtp"));

        Assert.IsFalse(await Send());
    }

    [TestMethod]
    public void Token_OfAnotherStoreOrChanged_NotRead()
    {
        var token = _links.Token(_order, "Ann Smith", "ann@example.com");

        Assert.IsNull(_links.Read(token, "s2"));
        Assert.IsNull(_links.Read(token + "x", "s1"));
        Assert.IsNull(_links.Read(null, "s1"));
        //a token of the guest order link is protected for another purpose
        Assert.IsNull(_links.Read(new EphemeralDataProtectionProvider().CreateProtector("other").Protect("o1"), "s1"));
    }
}
