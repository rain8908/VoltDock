using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace VoltDock.Services
{
    internal sealed class SingleFileBundleEntry
    {
        public required long Offset { get; init; }
        public required long Size { get; init; }
        public required long CompressedSize { get; init; }
        public required byte FileType { get; init; }
        public required string RelativePath { get; init; }
    }

    public static class SingleFileBundleExtractor
    {
        public const string OverlayEntryName = "appdir-overlay.zip";
        public const string OverlayResourceName = "VoltDock.appdir-overlay.zip";

        // Official .NET single-file bundle marker: SHA-256 of ".net core bundle"
        private static readonly byte[] BundleSignature =
        {
            0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38,
            0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
            0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18,
            0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae
        };

        public static bool HasEmbeddedAppDirOverlay(string? exePath = null)
        {
            // Fast path: check embedded resource in current assembly (zero disk scan, zero IncludeAllContentForSelfExtract)
            if (typeof(SingleFileBundleExtractor).Assembly.GetManifestResourceInfo(OverlayResourceName) != null)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return false;
            }

            try
            {
                using FileStream fs = File.OpenRead(exePath);
                List<SingleFileBundleEntry>? entries = ReadManifest(fs);
                if (entries == null)
                {
                    return false;
                }

                for (int i = 0; i < entries.Count; i++)
                {
                    if (string.Equals(entries[i].RelativePath, OverlayEntryName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Non-bundle binary or unreadable file
            }

            return false;
        }

        public static void ExtractToAppDir(string sourceSingleFileExe, string targetAppDir, Action<int>? onProgressPercent = null)
        {
            using FileStream fs = File.OpenRead(sourceSingleFileExe);
            List<SingleFileBundleEntry>? entries = ReadManifest(fs);
            if (entries == null || entries.Count == 0)
            {
                throw new InvalidDataException("Installer executable does not contain a valid .NET single-file bundle.");
            }

            using Stream? embeddedOverlayStream = typeof(SingleFileBundleExtractor).Assembly.GetManifestResourceStream(OverlayResourceName);
            SingleFileBundleEntry? bundleOverlayEntry = null;
            if (embeddedOverlayStream == null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (string.Equals(entries[i].RelativePath, OverlayEntryName, StringComparison.OrdinalIgnoreCase))
                    {
                        bundleOverlayEntry = entries[i];
                        break;
                    }
                }
            }

            if (embeddedOverlayStream == null && bundleOverlayEntry == null)
            {
                throw new InvalidDataException("Installer does not contain AppDir runtime overlay.");
            }

            Directory.CreateDirectory(targetAppDir);
            string normalizedTargetRoot = Path.GetFullPath(targetAppDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            int totalUnits = entries.Count + 20;
            int doneUnits = 0;
            int lastReported = -1;

            void Report(int done)
            {
                if (onProgressPercent == null) return;
                int pct = Math.Clamp((int)Math.Round(done * 100.0 / Math.Max(1, totalUnits)), 0, 100);
                if (pct != lastReported)
                {
                    lastReported = pct;
                    onProgressPercent(pct);
                }
            }

            // 1. Extract all managed & native payload files from our own .NET single-file bundle
            for (int i = 0; i < entries.Count; i++)
            {
                SingleFileBundleEntry entry = entries[i];
                if (string.Equals(entry.RelativePath, OverlayEntryName, StringComparison.OrdinalIgnoreCase))
                {
                    doneUnits++;
                    continue;
                }

                string relPath = entry.RelativePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                string destPath = Path.GetFullPath(Path.Combine(targetAppDir, relPath));
                if (!destPath.StartsWith(normalizedTargetRoot, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Unsafe bundle relative path: {entry.RelativePath}");
                }

                string? parent = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrWhiteSpace(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                ExtractEntryToFile(fs, entry, destPath);
                doneUnits++;
                if ((doneUnits & 7) == 0)
                {
                    Report(doneUnits);
                }
            }

            // 2. Extract the small host/CLR overlay zip (VoltDock.exe apphost, coreclr.dll, hostfxr.dll, hostpolicy.dll, deps.json, etc.)
            Stream overlayZipStream = embeddedOverlayStream ?? new MemoryStream(ReadEntryBytes(fs, bundleOverlayEntry!), writable: false);
            using (overlayZipStream)
            using (var zip = new ZipArchive(overlayZipStream, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry ze in zip.Entries)
                {
                    if (string.IsNullOrEmpty(ze.Name))
                    {
                        continue;
                    }

                    string relPath = ze.FullName.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                    string destPath = Path.GetFullPath(Path.Combine(targetAppDir, relPath));
                    if (!destPath.StartsWith(normalizedTargetRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException($"Unsafe overlay entry path: {ze.FullName}");
                    }

                    string? parent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrWhiteSpace(parent))
                    {
                        Directory.CreateDirectory(parent);
                    }

                    using Stream src = ze.Open();
                    using FileStream dst = File.Create(destPath);
                    src.CopyTo(dst);
                }
            }

            Report(totalUnits);
        }

        internal static List<SingleFileBundleEntry>? ReadManifest(FileStream fs)
        {
            long headerOffset = LocateBundleHeaderOffset(fs);
            if (headerOffset <= 0 || headerOffset >= fs.Length)
            {
                return null;
            }

            fs.Position = headerOffset;
            using var br = new BinaryReader(fs, System.Text.Encoding.UTF8, leaveOpen: true);
            uint major = br.ReadUInt32();
            _ = br.ReadUInt32(); // minor
            int fileCount = br.ReadInt32();
            _ = br.ReadString(); // bundleId

            if (fileCount <= 0 || fileCount > 20000)
            {
                return null;
            }

            if (major >= 2)
            {
                _ = br.ReadInt64(); // depsJsonOffset
                _ = br.ReadInt64(); // depsJsonSize
                _ = br.ReadInt64(); // runtimeConfigOffset
                _ = br.ReadInt64(); // runtimeConfigSize
                _ = br.ReadUInt64(); // flags
            }

            var list = new List<SingleFileBundleEntry>(fileCount);
            for (int i = 0; i < fileCount; i++)
            {
                long offset = br.ReadInt64();
                long size = br.ReadInt64();
                long compressedSize = major >= 6 ? br.ReadInt64() : 0L;
                byte fileType = br.ReadByte();
                string relPath = br.ReadString();

                if (offset < 0 || size < 0 || compressedSize < 0)
                {
                    throw new InvalidDataException($"Invalid bundle entry bounds: {relPath}");
                }

                long rawLen = compressedSize > 0 ? compressedSize : size;
                if (rawLen > 0 && (offset >= fs.Length || offset + rawLen > fs.Length))
                {
                    throw new InvalidDataException($"Bundle entry exceeds executable length: {relPath}");
                }

                list.Add(new SingleFileBundleEntry
                {
                    Offset = offset,
                    Size = size,
                    CompressedSize = compressedSize,
                    FileType = fileType,
                    RelativePath = relPath
                });
            }

            return list;
        }

        internal static long LocateBundleHeaderOffset(FileStream fs)
        {
            // Bundle signature normally lives inside the singlefilehost PE image (~8-12 MB from start),
            // but scan the full stream in 1 MB overlapping chunks and validate each candidate header
            // so signature collisions or large hosts can never misdirect extraction.
            const int chunkSize = 1024 * 1024;
            const int overlap = 48;
            long maxScan = fs.Length;
            byte[] buffer = new byte[chunkSize + overlap];

            fs.Position = 0;
            long basePos = 0;
            int carried = 0;

            while (basePos < maxScan)
            {
                int toRead = (int)Math.Min(chunkSize, maxScan - basePos);
                int read = fs.Read(buffer, carried, toRead);
                if (read <= 0)
                {
                    break;
                }

                int validLen = carried + read;
                int searchFrom = 0;
                while (searchFrom < validLen)
                {
                    int relIdx = buffer.AsSpan(searchFrom, validLen - searchFrom).IndexOf(BundleSignature);
                    if (relIdx < 0)
                    {
                        break;
                    }

                    int idx = searchFrom + relIdx;
                    if (idx >= 8)
                    {
                        long candidate = BitConverter.ToInt64(buffer, idx - 8);
                        if (candidate > 0 && candidate < fs.Length && IsPlausibleBundleHeader(fs, candidate))
                        {
                            return candidate;
                        }
                    }
                    searchFrom = idx + 1;
                }

                carried = Math.Min(overlap, validLen);
                Buffer.BlockCopy(buffer, validLen - carried, buffer, 0, carried);
                basePos += read;
            }

            return -1;
        }

        private static bool IsPlausibleBundleHeader(FileStream fs, long offset)
        {
            long savedPos = fs.Position;
            try
            {
                fs.Position = offset;
                using var br = new BinaryReader(fs, System.Text.Encoding.UTF8, leaveOpen: true);
                uint major = br.ReadUInt32();
                _ = br.ReadUInt32(); // minor
                int fileCount = br.ReadInt32();
                if (major < 1 || major > 6 || fileCount <= 0 || fileCount > 20000)
                {
                    return false;
                }

                string bundleId = br.ReadString();
                if (bundleId.Length > 256)
                {
                    return false;
                }

                if (major >= 2)
                {
                    if (fs.Position + 40 > fs.Length)
                    {
                        return false;
                    }
                    fs.Position += 40;
                }

                // Spot-check the first entry to confirm header structure and bounds
                long entryOffset = br.ReadInt64();
                long entrySize = br.ReadInt64();
                long entryCompressed = major >= 6 ? br.ReadInt64() : 0L;
                _ = br.ReadByte();
                string firstPath = br.ReadString();

                if (string.IsNullOrWhiteSpace(firstPath) || firstPath.Length > 512)
                {
                    return false;
                }

                long rawLen = entryCompressed > 0 ? entryCompressed : entrySize;
                return entryOffset >= 0
                    && entrySize >= 0
                    && entryCompressed >= 0
                    && (rawLen == 0 || (entryOffset < fs.Length && entryOffset + rawLen <= fs.Length));
            }
            catch
            {
                return false;
            }
            finally
            {
                fs.Position = savedPos;
            }
        }

        private static void ExtractEntryToFile(FileStream fs, SingleFileBundleEntry entry, string destPath)
        {
            fs.Position = entry.Offset;
            using FileStream dst = File.Create(destPath);
            if (entry.CompressedSize > 0)
            {
                using var slice = new BoundedReadStream(fs, entry.CompressedSize);
                using var deflate = new DeflateStream(slice, CompressionMode.Decompress, leaveOpen: false);
                deflate.CopyTo(dst);
            }
            else if (entry.Size > 0)
            {
                using var slice = new BoundedReadStream(fs, entry.Size);
                slice.CopyTo(dst);
            }

            if (dst.Length != entry.Size)
            {
                throw new InvalidDataException(
                    $"Bundle entry length mismatch for '{entry.RelativePath}': expected {entry.Size} bytes, extracted {dst.Length} bytes.");
            }
        }

        private static byte[] ReadEntryBytes(FileStream fs, SingleFileBundleEntry entry)
        {
            fs.Position = entry.Offset;
            using var ms = new MemoryStream((int)Math.Min(entry.Size, int.MaxValue));
            if (entry.CompressedSize > 0)
            {
                using var slice = new BoundedReadStream(fs, entry.CompressedSize);
                using var deflate = new DeflateStream(slice, CompressionMode.Decompress, leaveOpen: false);
                deflate.CopyTo(ms);
            }
            else if (entry.Size > 0)
            {
                using var slice = new BoundedReadStream(fs, entry.Size);
                slice.CopyTo(ms);
            }

            if (ms.Length != entry.Size)
            {
                throw new InvalidDataException(
                    $"Bundle entry length mismatch for '{entry.RelativePath}': expected {entry.Size} bytes, extracted {ms.Length} bytes.");
            }
            return ms.ToArray();
        }

        private sealed class BoundedReadStream : Stream
        {
            private readonly Stream _inner;
            private long _remaining;

            public BoundedReadStream(Stream inner, long length)
            {
                _inner = inner;
                _remaining = length;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => _remaining;
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (_remaining <= 0)
                {
                    return 0;
                }
                int toRead = (int)Math.Min(count, _remaining);
                int read = _inner.Read(buffer, offset, toRead);
                _remaining -= read;
                return read;
            }
        }
    }
}
