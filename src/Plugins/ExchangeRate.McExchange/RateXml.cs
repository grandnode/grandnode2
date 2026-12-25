using System.Xml;

namespace ExchangeRate.McExchange;

internal static class RateXml
{
    /// <summary>
    ///     Loads a bank response. A rate feed has no DTD; refusing one also refuses entity expansion and external
    ///     entities, so a tampered response is rejected instead of parsed.
    /// </summary>
    public static XmlDocument Load(string xml)
    {
        var document = new XmlDocument { XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        document.Load(reader);
        return document;
    }
}