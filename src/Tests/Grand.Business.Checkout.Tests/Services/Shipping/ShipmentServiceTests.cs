using Grand.Business.Checkout.Services.Shipping;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Data;
using Grand.Domain.Shipping;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Services.Shipping;

[TestClass]
public class ShipmentServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private Mock<IRepository<Shipment>> _repositoryMock;
    private Mock<IRepository<ShipmentNote>> _repositoryShipmentNoteMock;
    private IShipmentService _service;

    public ShipmentServiceTests()
    {
        _repositoryMock = new Mock<IRepository<Shipment>>();
        _repositoryShipmentNoteMock = new Mock<IRepository<ShipmentNote>>();
        _mediatorMock = new Mock<IMediator>();
        _service = new ShipmentService(_repositoryMock.Object, _repositoryShipmentNoteMock.Object,
            _mediatorMock.Object);
    }

    [TestMethod]
    public async Task InsertShipment_InvokeExpectedMethods()
    {
        await _service.InsertShipment(new Shipment());
        _repositoryMock.Verify(c => c.InsertAsync(It.IsAny<Shipment>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Shipment>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task InsertShipment_AssignsNextShipmentNumber()
    {
        _repositoryMock.Setup(c => c.Table).Returns(new List<Shipment>().AsQueryable());
        _repositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41);

        var shipment = new Shipment();
        await _service.InsertShipment(shipment);

        Assert.AreEqual(42, shipment.ShipmentNumber);
    }

    [TestMethod]
    public async Task InsertShipment_NoShipmentsYet_AssignsFirstShipmentNumber()
    {
        _repositoryMock.Setup(c => c.Table).Returns(new List<Shipment>().AsQueryable());
        _repositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var shipment = new Shipment();
        await _service.InsertShipment(shipment);

        Assert.AreEqual(1, shipment.ShipmentNumber);
    }

    [TestMethod]
    public async Task InsertShipment_ShipmentNumberTakenByAnotherInsert_ReadsItAgainAndRetries()
    {
        _repositoryMock.Setup(c => c.Table).Returns(new List<Shipment>().AsQueryable());
        _repositoryMock.SetupSequence(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41)
            .ReturnsAsync(42);

        var shipment = new Shipment();
        _repositoryMock.SetupSequence(c => c.InsertAsync(It.IsAny<Shipment>()))
            .Throws(new DuplicateKeyGrandException())
            .ReturnsAsync(shipment);

        await _service.InsertShipment(shipment);

        Assert.AreEqual(43, shipment.ShipmentNumber);
        _repositoryMock.Verify(c => c.InsertAsync(It.IsAny<Shipment>()), Times.Exactly(2));
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Shipment>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task InsertShipment_ShipmentNumberTakenOnEveryAttempt_ThrowsAndDoesNotNotify()
    {
        _repositoryMock.Setup(c => c.Table).Returns(new List<Shipment>().AsQueryable());
        _repositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41);
        _repositoryMock.Setup(c => c.InsertAsync(It.IsAny<Shipment>()))
            .Throws(new DuplicateKeyGrandException());

        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(async () =>
            await _service.InsertShipment(new Shipment()));

        _repositoryMock.Verify(c => c.InsertAsync(It.IsAny<Shipment>()), Times.Exactly(5));
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Shipment>>(), default), Times.Never);
    }

    [TestMethod]
    public async Task UpdateShipment_InvokeExpectedMethods()
    {
        await _service.UpdateShipment(new Shipment());
        _repositoryMock.Verify(c => c.UpdateAsync(It.IsAny<Shipment>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Shipment>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task DeleteShipment_InvokeExpectedMethods()
    {
        await _service.DeleteShipment(new Shipment());
        _repositoryMock.Verify(c => c.DeleteAsync(It.IsAny<Shipment>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<Shipment>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task DeleteShipmentNote_InvokeExpectedMethods()
    {
        await _service.DeleteShipmentNote(new ShipmentNote());
        _repositoryShipmentNoteMock.Verify(c => c.DeleteAsync(It.IsAny<ShipmentNote>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<ShipmentNote>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task InsertShipmentNote_InvokeExpectedMethods()
    {
        await _service.InsertShipmentNote(new ShipmentNote());
        _repositoryShipmentNoteMock.Verify(c => c.InsertAsync(It.IsAny<ShipmentNote>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<ShipmentNote>>(), default), Times.Once);
    }
}