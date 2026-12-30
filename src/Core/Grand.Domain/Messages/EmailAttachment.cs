namespace Grand.Domain.Messages;

/// <summary>
///     A file an email carries in itself, not a reference to a download
/// </summary>
public class EmailAttachment
{
    /// <summary>
    ///     Gets or sets the file name the recipient sees
    /// </summary>
    public string FileName { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the MIME content type, with its parameters (e.g. "text/calendar; charset=utf-8")
    /// </summary>
    public string ContentType { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the file content
    /// </summary>
    public byte[] Content { get; set; } = [];
}
