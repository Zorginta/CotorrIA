namespace TwitchTtsApp.Ai;

public sealed record ProveedorIaPreset(
    string Id,
    string Nombre,
    string BaseUrl,
    string Modelo,
    string Gratis,
    string Notas);

public static class ProveedoresIaPresets
{
    public const string IdPersonalizado = "personalizado";
    public const string IdGemini = "gemini";
    public const string IdOpenRouter = "openrouter";
    public const string IdGroq = "groq";

    public static ProveedorIaPreset Personalizado { get; } = new(
        IdPersonalizado,
        "Personalizado",
        "",
        "",
        "",
        "URL y modelo libres.");

    private static readonly ProveedorIaPreset[] PresetArray =
    {
        new(
            IdGemini,
            "Google Gemini",
            "https://generativelanguage.googleapis.com/v1beta/openai/",
            "gemini-3.5-flash-lite",
            "Sí",
            "Dejar Razonamiento en (por defecto) salvo necesidad."),
        new(
            IdOpenRouter,
            "OpenRouter",
            "https://openrouter.ai/api/v1",
            "openrouter/free",
            "Sí",
            "El filtro Solo gratis probables no lista openrouter/free; el preset completa el modelo."),
        new(
            IdGroq,
            "Groq",
            "https://api.groq.com/openai/v1",
            "openai/gpt-oss-20b",
            "Sí",
            "Destildar Solo gratis probables al cargar modelos.")
    };

    public static IReadOnlyList<ProveedorIaPreset> Presets { get; } =
        Array.AsReadOnly(PresetArray);

    public static IReadOnlyList<ProveedorIaPreset> Opciones { get; } =
        Array.AsReadOnly(PresetArray.Concat(new[] { Personalizado }).ToArray());

    public static string? NormalizarBaseUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
            return null;

        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri))
            return null;

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return null;

        if (string.IsNullOrEmpty(uri.Host))
            return null;

        var authority = uri.GetLeftPart(UriPartial.Authority);
        var path = uri.AbsolutePath.TrimEnd('/');
        return authority + path + uri.Query;
    }

    public static ProveedorIaPreset? BuscarPorBaseUrl(string? baseUrl)
    {
        var normalizada = NormalizarBaseUrl(baseUrl);
        if (normalizada is null)
            return null;

        foreach (var preset in Presets)
        {
            if (string.Equals(
                    NormalizarBaseUrl(preset.BaseUrl),
                    normalizada,
                    StringComparison.Ordinal))
                return preset;
        }

        return null;
    }
}
