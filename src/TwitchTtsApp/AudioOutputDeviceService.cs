using System.ComponentModel;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace TwitchTtsApp;

public sealed record AudioOutputDeviceInfo(
    int DeviceNumber,
    string Name,
    string FullName = "",
    bool IsTruncated = false)
{
    public string DisplayName =>
        string.IsNullOrWhiteSpace(FullName) ? Name : FullName;
}

public sealed record AudioOutputDeviceOption(
    int DeviceNumber,
    string Name,
    string DisplayName,
    bool Disponible = true,
    string ShortName = "",
    bool IsTruncated = false);

public static class AudioOutputDeviceService
{
    public const int MaxNameLength = 31;

    public static string NormalizeDeviceName(string? value) => (value ?? "").Trim();

    public static IReadOnlyList<AudioOutputDeviceOption> Enumerate() =>
        Enumerate(EnumerateWinMmDevices, EnumerateActiveRenderNames);

    public static IReadOnlyList<AudioOutputDeviceOption> Enumerate(
        Func<IReadOnlyList<AudioOutputDeviceInfo>> winMmEnumerator,
        Func<IReadOnlyList<string>> fullNameEnumerator)
    {
        ArgumentNullException.ThrowIfNull(winMmEnumerator);
        ArgumentNullException.ThrowIfNull(fullNameEnumerator);

        var shortDevices = ReadWinMmDevices(winMmEnumerator);
        var fullNames = EnumerateFullNamesSafely(fullNameEnumerator);
        return BuildOptions(CombineNames(shortDevices, fullNames));
    }

    public static int ResolveDeviceNumber(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (string.IsNullOrWhiteSpace(config.AudioOutputDeviceName))
            return -1;

        var deviceNumber = ResolveDeviceNumber(
            config.AudioOutputDeviceNumber,
            config.AudioOutputDeviceName);
        config.AudioOutputDeviceNumber = deviceNumber;
        return deviceNumber;
    }

    public static int ResolveDeviceNumber(int deviceNumber, string? deviceName) =>
        ResolveDeviceNumber(
            deviceNumber,
            deviceName,
            TryGetWinMmDevice,
            EnumerateWinMmDevices,
            EnumerateActiveRenderNames);

    public static int ResolveDeviceNumber(
        int deviceNumber,
        string? deviceName,
        Func<int, AudioOutputDeviceInfo?> findWinMmDevice,
        Func<IReadOnlyList<AudioOutputDeviceInfo>> winMmEnumerator,
        Func<IReadOnlyList<string>> fullNameEnumerator)
    {
        ArgumentNullException.ThrowIfNull(findWinMmDevice);
        ArgumentNullException.ThrowIfNull(winMmEnumerator);
        ArgumentNullException.ThrowIfNull(fullNameEnumerator);

        var saved = NormalizeDeviceName(deviceName);
        if (saved.Length == 0)
            return -1;

        var direct = findWinMmDevice(deviceNumber);
        if (direct is not null && direct.DeviceNumber == deviceNumber)
        {
            var directShortName = NormalizeDeviceName(direct.Name);
            var directOption = new AudioOutputDeviceOption(
                direct.DeviceNumber,
                direct.DisplayName,
                "",
                true,
                directShortName,
                direct.IsTruncated || directShortName.Length == MaxNameLength);
            if (IsExactNameMatch(directOption, saved) ||
                IsApproximateNameMatch(directOption, saved))
            {
                return deviceNumber;
            }
        }

        var shortDevices = ReadWinMmDevices(winMmEnumerator);
        var fullNames = EnumerateFullNamesSafely(fullNameEnumerator);
        var options = BuildOptions(CombineNames(shortDevices, fullNames));
        return ResolveDeviceNumber(options, deviceNumber, saved);
    }

    public static int ResolveDeviceNumber(
        IReadOnlyList<AudioOutputDeviceOption> devices,
        int deviceNumber,
        string? deviceName)
    {
        var saved = NormalizeDeviceName(deviceName);
        if (saved.Length == 0)
            return -1;

        var selected = FindMatchingDevice(devices, deviceNumber, saved, out var ambiguous);
        if (selected is not null)
            return selected.DeviceNumber;

        if (ambiguous)
        {
            throw new InvalidOperationException(
                "La salida de audio seleccionada no se pudo identificar de forma única. " +
                "Seleccioná otra en la pestaña Voz.");
        }

        throw new InvalidOperationException(
            "La salida de audio seleccionada ya no está disponible. " +
            "Seleccioná otra en la pestaña Voz.");
    }

