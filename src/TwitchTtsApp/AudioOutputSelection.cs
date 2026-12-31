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

        var nombre = nombrePreferido ?? "";
        var seleccionada = opciones.FirstOrDefault(dispositivo =>
            dispositivo.Disponible &&
            dispositivo.DeviceNumber == numeroPreferido &&
            dispositivo.Name.Equals(nombre, StringComparison.OrdinalIgnoreCase));
        seleccionada ??= opciones.FirstOrDefault(dispositivo =>
            dispositivo.Disponible &&
            dispositivo.Name.Equals(nombre, StringComparison.OrdinalIgnoreCase));

        if (seleccionada is null)
        {
            if (!string.IsNullOrWhiteSpace(nombre))
            {
                seleccionada = new AudioOutputDeviceOption(
                    numeroPreferido,
                    nombre,
                    $"{nombre} (no conectado)",
                    false);
                opciones.Add(seleccionada);
            }
            else
            {
                seleccionada = predeterminada;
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
            nombreFinal = seleccionada.Name;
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
            return enumerar().Any(dispositivo =>
                dispositivo.Disponible &&
                dispositivo.DeviceNumber >= 0 &&
                dispositivo.Name.Equals(seleccionada.Name, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }
}
