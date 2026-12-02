using System.Security.Cryptography;

namespace Bandeira.Api.Domain;

/// <summary>Estado do cartão na bandeira. O bloqueio não tem rota nesta spec (data-model §2).</summary>
internal enum EstadoCartaoBandeira
{
    Ativo,
    Bloqueado,
}

internal enum ResultadoAutorizacao
{
    Aprovada,
    Recusada,
}

/// <summary>Estado da reserva de uma autorização aprovada (data-model §2).</summary>
internal enum EstadoReserva
{
    Reservada,
    Confirmada,
    Desfeita,
}

/// <summary>Efeito de uma confirmação.</summary>
internal enum EfeitoConfirmacao
{
    Confirmada,
    JaConfirmada,
    Tardia,
}

/// <summary>Códigos estáveis de recusa, na ordem da decisão (FR-004; contracts/bandeira-api.md).</summary>
internal static class MotivoRecusaBandeira
{
    public const string CartaoNaoRegistrado = "cartao-nao-registrado";
    public const string CartaoBloqueado = "cartao-bloqueado";
    public const string Inadimplencia = "inadimplencia";
    public const string LimiteInsuficiente = "limite-insuficiente";
}

/// <summary>Código de autorização: 6 caracteres alfanuméricos maiúsculos, aleatórios.</summary>
internal static class CodigoAutorizacao
{
    public const int Tamanho = 6;
    private const string Alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    public static string Novo() => RandomNumberGenerator.GetString(Alfabeto, Tamanho);
}
