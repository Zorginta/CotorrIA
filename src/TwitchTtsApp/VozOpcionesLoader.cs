namespace TwitchTtsApp;

public interface IVozOpcionesLoader
{
    Task<IReadOnlyList<TtsEngine.PollyVoiceOption>> CargarVocesPollyAsync(
        string accessKeyId,
        string secretAccessKey,
        string region,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> CargarVocesWindowsAsync(
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudTtsVoiceOption>> CargarVocesCloudAsync(
        TtsProvider provider,
        string apiKey,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudTtsModelOption>> CargarModelosCloudAsync(
        TtsProvider provider,
        string apiKey,
        CancellationToken cancellationToken);
}

public sealed class VozOpcionesLoader : IVozOpcionesLoader
{
    private readonly Func<IReadOnlyList<string>> listarVocesWindows;

    public VozOpcionesLoader(Func<IReadOnlyList<string>>? listarVocesWindows = null)
    {
        this.listarVocesWindows = listarVocesWindows ?? (() => Array.Empty<string>());
    }

    public Task<IReadOnlyList<TtsEngine.PollyVoiceOption>> CargarVocesPollyAsync(
        string accessKeyId,
        string secretAccessKey,
        string region,
        CancellationToken cancellationToken) =>
        TtsEngine.GetSpanishPollyVoicesAsync(
            accessKeyId, secretAccessKey, region, cancellationToken);

    public Task<IReadOnlyList<string>> CargarVocesWindowsAsync(
        CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<string>>(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var voces = listarVocesWindows() ?? Array.Empty<string>();
                cancellationToken.ThrowIfCancellationRequested();
                return voces;
            },
            cancellationToken);

    public Task<IReadOnlyList<CloudTtsVoiceOption>> CargarVocesCloudAsync(
        TtsProvider provider,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var config = new AppConfig();
        var secret = CrearSecreto(provider, apiKey);
        var service = new CloudTtsService(config, secret);
        return service.GetVoicesAsync(provider, cancellationToken);
    }

    public Task<IReadOnlyList<CloudTtsModelOption>> CargarModelosCloudAsync(
        TtsProvider provider,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var config = new AppConfig();
        var secret = CrearSecreto(provider, apiKey);
        var service = new CloudTtsService(config, secret);
        return service.GetModelsAsync(provider, cancellationToken);
    }

    private static AppConfig.AwsSecret CrearSecreto(TtsProvider provider, string apiKey)
    {
        var secret = new AppConfig.AwsSecret();
        switch (provider)
        {
            case TtsProvider.FishAudio:
                secret.FishAudioApiKey = apiKey;
                break;
            case TtsProvider.ElevenLabs:
                secret.ElevenLabsApiKey = apiKey;
                break;
            case TtsProvider.TtsMonster:
                secret.TtsMonsterApiKey = apiKey;
                break;
        }
        return secret;
    }
}
