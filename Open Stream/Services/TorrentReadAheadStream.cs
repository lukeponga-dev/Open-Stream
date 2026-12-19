// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

namespace Open_Stream.Services;

// Only the pump touches MonoTorrent. The player can seek while a piece is pending.
internal sealed class TorrentReadAheadStream : Stream
{
    private readonly Stream source;
    private readonly byte[] ring;
    private readonly byte[] tail;
    private long? tailPosition;

    // MP4 indexes and Matroska cues can live at EOF. Serve decoder probes
    // from a separate cache without throwing away the primed playback window.
    public static async Task<TorrentReadAheadStream> OpenVideoAsync(Stream source, int capacity, CancellationToken token, bool indexReady = true)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            byte[] tail = Array.Empty<byte>();
            // An index probe is optional. Never wait on a missing last piece at startup.
            if (indexReady && source.Length > capacity)
            {
                using var probe = CancellationTokenSource.CreateLinkedTokenSource(token);
                probe.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    var data = new byte[128 * 1024];
                    source.Seek(-data.Length, SeekOrigin.End);
                    await source.ReadExactlyAsync(data, probe.Token).ConfigureAwait(false);
                    tail = data;
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                catch (InvalidOperationException ex) when (IsShortRead(ex)) { }
                catch (IOException) { /* Optional index unavailable. Read on demand instead. */ }
            }
            token.ThrowIfCancellationRequested();
            source.Seek(0, SeekOrigin.Begin);
            return new TorrentReadAheadStream(source, capacity, tail);
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }
    private readonly object gate = new();
    private readonly Task pump;
    private TaskCompletionSource changed = Signal();
    private CancellationTokenSource? pending;
    // Absolute offsets: retained ring start, next producer offset and consumer cursor.
    private long start, end, position;
    private bool closed;
    private Exception? failure;
    public string? ReadError
    {
        get
        {
            lock (gate) return failure is null ? null :
                $"Read at {end / 1048576.0:F1} MiB: {failure.GetType().Name} 0x{failure.HResult:X8}: {failure.Message}";
        }
    }

    private static TaskCompletionSource Signal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TorrentReadAheadStream(Stream source, int capacity) : this(source, capacity, Array.Empty<byte>()) { }

    private TorrentReadAheadStream(Stream source, int capacity, byte[] tail)
    {
        this.tail = tail;
        if (capacity < 262144) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.source = source;
        Length = source.Length;
        ring = new byte[capacity];
        pump = Task.Run(PumpAsync);
    }

    public long Available { get { lock (gate) return end - position; } }
    public int Capacity => ring.Length;
    public bool EndOfInput { get { lock (gate) return end >= Length; } }
    public override long Length { get; }
    public override long Position { get { lock (gate) return tailPosition ?? position; } set => Seek(value, SeekOrigin.Begin); }
    public override bool CanRead => !closed;
    public override bool CanSeek => !closed;
    public override bool CanWrite => false;

    // Called under gate: replace the signal before waking waiters so future waits see the next change.
    private void Notify()
    {
        var old = changed;
        changed = Signal();
        old.TrySetResult();
    }

    private void Check()
    {
        ObjectDisposedException.ThrowIf(closed, this);
    }

    private void CheckReadFailure()
    {
        if (failure != null) throw new IOException($"Torrent read failed ({failure.GetType().Name}, 0x{failure.HResult:X8})", failure);
    }

    // MonoTorrent 3.0.2 throws this specific error when its disk writer
    // returns fewer bytes than requested. Never publish that partial buffer.
    private static bool IsShortRead(InvalidOperationException error) =>
        error.Message.Contains("Could not read the requested data from the torrent", StringComparison.Ordinal);

    private static bool IsRetryable(Exception error, int attempt)
    {
        // Never retry a full disk or quota failure. Repeated reads cannot fix storage.
        if (unchecked((uint)error.HResult) is 0x80070070 or 0x80070027 or 0x80070718)
            return false;
        if (error is InvalidOperationException invalid && IsShortRead(invalid)) return attempt < 12;
        return error is IOException && attempt < 5;
    }

    private async Task<int> ReadChunkAsync(byte[] chunk, long offset, int size, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (source.Position != offset) source.Seek(offset, SeekOrigin.Begin);
            try
            {
                int received = await source.ReadAsync(chunk, 0, size, token).ConfigureAwait(false);
                if (received == 0 && offset < Length) throw new EndOfStreamException();
                return received;
            }
            catch (Exception ex) when (IsRetryable(ex, attempt))
            {
                size = Math.Min(size, 16 * 1024);
                await Task.Delay(Math.Min(1500, 100 << Math.Min(attempt, 4)), token).ConfigureAwait(false);
            }
        }
    }

    private async Task PumpAsync()
    {
        var chunk = new byte[128 * 1024];
        try
        {
            while (true)
            {
                Task? wait = null;
                CancellationTokenSource? read = null;
                long offset;
                int size;
                lock (gate)
                {
                    if (closed) return;
                    offset = end;
                    // Bound the next fetch by EOF, chunk size and free space ahead of the consumer.
                    size = (int)Math.Min(Math.Min(Length - end, chunk.Length), ring.Length - (end - position));
                    if (size == 0 || failure != null) wait = changed.Task;
                    else pending = read = new CancellationTokenSource();
                }
                if (wait != null) { await wait.ConfigureAwait(false); continue; }
                using (read)
                {
                    try
                    {
                        int count = await ReadChunkAsync(chunk, offset, size, read!.Token).ConfigureAwait(false);
                        lock (gate)
                        {
                            if (closed) return;
                            // Discard bytes from an in-flight read invalidated by a seek.
                            if (offset != end || read.IsCancellationRequested) continue;
                            if (count == 0) throw new EndOfStreamException();
                            // Split the write if it crosses the end of the circular buffer.
                            int index = (int)(end % ring.Length);
                            int first = Math.Min(count, ring.Length - index);
                            Array.Copy(chunk, 0, ring, index, first);
                            Array.Copy(chunk, first, ring, 0, count - first);
                            end += count;
                            start = Math.Max(start, end - ring.Length);
                            Notify();
                        }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException)
                    {
                        lock (gate)
                        {
                            if (closed) return;
                            if (read!.IsCancellationRequested || offset != end) continue;
                            // Keep good bytes readable. A new seek can request another region.
                            failure = ex;
                            Notify();
                        }
                    }
                    finally { lock (gate) pending = null; }
                }
            }
        }
        catch (Exception ex) { lock (gate) { failure = ex; Notify(); } }
        finally { source.Dispose(); }
    }

    public async Task PrimeAsync(int bytes, CancellationToken token)
    {
        while (true)
        {
            Task wait;
            lock (gate)
            {
                Check();
                if (Available >= Math.Min(Math.Min(bytes, ring.Length), Length - position)) return;
                CheckReadFailure();
                wait = changed.Task;
            }
            await wait.WaitAsync(token).ConfigureAwait(false);
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        lock (gate)
        {
            Check();
            long next = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => checked((tailPosition ?? position) + offset),
                SeekOrigin.End => checked(Length + offset),
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            if (next < 0) throw new IOException("Seek before torrent file");
            // Decoder alignment probes may seek beyond EOF. Do not pass those to the torrent.
            if (next >= Length)
            {
                tailPosition = next;
                Notify();
                return next;
            }
            if (tail.Length > 0 && next >= Length - tail.Length && (next < start || next > end))
            {
                tailPosition = next;
                Notify();
                return next;
            }
            tailPosition = null;
            // A backwards seek can leave too little room for an in-flight read.
            bool reset = next < start || next > end;
            // Seeking outside the retained range invalidates the ring.
            if (reset) start = end = next;
            if (reset || next == end)
            {
                if (pump.IsCompleted) CheckReadFailure();
                failure = null;
            }
            if (reset || next < position) _ = pending?.CancelAsync();
            position = next;
            Notify();
            return next;
        }
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            Task wait;
            lock (gate)
            {
                Check();
                if (tailPosition is long cursor)
                {
                    if (cursor >= Length) return 0;
                    int bytes = (int)Math.Min(Length - cursor, buffer.Length);
                    tail.AsMemory((int)(cursor - (Length - tail.Length)), bytes).CopyTo(buffer);
                    tailPosition = cursor + bytes;
                    return bytes;
                }
                // Empty or EOF reads return immediately rather than waiting for a producer signal.
                if (position == Length || buffer.IsEmpty) return 0;
                int count = (int)Math.Min(buffer.Length, end - position);
                if (count > 0)
                {
                    int index = (int)(position % ring.Length);
                    int first = Math.Min(count, ring.Length - index);
                    ring.AsMemory(index, first).CopyTo(buffer);
                    ring.AsMemory(0, count - first).CopyTo(buffer[first..]);
                    position += count;
                    Notify();
                    return count;
                }
                CheckReadFailure();
                wait = changed.Task;
            }
            await wait.WaitAsync(token).ConfigureAwait(false);
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
        ReadAsync(buffer.AsMemory(offset, count), token).AsTask();
    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
    protected override void Dispose(bool disposing)
    {
        lock (gate)
        {
            closed = true;
            pending?.CancelAsync();
            Notify();
        }
        base.Dispose(disposing);
    }
    public override async ValueTask DisposeAsync()
    {
        Dispose();
        await pump.ConfigureAwait(false);
    }
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
