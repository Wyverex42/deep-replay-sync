using System.IO;

namespace DeepReplaySync;

/// <summary>
/// The log, also in a file per day under %LOCALAPPDATA%\DeepReplaySync\logs, so a hold which lasted too long can be
/// looked up afterwards. Files older than KeepDays are deleted. Writing never throws: a failure only ends the file.
/// </summary>
sealed class LogFile
{
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepReplaySync", "logs");
    const int KeepDays = 14;

    readonly Lock _lock = new();
    StreamWriter? _writer;
    DateTime _day;
    bool _failed;

    public void Write(DateTime at, string message)
    {
        lock (_lock)
        {
            if (_failed) return;
            try
            {
                if (_writer is null || at.Date != _day) Open(at.Date);
                _writer!.WriteLine($"{at:HH:mm:ss.fff}  {message}");
            }
            catch (Exception)
            {
                _failed = true;
                _writer?.Dispose();
                _writer = null;
            }
        }
    }

    void Open(DateTime day)
    {
        _writer?.Dispose();
        Directory.CreateDirectory(Folder);
        _day = day;
        _writer = new StreamWriter(Path.Combine(Folder, $"{day:yyyy-MM-dd}.log"), append: true) { AutoFlush = true };
        foreach (var old in Directory.EnumerateFiles(Folder, "*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(old) < day.AddDays(-KeepDays)) File.Delete(old);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
