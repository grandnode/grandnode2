using Grand.Domain.Catalog;
using Grand.Web.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Tests.Extensions;

/// <summary>
///     The reservation picker posts the store's dates as yyyy-MM-dd; nothing else is read as a date
/// </summary>
[TestClass]
public class ReservationDatesTests
{
    private readonly Product _product = new() { ProductTypeId = ProductType.Reservation };

    [TestMethod]
    public void IsoDates_AreRead()
    {
        _product.ParseReservationDates("2030-03-09", "2030-03-12", out var startDate, out var endDate);

        Assert.AreEqual(new DateTime(2030, 3, 9), startDate);
        Assert.AreEqual(new DateTime(2030, 3, 12), endDate);
    }

    [TestMethod]
    [DataRow("03/09/2030", "03/12/2030")]
    [DataRow("2030-03-09", "03/12/2030")]
    [DataRow("2030-03-09", null)]
    [DataRow(null, "2030-03-12")]
    [DataRow("2030-02-30", "2030-03-12")]
    public void AnythingElse_ReadsNoDates(string? from, string? to)
    {
        _product.ParseReservationDates(from, to, out var startDate, out var endDate);

        Assert.IsNull(startDate);
        Assert.IsNull(endDate);
    }
}
