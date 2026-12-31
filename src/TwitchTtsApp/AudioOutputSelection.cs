using System.ComponentModel;

namespace TwitchTtsApp;

public static class AudioOutputSelection
{
    public static (IReadOnlyList<AudioOutputDeviceOption> Opciones, AudioOutputDeviceOption Seleccionada)
        ConstruirOpciones(
            IReadOnlyList<AudioOutputDeviceOption>? enumerados,
            int numeroPreferido,
            string? nombrePreferido)
    {
        var opciones = new List<AudioOutputDeviceOption>();
        if (enumerados is not null)
        {
            foreach (var dispositivo in enumerados)
            {
                if (dispositivo is not null)
                    opciones.Add(dispositivo);
            }
        }

        var predeterminada = opciones.FirstOrDefault(dispositivo =>
            dispositivo.Disponible &&
            dispositivo.DeviceNumber == -1 &&
            string.IsNullOrWhiteSpace(dispositivo.Name));
        if (predeterminada is null)
        {
            predeterminada = new AudioOutputDeviceOption(-1, "", "Predeterminada de Windows");
            opciones.Insert(0, predeterminada);
        }

        var nombre = AudioOutputDeviceService.NormalizeDeviceName(nombrePreferido);
        AudioOutputDeviceOption seleccionada = predeterminada;
        if (nombre.Length > 0)
        {
            var encontrada = AudioOutputDeviceService.FindMatchingDevice(
                opciones,
                numeroPreferido,
                nombre,
                out var ambiguo);
            if (encontrada is not null)
            {
                seleccionada = encontrada;
            }
            else
            {
                var display = ambiguo
                    ? $"{nombre} (no disponible)"
                    : $"{nombre} (sin conexión)";
                seleccionada = new AudioOutputDeviceOption(
                    numeroPreferido,
                    nombre,
                    display,
                    false);
                opciones.Add(seleccionada);
            }
        }

        return (opciones, seleccionada);
    }

    public static bool TryPrepararGuardado(
        bool cambio,
        AudioOutputDeviceOption? seleccionada,
        int numeroActual,
        string nombreActual,
        Func<int, string, int> resolver,
        out int numeroFinal,
        out string nombreFinal)
    {
        numeroFinal = numeroActual;
        nombreFinal = nombreActual;
        if (!cambio)
            return true;
        if (seleccionada is null || !seleccionada.Disponible)
            return false;

        try
        {
            numeroFinal = resolver(seleccionada.DeviceNumber, seleccionada.Name);
            nombreFinal = AudioOutputDeviceService.NormalizeDeviceName(seleccionada.Name);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    public static bool EstaDisponible(
        AudioOutputDeviceOption? seleccionada,
        Func<IReadOnlyList<AudioOutputDeviceOption>> enumerar)
    {
        if (seleccionada is null || !seleccionada.Disponible)
            return false;
        if (string.IsNullOrWhiteSpace(seleccionada.Name))
            return seleccionada.DeviceNumber == -1;

        try
        {
            var dispositivos = enumerar();
            return AudioOutputDeviceService.FindMatchingDevice(
                dispositivos,
                seleccionada.DeviceNumber,
                seleccionada.Name,
                out _) is not null;
        }
        catch
        {
            return false;
        }
    }
}
