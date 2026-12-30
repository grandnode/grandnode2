namespace Grand.Infrastructure.Configuration;

/// <summary>
///     Represents how long personal data is kept (bound from the "DataRetention" section of appsettings.json). The
///     daily "Personal data retention" task, disabled until an administrator enables it, deletes what is older; 0 or
///     less keeps the data forever.
/// </summary>
public class DataRetentionConfig
{
    /// <summary>
    ///     Days a sent e-mail, or one that used all its tries, is kept in the queue; e-mails still waiting to be sent are
    ///     never deleted
    /// </summary>
    public int QueuedEmailDays { get; set; } = 90;

    /// <summary>
    ///     Days a contact form message is kept
    /// </summary>
    public int ContactUsDays { get; set; } = 365;
}
