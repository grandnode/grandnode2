using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;

namespace Grand.Business.Catalog.Services.Products;

/// <summary>
///     Product reservation service
/// </summary>
public class ProductReservationService : IProductReservationService
{
    private readonly IRepository<CustomerReservationsHelper> _customerReservationsHelperRepository;
    private readonly IMediator _mediator;
    private readonly IRepository<ProductReservation> _productReservationRepository;
    private readonly IResourceLock _resourceLock;

    public ProductReservationService(
        IRepository<ProductReservation> productReservationRepository,
        IRepository<CustomerReservationsHelper> customerReservationsHelperRepository,
        IMediator mediator,
        IResourceLock resourceLock)
    {
        _productReservationRepository = productReservationRepository;
        _customerReservationsHelperRepository = customerReservationsHelperRepository;
        _mediator = mediator;
        _resourceLock = resourceLock;
    }


    /// <summary>
    ///     Gets product reservations for product Id
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="showVacant">Show vacant</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <param name="to">Slot date the range ends before (exclusive)</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Product reservations</returns>
    public virtual async Task<IPagedList<ProductReservation>> GetProductReservationsByProductId(string productId,
        bool? showVacant, DateTime? from, DateTime? to,
        int pageIndex = 0, int pageSize = int.MaxValue)
    {
        var query = _productReservationRepository.Table.Where(x => x.ProductId == productId);

        if (showVacant.HasValue)
            query = showVacant.Value
                ? query.Where(x => x.OrderId == "" || x.OrderId == null)
                : query.Where(x => x.OrderId != "" && x.OrderId != null);

        if (from.HasValue)
            query = query.Where(x => x.Date >= from.Value);

        if (to.HasValue)
            query = query.Where(x => x.Date < to.Value);

        query = query.OrderBy(x => x.Date);
        return await _productReservationRepository.PagedAsync(query, pageIndex, pageSize);
    }

    /// <summary>
    ///     Gets the date of the first vacant slot of a product at or after a date
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <returns>Date of the slot, or null when no vacant slot is left</returns>
    public virtual async Task<DateTime?> GetFirstVacantDate(string productId, DateTime from)
    {
        var query = VacantSlots(productId).Where(x => x.Date >= from).OrderBy(x => x.Date);
        var first = await _productReservationRepository.FirstOrDefaultAsync(query);
        return first?.Date;
    }

    /// <summary>
    ///     Gets the parameters of the vacant slots of a product at or after a date, each once
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <returns>Non-empty parameters</returns>
    public virtual async Task<IList<string>> GetVacantParameters(string productId, DateTime from)
    {
        var query = VacantSlots(productId)
            .Where(x => x.Date >= from && x.Parameter != "" && x.Parameter != null)
            .Select(x => x.Parameter!)
            .Distinct();
        //a distinct result has no order of its own
        return (await _productReservationRepository.ToListAsync(query)).Order(StringComparer.Ordinal).ToList();
    }

    public virtual async Task<IList<ProductReservation>?> TryBook(Product product,
        ShoppingCartItem shoppingCartItem, string orderId)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(shoppingCartItem);
        ArgumentException.ThrowIfNullOrEmpty(orderId);

        IList<ProductReservation> slots;
        await using (await _resourceLock.Acquire([LockKey(product.Id)]))
        {
            slots = await VacantSlotsToBook(product, shoppingCartItem);
            //a cart item with no slot to book would be paid for and get none
            if (slots.Count == 0)
                return null;

            var ids = slots.Select(x => x.Id).ToList();
            await _productReservationRepository.UpdateManyAsync(x => ids.Contains(x.Id),
                UpdateBuilder<ProductReservation>.Create().Set(x => x.OrderId, orderId));
        }

        foreach (var slot in slots)
        {
            slot.OrderId = orderId;

            //event
            await _mediator.EntityUpdated(slot);
        }

