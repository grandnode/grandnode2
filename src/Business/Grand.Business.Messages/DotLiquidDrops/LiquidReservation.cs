using DotLiquid;

namespace Grand.Business.Messages.DotLiquidDrops;

/// <summary>
///     Tokens of a booked reservation: what one order item books. The command handler fills every value, so the getters
///     never touch a service.
/// </summary>
public class LiquidReservation : Drop
{
    public LiquidReservation()
    {
        AdditionalTokens = new Dictionary<string, string>();
    }

    /// <summary>
    ///     Name of the product booked; HTML-encoded
    /// </summary>
    public string? ProductName { get; set; }

    /// <summary>
    ///     The date, or the dates from - to, as the store shows them: in the store's time zone, in the reservation date
    ///     format
    /// </summary>
    public string? Date { get; set; }

    /// <summary>
    ///     Resource of a day reservation; HTML-encoded, empty when there is none
    /// </summary>
    public string? Resource { get; set; }

    /// <summary>
    ///     Parameter of an hour reservation; HTML-encoded, empty when there is none
    /// </summary>
    public string? Parameter { get; set; }

    /// <summary>
    ///     Duration of an hour reservation; HTML-encoded, empty when there is none
    /// </summary>
    public string? Duration { get; set; }

    /// <summary>
    ///     Absolute link to the reservations in the customer's account
    /// </summary>
    public string? Url { get; set; }

    public IDictionary<string, string> AdditionalTokens { get; set; }
}
