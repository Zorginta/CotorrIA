using NAudio.Wave;

namespace TwitchTtsApp.Voice;

public sealed class AudioLevelAnalysis
{
    public AudioLevelAnalysis(double rmsDbFs, double voiceMs)
    {
        RmsDbFs = rmsDbFs;
        VoiceMs = voiceMs;
    }

    public double RmsDbFs { get; }
    public double VoiceMs { get; }
}

public static class AudioLevelAnalyzer
{
    public const double SilenceFloorDb = -120.0;
    private const double SegmentMs = 20.0;

    public static AudioLevelAnalysis Analyze(string wavPath, double silenceThresholdDb)
    {
        if (string.IsNullOrWhiteSpace(wavPath))
            throw new ArgumentException("Falta la ruta del WAV.", nameof(wavPath));
        if (!File.Exists(wavPath))
            throw new FileNotFoundException("No se encontró el WAV.", wavPath);

        using var reader = new WaveFileReader(wavPath);
        var format = reader.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16)
            throw new InvalidDataException("El WAV no es PCM de 16 bits.");
        if (format.SampleRate <= 0 || format.Channels <= 0)
            throw new InvalidDataException("Formato de WAV inválido.");

        var sampleProvider = reader.ToSampleProvider();
        var sampleRate = format.SampleRate;
        var channels = format.Channels;
        var framesPerSegment = Math.Max(1, (int)Math.Round(sampleRate * SegmentMs / 1000.0));
        var segmentSamples = framesPerSegment * channels;
        var buffer = new float[segmentSamples];

        double totalSumSquares = 0;
        long totalSamples = 0;
        double voiceMs = 0;

        while (true)
        {
            var read = ReadFully(sampleProvider, buffer, segmentSamples);
            if (read <= 0)
                break;

            double sumSquares = 0;
            for (var i = 0; i < read; i++)
            {
                double sample = buffer[i];
                sumSquares += sample * sample;
            }

            totalSumSquares += sumSquares;
            totalSamples += read;

            var framesInSegment = read / channels;
            var windowMs = framesInSegment * 1000.0 / sampleRate;
            var segmentDb = ToDb(sumSquares / read);
            if (windowMs > 0 && segmentDb > silenceThresholdDb)
                voiceMs += windowMs;

            if (read < segmentSamples)
                break;
        }

        var rmsDb = totalSamples > 0
            ? ToDb(totalSumSquares / totalSamples)
            : SilenceFloorDb;
        return new AudioLevelAnalysis(rmsDb, voiceMs);
    }

    private static int ReadFully(ISampleProvider provider, float[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var read = provider.Read(buffer, total, count - total);
            if (read <= 0)
                break;
            total += read;
        }
        return total;
    }

    private static double ToDb(double meanSquare)
    {
        if (meanSquare <= 0)
            return SilenceFloorDb;
        var db = 10.0 * Math.Log10(meanSquare);
        return Math.Max(SilenceFloorDb, db);
    }
}
