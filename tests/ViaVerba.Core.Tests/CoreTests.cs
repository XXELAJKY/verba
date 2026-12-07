using System.Security.Cryptography;
using ViaVerba.Crypto;
using ViaVerba.Delivery;
using ViaVerba.Hid;
using ViaVerba.Import;
using ViaVerba.Models;
using Xunit;

public class CryptoTests
{
    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(65536)] [InlineData(65537)] [InlineData(300000)]
    public void RoundTrip(int size)
    {
        var data = RandomNumberGenerator.GetBytes(size);
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(data), enc, "heslo-test", 2000);
        enc.Position = 0;
        using var dec = new MemoryStream();
        DictationCrypto.Decrypt(enc, dec, "heslo-test");
        Assert.Equal(data, dec.ToArray());
    }

    [Fact]
    public void WrongPasswordFails()
    {
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(new byte[100]), enc, "a", 2000);
        enc.Position = 0;
        Assert.Throws<CryptographicException>(() => DictationCrypto.Decrypt(enc, new MemoryStream(), "b"));
    }

    [Fact]
    public void TruncationDetected()
    {
        var data = RandomNumberGenerator.GetBytes(200000);
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(data), enc, "a", 2000);
        var bytes = enc.ToArray();
        // odrezanie posledneho bloku
        var cut = bytes.Take(bytes.Length - 1000).ToArray();
        Assert.ThrowsAny<Exception>(() => DictationCrypto.Decrypt(new MemoryStream(cut), new MemoryStream(), "a"));
    }

    [Fact]
    public void TamperDetected()
    {
        using var enc = new MemoryStream();
        DictationCrypto.Encrypt(new MemoryStream(new byte[500]), enc, "a", 2000);
        var b = enc.ToArray(); b[^5] ^= 1;
        Assert.Throws<CryptographicException>(() => DictationCrypto.Decrypt(new MemoryStream(b), new MemoryStream(), "a"));
    }
}

public class HidTests
{
    private static HidButtonProfile P() => new()
    {
        Name = "test",
        Bindings = { new HidButtonBinding(1, 0x01, DictationAction.Record), new HidButtonBinding(1, 0x02, DictationAction.Stop) }
    };

    [Fact]
    public void EdgeEventsOnly()
    {
        var m = new HidButtonMapper(P());
        Assert.Equal(new[] { new HidButtonEvent(DictationAction.Record, true) }, m.Process(new byte[] { 0, 0x01 }));
        Assert.Empty(m.Process(new byte[] { 0, 0x01 }));
        var e = m.Process(new byte[] { 0, 0x02 });
        Assert.Contains(new HidButtonEvent(DictationAction.Record, false), e);
        Assert.Contains(new HidButtonEvent(DictationAction.Stop, true), e);
    }

    [Fact]
    public void LearnFindsNewBits()
        => Assert.Equal(new[] { (2, (byte)0x08) }, HidButtonMapper.NewlySetBits(new byte[] { 0, 0, 0x01 }, new byte[] { 0, 0, 0x09 }));

    [Fact]
    public void BuiltInProfilesAreUnverifiedWhenTheyHaveButtons()
        => Assert.All(HidButtonProfile.BuiltIn.Where(p => p.HasButtons), p => Assert.False(p.Verified));
}

public class ImportDeliveryTests
{
    private static string Tmp() { var d = Path.Combine(Path.GetTempPath(), "vv_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    [Fact]
    public void DetectsFormats()
    {
        var d = Tmp();
        var wav = Path.Combine(d, "a.wav"); File.WriteAllBytes(wav, "RIFF\0\0\0\0WAVEfmt "u8.ToArray());
        var dss = Path.Combine(d, "a.dss"); File.WriteAllBytes(dss, new byte[] { 2, (byte)'d', (byte)'s', (byte)'s', 0, 0, 0, 0 });
        var ds2 = Path.Combine(d, "a.ds2"); File.WriteAllBytes(ds2, new byte[] { 3, (byte)'d', (byte)'s', (byte)'2', 0, 0, 0, 0 });
        Assert.Equal(AudioContainer.Wav, DictationImport.Detect(wav));
        Assert.Equal(AudioContainer.Dss, DictationImport.Detect(dss));
        Assert.Equal(AudioContainer.Ds2, DictationImport.Detect(ds2));
        Assert.Throws<DssConverterUnavailableException>(() => DictationImport.Import(dss, Path.Combine(d, "o"), null));
        Assert.EndsWith(".wav", DictationImport.Import(wav, Path.Combine(d, "o"), null));
    }

    [Fact]
    public void PackageEncryptsAndWritesManifest()
    {
        var d = Tmp();
        var wav = Path.Combine(d, "x.wav"); File.WriteAllBytes(wav, new byte[1000]);
        var meta = new DictationMetadata { FileName = "x.wav", Author = "Autor Test", IndexMarkersSec = { 2, 4 } };
        var pkg = PackageBuilder.Build(wav, meta, Path.Combine(d, "w"), "heslo");
        Assert.True(pkg.Encrypted);
        Assert.EndsWith(".venc", pkg.AudioPath);
        var xml = File.ReadAllText(pkg.ManifestPath);
        Assert.Contains("<Mark>2</Mark>", xml);
        Assert.Contains("<Encrypted>true</Encrypted>", xml);
    }
}
