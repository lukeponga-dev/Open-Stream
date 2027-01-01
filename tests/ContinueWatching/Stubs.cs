using System.Text.Json.Serialization;
using Open_Stream.Services;

namespace Open_Stream.Models
{
    internal sealed record MetaItem(string Id, string Type);
    internal sealed record WatchProgress(MetaItem Item, string VideoId, double PositionSeconds,
        double DurationSeconds, DateTimeOffset UpdatedAt);
    [JsonSerializable(typeof(WatchHistoryDocument))]
    internal partial class StremioJsonContext : JsonSerializerContext { }
}
namespace Open_Stream.Services
{
    internal sealed class DiagnosticsService
    {
        public static DiagnosticsService Current { get; } = new();
        public void Warn(string category, string message) => Console.Error.WriteLine(message);
    }
}
