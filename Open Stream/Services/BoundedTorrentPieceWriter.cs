// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using MonoTorrent;
using MonoTorrent.PieceWriter;
using ReusableTasks;

namespace Open_Stream.Services;

// Session-private backing store. Logical file offsets map to small disk pages,
// so reading a large media file never creates a multi-gigabyte logical file.
// Do not evict verified data behind MonoTorrent's read-only piece bitfield.
internal sealed class BoundedTorrentPieceWriter : IPieceWriter
{
    internal const int PageBytes = 1024 * 1024;
    private readonly string directory;
    private readonly long limit;
    // Serialize page allocation, reads, writes and clearing so the page map stays consistent.
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<string, Dictionary<long, Page>> files = new(StringComparer.Ordinal);
    private long reserved;
    private int nextId;
    private bool disposed;

    private sealed class Page(string path)
    {
        public readonly string Path = path;
        public readonly List<(int Start, int End)> Written = new();

        // Merge overlapping written intervals, including unaligned writes at
        // the start/end of files that share a BitTorrent piece.
        public void Record(int start, int end)
        {
            for (int i = Written.Count - 1; i >= 0; i--)
            {
                var r = Written[i];
                if (start > r.End || end < r.Start) continue;
                start = Math.Min(start, r.Start);
                end = Math.Max(end, r.End);
                Written.RemoveAt(i);
            }
            Written.Add((start, end));
        }

        public int Available(int offset, int count)
        {
            foreach (var r in Written)
                if (offset >= r.Start && offset < r.End)
                    return Math.Min(count, r.End - offset);
            return 0;
        }
    }

    public BoundedTorrentPieceWriter(string directory, long limit)
    {
        if (limit < PageBytes) throw new ArgumentOutOfRangeException(nameof(limit));
        this.directory = directory;
        this.limit = limit;
        Directory.CreateDirectory(directory);
    }

    public long ReservedBytes => Interlocked.Read(ref reserved);
    public int OpenFiles => 0; // The writer retains no file handles between I/O operations.
    public int MaximumOpenFiles { get; private set; } = 1;

    private Dictionary<long, Page> GetFile(ITorrentManagerFile file)
    {
        if (!files.TryGetValue(file.Path, out var pages))
            files.Add(file.Path, pages = new());
        return pages;
    }

    public async ReusableTask<int> ReadAsync(ITorrentManagerFile file, long offset, Memory<byte> buffer)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (offset < 0 || offset > file.Length) throw new ArgumentOutOfRangeException(nameof(offset));
            if (!files.TryGetValue(file.Path, out var pages)) return 0;
            int total = 0;
            while (total < buffer.Length && offset < file.Length)
            {
                if (!pages.TryGetValue(offset / PageBytes, out var page)) break;
                int within = (int)(offset % PageBytes);
                int count = (int)Math.Min(Math.Min(buffer.Length - total, PageBytes - within), file.Length - offset);
                // Return contiguous written data, never unwritten page regions.
                count = page.Available(within, count);
                if (count == 0) break;
                using var input = new FileStream(page.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
                input.Position = within;
                int read = await input.ReadAsync(buffer.Slice(total, count)).ConfigureAwait(false);
                total += read;
                offset += read;
                if (read != count) break;
            }
            return total;
        }
        finally { gate.Release(); }
    }

    public async ReusableTask WriteAsync(ITorrentManagerFile file, long offset, ReadOnlyMemory<byte> buffer)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (offset < 0 || offset > file.Length || buffer.Length > file.Length - offset)
                throw new ArgumentOutOfRangeException(nameof(offset));
            if (buffer.IsEmpty) return;
            var pages = GetFile(file);
            long first = offset / PageBytes, last = (offset + buffer.Length - 1) / PageBytes;
            long missing = 0;
            for (long i = first; i <= last; i++) if (!pages.ContainsKey(i)) missing++;
            // Check the full allocation budget before creating any new pages.
            if (missing > (limit - reserved) / PageBytes)
                throw new IOException("Torrent piece cache reached its reserved page budget; no verified pieces were discarded.", unchecked((int)0x80070070));
            int written = 0;
            while (written < buffer.Length)
            {
                long index = offset / PageBytes;
                if (!pages.TryGetValue(index, out var page))
                {
                    page = new Page(System.IO.Path.Combine(directory, $"{nextId++:X8}.page"));
                    pages.Add(index, page);
                    Interlocked.Add(ref reserved, PageBytes);
                }
                int within = (int)(offset % PageBytes);
                int count = Math.Min(buffer.Length - written, PageBytes - within);
                using var output = new FileStream(page.Path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
                output.Position = within;
                await output.WriteAsync(buffer.Slice(written, count)).ConfigureAwait(false);
                await output.FlushAsync().ConfigureAwait(false);
                // Mark bytes readable only once the page write and flush have finished.
                page.Record(within, within + count);
                written += count;
                offset += count;
            }
        }
        finally { gate.Release(); }
    }

    public async ReusableTask<bool> ExistsAsync(ITorrentManagerFile file)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try { return files.TryGetValue(file.Path, out var pages) && pages.Count != 0; }
        finally { gate.Release(); }
    }

    // Each operation opens/closes its page; all page paths remain private.
    public async ReusableTask CloseAsync(ITorrentManagerFile file) { await gate.WaitAsync().ConfigureAwait(false); gate.Release(); }
    public async ReusableTask FlushAsync(ITorrentManagerFile file) { await gate.WaitAsync().ConfigureAwait(false); gate.Release(); }
    public async ReusableTask MoveAsync(ITorrentManagerFile file, string newPath, bool overwrite) { await gate.WaitAsync().ConfigureAwait(false); gate.Release(); }
    public async ReusableTask SetMaximumOpenFilesAsync(int maximum) { await gate.WaitAsync().ConfigureAwait(false); try { MaximumOpenFiles = maximum; } finally { gate.Release(); } }
    // Caller must first stop the torrent manager (no in-flight disk operations).
    public async Task ClearAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            foreach (var pages in files.Values)
                foreach (var page in pages.Values)
                    File.Delete(page.Path);
            files.Clear();
            Interlocked.Exchange(ref reserved, 0);
        }
        finally { gate.Release(); }
    }

    public void Dispose() { gate.Wait(); try { disposed = true; } finally { gate.Release(); } }
}
