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

    /// <summary>
    ///     Gets the pauses between tries: the configured ones, or the default that covers a few hours of an SMTP outage
    /// </summary>
    public int[] GetRetryDelayMinutes()
    {
        return RetryDelayMinutes is { Length: > 0 } retryDelayMinutes ? retryDelayMinutes : [1, 5, 15, 30, 60, 120];
    }

    /// <summary>
    ///     Gets how many times an e-mail is tried before it is given up: one try more than there are pauses
    /// </summary>
    public int GetMaxSendTries()
    {
        return GetRetryDelayMinutes().Length + 1;
    }
}
