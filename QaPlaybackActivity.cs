using System.Text.Json;

internal static class QaPlaybackActivity
{
    private static readonly string? PathName = Environment.GetEnvironmentVariable("SCARFARI_QA_ACTIVITY");
    private static long _lastTick;
    private static string _lastStage = "";
    internal static void Report(string test, string stage, bool finished = false)
    {
        if (string.IsNullOrWhiteSpace(PathName) || !System.IO.Path.IsPathFullyQualified(PathName))
            return;
        var now = Environment.TickCount64;
        if (!finished && stage == _lastStage && now - _lastTick < 1800)
            return;
        try {
            var text = JsonSerializer.Serialize(new {
                label = test, stage, state = finished ? "finished" : "running",
                checkedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                pid = Environment.ProcessId
            });
            var temp = PathName + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, text);
            File.Move(temp, PathName, true);
            _lastStage = stage;
            _lastTick = now;
        } catch(IOException) { } catch(UnauthorizedAccessException) { }
    }
}