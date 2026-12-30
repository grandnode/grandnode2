using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Orders;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;

namespace Grand.Business.Catalog.Services.Products;

/// <summary>
///     Product reservation service
/// </summary>
public class ProductReservationService : IProductReservationService
{
    private readonly IDateTimeService _dateTimeService;
    private readonly IMediator _mediator;
    private readonly IRepository<ProductReservation> _productReservationRepository;
    private readonly IResourceLock _resourceLock;
    private readonly ISettingService _settingService;
    private readonly ShoppingCartSettings _shoppingCartSettings;

    public ProductReservationService(
        IRepository<ProductReservation> productReservationRepository,
        IMediator mediator,
        IResourceLock resourceLock,
        ShoppingCartSettings shoppingCartSettings,
        IDateTimeService dateTimeService,
        ISettingService settingService)
    {
        _productReservationRepository = productReservationRepository;
        _mediator = mediator;
        _resourceLock = resourceLock;
        _shoppingCartSettings = shoppingCartSettings;
        _dateTimeService = dateTimeService;
        _settingService = settingService;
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
    /// <param name="parameter">Only the slots with this parameter; all when empty</param>
    /// <returns>Product reservations</returns>
    public virtual async Task<IPagedList<ProductReservation>> GetProductReservationsByProductId(string productId,
        bool? showVacant, DateTime? from, DateTime? to,
        int pageIndex = 0, int pageSize = int.MaxValue, string? parameter = null)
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

        if (!string.IsNullOrEmpty(parameter))
            query = query.Where(x => x.Parameter == parameter);

        query = query.OrderBy(x => x.Date);
        return await _productReservationRepository.PagedAsync(query, pageIndex, pageSize);
    }

