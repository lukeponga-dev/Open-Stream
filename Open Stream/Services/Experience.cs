// Open Stream | GPL-3.0-only
using System;
using System.Linq;
using Windows.Storage;
namespace Open_Stream.Services;

internal static class Experience
{
    // Store only small values, scoped the same way as Discover selections.
    private static string Key(string name) => PrototypeSettings.PreferenceKey("UX." + name);
    public static string Get(string name, string fallback = "") =>
        ApplicationData.Current.LocalSettings.Values[Key(name)] as string ?? fallback;
    public static void Set(string name, string value) => ApplicationData.Current.LocalSettings.Values[Key(name)] = value;
    public static bool On(string name, bool fallback = false) => Get(name, fallback ? "On" : "Off") == "On";
    public static bool Match(string? code, string requested)
    {
        var lang = code?.ToLowerInvariant().Split('-', '_')[0];
        return requested switch {
            "English" => lang is "en" or "eng" or "english",
            "Spanish" => lang is "es" or "spa" or "spanish",
            "French" => lang is "fr" or "fra" or "fre" or "french",
            "German" => lang is "de" or "deu" or "ger" or "german",
            "Italian" => lang is "it" or "ita" or "italian",
            "Portuguese" => lang is "pt" or "por" or "portuguese",
            "Japanese" => lang is "ja" or "jpn" or "japanese",
            _ => false
        };
    }
    public static bool Preferred(Models.StreamItem source) =>
        source.CardQuality.StartsWith(Get("Quality", "Auto"), StringComparison.OrdinalIgnoreCase);
}