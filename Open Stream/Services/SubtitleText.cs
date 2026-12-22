// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the full terms.

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Open_Stream.Services;

internal sealed record SubtitleCue(TimeSpan Start, TimeSpan End, string Text);

/// <summary>Reads plain-text SRT and WebVTT; rendering uses the native player's media position.</summary>
internal static class SubtitleText
{
    private static readonly Regex Timing = new(@"^(?<start>(?:\d{1,3}:)?\d{2}:\d{2}[,.]\d{3})\s*-->\s*(?<end>(?:\d{1,3}:)?\d{2}:\d{2}[,.]\d{3})(?:\s.*)?$");
    private static readonly Regex Markup = new(@"<[^>]*>");

    public static IReadOnlyList<SubtitleCue> Parse(string content)
    {
        var lines = content.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var result = new List<SubtitleCue>();
        for (var i = 0; i < lines.Length; i++)
        {
            var match = Timing.Match(lines[i].Trim());
            if (!match.Success || !TryTime(match.Groups["start"].Value, out var start) ||
                !TryTime(match.Groups["end"].Value, out var end) || end <= start) continue;
            var body = new List<string>();
            while (i + 1 < lines.Length && !string.IsNullOrWhiteSpace(lines[i + 1]))
                body.Add(lines[++i]);
            var text = WebUtility.HtmlDecode(Markup.Replace(string.Join("\n", body), "")).Trim();
            if (text.Length > 0) result.Add(new SubtitleCue(start, end, text));
        }
        return result.OrderBy(cue => cue.Start).ToArray();
    }

    private static bool TryTime(string value, out TimeSpan time)
    {
        value = value.Replace(',', '.');
        if (value.Count(c => c == ':') == 1) value = "0:" + value;
        return TimeSpan.TryParseExact(value, @"h\:mm\:ss\.fff", CultureInfo.InvariantCulture, out time)
            || TimeSpan.TryParseExact(value, @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture, out time);
    }

    public static string At(IReadOnlyList<SubtitleCue> cues, TimeSpan position)
    {
        // Sequential ordering permits early exit and supports overlapping dialogue.
        return string.Join("\n", cues.TakeWhile(cue => cue.Start <= position)
            .Where(cue => position < cue.End).Select(cue => cue.Text));
    }
}
