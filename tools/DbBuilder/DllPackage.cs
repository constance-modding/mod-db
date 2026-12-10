using System.Text;
using ModDb.Models;

namespace DbBuilder;

internal enum IconStatus
{
    Ok,
    Absent,
    Invalid,
    TooLarge,
    Unavailable,
}

internal sealed record DllPackageContent(ModManifest Manifest, byte[]? Icon, IconStatus IconStatus, byte[] Zip);

internal static class DllPackage
{
    // Must match Manager.Core SafeZipExtractor.MaxEntryBytes: the manager refuses any zip entry above this size.
    public const long MaxDllBytes = 10L * 1024 * 1024;

    private const ushort Utf8Flag = 0x0800;
    private const ushort DosEpochDate = 0x0021;
    private const ushort ZipVersion = 20;

    private static readonly uint[] CrcTable = BuildCrcTable();

    public static byte[] BuildZip(byte[] manifest, byte[]? icon, string dllName, byte[] dll)
    {
        var entries = new List<(string Name, byte[] Data)> { ("manifest.json", manifest) };
        if (icon is not null)
        {
            entries.Add(("icon.png", icon));
        }

        entries.Add(($"plugins/{dllName}", dll));

        long total = 22;
        foreach ((string name, byte[] data) in entries)
        {
            total += 30 + 46 + 2L * Encoding.UTF8.GetByteCount(name) + data.Length;
        }

        byte[] result = new byte[total];
        using var stream = new MemoryStream(result);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        var offsets = new List<uint>();

        foreach ((string name, byte[] data) in entries)
        {
            offsets.Add((uint)stream.Position);
            byte[] nameBytes = Encoding.UTF8.GetBytes(name);
            writer.Write(0x04034b50u);
            writer.Write(ZipVersion);
            writer.Write(Utf8Flag);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(DosEpochDate);
            writer.Write(Crc32(data));
            writer.Write((uint)data.Length);
            writer.Write((uint)data.Length);
            writer.Write((ushort)nameBytes.Length);
            writer.Write((ushort)0);
            writer.Write(nameBytes);
            writer.Write(data);
        }

        uint centralOffset = (uint)stream.Position;
        for (int i = 0; i < entries.Count; i++)
        {
            byte[] nameBytes = Encoding.UTF8.GetBytes(entries[i].Name);
            writer.Write(0x02014b50u);
            writer.Write(ZipVersion);
            writer.Write(ZipVersion);
            writer.Write(Utf8Flag);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(DosEpochDate);
            writer.Write(Crc32(entries[i].Data));
            writer.Write((uint)entries[i].Data.Length);
            writer.Write((uint)entries[i].Data.Length);
            writer.Write((ushort)nameBytes.Length);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(0u);
            writer.Write(offsets[i]);
            writer.Write(nameBytes);
        }

        uint centralSize = (uint)stream.Position - centralOffset;
        writer.Write(0x06054b50u);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)entries.Count);
        writer.Write((ushort)entries.Count);
        writer.Write(centralSize);
        writer.Write(centralOffset);
        writer.Write((ushort)0);

        writer.Flush();
        return result;
    }

    public static async Task<DllPackageContent> LoadAsync(
        HttpClient http,
        string repo,
        string tag,
        GitHubAsset dll,
        CancellationToken cancellationToken)
    {
        if (dll.Name.Contains('/') || dll.Name.Contains('\\') || dll.Name.Contains(':') || dll.Name.Contains(".."))
        {
            throw new InvalidDataException($"The dll asset name '{dll.Name}' is not a safe file name.");
        }

        string rawBase = $"https://raw.githubusercontent.com/{repo}/refs/tags/{string.Join('/', tag.Split('/').Select(Uri.EscapeDataString))}";

        byte[] manifestBytes = await ModZip.FetchBytesAsync(http, $"{rawBase}/manifest.json", ModZip.MaxManifestBytes, cancellationToken)
            ?? throw new InvalidDataException("manifest.json not found at the repository root for this tag.");
        ModManifest manifest = ModDbJson.DeserializeModManifest(new MemoryStream(manifestBytes));

        byte[]? icon = null;
        IconStatus iconStatus;
        try
        {
            icon = await ModZip.FetchBytesAsync(http, $"{rawBase}/icon.png", ModZip.MaxIconBytes, cancellationToken);
            iconStatus = icon is null ? IconStatus.Absent : ModZip.IsPng(icon) ? IconStatus.Ok : IconStatus.Invalid;
        }
        catch (InvalidDataException)
        {
            iconStatus = IconStatus.TooLarge;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException &&
            !cancellationToken.IsCancellationRequested)
        {
            iconStatus = IconStatus.Unavailable;
        }

        if (iconStatus != IconStatus.Ok)
        {
            icon = null;
        }

        byte[] dllBytes = await ModZip.FetchBytesAsync(http, dll.DownloadUrl, MaxDllBytes, cancellationToken)
            ?? throw new InvalidDataException($"The dll asset '{dll.Name}' could not be downloaded (404).");

        if (dllBytes.Length < 64 || dllBytes[0] != (byte)'M' || dllBytes[1] != (byte)'Z')
        {
            throw new InvalidDataException($"The dll asset '{dll.Name}' is not a PE file.");
        }

        return new DllPackageContent(manifest, icon, iconStatus, BuildZip(manifestBytes, icon, dll.Name, dllBytes));
    }

    internal static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
