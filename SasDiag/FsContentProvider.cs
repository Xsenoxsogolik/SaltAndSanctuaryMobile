using MonoGame.Framework.Content;

namespace SasDiag;

// MonoGame на Android ищет контент только в assets APK (TitleContainer.PlatformOpenStream).
// Этот провайдер отдаёт файлы из files/input (Content скопирован туда) и пишет трассу запросов.
sealed class FsContentProvider : IContentProvider
{
    readonly string _root;
    readonly string _tracePath;
    readonly object _lock = new();
    readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
    int _requests, _missing, _lines;

    public FsContentProvider(string root, string tracePath)
    {
        _root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        _tracePath = tracePath;
        try { File.Delete(_tracePath); } catch { }
    }

    string Resolve(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var full = Path.GetFullPath(Path.Combine(_root, name.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(_root, StringComparison.Ordinal) ? full : null;
    }

    public Task<bool> FetchContent(string name)
    {
        var full = Resolve(name);
        var exists = full != null && File.Exists(full);
        Interlocked.Increment(ref _requests);
        if (!exists) Interlocked.Increment(ref _missing);
        Trace(name, exists, full);
        return Task.FromResult(exists);
    }

    public Stream OpenReadStream(string name)
    {
        var full = Resolve(name);
        if (full == null || !File.Exists(full))
        {
            Interlocked.Increment(ref _missing);
            Trace(name, false, full);
            return null;
        }
        try { return File.OpenRead(full); }
        catch (Exception e)
        {
            Trace(name, false, full + " [ошибка: " + e.GetType().Name + ": " + e.Message + "]");
            return null;
        }
    }

    void Trace(string name, bool found, string full)
    {
        lock (_lock)
        {
            if (_lines >= 1500) return;
            _lines++;
            try
            {
                File.AppendAllText(_tracePath,
                    (found ? "OK   " : "MISS ") + _sw.ElapsedMilliseconds.ToString().PadLeft(7) + " ms  " +
                    name + " -> " + (full ?? "(вне корня)") + "\n");
            }
            catch { }
        }
    }

    public string Summary => $"ContentProvider: запросов={_requests}, не найдено={_missing}, строк трассы={_lines}";
}
