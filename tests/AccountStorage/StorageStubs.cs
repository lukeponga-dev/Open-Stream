// Open Stream - Native media discovery and playback for Windows and Xbox.
// SPDX-License-Identifier: GPL-3.0-only

// Only the Windows storage surface is replaced. Production settings and serializers run unchanged.
namespace Windows.Storage
{
    public enum ApplicationDataCreateDisposition { Always }
    public sealed class ApplicationData
    {
        public static ApplicationData Current { get; } = new();
        public ApplicationDataContainer LocalSettings { get; } = new();
        public StorageFolder LocalFolder { get; } = new();
    }
    public sealed class StorageFolder
    {
        public string Path { get; set; } = "";
    }
    public sealed class ApplicationDataContainer
    {
        public LimitedSettings Values { get; } = new();
        private readonly Dictionary<string, ApplicationDataContainer> _containers = new();
        public ApplicationDataContainer CreateContainer(string key, ApplicationDataCreateDisposition disposition)
        {
            if (!_containers.TryGetValue(key, out var container)) _containers[key] = container = new();
            return container;
        }
    }
    public sealed class LimitedSettings : Dictionary<string, object?>
    {
        public new object? this[string key]
        {
            get => TryGetValue(key, out var value) ? value : null;
            set
            {
                // Simulate the small per-value quota that raises an exception on Xbox.
                if (value is string text && global::System.Text.Encoding.Unicode.GetByteCount(text) > 8192)
                    throw new InvalidOperationException("The size of the state manager setting value has exceeded the limit.");
                base[key] = value;
            }
        }
    }
}
namespace Windows.ApplicationModel.Activation { }
namespace Windows.System.Profile { }
namespace Windows.UI.ViewManagement { }
namespace Windows.UI.Xaml { }
namespace Windows.UI.Xaml.Controls { }
namespace Open_Stream.Services
{
    internal sealed class DiagnosticsService
    {
        public static DiagnosticsService Current { get; } = new();
        public void Warn(string category, string message) { }
    }
}
