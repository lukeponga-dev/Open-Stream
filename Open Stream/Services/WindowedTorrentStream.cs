// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.PiecePicking;

namespace Open_Stream.Services;

// MonoTorrent 3.0.2 has no public live-piece invalidation API. Restrict downloads
// to one fixed window, then stop the manager and reset its verified bitfield
// before reclaiming the backing pages. A seek outside the window downloads again.
internal sealed class WindowedTorrentStream : Stream
{
    internal const int DefaultWindowBytes = 64 * 1024 * 1024;
    private readonly TorrentManager manager;
    private readonly ITorrentManagerFile file;
    private readonly BoundedTorrentPieceWriter writer;
    private readonly int piecesPerWindow;
    private readonly bool pinIndexes;
    private readonly int headLast, tailFirst;
    private readonly long headEnd, tailStart;
    private Stream? raw;
    private long position;
    private long windowStart = -1, windowEnd = -1;
    private bool disposed;

    public WindowedTorrentStream(TorrentManager manager, ITorrentManagerFile file,
        BoundedTorrentPieceWriter writer, int windowBytes = DefaultWindowBytes, bool pinIndexes = false)
    {
        this.manager = manager;
        this.file = file;
        this.writer = writer;
        int pieceLength = manager.Torrent!.PieceLength;
        if (pieceLength > 16 * 1024 * 1024)
            throw new NotSupportedException("Torrent pieces are too large for the Xbox playback cache.");
        this.pinIndexes = pinIndexes;
        // Leave room for index and guard pieces, even with large torrent pieces.
        if (pinIndexes && windowBytes == DefaultWindowBytes && pieceLength > 4 * 1024 * 1024)
            windowBytes = Math.Min(windowBytes, 16 * 1024 * 1024);
        piecesPerWindow = Math.Max(1, windowBytes / pieceLength);
        // Pin the first and last pieces for common container header and index probes.
        headLast = Math.Min(file.EndPieceIndex, file.StartPieceIndex + 1);
        tailFirst = Math.Max(file.StartPieceIndex, file.EndPieceIndex - 1);
        headEnd = Math.Min(file.Length, ((long)headLast + 1) * pieceLength - file.OffsetInTorrent);
        tailStart = Math.Max(0, (long)tailFirst * pieceLength - file.OffsetInTorrent);
    }

    private long ReadableEnd(long at)
    {
        long end = at >= windowStart && at < windowEnd ? windowEnd : -1;
        if (pinIndexes && at < headEnd) end = Math.Max(end, headEnd);
        if (pinIndexes && at >= tailStart) end = Length;
        return end;
    }

    private async Task EnsureWindowAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (raw != null && ReadableEnd(position) > position)
            return;

