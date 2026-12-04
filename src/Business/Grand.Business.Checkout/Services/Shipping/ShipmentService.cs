using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Shipping;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Grand.SharedKernel;

namespace Grand.Business.Checkout.Services.Shipping;

/// <summary>
///     Shipment service
/// </summary>
public class ShipmentService : IShipmentService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    /// <param name="shipmentRepository">Shipment repository</param>
    /// <param name="shipmentNoteRepository">Order note repository</param>
    /// <param name="mediator">Mediator</param>
    public ShipmentService(IRepository<Shipment> shipmentRepository, IRepository<ShipmentNote> shipmentNoteRepository,
        IMediator mediator)
    {
        _shipmentRepository = shipmentRepository;
        _shipmentNoteRepository = shipmentNoteRepository;
        _mediator = mediator;
    }

    #endregion

    #region Fields

    /// <summary>
    ///     How many times a shipment insert is retried when another insert took the same shipment number
    /// </summary>
    private const int ShipmentNumberAttempts = 5;

    private readonly IRepository<Shipment> _shipmentRepository;
    private readonly IRepository<ShipmentNote> _shipmentNoteRepository;
    private readonly IMediator _mediator;

    #endregion

    #region Methods

    /// <summary>
    ///     Search shipments
    /// </summary>
    /// <param name="vendorId">Vendor identifier; "" to load all records</param>
    /// <param name="storeId">Store identifier</param>
    /// <param name="warehouseId">
    ///     Warehouse identifier, only shipments with products from a specified warehouse will be loaded;
    ///     0 to load all orders
    /// </param>
    /// <param name="shippingCountryId">Shipping country identifier; "" to load all records</param>
    /// <param name="shippingStateId">Shipping state identifier; "" to load all records</param>
    /// <param name="shippingCity">Shipping city; null to load all records</param>
    /// <param name="trackingNumber">Search by tracking number</param>
    /// <param name="loadNotShipped">A value indicating whether we should load only not shipped shipments</param>
    /// <param name="createdFromUtc">Created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Created date to (UTC); null to load all records</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Shipments</returns>
    public virtual async Task<IPagedList<Shipment>> GetAllShipments(string? storeId = "", string? vendorId = "",
        string? warehouseId = "",
        string? shippingCountryId = "",
        int shippingStateId = 0,
        string? shippingCity = null,
        string? trackingNumber = null,
        bool loadNotShipped = false,
        DateTime? createdFromUtc = null, DateTime? createdToUtc = null,
        int pageIndex = 0, int pageSize = int.MaxValue)
    {
        var query = from p in _shipmentRepository.Table
            select p;

        if (!string.IsNullOrEmpty(storeId)) query = query.Where(x => x.StoreId == storeId);
        if (!string.IsNullOrEmpty(vendorId)) query = query.Where(x => x.VendorId == vendorId);
        if (!string.IsNullOrEmpty(trackingNumber))
            query = query.Where(s => s.TrackingNumber != null && s.TrackingNumber.Contains(trackingNumber));

        if (loadNotShipped)
            query = query.Where(s => !s.ShippedDateUtc.HasValue);
        if (createdFromUtc.HasValue)
            query = query.Where(s => createdFromUtc.Value <= s.CreatedOnUtc);
        if (createdToUtc.HasValue)
            query = query.Where(s => createdToUtc.Value >= s.CreatedOnUtc);

        query = query.OrderByDescending(x => x.CreatedOnUtc);
        var shipments = await _shipmentRepository.PagedAsync(query, pageIndex, pageSize);
        return shipments;
    }

    /// <summary>
    ///     Get shipment by identifiers
    /// </summary>
    /// <param name="shipmentIds">Shipment identifiers</param>
    /// <returns>Shipments</returns>
    public virtual async Task<IList<Shipment>> GetShipmentsByIds(string[] shipmentIds)
    {
        if (shipmentIds == null || shipmentIds.Length == 0)
            return new List<Shipment>();

        var query = from o in _shipmentRepository.Table
            where shipmentIds.Contains(o.Id)
            select o;
        return await _shipmentRepository.ToListAsync(query);
    }


    public virtual async Task<IList<Shipment>> GetShipmentsByOrder(string orderId)
    {
        return await _shipmentRepository.ToListAsync(
            _shipmentRepository.Table.Where(x => x.OrderId == orderId));
    }

    /// <summary>
    ///     Gets a shipment
    /// </summary>
    /// <param name="shipmentId">Shipment identifier</param>
    /// <returns>Shipment</returns>
    public virtual Task<Shipment?> GetShipmentById(string? shipmentId)
    {
        return _shipmentRepository.GetByIdAsync(shipmentId);
    }

    /// <summary>
    ///     Inserts a shipment
    /// </summary>
    /// <param name="shipment">Shipment</param>
    public virtual async Task InsertShipment(Shipment shipment)
    {
        ArgumentNullException.ThrowIfNull(shipment);

        //the shipment number is taken from the collection itself, so two concurrent inserts can read the same
        //value - the unique index on ShipmentNumber rejects the loser and the number is read again
        var query = _shipmentRepository.Table.OrderByDescending(x => x.ShipmentNumber).Select(x => x.ShipmentNumber);
        for (var attempt = 1;; attempt++)
        {
            var lastShipmentNumber = await _shipmentRepository.FirstOrDefaultAsync(query);
            shipment.ShipmentNumber = lastShipmentNumber + 1;

            try
            {
                await _shipmentRepository.InsertAsync(shipment);
                break;
            }
            catch (DuplicateKeyGrandException) when (attempt < ShipmentNumberAttempts)
            {
            }
        }

        //event notification
        await _mediator.EntityInserted(shipment);
    }

    /// <summary>
    ///     Updates the shipment
    /// </summary>
    /// <param name="shipment">Shipment</param>
    public virtual async Task UpdateShipment(Shipment shipment)
    {
        ArgumentNullException.ThrowIfNull(shipment);

        await _shipmentRepository.UpdateAsync(shipment);

        //event notification
        await _mediator.EntityUpdated(shipment);
    }

    /// <summary>
    ///     Deletes a shipment
    /// </summary>
    /// <param name="shipment">Shipment</param>
    public virtual async Task DeleteShipment(Shipment shipment)
    {
        ArgumentNullException.ThrowIfNull(shipment);

        await _shipmentRepository.DeleteAsync(shipment);

        //event notification
        await _mediator.EntityDeleted(shipment);
    }

    #region Shipment notes

    /// <summary>
    ///     Deletes an order note
    /// </summary>
    /// <param name="shipmentNote">The order note</param>
    public virtual async Task DeleteShipmentNote(ShipmentNote shipmentNote)
    {
        ArgumentNullException.ThrowIfNull(shipmentNote);

        await _shipmentNoteRepository.DeleteAsync(shipmentNote);

        //event notification
        await _mediator.EntityDeleted(shipmentNote);
    }

    /// <summary>
    ///     Deletes an shipment note
    /// </summary>
    /// <param name="shipmentNote">The shipment note</param>
    public virtual async Task InsertShipmentNote(ShipmentNote shipmentNote)
    {
        ArgumentNullException.ThrowIfNull(shipmentNote);

        await _shipmentNoteRepository.InsertAsync(shipmentNote);

        //event notification
        await _mediator.EntityInserted(shipmentNote);
    }

    public virtual async Task<IList<ShipmentNote>> GetShipmentNotes(string shipmentId)
    {
        var query = from shipmentNote in _shipmentNoteRepository.Table
            where shipmentNote.ShipmentId == shipmentId
            orderby shipmentNote.CreatedOnUtc descending
            select shipmentNote;

        return await _shipmentNoteRepository.ToListAsync(query);
    }

    /// <summary>
    ///     Get shipment note by id
    /// </summary>
    /// <param name="shipmentNoteId">Shipment note identifier</param>
    /// <returns>shipmentNote</returns>
    public virtual async Task<ShipmentNote?> GetShipmentNote(string shipmentNoteId)
    {
        return await _shipmentNoteRepository.FirstOrDefaultAsync(
            _shipmentNoteRepository.Table.Where(x => x.Id == shipmentNoteId));
    }

    #endregion

    #endregion
}