namespace Grand.Infrastructure.Configuration;

/// <summary>
///     Represents the queued e-mail config (bound from the "QueuedEmail" section of appsettings.json)
/// </summary>
public class QueuedEmailConfig
{
    /// <summary>
    ///     Minutes the "Send emails" task waits before the next try of an e-mail that failed to send, one value per
    ///     retry - an e-mail gets one try more than there are values. Null or empty uses the default of the task.
    /// </summary>
    public int[]? RetryDelayMinutes { get; set; }
}