        return slots;
    }

    /// <summary>
    ///     Adds to the product's calendar the slots of a plan it does not have yet
    /// </summary>
    /// <param name="product">Reservation product</param>
    /// <param name="plan">Slots to generate</param>
    /// <returns>Slots created and skipped</returns>
    public virtual async Task<ReservationCalendarResult> GenerateCalendar(Product product, ReservationCalendarPlan plan)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plan.Interval);

        //a second generation of the product reading the slots before this one wrote them would add them again
        await using (await _resourceLock.Acquire([LockKey(product.Id)]))
        {
            return await AddMissingSlots(product, plan);
        }
    }

    private async Task<ReservationCalendarResult> AddMissingSlots(Product product, ReservationCalendarPlan plan)
    {
        var byDays = plan.IntervalUnit == IntervalUnit.Day;
        //a day range books a resource and an hour slot is booked alone, so the slots of a product are all of one kind
        if (byDays != (product.IntervalUnitId == IntervalUnit.Day) &&
            await _productReservationRepository.AnyAsync(
                _productReservationRepository.Table.Where(x => x.ProductId == product.Id)))
            return new ReservationCalendarResult(0, 0, IntervalUnitChanged: true);

        //stored as the slots generated before: FindGroupToBook groups day slots by the resource as stored, null included
        var resource = byDays ? plan.Resource : "";
        var parameter = byDays ? "" : plan.Parameter;
        var quantity = byDays ? 1 : plan.Quantity;

        var from = plan.StartDate.Date;
        //the last tick of the end date: a day added to the last date of the calendar would not exist
        var to = plan.EndDate.Date.AddTicks(TimeSpan.TicksPerDay - 1);
        var inRange = await _productReservationRepository.ToListAsync(_productReservationRepository.Table
            .Where(x => x.ProductId == product.Id && x.Date >= from && x.Date <= to));
        //compared in UTC: a slot is read back in UTC (MongoDB) or local time (LiteDB), the plan is in neither
        var existing = inRange
            .Where(x => (x.Resource ?? "") == (resource ?? "") && (x.Parameter ?? "") == (parameter ?? ""))
            .CountBy(x => x.Date.ToUniversalTime())
            .ToDictionary();

        var slots = new List<ProductReservation>();
        var skipped = 0;
        foreach (var date in SlotDates(plan))
        {
            var has = existing.GetValueOrDefault(date.ToUniversalTime());
            skipped += Math.Min(has, quantity);
            for (var i = has; i < quantity; i++)
            {
                //a partial calendar would leave the admin to find where it stopped
                if (slots.Count == ReservationCalendarPlan.MaxSlots)
                    return new ReservationCalendarResult(0, 0, LimitReached: true);

                slots.Add(new ProductReservation {
                    ProductId = product.Id,
                    Date = date,
                    OrderId = "",
                    Resource = resource,
                    Parameter = parameter,
                    Duration = plan.Duration
                });
            }
        }

        foreach (var slot in slots)
            await InsertProductReservation(slot);

        return new ReservationCalendarResult(slots.Count, skipped);
    }

    //a day of a calendar by days, or each time from the start to the end time of a day of a calendar by minutes or hours
    private static IEnumerable<DateTime> SlotDates(ReservationCalendarPlan plan)
    {
        var byDays = plan.IntervalUnit == IntervalUnit.Day;
        var dayStep = byDays ? plan.Interval : 1;
        var timeStep = plan.IntervalUnit == IntervalUnit.Hour
            ? TimeSpan.FromHours(plan.Interval)
            : TimeSpan.FromMinutes(plan.Interval);

        var days = (plan.EndDate.Date - plan.StartDate.Date).Days;
        for (long offset = 0; offset <= days; offset += dayStep)
        {
            var day = plan.StartDate.Date.AddDays(offset);
            if (!plan.WeekDays.Contains(day.DayOfWeek))
                continue;

            if (byDays)
            {
                yield return day;
                continue;
            }

            for (var time = plan.StartTime; time <= plan.EndTime; time += timeStep)
                yield return day + time;
        }
    }

    /// <summary>
    ///     Adds product reservation
    /// </summary>
    /// <param name="productReservation">Product reservation</param>
    public virtual async Task InsertProductReservation(ProductReservation productReservation)
    {
        ArgumentNullException.ThrowIfNull(productReservation);

        await _productReservationRepository.InsertAsync(productReservation);

        //event
        await _mediator.EntityInserted(productReservation);
    }

    /// <summary>
    ///     Updates product reservation
    /// </summary>
    /// <param name="productReservation">Product reservation</param>
    public virtual async Task UpdateProductReservation(ProductReservation productReservation)
    {
        ArgumentNullException.ThrowIfNull(productReservation);

        await _productReservationRepository.UpdateAsync(productReservation);

        //event
        await _mediator.EntityUpdated(productReservation);
    }

    /// <summary>
    ///     Deletes a product reservation
    /// </summary>
    /// <param name="productReservation">Product reservation</param>
    public virtual async Task DeleteProductReservation(ProductReservation productReservation)
    {
        ArgumentNullException.ThrowIfNull(productReservation);

        await _productReservationRepository.DeleteAsync(productReservation);

        //event
        await _mediator.EntityDeleted(productReservation);
    }

    /// <summary>
    ///     Gets product reservation for specified Id
    /// </summary>
    /// <param name="id">Product ident</param>
    /// <returns>Product reservation</returns>
    public virtual Task<ProductReservation?> GetProductReservation(string? id)
    {
        return _productReservationRepository.GetByIdAsync(id);
    }

    /// <summary>
    ///     Adds customer reservations helper
    /// </summary>
    /// <param name="crh"></param>
    public virtual async Task InsertCustomerReservationsHelper(CustomerReservationsHelper crh)
    {
        ArgumentNullException.ThrowIfNull(crh);

        await _customerReservationsHelperRepository.InsertAsync(crh);

        //event
        await _mediator.EntityInserted(crh);
    }

    /// <summary>
    ///     Deletes customer reservations helper
    /// </summary>
    /// <param name="crh"></param>
    public virtual async Task DeleteCustomerReservationsHelper(CustomerReservationsHelper crh)
    {
        ArgumentNullException.ThrowIfNull(crh);

        await _customerReservationsHelperRepository.DeleteAsync(crh);

        //event
        await _mediator.EntityDeleted(crh);
    }


    /// <summary>
    ///     Cancel reservations by orderId
    /// </summary>
    /// <param name="orderId"></param>
    public virtual async Task CancelReservationsByOrderId(string orderId)
    {
        if (string.IsNullOrEmpty(orderId))
            return;

        var slots = await _productReservationRepository.ToListAsync(
            _productReservationRepository.Table.Where(x => x.OrderId == orderId));
        if (slots.Count == 0)
            return;

        await _productReservationRepository.UpdateManyAsync(x => x.OrderId == orderId,
            UpdateBuilder<ProductReservation>.Create().Set(x => x.OrderId, ""));

        foreach (var slot in slots)
        {
            slot.OrderId = "";

            //event
            await _mediator.EntityUpdated(slot);
        }
    }

    /// <summary>
    ///     Gets customer reservations helper by id
    /// </summary>
    /// <param name="id"></param>
    /// <returns>CustomerReservationsHelper</returns>
    public virtual Task<CustomerReservationsHelper?> GetCustomerReservationsHelperById(string id)
    {
        return _customerReservationsHelperRepository.GetByIdAsync(id);
    }

    /// <summary>
    ///     Gets customer reservations helpers
    /// </summary>
    /// <returns>
    ///     List<CustomerReservationsHelper />
    /// </returns>
    public virtual async Task<IList<CustomerReservationsHelper>> GetCustomerReservationsHelpers(string customerId)
    {
        return await _customerReservationsHelperRepository.ToListAsync(
            _customerReservationsHelperRepository.Table.Where(x => x.CustomerId == customerId));
    }

    /// <summary>
    ///     Gets customer reservations helper by Shopping Cart Item id
    /// </summary>
    /// <param name="sciId">sci ident</param>
    /// <returns>
    ///     IList<CustomerReservationsHelper />
    /// </returns>
    public virtual async Task<IList<CustomerReservationsHelper>> GetCustomerReservationsHelperBySciId(string sciId)
    {
        return await _customerReservationsHelperRepository.ToListAsync(
            _customerReservationsHelperRepository.Table.Where(x => x.ShoppingCartItemId == sciId));
    }

    private async Task<IList<ProductReservation>> VacantSlotsToBook(Product product,
        ShoppingCartItem shoppingCartItem)
    {
        if (!string.IsNullOrEmpty(shoppingCartItem.ReservationId))
        {
            var slot = await _productReservationRepository.GetByIdAsync(shoppingCartItem.ReservationId);
            return slot != null && slot.ProductId == product.Id && string.IsNullOrEmpty(slot.OrderId)
                ? [slot]
                : [];
        }

        if (!shoppingCartItem.RentalStartDateUtc.HasValue || !shoppingCartItem.RentalEndDateUtc.HasValue)
            return [];
        var start = shoppingCartItem.RentalStartDateUtc.Value;
        var end = shoppingCartItem.RentalEndDateUtc.Value;

        //the slots held for the cart item when it was added, so the order gets the resource the customer was shown
        var held = (await GetCustomerReservationsHelperBySciId(shoppingCartItem.Id))
            .Select(x => x.ReservationId).ToList();
        if (held.Count > 0)
        {
            var heldSlots = await _productReservationRepository.ToListAsync(VacantSlots(product.Id)
                .Where(x => held.Contains(x.Id)));
            var heldGroup = heldSlots.FindGroupToBook(product, start, end);
            if (heldGroup != null)
                return heldGroup.InRentalPeriod(product, start, end).ToList();
        }

        //only the date part of a stored slot counts, so a day either side covers any time-of-day offset
        var from = start.Date.AddDays(-1);
        var to = end.Date.AddDays(2);
        var vacant = await _productReservationRepository.ToListAsync(VacantSlots(product.Id)
            .Where(x => x.Date >= from && x.Date < to)
            .OrderBy(x => x.Date));
        var groupToBook = vacant.FindGroupToBook(product, start, end);
        return groupToBook?.InRentalPeriod(product, start, end).ToList() ?? [];
    }

    private IQueryable<ProductReservation> VacantSlots(string productId)
    {
        return _productReservationRepository.Table
            .Where(x => x.ProductId == productId && (x.OrderId == "" || x.OrderId == null));
    }

    private static string LockKey(string productId)
    {
        return $"{nameof(ProductReservation)}:{productId}";
    }
}