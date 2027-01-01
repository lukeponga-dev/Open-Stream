// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace  Open_Stream.Models;

// NativeAOT-friendly serializers: register every API payload used at runtime so JSON
// serialization does not depend on reflection-based type discovery.
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(StremioLoginRequest))]
[JsonSerializable(typeof(StremioAuthenticatedRequest))]
[JsonSerializable(typeof(StremioProfileAuthRequest))]
[JsonSerializable(typeof(StremioAddonCollectionRequest))]
[JsonSerializable(typeof(StremioAddonCollectionSetRequest))]
[JsonSerializable(typeof(StremioDatastoreRequest))]
[JsonSerializable(typeof(StremioDatastoreEnvelope))]
[JsonSerializable(typeof(List<StremioLibraryItem>))]
[JsonSerializable(typeof(StremioLoginEnvelope))]
[JsonSerializable(typeof(StremioFacebookCredentialsEnvelope))]
[JsonSerializable(typeof(StremioUserEnvelope))]
[JsonSerializable(typeof(StremioApiEnvelope))]
[JsonSerializable(typeof(StremioAddonCollectionEnvelope))]
[JsonSerializable(typeof(AddonManifest))]
[JsonSerializable(typeof(CatalogResponse))]
[JsonSerializable(typeof(MetaResponse))]
[JsonSerializable(typeof(StreamResponse))]
[JsonSerializable(typeof(SubtitleResponse))]
[JsonSerializable(typeof(StremioTorrentCreateRequest))]
[JsonSerializable(typeof(List<MetaItem>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Open_Stream.Services.WatchHistoryDocument))]
[JsonSerializable(typeof(WatchProgress))]
[JsonSerializable(typeof(List<WatchProgress>))]
[JsonSerializable(typeof(AccountLibrary))]
internal sealed partial class StremioJsonContext : JsonSerializerContext;
