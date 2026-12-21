namespace InputTracker;

internal static class UserFacingError
{
    // Preserve short validation prompts from the UI, never surface native exception text.
    internal static string Describe(Exception error, string fallback)
    {
        string message = error.Message;
        return error is InvalidOperationException or ArgumentException
            && message.Length > 0 && message[0] is >= '一' and <= '鿿'
            && message.Length <= 64 && !message.Contains('\n')
            ? message : fallback;
    }
}
