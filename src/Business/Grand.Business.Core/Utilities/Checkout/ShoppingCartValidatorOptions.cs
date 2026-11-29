namespace Grand.Business.Core.Utilities.Checkout;

public class ShoppingCartValidatorOptions
{
    public bool GetAttributesWarnings = true;
    public bool GetGiftVoucherWarnings = true;
    public bool GetInventoryWarnings = true;
    public bool GetRequiredProductWarnings = true;
    public bool GetReservationWarnings = true;
    public bool GetStandardWarnings = true;

    /// <summary>
    ///     Whether the reservation check of an item already in the cart holds its slots again, renewing a hold that ran
    ///     out. A caller that holds the slots itself after the checks turns it off; the check then leaves their
    ///     availability to that hold.
    /// </summary>
    public bool HoldReservationSlots = true;

    /// <summary>
    ///     A copy whose reservation check leaves the availability of the slots to the caller's own hold
    /// </summary>
    public ShoppingCartValidatorOptions WithoutReservationHold()
    {
        var copy = (ShoppingCartValidatorOptions)MemberwiseClone();
        copy.HoldReservationSlots = false;
        return copy;
    }
}