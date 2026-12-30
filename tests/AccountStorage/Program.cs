// Open Stream - Native media discovery and playback for Windows and Xbox.
// SPDX-License-Identifier: GPL-3.0-only

using Open_Stream.Models;
using Open_Stream.Services;
using Windows.Storage;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var folder = Directory.CreateTempSubdirectory("openstream-account-storage-");
try
{
    ApplicationData.Current.LocalFolder.Path = folder.FullName;
    var legacy = ApplicationData.Current.LocalSettings.Values;
    // Isolation is essential for autoplay, language and hidden shelves.
    PrototypeSettings.ActiveAccountId = "ux-first";
    Experience.Set("Autoplay","On");
    Experience.Set("Hidden","only-first");
    Experience.Set("Audio","English");
    Check(Experience.Match("en-NZ",Experience.Get("Audio")), "Regional audio language");
    Check(Experience.Match("spa","Spanish") && !Experience.Match("fra","Spanish"), "Subtitle language");
    PrototypeSettings.ActiveAccountId = "ux-second";
    Check(!Experience.On("Autoplay") && Experience.Get("Hidden") == "", "Preferences leaked across profiles");
    Check(Experience.On("Resume",true) && !Experience.On("Recovery"), "Playback defaults");
    PrototypeSettings.ActiveAccountId = "ux-first";
    Check(Experience.On("Autoplay") && Experience.Get("Hidden") == "only-first", "Profile settings did not persist");
    PrototypeSettings.ActiveAccountId = "discover-first";
    PrototypeSettings.DiscoverSelection = "catalogue-a\n2026";
    PrototypeSettings.ActiveAccountId = "discover-second";
    Check(PrototypeSettings.DiscoverSelection is null, "Discover filters leaked across profiles");
    PrototypeSettings.DiscoverSelection = "catalogue-b\nDrama";
    PrototypeSettings.ActiveAccountId = "discover-first";
    Check(PrototypeSettings.DiscoverSelection == "catalogue-a\n2026", "Discover filters were not restored");
    PrototypeSettings.ActiveAccountId = null;
    // Existing signed-out provider data must survive an upgrade.
    legacy["StreamAddons"] = "https://legacy.example/manifest.json";
    // A blocked file write must leave the legacy value readable and available for retry.
    ApplicationData.Current.LocalFolder.Path = Path.Combine(folder.FullName, "missing");
    Check(PrototypeSettings.GetStreamAddons().Single().ManifestUri.Host == "legacy.example", "Failed migration hid provider");
    Check(legacy.ContainsKey("StreamAddons"), "Failed migration removed legacy setting");
    ApplicationData.Current.LocalFolder.Path = folder.FullName;
    Check(PrototypeSettings.GetStreamAddons().Single().ManifestUri.Host == "legacy.example", "Legacy migration lost provider");
    Check(!legacy.ContainsKey("StreamAddons"), "Legacy setting was not migrated");
    Check(PrototypeSettings.GetStreamAddons().Count == 1, "Migrated data was not persisted");

    var addons = Enumerable.Range(0, 60).Select(i => new AddonEndpoint($"Provider {i}",
        new Uri($"https://provider{i}.example/{new string('x', 250)}/manifest.json"))).ToList();
    PrototypeSettings.ActiveAccountId = "profile-a";
    PrototypeSettings.SetStreamAddons(addons);
    PrototypeSettings.SetMetadataAddons(addons);
    Check(PrototypeSettings.GetStreamAddons().Select(a => a.ManifestUri).SequenceEqual(addons.Select(a => a.ManifestUri)), "Large stream collection not preserved");
    Check(PrototypeSettings.GetMetadataAddons().Count == addons.Count, "Large metadata collection not preserved");
    foreach (var addon in addons) PrototypeSettings.MarkAddonRemoved(addon.ManifestUri.AbsoluteUri);
    Check(PrototypeSettings.GetRemovedAddonUrls().Count == addons.Count, "Large removal collection not preserved");
    PrototypeSettings.ClearRemovedAddon(addons[0].ManifestUri.AbsoluteUri);
    Check(PrototypeSettings.GetRemovedAddonUrls().Count == addons.Count - 1, "Individual removal was not cleared");
    // Other profiles cannot see the first profile's data.
    PrototypeSettings.ActiveAccountId = "profile-b";
    Check(PrototypeSettings.GetStreamAddons().Count == 0 && PrototypeSettings.GetMetadataAddons().Count == 0 && PrototypeSettings.GetRemovedAddonUrls().Count == 0, "Profile data leaked");
    Check(PrototypeSettings.GetStreamAddons("profile-a").Count == addons.Count, "Explicit profile lookup did not preserve data");
    PrototypeSettings.ClearRemovedAddons("profile-a");
    Check(PrototypeSettings.GetRemovedAddonUrls("profile-a").Count == 0, "Cleared removals were restored");

    var avatar = "data:image/png;base64," + new string('a', 24000);
    PrototypeSettings.SaveProfileCache(new AccountProfileCache("test@example.invalid", "profile-b", avatar, addons.Count));
    Check(PrototypeSettings.GetProfileCache()?.Avatar == avatar, "Large avatar was not preserved");
    PrototypeSettings.ClearProfileCache();
    Check(PrototypeSettings.GetProfileCache() is null, "Sign-out did not clear profile cache");
    // Recreate just the small settings; the previous avatar must not reappear.
    legacy["ProfileEmail"] = "test@example.invalid";
    Check(PrototypeSettings.GetProfileCache()?.Avatar is null, "Signed-out avatar was restored");
    Console.WriteLine("Account storage regression tests passed (large values, migration, profile isolation, sign-out).");
}
finally
{
    // Delete only files created by the isolated test, not application data.
    foreach (var file in folder.GetFiles()) file.Delete();
    folder.Delete();
}
