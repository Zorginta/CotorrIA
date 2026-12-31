namespace TwitchTtsApp.Ai;

public enum AiError
{
    None,
    Timeout,
    RateLimited,
    Auth,
    Network,
    EmptyResponse,
    Other
}

public sealed class AiResult
{
    private AiResult(bool success, string text, AiError error, int? httpStatus = null)
    {
        Success = success;
        Text = text;
        Error = error;
        HttpStatus = httpStatus;
    }

    public bool Success { get; }
    public string Text { get; }
    public AiError Error { get; }
    public int? HttpStatus { get; }

    public static AiResult Ok(string text, int? httpStatus = null) =>
        new(true, text ?? "", AiError.None, httpStatus);

    public static AiResult Fail(AiError error, int? httpStatus = null) =>
        new(false, "", error, httpStatus);
}