    /// <summary>
    ///     Gets the slots of a product that match the criteria, the earliest first
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <param name="to">Slot date the range ends before (exclusive)</param>
    /// <param name="state">Only the slots in this state now; all when null</param>
    /// <param name="resource">Only the slots of this resource; all when empty</param>
    /// <param name="parameter">Only the slots with this parameter; all when empty</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    public virtual async Task<IPagedList<ProductReservation>> SearchProductReservations(string productId,
        DateTime? from = null, DateTime? to = null, ReservationState? state = null, string? resource = null,
        string? parameter = null, int pageIndex = 0, int pageSize = int.MaxValue)
    {
        var now = DateTime.UtcNow;
        //the same states as ProductReservationExtensions.State
        var query = state switch {
            ReservationState.Free => NotHeld(BookableSlots(productId), now),
            ReservationState.Held => BookableSlots(productId).Where(x => x.HeldUntilUtc > now),
            ReservationState.Booked => _productReservationRepository.Table
                .Where(x => x.ProductId == productId && x.OrderId != "" && x.OrderId != null),
            ReservationState.Blocked => BlockedSlots(productId),
            _ => _productReservationRepository.Table.Where(x => x.ProductId == productId)
        };

        if (from.HasValue)
            query = query.Where(x => x.Date >= from.Value);

        if (to.HasValue)
            query = query.Where(x => x.Date < to.Value);

        if (!string.IsNullOrEmpty(resource))
            query = query.Where(x => x.Resource == resource);

        if (!string.IsNullOrEmpty(parameter))
            query = query.Where(x => x.Parameter == parameter);

        query = query.OrderBy(x => x.Date);
        return await _productReservationRepository.PagedAsync(query, pageIndex, pageSize);
    }

    /// <summary>
    ///     Deletes the slots of a product among the given ones that no order booked, a slot held in a cart included;
    ///     a slot booked meanwhile, or one of another product, stays
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="ids">Identifiers of the slots to delete</param>
    /// <returns>Number of the slots deleted</returns>
    public virtual async Task<int> DeleteVacantReservations(string productId, IList<string> ids)
    {
        if (ids.Count == 0)
            return 0;

        var vacant = await _productReservationRepository.ToListAsync(
            VacantSlots(productId).Where(x => ids.Contains(x.Id)));
        if (vacant.Count == 0)
            return 0;

        //one filtered delete: the order is checked on each slot as it is deleted, so a checkout booking one of
        //them meanwhile keeps it
        var vacantIds = vacant.Select(x => x.Id).ToList();
        await _productReservationRepository.DeleteManyAsync(x =>
            x.ProductId == productId && vacantIds.Contains(x.Id) && (x.OrderId == "" || x.OrderId == null));

        return vacant.Count;
    }

    public virtual async Task<ReservationCalendarCleared> ClearCalendar(string productId)
    {
        var query = BookableSlots(productId);
        var deleted = await _productReservationRepository.CountAsync(query);
        //one filtered delete: a slot booked or blocked meanwhile is checked as it is deleted, and stays
        await _productReservationRepository.DeleteManyAsync(x =>
            x.ProductId == productId && (x.OrderId == "" || x.OrderId == null) && x.IsBlocked != true);

        var blockedQuery = BlockedSlots(productId);
        var blockedKept = await _productReservationRepository.CountAsync(blockedQuery);
        return new ReservationCalendarCleared(deleted, blockedKept);
    }

    public virtual async Task<int> BlockReservations(string productId, IList<string> ids, string note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(note);
        note = note.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(note.Length, ProductReservationExtensions.MaxBlockedNoteLength,
            nameof(note));
        if (ids.Count == 0)
            return 0;

        List<ProductReservation> blocked;
        List<ProductReservation> released;
        //under the product lock: a checkout books a slot or the block takes it, never both
        await using (await _resourceLock.Acquire([LockKey(productId)]))
        {
            var query = VacantSlots(productId).Where(x => ids.Contains(x.Id));
            blocked = (await _productReservationRepository.ToListAsync(query)).ToList();
            if (blocked.Count == 0)
                return 0;

            var blockedIds = blocked.Select(x => x.Id).ToList();
            //a cart item holding one of them can no longer book its choice, and its next check finds no slots to
            //hold, so the rest of its hold ends here: the other days of a range would stay out of sale until then
            var holders = blocked.Select(x => x.ShoppingCartItemId).Where(x => !string.IsNullOrEmpty(x)).Distinct()
                .ToList();
            released = holders.Count > 0
                ? (await _productReservationRepository.ToListAsync(VacantSlots(productId)
                    .Where(x => holders.Contains(x.ShoppingCartItemId) && !blockedIds.Contains(x.Id)))).ToList()
                : [];
            if (released.Count > 0)
            {
                var releasedIds = released.Select(x => x.Id).ToList();
                await _productReservationRepository.UpdateManyAsync(x => releasedIds.Contains(x.Id), ClearHold());
            }

            await _productReservationRepository.UpdateManyAsync(x => blockedIds.Contains(x.Id),
                ClearHold().Set(x => x.IsBlocked, true).Set(x => x.BlockedNote, note));
        }

        foreach (var slot in released)
            await PublishHold(slot, null, null, null);
        foreach (var slot in blocked)
        {
            slot.IsBlocked = true;
            slot.BlockedNote = note;
            await PublishHold(slot, null, null, null);
        }

        return blocked.Count;
    }

    public virtual async Task<int> UnblockReservations(string productId, IList<string> ids)
    {
        if (ids.Count == 0)
            return 0;

        var query = BlockedSlots(productId).Where(x => ids.Contains(x.Id));
        var unblocked = await _productReservationRepository.ToListAsync(query);
        if (unblocked.Count == 0)
            return 0;

        var unblockedIds = unblocked.Select(x => x.Id).ToList();
        await _productReservationRepository.UpdateManyAsync(x => unblockedIds.Contains(x.Id),
            UpdateBuilder<ProductReservation>.Create().Set(x => x.IsBlocked, false).Set(x => x.BlockedNote, null));

        foreach (var slot in unblocked)
        {
            slot.IsBlocked = false;
            slot.BlockedNote = null;

            //event
            await _mediator.EntityUpdated(slot);
        }

        return unblocked.Count;
    }

    /// <summary>
    ///     Gets, for each parameter of the vacant slots of a product at or after a date that no cart holds now, the
    ///     date of its first slot
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <returns>One entry per parameter, the earliest first; empty when no vacant slot is left</returns>
    public virtual async Task<IList<FirstVacantDate>> GetFirstVacantDates(string productId, DateTime from)
    {
        //a slot in a cart, the customer's own included, is not offered again
        var query = NotHeld(BookableSlots(productId), DateTime.UtcNow).Where(x => x.Date >= from);

        //one row per parameter, grouped in the database
        var groups = await _productReservationRepository.ToListAsync(query
            .GroupBy(x => x.Parameter)
            .Select(g => new { Parameter = g.Key, Date = g.Min(x => x.Date) }));

        //a missing and an empty parameter are the same "none"
        return groups
            .GroupBy(x => x.Parameter ?? "")
            .Select(g => new FirstVacantDate(g.Key, g.Min(x => x.Date)))
            .OrderBy(x => x.Date)
            .ThenBy(x => x.Parameter, StringComparer.Ordinal)
            .ToList();
    }

    public virtual async Task<IList<ReservationAvailableDate>> GetAvailability(Product product, Customer customer,
        DateTime firstDate, DateTime lastDate, string? parameter, string? shoppingCartItemId)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(customer);

        var byDays = product.IntervalUnitId == IntervalUnit.Day;
        var storeTimeZone = await GetTimeZone(product);
        var now = DateTime.UtcNow;
        var from = firstDate.Date.StoreTimeToUtc(storeTimeZone);
        var firstBookable = product.FirstBookableSlot(now, storeTimeZone);
        if (from < firstBookable)
            from = firstBookable;
        //the horizon limits the dates a reservation starts on, not how far a range runs
        var lastStartDate = product.LastBookableDate(now, storeTimeZone) is { } horizon && horizon < lastDate.Date
            ? horizon
            : lastDate.Date;
        if (lastStartDate < firstDate.Date)
            return [];
        //a range starting on the last date is read on by its minimum length, so a run is not cut shorter than that
        var to = (byDays ? lastDate.Date.AddDays(1 + product.MinimumDays()) : lastStartDate.AddDays(1))
            .StoreTimeToUtc(storeTimeZone);
        if (to <= from)
            return [];

        //free as the cart books them: a slot held by another cart item is not, the customer's other items included;
        //only the item edited, when it is the customer's, keeps what it holds
        var itemId = customer.ShoppingCartItems.Any(x => x.Id == shoppingCartItemId) ? shoppingCartItemId : null;
        var query = string.IsNullOrEmpty(itemId)
            ? NotHeld(BookableSlots(product.Id), now)
            : BookableSlots(product.Id)
                .Where(x => x.HeldUntilUtc == null || x.HeldUntilUtc <= now || x.ShoppingCartItemId == itemId);
        query = query.Where(x => x.Date >= from && x.Date < to);
        //a range books one resource whatever the parameter of its slots, as the cart does
        if (!byDays && !string.IsNullOrEmpty(parameter))
            query = query.Where(x => x.Parameter == parameter);

        var free = await _productReservationRepository.ToListAsync(query.OrderBy(x => x.Date));
        if (byDays)
            return free.AvailableDays(product, storeTimeZone).Where(x => x.Date <= lastStartDate).ToList();

        //a slot of another item of the cart is not offered again, its hold ended or not
        var inCart = customer.ShoppingCartItems
            .Where(x => !string.IsNullOrEmpty(x.ReservationId) && x.Id != itemId)
            .Select(x => x.ReservationId).ToHashSet();
        return free.Where(x => !inCart.Contains(x.Id)).AvailableSlots(storeTimeZone);
    }

    public virtual async Task<IList<ProductReservation>?> TryBook(Product product,
        ShoppingCartItem shoppingCartItem, string orderId, string orderItemId)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(shoppingCartItem);
        ArgumentException.ThrowIfNullOrEmpty(orderId);
        ArgumentException.ThrowIfNullOrEmpty(orderItemId);

        IList<ProductReservation> slots;
        await using (await _resourceLock.Acquire([LockKey(product.Id)]))
        {
            slots = await SlotsToBook(product, shoppingCartItem);
            //a cart item with no slot to book would be paid for and get none
            if (slots.Count == 0)
                return null;

            var ids = slots.Select(x => x.Id).ToList();
            //a booked slot is no longer held: the cart item goes with the order. A slot freed by a cancelled order
            //still carries the reminder of that booking; the new booking gets its own
            await _productReservationRepository.UpdateManyAsync(x => ids.Contains(x.Id),
                ClearHold().Set(x => x.OrderId, orderId).Set(x => x.OrderItemId, orderItemId)
                    .Set(x => x.ReminderSentOnUtc, null));
        }

        foreach (var slot in slots)
        {
            slot.OrderId = orderId;
            slot.OrderItemId = orderItemId;
            slot.ReminderSentOnUtc = null;
            slot.ShoppingCartItemId = null;
            slot.HeldByCustomerId = null;
            slot.HeldUntilUtc = null;

            //event
            await _mediator.EntityUpdated(slot);
        }

        return slots;
    }

    public virtual async Task<bool> TryHold(Product product, ShoppingCartItem shoppingCartItem, string customerId)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(shoppingCartItem);
        ArgumentException.ThrowIfNullOrEmpty(customerId);

        var minutes = _shoppingCartSettings.ReservationHoldMinutes;
        //checked first without the lock: every view of the cart checks its items, and most find their hold still fresh
        var current = await SlotsToBook(product, shoppingCartItem);
        if (current.Count == 0)
            return false;
        //with no minutes the cart blocks no one, so there is nothing to write
        if (minutes <= 0)
            return true;
        var itemId = shoppingCartItem.Id;
        //a range shortened still holds the days it dropped, which only the write below releases
        if (current.All(x => IsFreshHold(x, itemId, customerId, minutes)))
        {
            var currentIds = current.Select(x => x.Id).ToList();
            var dropped = await _productReservationRepository.ToListAsync(VacantSlots(product.Id)
                .Where(x => x.ShoppingCartItemId == itemId && !currentIds.Contains(x.Id)));
            if (dropped.Count == 0)
                return true;
        }

        var heldUntil = DateTime.UtcNow.AddMinutes(minutes);
        List<ProductReservation> released;
        IList<ProductReservation> slots;
        await using (await _resourceLock.Acquire([LockKey(product.Id)]))
        {
            slots = await SlotsToBook(product, shoppingCartItem);
            if (slots.Count == 0)
                return false;

            //a cart item holds only the slots of its current choice
            var ids = slots.Select(x => x.Id).ToList();
            released = (await _productReservationRepository.ToListAsync(VacantSlots(product.Id)
                .Where(x => x.ShoppingCartItemId == itemId && !ids.Contains(x.Id)))).ToList();
            if (released.Count > 0)
            {
                var releasedIds = released.Select(x => x.Id).ToList();
                await _productReservationRepository.UpdateManyAsync(x => releasedIds.Contains(x.Id), ClearHold());
            }

            await _productReservationRepository.UpdateManyAsync(x => ids.Contains(x.Id),
                UpdateBuilder<ProductReservation>.Create()
                    .Set(x => x.ShoppingCartItemId, itemId)
                    .Set(x => x.HeldByCustomerId, customerId)
                    .Set(x => x.HeldUntilUtc, heldUntil));
        }

        foreach (var slot in released)
            await PublishHold(slot, null, null, null);
        foreach (var slot in slots)
            await PublishHold(slot, itemId, customerId, heldUntil);

        return true;
    }

    public virtual async Task MoveHolds(ShoppingCartItem from, ShoppingCartItem to, string customerId)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentException.ThrowIfNullOrEmpty(customerId);

        var fromId = from.Id;
        List<ProductReservation> moved;
        //under the product lock, so no other cart takes the slots between the two items
        await using (await _resourceLock.Acquire([LockKey(from.ProductId)]))
        {
            moved = (await _productReservationRepository.ToListAsync(VacantSlots(from.ProductId)
                .Where(x => x.ShoppingCartItemId == fromId))).ToList();
            if (moved.Count == 0)
                return;

            var ids = moved.Select(x => x.Id).ToList();
            await _productReservationRepository.UpdateManyAsync(x => ids.Contains(x.Id),
                UpdateBuilder<ProductReservation>.Create()
                    .Set(x => x.ShoppingCartItemId, to.Id)
                    .Set(x => x.HeldByCustomerId, customerId));
        }

        foreach (var slot in moved)
            await PublishHold(slot, to.Id, customerId, slot.HeldUntilUtc);
    }

    public virtual async Task<bool> CanBook(Product product, ShoppingCartItem shoppingCartItem)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(shoppingCartItem);

        return (await SlotsToBook(product, shoppingCartItem)).Count > 0;
    }

    public virtual async Task<TimeZoneInfo> GetTimeZone(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);

        //a product of one store follows that store, a shared one the zone of all stores: the slots of a product are
        //the same days whichever store shows them
        var storeId = product.LimitedToStores && product.Stores.Count == 1 ? product.Stores[0] : "";
        var timeZoneId = (await _settingService.LoadSetting<DateTimeSettings>(storeId)).DefaultStoreTimeZoneId;
        if (string.IsNullOrEmpty(timeZoneId))
            return TimeZoneInfo.Local;
        try
        {
            return _dateTimeService.FindTimeZoneById(timeZoneId);
        }
        catch (Exception exc) when (exc is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            //unknown on this machine: the server's zone, as DateTimeService.CurrentTimeZone falls back to
            return TimeZoneInfo.Local;
        }
    }

    public virtual async Task ReleaseHolds(ShoppingCartItem shoppingCartItem)
    {
        ArgumentNullException.ThrowIfNull(shoppingCartItem);

        var itemId = shoppingCartItem.Id;
        //a booked slot belongs to its order, not to the cart item it came from
        var released = await _productReservationRepository.ToListAsync(VacantSlots(shoppingCartItem.ProductId)
            .Where(x => x.ShoppingCartItemId == itemId));
        if (released.Count == 0)
            return;

        var ids = released.Select(x => x.Id).ToList();
        await _productReservationRepository.UpdateManyAsync(x => ids.Contains(x.Id), ClearHold());
        foreach (var slot in released)
            await PublishHold(slot, null, null, null);
    }

    public virtual async Task<DateTime?> GetHeldUntil(ShoppingCartItem shoppingCartItem)
    {
        ArgumentNullException.ThrowIfNull(shoppingCartItem);

        var itemId = shoppingCartItem.Id;
        var held = await _productReservationRepository.ToListAsync(VacantSlots(shoppingCartItem.ProductId)
            .Where(x => x.ShoppingCartItemId == itemId && x.HeldUntilUtc != null));
        if (held.Count == 0)
            return null;

        //the item's slots are held together, so the first to run out ends the hold;
        //a stored date is read back in UTC (MongoDB) or local time (LiteDB)
        var heldUntil = held.Min(x => x.HeldUntilUtc!.Value.ToUniversalTime());
        return heldUntil > DateTime.UtcNow ? heldUntil : null;
    }

    private async Task PublishHold(ProductReservation slot, string? shoppingCartItemId, string? customerId,
        DateTime? heldUntilUtc)
    {
        slot.ShoppingCartItemId = shoppingCartItemId;
        slot.HeldByCustomerId = customerId;
        slot.HeldUntilUtc = heldUntilUtc;

        //event
        await _mediator.EntityUpdated(slot);
    }

    //held by the item for more than half of the hold time still: renewing it on every view would only add writes
    private static bool IsFreshHold(ProductReservation slot, string shoppingCartItemId, string customerId, int minutes)
    {
        return slot.ShoppingCartItemId == shoppingCartItemId && slot.HeldByCustomerId == customerId &&
               slot.HeldUntilUtc.HasValue &&
               slot.HeldUntilUtc.Value.ToUniversalTime() > DateTime.UtcNow.AddMinutes(minutes / 2.0);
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

    /// <summary>
    ///     Whether the product may not take the interval unit: it has slots, by days and the unit is not, or the reverse
    /// </summary>
    /// <param name="product">Reservation product as stored</param>
    /// <param name="intervalUnit">Interval unit to save</param>
    public virtual async Task<bool> IntervalUnitChangeRefused(Product product, IntervalUnit intervalUnit)
    {
        ArgumentNullException.ThrowIfNull(product);

        //a day range books a resource and an hour slot is booked alone, so the slots of a product are all of one kind
        return (intervalUnit == IntervalUnit.Day) != (product.IntervalUnitId == IntervalUnit.Day) &&
               await _productReservationRepository.AnyAsync(
                   _productReservationRepository.Table.Where(x => x.ProductId == product.Id));
    }

    private async Task<ReservationCalendarResult> AddMissingSlots(Product product, ReservationCalendarPlan plan)
    {
        var byDays = plan.IntervalUnit == IntervalUnit.Day;

        //the plan is in the store's wall-clock time, the slots are stored as UTC
        var storeTimeZone = await GetTimeZone(product);

        //stored as the slots generated before: FindGroupToBook groups day slots by the resource as stored, null included
        var resource = byDays ? plan.Resource : "";
        var parameter = byDays ? "" : plan.Parameter;
        var quantity = byDays ? 1 : plan.Quantity;

        var from = plan.StartDate.Date.StoreTimeToUtc(storeTimeZone);
        //the last tick of the end date: a day added to the last date of the calendar would not exist
        var to = plan.EndDate.Date.AddTicks(TimeSpan.TicksPerDay - 1).StoreTimeToUtc(storeTimeZone);
        var inRange = await _productReservationRepository.ToListAsync(_productReservationRepository.Table
            .Where(x => x.ProductId == product.Id && x.Date >= from && x.Date <= to));
        //compared in UTC: a slot is read back in UTC (MongoDB) or local time (LiteDB)
        var existing = inRange
            .Where(x => (x.Resource ?? "") == (resource ?? "") && (x.Parameter ?? "") == (parameter ?? ""))
            .CountBy(x => x.Date.ToUniversalTime())
            .ToDictionary();

        var slots = new List<ProductReservation>();
        var skipped = 0;
        foreach (var date in SlotDates(plan, storeTimeZone))
        {
            var has = existing.GetValueOrDefault(date);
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

    //a day of a calendar by days, or each time from the start to the end time of a day of a calendar by minutes or hours,
    //in UTC: a day starts at the store's midnight, and a time the clocks skip when they go forward has no slot
    private static IEnumerable<DateTime> SlotDates(ReservationCalendarPlan plan, TimeZoneInfo storeTimeZone)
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
                yield return day.StoreTimeToUtc(storeTimeZone);
                continue;
            }

            for (var time = plan.StartTime; time <= plan.EndTime; time += timeStep)
            {
                //a wall-clock time, whatever kind the plan's dates were given with
                var storeTime = DateTime.SpecifyKind(day + time, DateTimeKind.Unspecified);
                if (!storeTimeZone.IsInvalidTime(storeTime))
                    yield return storeTime.StoreTimeToUtc(storeTimeZone);
            }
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
            UpdateBuilder<ProductReservation>.Create().Set(x => x.OrderId, "").Set(x => x.OrderItemId, null));

        foreach (var slot in slots)
        {
            slot.OrderId = "";
            slot.OrderItemId = null;

            //event
            await _mediator.EntityUpdated(slot);
        }
    }

    /// <summary>
    ///     Frees the slots booked by one order item; the other items of its order keep theirs
    /// </summary>
    /// <param name="orderItemId">Order item Id</param>
    public virtual async Task CancelReservationsByOrderItemId(string orderItemId)
    {
        if (string.IsNullOrEmpty(orderItemId))
            return;

        await _productReservationRepository.UpdateManyAsync(x => x.OrderItemId == orderItemId,
            UpdateBuilder<ProductReservation>.Create().Set(x => x.OrderId, "").Set(x => x.OrderItemId, null));
    }

    //the slots a cart item books, of those free for it: vacant and held by no other cart item now
    private async Task<IList<ProductReservation>> SlotsToBook(Product product, ShoppingCartItem shoppingCartItem)
    {
        var now = DateTime.UtcNow;
        if (!string.IsNullOrEmpty(shoppingCartItem.ReservationId))
        {
            var slot = await _productReservationRepository.GetByIdAsync(shoppingCartItem.ReservationId);
            return slot != null && slot.ProductId == product.Id && string.IsNullOrEmpty(slot.OrderId) &&
                   !slot.IsBlocked && IsFreeFor(slot, shoppingCartItem.Id, now)
                ? [slot]
                : [];
        }

        if (!shoppingCartItem.RentalStartDateUtc.HasValue || !shoppingCartItem.RentalEndDateUtc.HasValue)
            return [];
        var start = shoppingCartItem.RentalStartDateUtc.Value;
        var end = shoppingCartItem.RentalEndDateUtc.Value;

        var (from, to) = ProductReservationExtensions.SlotRangeOfRentalPeriod(start, end);
        var itemId = shoppingCartItem.Id;
        var query = BookableSlots(product.Id)
            .Where(x => x.HeldUntilUtc == null || x.HeldUntilUtc <= now || x.ShoppingCartItemId == itemId)
            .Where(x => x.Date >= from && x.Date < to)
            .OrderBy(x => x.Date);
        var free = await _productReservationRepository.ToListAsync(query);

        //the resource the item holds first, so a renewed hold and the order keep what the customer was given
        var held = free.Where(x => x.ShoppingCartItemId == itemId).ToList();
        var storeTimeZone = await GetTimeZone(product);
        var groupToBook = (held.Count > 0 ? held.FindGroupToBook(product, start, end, storeTimeZone) : null) ??
                          free.FindGroupToBook(product, start, end, storeTimeZone);
        return groupToBook?.InRentalPeriod(product, start, end, storeTimeZone).ToList() ?? [];
    }

    //a stored date is read back in UTC (MongoDB) or local time (LiteDB)
    private static bool IsFreeFor(ProductReservation slot, string shoppingCartItemId, DateTime now)
    {
        return slot.HeldUntilUtc == null || slot.HeldUntilUtc.Value.ToUniversalTime() <= now ||
               slot.ShoppingCartItemId == shoppingCartItemId;
    }

    private static IQueryable<ProductReservation> NotHeld(IQueryable<ProductReservation> query, DateTime now)
    {
        return query.Where(x => x.HeldUntilUtc == null || x.HeldUntilUtc <= now);
    }

    private static UpdateBuilder<ProductReservation> ClearHold()
    {
        return UpdateBuilder<ProductReservation>.Create()
            .Set(x => x.ShoppingCartItemId, null)
            .Set(x => x.HeldByCustomerId, null)
            .Set(x => x.HeldUntilUtc, null);
    }

    private IQueryable<ProductReservation> VacantSlots(string productId)
    {
        return _productReservationRepository.Table
            .Where(x => x.ProductId == productId && (x.OrderId == "" || x.OrderId == null));
    }

    //vacant and not blocked by staff: what a cart may hold and an order book
    private IQueryable<ProductReservation> BookableSlots(string productId)
    {
        //!= true: a slot stored before the field has none, and only a test that is not "true" matches a missing field
        return VacantSlots(productId).Where(x => x.IsBlocked != true);
    }

    //taken out of sale by staff; a booked slot cannot be blocked
    private IQueryable<ProductReservation> BlockedSlots(string productId)
    {
        return VacantSlots(productId).Where(x => x.IsBlocked);
    }

    private static string LockKey(string productId)
    {
        return $"{nameof(ProductReservation)}:{productId}";
    }
}