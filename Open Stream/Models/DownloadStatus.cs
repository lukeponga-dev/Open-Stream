// Open Stream - Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
namespace Open_Stream.Models;

/// <summary>Lifecycle of a server-managed download.</summary>
public enum DownloadStatus { Queued, Downloading, Paused, Completed, Failed, Cancelled }
