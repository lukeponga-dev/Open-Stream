# Open Stream - Native media discovery and playback for Windows and Xbox.
# Copyright (C) 2026 Kiwi Cloud
# SPDX-License-Identifier: GPL-3.0-only
# See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

param([string]$BindAddress = '127.0.0.1', [int]$Port = 11346)
$ErrorActionPreference = 'Stop'
if ($BindAddress -eq '0.0.0.0') { throw 'Choose a specific trusted LAN address instead.' }
if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker Desktop with Linux containers is required.' }
docker info --format '{{.ServerVersion}}'
if ($LASTEXITCODE -ne 0) { throw 'Start Docker Desktop first.' }
Write-Host "Starting local Stremio-compatible server at http://${BindAddress}:${Port}/"
docker run --rm --name open-stream-torrent -p "${BindAddress}:${Port}:11470" -v open-stream-torrent-cache:/root/.stremio-server stremio/server:latest
if ($LASTEXITCODE -ne 0) { throw 'Torrent server failed to start.' }
