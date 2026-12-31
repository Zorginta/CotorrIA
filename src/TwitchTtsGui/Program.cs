using TwitchTtsApp;
using TwitchTtsApp.Logging;
using TwitchTtsApp.Voice;

namespace TwitchTtsGui;

internal static class Program
{
    private const string NombreMutexInstancia = @"Local\Zorginta.CotorrIA";

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instanceMutex = new Mutex(
            initiallyOwned: true, NombreMutexInstancia, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "CotorrIA ya está abierto. Usá la ventana existente en lugar de iniciar otra.",
                "CotorrIA",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        PushToTalkRecorder.CleanupTempFiles();

        var appLogger = new AppLogger();
        appLogger.Log("ARRANQUE", $"v{AppVersion.Current}");

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => HandleUiCrash(appLogger, e.Exception);
        AppDomain.CurrentDomain.UnhandledException +=
            (_, e) => HandleProcessCrash(appLogger, e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException +=
            (_, e) => appLogger.LogException("CRASH_TAREA", e.Exception);

        AplicacionBardeador? host = null;
        try
        {
            host = new AplicacionBardeador(appLogger);
            Application.Run(new VentanaNueva.VentanaPrincipalNueva(host));
        }
        catch (MigracionDatosIncompletaException)
        {
            appLogger.Log("MIGRACION_DATOS", "INCOMPLETA");
            MessageBox.Show(
                AppConfig.MigrationFailedMessage,
                "CotorrIA",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            var apagadoRapido = host?.EsApagadoWindowsRapido == true;
            if (host is not null && !apagadoRapido)
            {
                try
                {
                    host.CerrarAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    appLogger.LogException("CIERRE_HOST_FALLO", ex);
                }
            }

            appLogger.Log("CIERRE");
            try
            {
                instanceMutex.ReleaseMutex();
            }
            finally
            {
                if (!apagadoRapido)
                    appLogger.Dispose();
            }
        }
    }

    private static void HandleUiCrash(AppLogger appLogger, Exception? ex)
    {
        if (ex is not null)
            appLogger.LogException("CRASH_UI", ex);

        try
        {
            MessageBox.Show(
                "Ocurrió un error inesperado. Se anotó en los logs.",
                "CotorrIA",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        catch
        {
        }
    }

    private static void HandleProcessCrash(AppLogger appLogger, Exception? ex)
    {
        if (ex is not null)
            appLogger.LogException("CRASH_PROCESO", ex);

        appLogger.Flush(TimeSpan.FromSeconds(1));
    }
}
