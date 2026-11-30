using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cobrancas.Application.Abstracoes;

/// <summary>Recebível bloqueado, com a descrição da cobrança para o lançamento.</summary>
internal sealed record RecebivelBloqueado(Recebivel Recebivel, string DescricaoCobranca);

/// <summary>Persistência de recebíveis (specs/014-cartao-credito-cobrancas, US6).</summary>
internal interface IRecebivelRepositorio
{
    /// <summary>Bloqueia o recebível; exige transação.</summary>
    Task<RecebivelBloqueado?> BloquearAsync(RecebivelId recebivelId, CancellationToken cancellationToken);

    /// <summary>Recebível antecipado com a chave, se houver.</summary>
    Task<RecebivelId?> ObterPorChaveAsync(UsuarioId lojista, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// <summary>Pendentes com data prevista até hoje (FR-031).</summary>
    Task<IReadOnlyList<RecebivelId>> ListarDevidosAsync(DateOnly hoje, CancellationToken cancellationToken);
}