    public static AudioOutputDeviceOption? FindMatchingDevice(
        IReadOnlyList<AudioOutputDeviceOption>? devices,
        int deviceNumber,
        string? deviceName,
        out bool ambiguous)
    {
        ambiguous = false;
        var saved = NormalizeDeviceName(deviceName);
        if (saved.Length == 0 || devices is null)
            return null;

        var disponibles = new List<AudioOutputDeviceOption>();
        foreach (var device in devices)
        {
            if (device is not null && device.Disponible && device.DeviceNumber >= 0)
                disponibles.Add(device);
        }

        var exact = disponibles.Where(device => IsExactNameMatch(device, saved)).ToList();
        var candidates = exact.Count > 0
            ? exact
            : disponibles.Where(device => IsApproximateNameMatch(device, saved)).ToList();
        if (candidates.Count == 0)
            return null;

        var byNumber = candidates.FirstOrDefault(device => device.DeviceNumber == deviceNumber);
        if (byNumber is not null)
            return byNumber;

        if (candidates.Count == 1)
            return candidates[0];

        ambiguous = true;
        return null;
    }

    private static IReadOnlyList<AudioOutputDeviceInfo> ReadWinMmDevices(
        Func<IReadOnlyList<AudioOutputDeviceInfo>> winMmEnumerator)
    {
        var shortDevices = new List<AudioOutputDeviceInfo>();
        var enumerated = winMmEnumerator();
        if (enumerated is null)
            return shortDevices;

        foreach (var device in enumerated)
        {
            if (device is null)
                continue;
            var name = NormalizeDeviceName(device.Name);
            if (name.Length == 0)
                continue;
            var isTruncated = device.IsTruncated || name.Length == MaxNameLength;
            shortDevices.Add(new AudioOutputDeviceInfo(
                device.DeviceNumber,
                name,
                IsTruncated: isTruncated));
        }
        return shortDevices;
    }

    private static IReadOnlyList<string> EnumerateFullNamesSafely(
        Func<IReadOnlyList<string>> fullNameEnumerator)
    {
        var names = new List<string>();
        try
        {
            var enumerated = fullNameEnumerator();
            if (enumerated is null)
                return names;
            foreach (var fullName in enumerated)
            {
                var name = NormalizeDeviceName(fullName);
                if (name.Length > 0)
                    names.Add(name);
            }
        }
        catch
        {
            names.Clear();
        }
        return names;
    }

    private static IReadOnlyList<AudioOutputDeviceInfo> EnumerateWinMmDevices()
    {
        var devices = new List<AudioOutputDeviceInfo>();
        var deviceCount = WaveOutGetNumDevs();
        for (uint index = 0; index < deviceCount; index++)
        {
            var result = WaveOutGetDevCaps(
                new UIntPtr(index),
                out var capabilities,
                (uint)Marshal.SizeOf<WaveOutCapabilities>());
            if (result != 0)
                throw new Win32Exception((int)result, "No se pudo leer un dispositivo de salida.");
            devices.Add(CreateWinMmDevice((int)index, capabilities.ProductName));
        }
        return devices;
    }

    private static AudioOutputDeviceInfo? TryGetWinMmDevice(int deviceNumber)
    {
        if (deviceNumber < 0)
            return null;
        try
        {
            var deviceCount = WaveOutGetNumDevs();
            if ((uint)deviceNumber >= deviceCount)
                return null;
            var result = WaveOutGetDevCaps(
                new UIntPtr((uint)deviceNumber),
                out var capabilities,
                (uint)Marshal.SizeOf<WaveOutCapabilities>());
            if (result != 0)
                return null;
            return CreateWinMmDevice(deviceNumber, capabilities.ProductName);
        }
        catch
        {
            return null;
        }
    }

    private static AudioOutputDeviceInfo CreateWinMmDevice(int index, string? productName)
    {
        var originalName = productName ?? "";
        var name = NormalizeDeviceName(originalName);
        var isFallback = name.Length == 0;
        if (isFallback)
            name = $"Salida de audio {index + 1}";
        var isTruncated = !isFallback && originalName.Length == MaxNameLength;
        return new AudioOutputDeviceInfo(index, name, IsTruncated: isTruncated);
    }

    private static IReadOnlyList<string> EnumerateActiveRenderNames()
    {
        var names = new List<string>();
        using var enumerator = new MMDeviceEnumerator();
        var devices = enumerator.EnumerateAudioEndPoints(
            DataFlow.Render,
            DeviceState.Active);
        foreach (var device in devices)
        {
            try
            {
                var name = NormalizeDeviceName(device.FriendlyName);
                if (name.Length > 0)
                    names.Add(name);
            }
            catch
            {
            }
            finally
            {
                try
                {
                    device.Dispose();
                }
                catch
                {
                }
            }
        }
        return names;
    }

