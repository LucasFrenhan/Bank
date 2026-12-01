using System.Security.Cryptography;
using System.Text;

namespace Bank.Modulos.Cartoes.Application.BandeiraExterna;

/// <summary>UUID versão 5 (RFC 9562, §5.5): SHA-1 do namespace e do nome, determinístico.</summary>
internal static class Uuid
{
    public static Guid V5(Guid espacoDeNomes, string nome)
    {
        ArgumentNullException.ThrowIfNull(nome);
        var bytes = new byte[16 + Encoding.UTF8.GetByteCount(nome)];
        espacoDeNomes.TryWriteBytes(bytes, bigEndian: true, out _);
        Encoding.UTF8.GetBytes(nome, bytes.AsSpan(16));

#pragma warning disable CA5350 // SHA-1 é o que a RFC define para a versão 5; não é uso criptográfico
        var hash = SHA1.HashData(bytes);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}
