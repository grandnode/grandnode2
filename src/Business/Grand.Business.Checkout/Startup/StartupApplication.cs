using Grand.Business.Checkout.Services.CheckoutAttributes;
using Grand.Business.Checkout.Services.ExportImport;
using Grand.Business.Checkout.Services.GiftVouchers;
using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Checkout.Services.Payments;
using Grand.Business.Checkout.Services.Shipping;
using Grand.Business.Checkout.Services.Shipping.ReturnProviders;
using Grand.Business.Core.Interfaces.Checkout.CheckoutAttributes;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.ExportImport;
using Grand.Business.Core.Interfaces.System.Reports;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Grand.Business.Checkout.Startup;

public class StartupApplication : IStartupApplication
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        RegisterOrdersService(services);
        RegisterPaymentsService(services);
        RegisterShippingService(services);
        RegisterExportImport(services);
    }

    public int Priority => 100;
    public bool BeforeConfigure => false;


    private static void RegisterOrdersService(IServiceCollection serviceCollection)
    {
        serviceCollection.AddScoped<ILoyaltyPointsService, LoyaltyPointsService>();
        serviceCollection.AddScoped<IGiftVoucherService, GiftVoucherService>();
        serviceCollection.AddScoped<IOrderService, OrderService>();
        serviceCollection.AddScoped<IOrderStatusService, OrderStatusService>();
        serviceCollection.AddScoped<IOrderCalculationService, OrderCalculationService>();
        serviceCollection.AddScoped<IShoppingCartSubTotalService, ShoppingCartSubTotalService>();
        serviceCollection.AddScoped<IShoppingCartShippingService, ShoppingCartShippingService>();
        serviceCollection.AddScoped<IShoppingCartTaxService, ShoppingCartTaxService>();
        serviceCollection.AddScoped<ILoyaltyPointsCalculationService, LoyaltyPointsCalculationService>();
        serviceCollection.AddScoped<IMerchandiseReturnService, MerchandiseReturnService>();
        serviceCollection.AddScoped<IMerchandiseReturnWorkflowService, MerchandiseReturnWorkflowService>();
        serviceCollection.AddScoped<IMerchandiseReturnLabelService, MerchandiseReturnLabelService>();
        serviceCollection.AddScoped<IMerchandiseReturnRefundService, MerchandiseReturnRefundService>();
        serviceCollection.AddScoped<IOrderApprovalService, OrderApprovalService>();
        serviceCollection.AddScoped<IOrderPlacementService, OrderPlacementService>();
        serviceCollection.AddScoped<ICheckoutClaimService, CheckoutClaimService>();
        serviceCollection.AddScoped<IOrderPlacementRuleProvider, OrderApprovalLimitRuleProvider>();
        serviceCollection.AddScoped<IOrderPlacementRuleProvider, RecurringPaymentRuleProvider>();
        serviceCollection.AddScoped<ICompanyCreditService, CompanyCreditService>();
        serviceCollection.AddScoped<IPaymentReminderService, PaymentReminderService>();
        serviceCollection.AddScoped<IReservationReminderService, ReservationReminderService>();
        serviceCollection.AddScoped<IRecurringPaymentService, RecurringPaymentService>();
        serviceCollection.AddScoped<ILoyaltyPointsService, LoyaltyPointsService>();
        serviceCollection.AddScoped<IShoppingCartService, ShoppingCartService>();
        serviceCollection.AddScoped<IShoppingCartValidator, ShoppingCartValidator>();
        serviceCollection.AddScoped<ICheckoutAttributeFormatter, CheckoutAttributeFormatter>();
        serviceCollection.AddScoped<ICheckoutAttributeParser, CheckoutAttributeParser>();
        serviceCollection.AddScoped<ICheckoutAttributeService, CheckoutAttributeService>();
        serviceCollection.AddScoped<IOrderTagService, OrderTagService>();
        serviceCollection.AddScoped<IOrderReportService, OrderReportService>();
    }

    private static void RegisterPaymentsService(IServiceCollection serviceCollection)
    {
        serviceCollection.AddScoped<IPaymentService, PaymentService>();
        serviceCollection.AddScoped<IPaymentTransactionService, PaymentTransactionService>();
        serviceCollection.AddScoped<IPaymentTransactionHistoryService, PaymentTransactionHistoryService>();
    }

    private static void RegisterShippingService(IServiceCollection serviceCollection)
    {
        serviceCollection.AddScoped<IShipmentService, ShipmentService>();
        serviceCollection.AddScoped<IShippingService, ShippingService>();
        serviceCollection.AddScoped<IReturnShippingService, ReturnShippingService>();
        serviceCollection.AddScoped<IReturnShippingProvider, SendYourselfReturnProvider>();
        serviceCollection.AddScoped<IReturnShippingProvider, InStoreReturnProvider>();
        serviceCollection.AddScoped<IPickupPointService, PickupPointService>();
        serviceCollection.AddScoped<IDeliveryDateService, DeliveryDateService>();
        serviceCollection.AddScoped<IWarehouseService, WarehouseService>();
        serviceCollection.AddScoped<IWarehouseLocationService, WarehouseLocationService>();
        serviceCollection.AddScoped<IShippingMethodService, ShippingMethodService>();
    }

    private static void RegisterExportImport(IServiceCollection serviceCollection)
    {
        serviceCollection.AddScoped<ISchemaProperty<Order>, OrderSchemaProperty>();
    }
}