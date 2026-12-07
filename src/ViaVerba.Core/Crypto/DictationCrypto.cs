using System.Security.Cryptography;
using System.Text;

namespace ViaVerba.Crypto;

/// <summary>
/// Vlastny format .venc (nie je kompatibilny s ODMS): AES-256-GCM po blokoch 64 KB, kluc z hesla cez PBKDF2-SHA256.
/// Hlavicka: "VVENC1" | iteracie(int32) | sol(16) | prefix nonce(4). Blok: priznak posledneho(1) | dlzka(int32) | tag(16) | data.
/// AAD bloku = priznak + dlzka + poradie bloku, takze skrateny alebo premiesany subor sa odmietne.
/// </summary>
public static class DictationCrypto
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("VVENC1");
    private const int ChunkSize = 64 * 1024, SaltLen = 16, TagLen = 16, NoncePrefixLen = 4, DefaultIterations = 200_000;

    public static void Encrypt(Stream input, Stream output, string password, int iterations = DefaultIterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltLen);
        var prefix = RandomNumberGenerator.GetBytes(NoncePrefixLen);
        output.Write(Magic);
        output.Write(BitConverter.GetBytes(iterations));
        output.Write(salt);
        output.Write(prefix);

        using var aes = new AesGcm(DeriveKey(password, salt, iterations), TagLen);
        var buf = new byte[ChunkSize];
        var next = new byte[ChunkSize];
        int len = ReadFull(input, buf);
        ulong counter = 0;
        while (true)
        {
            int nextLen = len == ChunkSize ? ReadFull(input, next) : 0;
            bool last = nextLen == 0;
            var cipher = new byte[len];
            var tag = new byte[TagLen];
            aes.Encrypt(Nonce(prefix, counter), buf.AsSpan(0, len), cipher, tag, Aad(last, len, counter));
            output.WriteByte(last ? (byte)1 : (byte)0);
            output.Write(BitConverter.GetBytes(len));
            output.Write(tag);
            output.Write(cipher);
            if (last) break;
            (buf, next) = (next, buf);
            len = nextLen;
            counter++;
        }
    }

    public static void Decrypt(Stream input, Stream output, string password)
    {
        var magic = new byte[Magic.Length];
        if (ReadFull(input, magic) != Magic.Length || !magic.AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Nie je subor Via.Verba (.venc).");
        var it = new byte[4]; var salt = new byte[SaltLen]; var prefix = new byte[NoncePrefixLen];
        if (ReadFull(input, it) != 4 || ReadFull(input, salt) != SaltLen || ReadFull(input, prefix) != NoncePrefixLen)
            throw new InvalidDataException("Poskodena hlavicka.");
        int iterations = BitConverter.ToInt32(it);
        if (iterations < 1000 || iterations > 5_000_000) throw new InvalidDataException("Neplatne iteracie.");

        using var aes = new AesGcm(DeriveKey(password, salt, iterations), TagLen);
        ulong counter = 0;
        while (true)
        {
            int flag = input.ReadByte();
            if (flag < 0) throw new InvalidDataException("Subor je skraty.");
            var lb = new byte[4];
            if (ReadFull(input, lb) != 4) throw new InvalidDataException("Subor je skraty.");
            int len = BitConverter.ToInt32(lb);
            if (len < 0 || len > ChunkSize) throw new InvalidDataException("Neplatna dlzka bloku.");
            var tag = new byte[TagLen]; var cipher = new byte[len];
            if (ReadFull(input, tag) != TagLen || ReadFull(input, cipher) != len) throw new InvalidDataException("Subor je skraty.");
            var plain = new byte[len];
            try { aes.Decrypt(Nonce(prefix, counter), cipher, tag, plain, Aad(flag == 1, len, counter)); }
            catch (CryptographicException) { throw new CryptographicException("Nespravne heslo alebo poskodeny subor."); }
            output.Write(plain);
            if (flag == 1) break;
            counter++;
        }
    }

    public static void EncryptFile(string src, string dst, string password)
    {
        using var i = File.OpenRead(src); using var o = File.Create(dst);
        Encrypt(i, o, password);
    }

    public static void DecryptFile(string src, string dst, string password)
    {
        using var i = File.OpenRead(src); using var o = File.Create(dst);
        Decrypt(i, o, password);
    }

    private static byte[] DeriveKey(string password, byte[] salt, int iterations)
        => Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, 32);

    private static byte[] Nonce(byte[] prefix, ulong counter)
    {
        var n = new byte[12];
        prefix.CopyTo(n, 0);
        for (int i = 0; i < 8; i++) n[11 - i] = (byte)(counter >> (8 * i));
        return n;
    }

    private static byte[] Aad(bool last, int len, ulong counter)
    {
        var a = new byte[13];
        a[0] = last ? (byte)1 : (byte)0;
        BitConverter.GetBytes(len).CopyTo(a, 1);
        BitConverter.GetBytes(counter).CopyTo(a, 5);
        return a;
    }

    private static int ReadFull(Stream s, byte[] buf)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int n = s.Read(buf, total, buf.Length - total);
            if (n == 0) break;
            total += n;
        }
        return total;
    }
}
