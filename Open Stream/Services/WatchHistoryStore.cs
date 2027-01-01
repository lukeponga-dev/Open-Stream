using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Open_Stream.Models;

namespace Open_Stream.Services;

internal sealed class WatchHistoryDocument
{
    public int Version { get; set; } = 1;
    public List<WatchProgress> Items { get; set; } = [];
}

// Keep an in-memory snapshot for immediate UI reads. Disk writes are ordered and atomic.
internal static class WatchHistoryStore
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, List<WatchProgress>> Cache = new();
    private static Task _pending = Task.CompletedTask;
    private static long _sequence;
    private static readonly Dictionary<(string Path, string Type, string Id, string Video), long> Sessions = new();

    public static long BeginSession(string path, string type, string id, string video)
    {
        lock (Gate)
        {
            var sequence = ++_sequence;
            Sessions[(path, type, id, video)] = sequence;
            return sequence;
        }
    }


    public static IReadOnlyList<WatchProgress> Read(string path, Func<List<WatchProgress>> legacy)
    {
        lock (Gate)
        {
            if (!Cache.TryGetValue(path, out var items))
            {
                items = null;
                try
                {
                    if (File.Exists(path))
                    {
                        var doc = JsonSerializer.Deserialize(File.ReadAllText(path), StremioJsonContext.Default.WatchHistoryDocument);
                        if (doc?.Version == 1) items = doc.Items;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    DiagnosticsService.Current.Warn("watch-history", "Could not read local history: " + ex.Message);
                }
                items ??= legacy();
                Cache[path] = items;
            }
            return items.ToList();
        }
    }

    public static void Save(string path, Func<List<WatchProgress>> legacy, WatchProgress progress, long session = 0)
    {
        lock (Gate)
        {
            var key = (path, progress.Item.Type, progress.Item.Id, progress.VideoId);
            if (session != 0 && (!Sessions.TryGetValue(key, out var current) || current != session)) return;
            if (session == 0) Sessions.Remove(key);
            var items = Read(path, legacy).ToList();
            items.RemoveAll(p => p.Item.Type == progress.Item.Type && p.Item.Id == progress.Item.Id && p.VideoId == progress.VideoId);
            items.Insert(0, progress);
            items = items.OrderByDescending(p => p.UpdatedAt).Take(100).ToList();
            Cache[path] = items;
            var snapshot = new WatchHistoryDocument { Items = items.ToList() };
            var previous = _pending;
            _pending = Task.Run(async () =>
            {
                await previous;
                try
                {
                    var json = JsonSerializer.Serialize(snapshot, StremioJsonContext.Default.WatchHistoryDocument);
                    var temporary = path + ".tmp";
                    await File.WriteAllTextAsync(temporary, json);
                    File.Move(temporary, path, true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    DiagnosticsService.Current.Warn("watch-history", "Could not write local history: " + ex.Message);
                }
            });
        }
    }

    public static Task FlushAsync() { lock (Gate) return _pending; }
}
