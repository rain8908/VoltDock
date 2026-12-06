param(
    [Parameter(Mandatory = $true)][string]$SingleFileExe,
    [Parameter(Mandatory = $true)][string]$AppDir,
    [Parameter(Mandatory = $true)][string]$OutputZip
)

$ErrorActionPreference = 'Stop'

$resolvedExe = (Resolve-Path $SingleFileExe).Path
$resolvedAppDir = (Resolve-Path $AppDir).Path
$outParent = Split-Path -Parent $OutputZip
if ($outParent) {
    New-Item -ItemType Directory -Force -Path $outParent | Out-Null
}
if (Test-Path $OutputZip) {
    Remove-Item -Force $OutputZip
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

public static class AppDirOverlayBuilder
{
    private static readonly byte[] Sig =
    {
        0x8b,0x12,0x02,0xb9,0x6a,0x61,0x20,0x38,0x72,0x7b,0x93,0x02,0x14,0xd7,0xa0,0x32,
        0x13,0xf5,0xb9,0xe6,0xef,0xae,0x33,0x18,0xee,0x3b,0x2d,0xce,0x24,0xb3,0x6a,0xae
    };

    public static void Build(string singleFileExe, string appDir, string outputZip)
    {
        byte[] bytes = File.ReadAllBytes(singleFileExe);
        int pos = bytes.AsSpan().IndexOf(Sig);
        if (pos < 8)
            throw new InvalidDataException("Single-file bundle signature not found in " + singleFileExe);

        long headerOff = BitConverter.ToInt64(bytes, pos - 8);
        var bundleFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var ms = new MemoryStream(bytes, writable: false))
        {
            ms.Position = headerOff;
            using var br = new BinaryReader(ms);
            uint major = br.ReadUInt32();
            _ = br.ReadUInt32();
            int count = br.ReadInt32();
            _ = br.ReadString();
            if (major >= 2)
            {
                br.ReadInt64(); br.ReadInt64(); br.ReadInt64(); br.ReadInt64(); br.ReadUInt64();
            }
            for (int i = 0; i < count; i++)
            {
                br.ReadInt64(); br.ReadInt64();
                if (major >= 6) br.ReadInt64();
                br.ReadByte();
                bundleFiles.Add(br.ReadString().Replace('/', '\\'));
            }
        }

        int countAdded = 0;
        long rawBytes = 0;
        using (var fs = File.Create(outputZip))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            foreach (string file in Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(appDir, file);
                if (!bundleFiles.Contains(rel)
                    || rel.Equals("VoltDock.deps.json", StringComparison.OrdinalIgnoreCase)
                    || rel.Equals("VoltDock.runtimeconfig.json", StringComparison.OrdinalIgnoreCase))
                {
                    var entry = zip.CreateEntry(rel.Replace('\\', '/'), CompressionLevel.SmallestSize);
                    using Stream es = entry.Open();
                    using FileStream src = File.OpenRead(file);
                    src.CopyTo(es);
                    countAdded++;
                    rawBytes += new FileInfo(file).Length;
                }
            }
        }

        long zipBytes = new FileInfo(outputZip).Length;
        Console.WriteLine($"Built AppDir overlay: {countAdded} files, {rawBytes / 1048576.0:F2} MB raw -> {zipBytes / 1048576.0:F2} MB zip");
    }
}
"@

[AppDirOverlayBuilder]::Build($resolvedExe, $resolvedAppDir, $OutputZip)