        // Only the read-ahead pump uses this stream. Complete the reset even if
        // a seek cancels the pending read, so no stale verified pieces survive.
        raw?.Dispose();
        raw = null;
        windowStart = windowEnd = -1;
        var previousPeers = manager.Torrent!.IsPrivate ? Array.Empty<PeerInfo>() :
            (await manager.GetPeersAsync().ConfigureAwait(false)).Select(p => new PeerInfo(p.Uri, p.PeerID, p.IsSeeder)).ToArray();
        if (manager.State != TorrentState.Stopped)
            await manager.StopAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);

        var torrent = manager.Torrent!;
        // Convert the file-relative cursor to an absolute torrent piece index.
        int piece = torrent.ByteOffsetToPieceIndex(file.OffsetInTorrent + position);
        int first = file.StartPieceIndex + (piece - file.StartPieceIndex) / piecesPerWindow * piecesPerWindow;
        int last = Math.Min(file.EndPieceIndex, first + piecesPerWindow - 1);
        // LocalStream includes the subsequent piece when a read ends exactly
        // at a piece boundary. Permit one guard piece, but no background picking.
        int guard = Math.Min(file.EndPieceIndex, last + 1);
        // The stopped manager can now reclaim pages and reset its old verification state together.
        await writer.ClearAsync().ConfigureAwait(false);
        var empty = new BitField(torrent.PieceCount);
        await manager.LoadFastResumeAsync(new FastResume(manager.InfoHashes, empty, empty)).ConfigureAwait(false);
        await manager.ChangePickerAsync(pinIndexes
            ? new WindowPieceRequester(first, guard, file.StartPieceIndex, Math.Min(file.EndPieceIndex, headLast + 1), tailFirst, file.EndPieceIndex)
            : new WindowPieceRequester(first, guard)).ConfigureAwait(false);
        await manager.StartAsync().ConfigureAwait(false);
        if (previousPeers.Length > 0) await manager.AddPeersAsync(previousPeers).ConfigureAwait(false);
        raw = await manager.StreamProvider!.CreateStreamAsync(file, false, CancellationToken.None).ConfigureAwait(false);
        windowStart = Math.Max(0, (long)first * torrent.PieceLength - file.OffsetInTorrent);
        windowEnd = Math.Min(file.Length, ((long)last + 1) * torrent.PieceLength - file.OffsetInTorrent);
        raw.Position = position;
        token.ThrowIfCancellationRequested();
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (position >= Length || count == 0) return 0;
        await EnsureWindowAsync(token).ConfigureAwait(false);
        raw!.Position = position;
        int n = await raw.ReadAsync(buffer, offset, (int)Math.Min(count, ReadableEnd(position) - position), token).ConfigureAwait(false);
        position += n;
        return n;
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        long next = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => checked(position + offset),
            SeekOrigin.End => checked(Length + offset),
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };
        if (next < 0) throw new IOException("Seek before torrent file");
        return position = next;
    }
    public override bool CanRead => !disposed;
    public override bool CanSeek => !disposed;
    public override bool CanWrite => false;
    public override long Length => file.Length;
    public override long Position { get => position; set => Seek(value, SeekOrigin.Begin); }
    protected override void Dispose(bool disposing) { disposed = true; if (disposing) raw?.Dispose(); base.Dispose(disposing); }
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

// Wrap the public streaming requester with an extra ignore mask. The mask is
// immutable for this manager generation, including while hashing/writing.
internal sealed class WindowPieceRequester(int first, int last, int headFirst = 0, int headLast = -1, int tailFirst = 0, int tailLast = -1) : IStreamingPieceRequester
{
    private readonly StreamingPieceRequester inner = new();
    public bool InEndgameMode => inner.InEndgameMode;
    public void Initialise(IPieceRequesterData data, IMessageEnqueuer enqueuer, ReadOnlySpan<ReadOnlyBitField> ignored)
    {
        // An ignored bit is true; only the active window and pinned index ranges are eligible.
        var outside = new BitField(data.PieceCount).SetAll(true);
        for (int i = Math.Max(0, first); i <= Math.Min(last, data.PieceCount - 1); i++) outside[i] = false;
        for (int i = Math.Max(0, headFirst); i <= Math.Min(headLast, data.PieceCount - 1); i++) outside[i] = false;
        for (int i = Math.Max(0, tailFirst); i <= Math.Min(tailLast, data.PieceCount - 1); i++) outside[i] = false;
        var masks = new ReadOnlyBitField[ignored.Length + 1];
        ignored.CopyTo(masks);
        masks[^1] = outside;
        inner.Initialise(data, enqueuer, masks);
    }
    public void AddRequests(ReadOnlySpan<(IRequester Peer, ReadOnlyBitField Available)> peers) => inner.AddRequests(peers);
    public void AddRequests(IRequester peer, ReadOnlyBitField available, ReadOnlySpan<ReadOnlyBitField> peers) => inner.AddRequests(peer, available, peers);
    public bool ValidatePiece(IRequester peer, PieceSegment segment, out bool complete, HashSet<IRequester> peers) => inner.ValidatePiece(peer, segment, out complete, peers);
    public bool IsInteresting(IRequester peer, ReadOnlyBitField bits) => inner.IsInteresting(peer, bits);
    public void CancelRequests(IRequester peer, int start, int end) => inner.CancelRequests(peer, start, end);
    public void RequestRejected(IRequester peer, PieceSegment piece) => inner.RequestRejected(peer, piece);
    public int CurrentRequestCount() => inner.CurrentRequestCount();
    public void SeekToPosition(ITorrentManagerFile file, long pos) => inner.SeekToPosition(file, pos);
    public void ReadToPosition(ITorrentManagerFile file, long pos) => inner.ReadToPosition(file, pos);
}