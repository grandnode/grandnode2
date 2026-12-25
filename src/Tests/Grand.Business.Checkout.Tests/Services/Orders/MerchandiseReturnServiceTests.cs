using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Orders;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Events;
using Grand.Infrastructure.Tests.Caching;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Services.Orders;

[TestClass]
public class MerchandiseReturnServiceTests
{
    private MemoryCacheBase _cacheBase;

    private Mock<IMediator> _mediatorMock;
    private IRepository<MerchandiseReturnAction> _merchandiseReturnActionRepository;
    private IRepository<MerchandiseReturnNote> _merchandiseReturnNoteRepository;
    private IRepository<MerchandiseReturnReason> _merchandiseReturnReasonRepository;
    private MerchandiseReturnService _merchandiseReturnService;

    private IRepository<MerchandiseReturn> _repository;

    public MerchandiseReturnServiceTests()
    {
        _repository = new MongoDBRepositoryTest<MerchandiseReturn>();
        _merchandiseReturnActionRepository = new MongoDBRepositoryTest<MerchandiseReturnAction>();
        _merchandiseReturnReasonRepository = new MongoDBRepositoryTest<MerchandiseReturnReason>();
        _merchandiseReturnNoteRepository = new MongoDBRepositoryTest<MerchandiseReturnNote>();

        _mediatorMock = new Mock<IMediator>();

        _mediatorMock.Setup(x => x.Send(It.IsAny<GetMerchandiseReturnQuery>(), default))
            .Returns(() => _repository.PagedAsync(_repository.Table, 0, int.MaxValue));

        _cacheBase = new MemoryCacheBase(MemoryCacheTest.Get(), _mediatorMock.Object,
            new CacheConfig { DefaultCacheTimeMinutes = 1 });

        _merchandiseReturnService = new MerchandiseReturnService(_repository, _merchandiseReturnActionRepository,
            _merchandiseReturnReasonRepository, _merchandiseReturnNoteRepository, _cacheBase, _mediatorMock.Object);
    }

