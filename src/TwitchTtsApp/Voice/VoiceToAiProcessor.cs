using System.Globalization;
using TwitchTtsApp.Ai;

namespace TwitchTtsApp.Voice;

public enum VoiceProcessOutcomeKind
{
    TranscribedOnly,
    Answered,
    FixedPhrase,
    Silence,
    RateLimited,
    Error
}

public sealed record VoiceProcessOutcome(
    VoiceProcessOutcomeKind Kind,
    string Text,
    string Message,
    bool LimitReached = false);

public interface IVoiceToAiMonitor
{
    event Action<string, bool>? StatusChanged;
    event Action<string>? LastTextChanged;
    string LastText { get; }
    string LastStatus { get; }
    bool LastStatusWarning { get; }
}

public sealed class VoiceToAiProcessor : IVoiceToAiMonitor
{
    private readonly AppConfig config;
    private readonly SttService sttService;
    private readonly Func<AppConfig, string, ITranscriber> transcriberFactory;
    private readonly Func<string> apiKeyProvider;
    private readonly Func<string> ownerLoginProvider;
    private readonly ChatMessageHandler chatMessageHandler;
    private readonly SemaphoreSlim processLock = new(1, 1);
    private string lastText = "";
    private string lastStatus = "Voz a texto: listo";
    private int lastStatusWarning;

    public VoiceToAiProcessor(
        AppConfig config,
        SttService sttService,
        Func<AppConfig, string, ITranscriber> transcriberFactory,
        Func<string> apiKeyProvider,
        Func<string> ownerLoginProvider,
        ChatMessageHandler chatMessageHandler)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.sttService = sttService ?? throw new ArgumentNullException(nameof(sttService));
        this.transcriberFactory = transcriberFactory ??
            throw new ArgumentNullException(nameof(transcriberFactory));
        this.apiKeyProvider = apiKeyProvider ??
            throw new ArgumentNullException(nameof(apiKeyProvider));
        this.ownerLoginProvider = ownerLoginProvider ??
            throw new ArgumentNullException(nameof(ownerLoginProvider));
        this.chatMessageHandler = chatMessageHandler ??
            throw new ArgumentNullException(nameof(chatMessageHandler));
    }

    public event Action<string, bool>? StatusChanged;
    public event Action<string>? LastTextChanged;
    public string LastText => Volatile.Read(ref lastText);
    public string LastStatus => Volatile.Read(ref lastStatus);
    public bool LastStatusWarning => Volatile.Read(ref lastStatusWarning) != 0;

    private void NotificarEstado(string texto, bool warning)
    {
        var seguro = texto ?? "";
        Volatile.Write(ref lastStatus, seguro);
        Volatile.Write(ref lastStatusWarning, warning ? 1 : 0);
        StatusChanged?.Invoke(seguro, warning);
    }

    private void NotificarUltimoTexto(string texto)
    {
        var seguro = texto ?? "";
        Volatile.Write(ref lastText, seguro);
        LastTextChanged?.Invoke(seguro);
    }

    public async Task<VoiceProcessOutcome> ProcessAsync(
        string wavPath,
        double durationSeconds,
        CancellationToken cancellationToken = default)
    {
        await processLock.WaitAsync(cancellationToken);
        try
        {
            if (!config.AiSttEnabled)
                return new VoiceProcessOutcome(VoiceProcessOutcomeKind.Error, "", "");

            var durationText = durationSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            NotificarEstado("Voz a texto: transcribiendo...", false);

            var apiKey = apiKeyProvider() ?? "";
            var transcriber = transcriberFactory(config, apiKey);
            var options = new SttProcessOptions
            {
                SilenceThresholdDb = config.AiSttSilenceThresholdDb,
                MinVoiceMs = config.AiSttMinVoiceMs,
                MaxAudioSecondsPerDay = config.AiSttMaxAudioSecondsPerDay,
                ApiKey = apiKey
            };
            var result = await sttService.TranscribeAsync(
                wavPath, durationSeconds, transcriber, options, cancellationToken);

            if (!result.Success)
            {
                NotificarEstado(result.Message, true);
                return new VoiceProcessOutcome(
                    VoiceProcessOutcomeKind.Error, "", result.Message, result.LimitReached);
            }

            NotificarUltimoTexto(result.Text);

            if (!config.AiVoiceToAiEnabled)
            {
                var ready = $"Voz a texto: listo ({durationText} s de audio)";
                NotificarEstado(ready, false);
                return new VoiceProcessOutcome(
                    VoiceProcessOutcomeKind.TranscribedOnly, result.Text, ready);
            }

            var owner = (ownerLoginProvider() ?? "").Trim();
            NotificarEstado("Voz a texto: pensando...", false);
            var reply = await chatMessageHandler.HandleOwnerVoiceAsync(
                owner, result.Text, cancellationToken);

            var outcomeKind = reply.Result switch
            {
                AiOwnerVoiceResult.Text => VoiceProcessOutcomeKind.Answered,
                AiOwnerVoiceResult.FixedPhrase => VoiceProcessOutcomeKind.FixedPhrase,
                AiOwnerVoiceResult.RateLimited => VoiceProcessOutcomeKind.RateLimited,
                AiOwnerVoiceResult.Error => VoiceProcessOutcomeKind.Error,
                _ => VoiceProcessOutcomeKind.Silence
            };

            string message;
            var warning = false;
            switch (outcomeKind)
            {
                case VoiceProcessOutcomeKind.Answered:
                    message = $"Voz a texto: listo ({durationText} s de audio)";
                    break;
                case VoiceProcessOutcomeKind.RateLimited:
                    message = "Voz a texto: límite global de IA alcanzado";
                    warning = true;
                    break;
                case VoiceProcessOutcomeKind.FixedPhrase:
                case VoiceProcessOutcomeKind.Silence:
                    message = "Voz a texto: la IA no respondió";
                    warning = true;
                    break;
                default:
                    message = "Voz a texto: no se pudo procesar.";
                    warning = true;
                    outcomeKind = VoiceProcessOutcomeKind.Error;
                    break;
            }

            NotificarEstado(message, warning);
            return new VoiceProcessOutcome(outcomeKind, reply.Text, message);
        }
        finally
        {
            processLock.Release();
        }
    }
}
