namespace Grand.Infrastructure.Caching.Constants;

public static partial class CacheKey
{
    #region Order status

    /// <summary>
    ///     Key for caching
    /// </summary>
    public static string ORDER_STATUS_ALL => "Grand.orderstatus.all";

    #endregion

    #region Checkout attributes

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : store ID
    ///     {1} : >A value indicating whether we should exclude shippable attributes
    ///     {2} : show hidden (group-limited) attributes?
    ///     {3} : customer group ids (empty when ACL does not apply)
    /// </remarks>
    public static string CHECKOUTATTRIBUTES_ALL_KEY => "Grand.checkoutattribute.all-{0}-{1}-{2}-{3}";

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : checkout attribute ID
    /// </remarks>
    public static string CHECKOUTATTRIBUTES_BY_ID_KEY => "Grand.checkoutattribute.id-{0}";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string CHECKOUTATTRIBUTES_PATTERN_KEY => "Grand.checkoutattribute.";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string CHECKOUTATTRIBUTEVALUES_PATTERN_KEY => "Grand.checkoutattributevalue.";

    #endregion

    #region Order tags

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : store ID
    /// </remarks>
    public static string ORDERTAG_COUNT_KEY => "Grand.ordertag.count-{0}";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string ORDERTAG_PATTERN_KEY => "Grand.ordertag.";

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : order ID
    /// </remarks>
    public static string ORDERS_BY_ID_KEY => "Grand.order.id-{0}";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string ORDERS_PATTERN_KEY => "Grand.order.";

    /// <summary>
    ///     Key marking a link sent to a guest's order lately; outside ORDERS_PATTERN_KEY, which every change of an
    ///     order clears. {0} - order ID
    /// </summary>
    public static string GUEST_ORDER_LINK_KEY => "Grand.guestorder.link-{0}";

    /// <summary>
    ///     Key marking a withdrawal link sent for an order lately; outside ORDERS_PATTERN_KEY, which every change of an
    ///     order clears. {0} - order ID
    /// </summary>
    public static string CONTRACT_WITHDRAWAL_LINK_KEY => "Grand.withdrawal.link-{0}";

    #endregion
}