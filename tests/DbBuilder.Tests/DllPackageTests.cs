using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace DbBuilder.Tests;

public class DllPackageTests
{
    private static readonly byte[] Manifest = Encoding.UTF8.GetBytes("{\"id\":\"a.b\"}");
    private static readonly byte[] Icon = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly byte[] Dll = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();

    [Fact]
    public void BuildZip_IsDeterministic()
    {
        byte[] first = DllPackage.BuildZip(Manifest, Icon, "Mod.dll", Dll);
        byte[] second = DllPackage.BuildZip(Manifest, Icon, "Mod.dll", Dll);

        Assert.Equal(first, second);
        Assert.Equal(SHA256.HashData(first), SHA256.HashData(second));
    }

    [Fact]
    public void BuildZip_HasExpectedLayoutAndContent()
    {
        byte[] zip = DllPackage.BuildZip(Manifest, Icon, "Mod.dll", Dll);

        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        Assert.Equal(["manifest.json", "icon.png", "plugins/Mod.dll"], archive.Entries.Select(e => e.FullName));
        Assert.Equal(Dll, Read(archive.GetEntry("plugins/Mod.dll")!));
        Assert.Equal(Manifest, Read(archive.GetEntry("manifest.json")!));
        Assert.Equal(Icon, Read(archive.GetEntry("icon.png")!));
    }

    [Fact]
    public void BuildZip_OmitsIconWhenAbsent()
    {
        byte[] zip = DllPackage.BuildZip(Manifest, null, "Mod.dll", Dll);

        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        Assert.Equal(["manifest.json", "plugins/Mod.dll"], archive.Entries.Select(e => e.FullName));
    }

    [Fact]
    public void Crc32_MatchesKnownCheckValue()
    {
        Assert.Equal(0xCBF43926u, DllPackage.Crc32("123456789"u8.ToArray()));
    }

    [Fact]
    public void BuildZip_WritesExpectedHeaders()
    {
        byte[] zip = DllPackage.BuildZip(Manifest, null, "Mod.dll", Dll);

        Assert.Equal(0x04034b50u, BitConverter.ToUInt32(zip, 0));
        Assert.Equal((ushort)20, BitConverter.ToUInt16(zip, 4));
        Assert.Equal((ushort)0x0800, BitConverter.ToUInt16(zip, 6));
        Assert.Equal((ushort)0, BitConverter.ToUInt16(zip, 8));
        Assert.Equal((ushort)0x0021, BitConverter.ToUInt16(zip, 12));

        int eocd = zip.Length - 22;
        Assert.Equal(0x06054b50u, BitConverter.ToUInt32(zip, eocd));
        uint centralSize = BitConverter.ToUInt32(zip, eocd + 12);
        uint centralOffset = BitConverter.ToUInt32(zip, eocd + 16);
        Assert.Equal(0x02014b50u, BitConverter.ToUInt32(zip, (int)centralOffset));
        Assert.Equal((uint)eocd, centralOffset + centralSize);
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
