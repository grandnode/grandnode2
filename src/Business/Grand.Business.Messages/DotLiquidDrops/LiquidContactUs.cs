using DotLiquid;
using System.Net;

namespace Grand.Business.Messages.DotLiquidDrops;

public class LiquidContactUs : Drop
{
    /// <summary>
    ///     Subject line of an enquiry with its own subject. The visitor's text is the value of the token, never the
    ///     template source
    /// </summary>
    public const string SubjectTemplate = "{{ContactUs.Subject}}";

    public LiquidContactUs(string senderEmail, string senderName, string subject, string body,
        string attributeDescription)
    {
        SenderEmail = WebUtility.HtmlEncode(senderEmail);
        SenderName = WebUtility.HtmlEncode(senderName);
        Subject = WebUtility.HtmlEncode(subject);
        Body = body;
        AttributeDescription = attributeDescription;

        AdditionalTokens = new Dictionary<string, string>();
    }

    public string SenderEmail { get; }

    public string SenderName { get; }

    public string Subject { get; }

    public string Body { get; }

    public string AttributeDescription { get; }

    public IDictionary<string, string> AdditionalTokens { get; set; }
}