    private static IReadOnlyList<AudioOutputDeviceInfo> CombineNames(
        IReadOnlyList<AudioOutputDeviceInfo> shortDevices,
        IReadOnlyList<string> fullNames)
    {
        var matchesByShort = new List<int>[shortDevices.Count];
        var matchesByFull = new List<int>[fullNames.Count];
        for (var i = 0; i < shortDevices.Count; i++)
            matchesByShort[i] = [];
        for (var j = 0; j < fullNames.Count; j++)
            matchesByFull[j] = [];

        for (var i = 0; i < shortDevices.Count; i++)
        {
            var shortName = shortDevices[i].Name;
            for (var j = 0; j < fullNames.Count; j++)
            {
                if (!NameMatches(shortName, shortDevices[i].IsTruncated, fullNames[j]))
                    continue;
                matchesByShort[i].Add(j);
                matchesByFull[j].Add(i);
            }
        }

        var result = new List<AudioOutputDeviceInfo>(shortDevices.Count);
        for (var i = 0; i < shortDevices.Count; i++)
        {
            var device = shortDevices[i];
            var fullName = "";
            if (matchesByShort[i].Count == 1)
            {
                var matchedFullIndex = matchesByShort[i][0];
                if (matchesByFull[matchedFullIndex].Count == 1)
                    fullName = fullNames[matchedFullIndex];
            }
            result.Add(new AudioOutputDeviceInfo(
                device.DeviceNumber,
                device.Name,
                fullName,
                device.IsTruncated));
        }
        return result;
    }

    private static bool NameMatches(string shortName, bool isTruncated, string fullName)
    {
        if (string.IsNullOrWhiteSpace(shortName) || string.IsNullOrWhiteSpace(fullName))
            return false;
        if (shortName.Equals(fullName, StringComparison.OrdinalIgnoreCase))
            return true;
        return isTruncated &&
               fullName.StartsWith(shortName, StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<AudioOutputDeviceOption> BuildOptions(
        IReadOnlyList<AudioOutputDeviceInfo> devices)
    {
        var options = new List<AudioOutputDeviceOption>
        {
            new(-1, "", "Predeterminada de Windows", true, "", false)
        };
        foreach (var device in devices)
        {
            var canonical = device.DisplayName;
            options.Add(new AudioOutputDeviceOption(
                device.DeviceNumber,
                canonical,
                $"{canonical} (dispositivo {device.DeviceNumber + 1})",
                true,
                device.Name,
                device.IsTruncated));
        }
        return options;
    }

    private static bool IsExactNameMatch(AudioOutputDeviceOption option, string saved)
    {
        var name = NormalizeDeviceName(option.Name);
        if (name.Length > 0 && name.Equals(saved, StringComparison.OrdinalIgnoreCase))
            return true;
        var shortName = NormalizeDeviceName(option.ShortName);
        return shortName.Length > 0 &&
               shortName.Equals(saved, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsApproximateNameMatch(AudioOutputDeviceOption option, string saved)
    {
        var name = NormalizeDeviceName(option.Name);
        var shortName = NormalizeDeviceName(option.ShortName);
        if (shortName.Length == 0)
            shortName = name;
        if (shortName.Length == 0)
            return false;

        var shortIsTruncated = option.IsTruncated || shortName.Length == MaxNameLength;
        if (shortIsTruncated &&
            saved.Length > shortName.Length &&
            saved.StartsWith(shortName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return saved.Length == MaxNameLength &&
               name.Length > MaxNameLength &&
               name.StartsWith(saved, StringComparison.OrdinalIgnoreCase);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WaveOutCapabilities
    {
        public ushort ManufacturerId;
        public ushort ProductId;
        public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string ProductName;
        public uint SupportedFormats;
        public ushort Channels;
        public ushort Reserved;
        public uint Support;
    }

    [DllImport("winmm.dll", EntryPoint = "waveOutGetNumDevs")]
    private static extern uint WaveOutGetNumDevs();

    [DllImport("winmm.dll", EntryPoint = "waveOutGetDevCapsW", CharSet = CharSet.Unicode)]
    private static extern uint WaveOutGetDevCaps(
        UIntPtr deviceNumber,
        out WaveOutCapabilities capabilities,
        uint capabilitiesSize);
}
