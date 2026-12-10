using System.IO.Compression;
using System.Security.Cryptography;
using ModDb.Models;

namespace DbBuilder;

internal static class ModZip
{
    public const long MaxZipBytes = 200L * 1024 * 1024;
    public const long MaxManifestBytes = 256 * 1024;
    public const long MaxIconBytes = 1024 * 1024;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // Separate client for asset downloads: no GitHub credentials, so a token
    // can never leak to the CDN a release URL redirects to.
    public static HttpClient CreateDownloadClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("constance-modding/mod-db-dbbuilder");
        return http;
    }

    public static async Task DownloadAsync(HttpClient http, string url, string destinationPath, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is > MaxZipBytes)
        {
            throw new InvalidDataException($"The asset declares a size above the {MaxZipBytes} bytes cap.");
        }

        await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using FileStream destination = File.Create(destinationPath);
        await CopyCappedAsync(source, destination, MaxZipBytes, cancellationToken);
    }

    public static async Task<byte[]?> FetchBytesAsync(HttpClient http, string url, long maxBytes, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is { } declared && declared > maxBytes)
        {
            throw new InvalidDataException($"The file declares a size above the {maxBytes} bytes cap.");
        }

        await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken);
        int capacity = (int)Math.Min(response.Content.Headers.ContentLength ?? 0, maxBytes);
        var buffer = new MemoryStream(capacity);
        await CopyCappedAsync(source, buffer, maxBytes, cancellationToken);
        return buffer.TryGetBuffer(out ArraySegment<byte> segment) && segment.Count == segment.Array!.Length
            ? segment.Array
            : buffer.ToArray();
    }

    public static bool IsPng(byte[] data) =>
        data.Length >= PngSignature.Length && data.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature);

    public static async Task<bool> TryDownloadAsync(HttpClient http, string url, string destinationPath, CancellationToken cancellationToken)
    {
        try
        {
            await DownloadAsync(http, url, destinationPath, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException or InvalidDataException)
        {
            TryDelete(destinationPath);
            return false;
        }
    }

    public static string ComputeSha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static ModManifest ReadManifest(string zipPath)
    {
        using ZipArchive archive = ZipFile.OpenRead(zipPath);

        ZipArchiveEntry? entry = archive.GetEntry("manifest.json");
        if (entry is null)
        {
            throw new InvalidDataException("manifest.json not found at the root of the zip.");
        }

        if (entry.Length > MaxManifestBytes)
        {
            throw new InvalidDataException($"manifest.json is above the {MaxManifestBytes} bytes cap.");
        }

        using Stream stream = entry.Open();
        byte[] buffer = ReadCapped(stream, MaxManifestBytes);
        return ModDbJson.DeserializeModManifest(new MemoryStream(buffer));
    }

    public static void ValidateLayout(ZipArchive archive)
    {
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string fullName = entry.FullName;

            if (fullName.StartsWith('/') ||
                fullName.Contains('\\') ||
                fullName.Contains(':') ||
                fullName.Split('/').Contains(".."))
            {
                throw new InvalidDataException($"The zip contains an unsafe entry path: '{fullName}'.");
            }
        }
    }

    public static bool TryExtractIcon(string zipPath, string iconPath)
    {
        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry? entry = archive.GetEntry("icon.png");

        if (entry is null || entry.Length > MaxIconBytes)
        {
            return false;
        }

        byte[] icon;
        using (Stream stream = entry.Open())
        {
            icon = ReadCapped(stream, MaxIconBytes);
        }

        if (!IsPng(icon))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(iconPath)!);
        File.WriteAllBytes(iconPath, icon);
        return true;
    }

    public static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static async Task CopyCappedAsync(Stream source, Stream destination, long maxBytes, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new InvalidDataException($"The asset is above the {maxBytes} bytes cap.");
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    private static byte[] ReadCapped(Stream stream, long maxBytes)
    {
        var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new InvalidDataException($"The zip entry is above the {maxBytes} bytes cap.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}