    [TestMethod]
    public async Task GetMerchandiseReturnByIdTest()
    {
        //Arange
        var merchandiseReturn = new MerchandiseReturn();
        await _repository.InsertAsync(merchandiseReturn);

        //Act
        var result = _merchandiseReturnService.GetMerchandiseReturnById(merchandiseReturn.Id);

        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task GetMerchandiseReturnByIdTest_ReturnNumber()
    {
        //Arange
        var merchandiseReturn = new MerchandiseReturn { ReturnNumber = 1 };
        await _repository.InsertAsync(merchandiseReturn);

        //Act
        var result = _merchandiseReturnService.GetMerchandiseReturnById(merchandiseReturn.ReturnNumber);

        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task SearchMerchandiseReturnsTest()
    {
        //Arange
        var merchandiseReturn = new MerchandiseReturn();
        await _repository.InsertAsync(merchandiseReturn);

        //Act
        var result = await _merchandiseReturnService.SearchMerchandiseReturns();

        //Assert
        Assert.IsNotEmpty(result);
    }

    [TestMethod]
    public async Task GetAllMerchandiseReturnActionsTest()
    {
        //Arrange
        await _merchandiseReturnActionRepository.InsertAsync(new MerchandiseReturnAction());
        await _merchandiseReturnActionRepository.InsertAsync(new MerchandiseReturnAction());

        //Act
        var result = await _merchandiseReturnService.GetAllMerchandiseReturnActions();

        //Assert
        Assert.IsNotEmpty(result);
        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task GetMerchandiseReturnActionByIdTest()
    {
        //Arrange
        await _merchandiseReturnActionRepository.InsertAsync(new MerchandiseReturnAction { Id = "1" });
        await _merchandiseReturnActionRepository.InsertAsync(new MerchandiseReturnAction());

        //Act
        var result = await _merchandiseReturnService.GetMerchandiseReturnActionById("1");

        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task InsertMerchandiseReturnTest()
    {
        //Act
        await _merchandiseReturnService.InsertMerchandiseReturn(new MerchandiseReturn());

        //Assert
        Assert.IsNotEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task InsertMerchandiseReturn_AssignsConsecutiveReturnNumbers()
    {
        //Arrange
        var first = new MerchandiseReturn();
        var second = new MerchandiseReturn();

        //Act
        await _merchandiseReturnService.InsertMerchandiseReturn(first);
        await _merchandiseReturnService.InsertMerchandiseReturn(second);

        //Assert
        Assert.AreEqual(1, first.ReturnNumber);
        Assert.AreEqual(2, second.ReturnNumber);
    }

    [TestMethod]
    public async Task InsertMerchandiseReturn_ReturnNumberTakenByAnotherInsert_ReadsItAgainAndRetries()
    {
        //Arrange
        var repositoryMock = new Mock<IRepository<MerchandiseReturn>>();
        repositoryMock.Setup(c => c.Table).Returns(new List<MerchandiseReturn>().AsQueryable());
        repositoryMock.SetupSequence(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41)
            .ReturnsAsync(42);
        var merchandiseReturn = new MerchandiseReturn();
        repositoryMock.SetupSequence(c => c.InsertAsync(It.IsAny<MerchandiseReturn>()))
            .Throws(new DuplicateKeyGrandException())
            .ReturnsAsync(merchandiseReturn);
        var service = new MerchandiseReturnService(repositoryMock.Object, _merchandiseReturnActionRepository,
            _merchandiseReturnReasonRepository, _merchandiseReturnNoteRepository, _cacheBase, _mediatorMock.Object);

        //Act
        await service.InsertMerchandiseReturn(merchandiseReturn);

        //Assert
        Assert.AreEqual(43, merchandiseReturn.ReturnNumber);
        repositoryMock.Verify(c => c.InsertAsync(It.IsAny<MerchandiseReturn>()), Times.Exactly(2));
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<MerchandiseReturn>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task InsertMerchandiseReturn_ReturnNumberTakenOnEveryAttempt_ThrowsAndDoesNotNotify()
    {
        //Arrange
        var repositoryMock = new Mock<IRepository<MerchandiseReturn>>();
        repositoryMock.Setup(c => c.Table).Returns(new List<MerchandiseReturn>().AsQueryable());
        repositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41);
        repositoryMock.Setup(c => c.InsertAsync(It.IsAny<MerchandiseReturn>()))
            .Throws(new DuplicateKeyGrandException());
        var service = new MerchandiseReturnService(repositoryMock.Object, _merchandiseReturnActionRepository,
            _merchandiseReturnReasonRepository, _merchandiseReturnNoteRepository, _cacheBase, _mediatorMock.Object);

        //Act and assert
        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(async () =>
            await service.InsertMerchandiseReturn(new MerchandiseReturn()));

        repositoryMock.Verify(c => c.InsertAsync(It.IsAny<MerchandiseReturn>()), Times.Exactly(5));
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<MerchandiseReturn>>(), default), Times.Never);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnTest()
    {
        //Arange
        var merchandiseReturn = new MerchandiseReturn();
        await _repository.InsertAsync(merchandiseReturn);

        //Act
        merchandiseReturn.CustomerComments = "test";
        await _merchandiseReturnService.UpdateMerchandiseReturn(merchandiseReturn);

        //Assert
        Assert.AreEqual("test", _repository.Table.First(x => x.Id == merchandiseReturn.Id).CustomerComments);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnShipping_KeepsFieldsChangedInTheMeantime()
    {
        //Arange
        var merchandiseReturn = new MerchandiseReturn {
            MerchandiseReturnStatus = MerchandiseReturnStatus.Pending,
            ReturnShipping = new MerchandiseReturnShipping { LabelStatus = ReturnLabelStatus.Pending }
        };
        await _repository.InsertAsync(merchandiseReturn);
        var rejected = _repository.Table.First(x => x.Id == merchandiseReturn.Id);
        rejected.MerchandiseReturnStatus = MerchandiseReturnStatus.Rejected;
        await _repository.UpdateAsync(rejected);

        //Act
        merchandiseReturn.ReturnShipping.LabelStatus = ReturnLabelStatus.Created;
        merchandiseReturn.ReturnShipping.TrackingNumber = "T1";
        await _merchandiseReturnService.UpdateMerchandiseReturnShipping(merchandiseReturn);

        //Assert
        var stored = _repository.Table.First(x => x.Id == merchandiseReturn.Id);
        Assert.AreEqual(MerchandiseReturnStatus.Rejected, stored.MerchandiseReturnStatus);
        Assert.IsNotNull(stored.ReturnShipping);
        Assert.AreEqual(ReturnLabelStatus.Created, stored.ReturnShipping.LabelStatus);
        Assert.AreEqual("T1", stored.ReturnShipping.TrackingNumber);
        _mediatorMock.Verify(x => x.Publish(It.IsAny<EntityUpdated<MerchandiseReturn>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task DeleteMerchandiseReturnTest()
    {
        //Arange
        var merchandiseReturn = new MerchandiseReturn();
        await _repository.InsertAsync(merchandiseReturn);

        //Act
        await _merchandiseReturnService.DeleteMerchandiseReturn(merchandiseReturn);

        //Assert
        Assert.IsEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task InsertMerchandiseReturnActionTest()
    {
        //Act
        await _merchandiseReturnService.InsertMerchandiseReturnAction(new MerchandiseReturnAction());

        //Assert
        Assert.IsNotEmpty(_merchandiseReturnActionRepository.Table);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnActionTest()
    {
        //Arange
        var merchandiseReturnAction = new MerchandiseReturnAction();
        await _merchandiseReturnActionRepository.InsertAsync(merchandiseReturnAction);

        //Act
        merchandiseReturnAction.Name = "test";
        await _merchandiseReturnService.UpdateMerchandiseReturnAction(merchandiseReturnAction);

        //Assert
        Assert.AreEqual("test", _merchandiseReturnActionRepository.Table.First(x => x.Id == merchandiseReturnAction.Id)
            .Name);
    }

    [TestMethod]
    public async Task DeleteMerchandiseReturnActionTest()
    {
        //Arange
        var merchandiseReturnAction = new MerchandiseReturnAction();
        await _merchandiseReturnActionRepository.InsertAsync(merchandiseReturnAction);

        //Act
        await _merchandiseReturnService.DeleteMerchandiseReturnAction(merchandiseReturnAction);

        //Assert
        Assert.IsEmpty(_merchandiseReturnActionRepository.Table);
    }

    [TestMethod]
    public async Task DeleteMerchandiseReturnReasonTest()
    {
        //Arange
        var merchandiseReturnReason = new MerchandiseReturnReason();
        await _merchandiseReturnReasonRepository.InsertAsync(merchandiseReturnReason);

        //Act
        await _merchandiseReturnService.DeleteMerchandiseReturnReason(merchandiseReturnReason);

        //Assert
        Assert.IsEmpty(_merchandiseReturnReasonRepository.Table);
    }

    [TestMethod]
    public async Task GetAllMerchandiseReturnReasonsTest()
    {
        //Arrange
        await _merchandiseReturnReasonRepository.InsertAsync(new MerchandiseReturnReason { Id = "1" });
        await _merchandiseReturnReasonRepository.InsertAsync(new MerchandiseReturnReason());

        //Act
        var result = await _merchandiseReturnService.GetAllMerchandiseReturnReasons();

        //Assert
        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task GetMerchandiseReturnReasonByIdTest()
    {
        //Arrange
        await _merchandiseReturnReasonRepository.InsertAsync(new MerchandiseReturnReason { Id = "1" });
        await _merchandiseReturnReasonRepository.InsertAsync(new MerchandiseReturnReason());

        //Act
        var result = await _merchandiseReturnService.GetMerchandiseReturnReasonById("1");

        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task InsertMerchandiseReturnReasonTest()
    {
        //Arange
        var merchandiseReturnReason = new MerchandiseReturnReason();

        //Act
        await _merchandiseReturnService.InsertMerchandiseReturnReason(merchandiseReturnReason);

        //Assert
        Assert.IsNotEmpty(_merchandiseReturnReasonRepository.Table);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnReasonTest()
    {
        //Arange
        var merchandiseReturnReason = new MerchandiseReturnReason();
        await _merchandiseReturnReasonRepository.InsertAsync(merchandiseReturnReason);
        //Act
        merchandiseReturnReason.Name = "test";
        await _merchandiseReturnService.UpdateMerchandiseReturnReason(merchandiseReturnReason);

        //Assert
        Assert.AreEqual("test", _merchandiseReturnReasonRepository.Table.First(x => x.Id == merchandiseReturnReason.Id)
            .Name);
    }

    [TestMethod]
    public async Task DeleteMerchandiseReturnNoteTest()
    {
        //Arange
        var merchandiseReturnNote = new MerchandiseReturnNote();
        await _merchandiseReturnNoteRepository.InsertAsync(merchandiseReturnNote);

        //Act
        await _merchandiseReturnService.DeleteMerchandiseReturnNote(merchandiseReturnNote);

        //Assert
        Assert.IsEmpty(_merchandiseReturnNoteRepository.Table);
    }

    [TestMethod]
    public async Task InsertMerchandiseReturnNoteTest()
    {
        //Arange
        var merchandiseReturnNote = new MerchandiseReturnNote();

        //Act
        await _merchandiseReturnService.InsertMerchandiseReturnNote(merchandiseReturnNote);

        //Assert
        Assert.IsNotEmpty(_merchandiseReturnNoteRepository.Table);
    }

    [TestMethod]
    public async Task GetMerchandiseReturnNotesTest()
    {
        //Arange
        var merchandiseReturnNote = new MerchandiseReturnNote { MerchandiseReturnId = "1" };
        await _merchandiseReturnNoteRepository.InsertAsync(merchandiseReturnNote);

        //Act
        var result = await _merchandiseReturnService.GetMerchandiseReturnNotes("1");

        //Assert
        Assert.HasCount(1, result);
    }

    [TestMethod]
    public async Task GetMerchandiseReturnNoteTest()
    {
        //Arange
        var merchandiseReturnNote = new MerchandiseReturnNote { Id = "1" };
        await _merchandiseReturnNoteRepository.InsertAsync(merchandiseReturnNote);

        //Act
        var result = await _merchandiseReturnService.GetMerchandiseReturnNote("1");

        //Assert
        Assert.IsNotNull(result);
    }
}