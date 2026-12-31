using System.Text;

namespace TwitchTtsApp.Logging;

public interface ILogFileSystem
{
    void CreateDirectory(string path);
    IEnumerable<string> EnumerateFiles(string directory);
    void AppendAllText(string path, string contents);
    void Delete(string path);
}

internal sealed class FileLogFileSystem : ILogFileSystem
{
    private static readonly Encoding Utf8NoBom =
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static readonly FileLogFileSystem Instance = new();

    private FileLogFileSystem()
    {
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public IEnumerable<string> EnumerateFiles(string directory) =>
        Directory.EnumerateFiles(directory);

    public void AppendAllText(string path, string contents) =>
        File.AppendAllText(path, contents, Utf8NoBom);

    public void Delete(string path) => File.Delete(path);
}
