using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Marketing.Documents;
using Grand.Domain.Directory;
using Grand.Domain.Documents;
using Grand.Web.Common.Localization;
using Grand.Web.Features.Models.Customers;
using Grand.Web.Models.Customer;
using Grand.Mediator;
using Document = Grand.Web.Models.Customer.Document;

namespace Grand.Web.Features.Handlers.Customers;

public class GetDocumentsHandler : IRequestHandler<GetDocuments, DocumentsModel>
{
    private readonly ICurrencyService _currencyService;
    private readonly IDocumentService _documentService;
    private readonly DocumentSettings _documentSettings;
    private readonly IDocumentTypeService _documentTypeService;
    private readonly IEnumTranslationService _enumTranslationService;
    private readonly IPriceFormatter _priceFormatter;

    public GetDocumentsHandler(IDocumentService documentService,
        IDocumentTypeService documentTypeService,
        DocumentSettings documentSettings,
        IEnumTranslationService enumTranslationService,
        ICurrencyService currencyService,
        IPriceFormatter priceFormatter)
    {
        _documentService = documentService;
        _documentTypeService = documentTypeService;
        _documentSettings = documentSettings;
        _enumTranslationService = enumTranslationService;
        _currencyService = currencyService;
        _priceFormatter = priceFormatter;
    }

    public async Task<DocumentsModel> Handle(GetDocuments request, CancellationToken cancellationToken)
    {
        if (request.Command.PageSize <= 0) request.Command.PageSize = _documentSettings.PageSize;
        if (request.Command.PageNumber <= 0) request.Command.PageNumber = 1;

        var model = new DocumentsModel {
            CustomerId = request.Customer.Id
        };
        var documents = await _documentService.GetByCustomer(request.Customer, request.Store.Id,
            request.Command.PageNumber - 1, request.Command.PageSize);
        model.PagingContext.LoadPagedList(documents);

        //one query for the page, not one for every document
        var documentTypes = documents.Count > 0
            ? (await _documentTypeService.GetAll()).ToDictionary(x => x.Id, x => x.Name)
            : new Dictionary<string, string>();

        foreach (var item in documents)
        {
            var currency = await GetCurrency(item.CurrencyCode);
            var doc = new Document {
                Id = item.Id,
                Amount = _priceFormatter.FormatPrice(item.TotalAmount, currency),
                AmountValue = item.TotalAmount,
                OutstandAmount = _priceFormatter.FormatPrice(item.OutstandAmount, currency),
                OutstandAmountValue = item.OutstandAmount,
                CurrencyCode = item.CurrencyCode,
                Link = IsWebLink(item.Link) ? item.Link : null,
                Name = item.Name,
                Number = item.Number,
                Quantity = item.Quantity,
                Status = _enumTranslationService.GetTranslationEnum(item.StatusId),
                Description = item.Description,
                DocDate = item.DocDate,
                DueDate = item.DueDate,
                DocumentType = item.DocumentTypeId != null ? documentTypes.GetValueOrDefault(item.DocumentTypeId) : null,
                DownloadId = item.DownloadId
            };
            model.DocumentList.Add(doc);
        }

        return model;
    }

    private async Task<Currency?> GetCurrency(string? currencyCode)
    {
        //a document without a currency code holds its amounts in the primary store currency
        if (string.IsNullOrEmpty(currencyCode))
            return await _currencyService.GetPrimaryStoreCurrency();

        //a code that is not a currency of the store is still shown next to the amount
        return await _currencyService.GetCurrencyByCode(currencyCode) ?? new Currency { CurrencyCode = currencyCode };
    }

    //the link is rendered as an anchor, so a javascript: or data: link is not passed on
    private static bool IsWebLink(string? link)
    {
        return Uri.TryCreate(link, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}