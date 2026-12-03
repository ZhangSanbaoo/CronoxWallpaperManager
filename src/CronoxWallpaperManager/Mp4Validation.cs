using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace CronoxWallpaperManager;

internal static class Mp4Validation
{
    // Structural guard, not a full video decoder. The vendor creates ordinary MP4 files.
    private static bool Boxes(Stream stream, long end, bool movie, out bool media, out bool track)
    {
        media = false; track = false;
        bool moov = false;
        Span<byte> header = stackalloc byte[16];
        while (stream.Position < end)
        {
            long start = stream.Position;
            if (end - start < 8) return false;
            stream.ReadExactly(header[..8]);
            ulong size = BinaryPrimitives.ReadUInt32BigEndian(header[..4]);
            string kind = Encoding.ASCII.GetString(header.Slice(4, 4));
            int headerSize = 8;
            if (size == 1)
            {
                if (end - start < 16) return false;
                stream.ReadExactly(header.Slice(8, 8));
                size = BinaryPrimitives.ReadUInt64BigEndian(header.Slice(8, 8));
                headerSize = 16;
            }
            else if (size == 0) size = (ulong)(end - start);
            if (size < (ulong)headerSize || size > (ulong)(end - start)) return false;
            long next = start + (long)size;
            if (kind == "mdat" && size > (ulong)headerSize) media = true;
            if (movie && kind == "trak" && size > (ulong)headerSize) track = true;
            if (!movie && kind == "moov")
            {
                if (!Boxes(stream, next, true, out _, out bool hasTrack) || !hasTrack) return false;
                moov = true;
            }
            stream.Position = next;
        }
        return stream.Position == end && (movie || (moov && media));
    }

    private static bool ValidStream(Stream stream)
    {
        if (stream.Length < 1024 || stream.Length > 20L * 1024 * 1024) return false;
        stream.Position = 0;
        return Boxes(stream, stream.Length, false, out _, out _);
    }

    public static bool IsValid(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return ValidStream(stream);
        }
        catch { return false; }
    }

    public static async Task CopyWhenComplete(string source, string target, Action<string> progress, Func<Task<bool>>? readProgress=null,CancellationToken ct=default)
    {
        var elapsed = Stopwatch.StartNew();
        long previousSize = -1, previousTicks = -1;
        int stable = 0;
        string partial = target + ".partial";
        progress("等待华硕完成转码及 MP4 封装…");
        try
        {
            while (elapsed.Elapsed < TimeSpan.FromSeconds(45))
            {
                ct.ThrowIfCancellationRequested();
                bool reportedComplete=readProgress!=null && await readProgress();
                var info = new FileInfo(source);
                if (info.Exists && info.Length == previousSize && info.LastWriteTimeUtc.Ticks == previousTicks)
                    stable++;
                else stable = 0;
                previousSize = info.Exists ? info.Length : -1;
                previousTicks = info.Exists ? info.LastWriteTimeUtc.Ticks : -1;
                if (reportedComplete && previousSize > 20L*1024*1024) throw new IOException("华硕输出超过 20 MiB；请改用本地转换。");
                if (stable >= (reportedComplete ? 2 : 6) && previousSize >= 1024)
                {
                    bool copied = false;
                    try
                    {
                        // Deny concurrent writes while validating and copying the same handle.
                        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                        if (input.Length == previousSize && ValidStream(input))
                        {
                            input.Position = 0;
                            using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                await input.CopyToAsync(output,ct);
                                output.Flush(true);
                            }
                            copied = IsValid(partial) && new FileInfo(partial).Length == input.Length;
                        }
                    }
                    catch (IOException) { }
                    if (copied)
                    {
                        File.Move(partial, target, false);
                        Storage.Log($"Validated cache: {target}, {new FileInfo(target).Length} bytes; waited {elapsed.Elapsed.TotalSeconds:F1}s");
                        return;
                    }
                }
                progress($"等待华硕完成转码… {elapsed.Elapsed.TotalSeconds:F0}s / {Math.Max(0,previousSize):N0} bytes");
                await Task.Delay(1000,ct);
            }
            throw new IOException("等待转码超时：未取得完整且稳定的 MP4；保留官方临时记录，不播放损坏文件。");
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
}
