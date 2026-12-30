using System.Collections.Concurrent;
using System.Text.Json;
using Serilog;

namespace Payslip.Api;

/// <summary>Signed-in sessions and their last activity, kept in the data folder so a restart or deployment does not sign anyone out.</summary>
public sealed class SessionStore
{
    readonly string path;
    readonly ConcurrentDictionary<string, DateTime> items = new();       // session id -> last request
    readonly object gate = new();

    public SessionStore(string dir)
    {
        path = Path.Combine(dir, "sessions.json");
        try { if (File.Exists(path)) foreach (var s in JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(path))!) items[s.Key] = s.Value; }
        catch (Exception ex) { Log.Warning(ex, "Saved sessions could not be read; users have to sign in again"); }
    }

    public bool TryGet(string sid, out DateTime last) => items.TryGetValue(sid, out last);
    public void Touch(string sid, DateTime at) { items[sid] = at; Save(at); }
    public void Remove(string sid) { if (items.TryRemove(sid, out _)) Save(DateTime.MinValue); }

    /// <summary>Signs a user out everywhere. A session id starts with its user id.</summary>
    public void RemoveAll(int userId) { foreach (var sid in items.Keys.Where(k => k.StartsWith($"{userId}."))) Remove(sid); }

    void Save(DateTime now)
    {
        lock (gate)
        {
            foreach (var s in items) if (now - s.Value > TimeSpan.FromDays(1)) items.TryRemove(s.Key, out _);   // long abandoned
            try { File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(items)); File.Move(path + ".tmp", path, overwrite: true); }
            catch (Exception ex) { Log.Warning(ex, "Sessions could not be saved"); }
        }
    }
}
