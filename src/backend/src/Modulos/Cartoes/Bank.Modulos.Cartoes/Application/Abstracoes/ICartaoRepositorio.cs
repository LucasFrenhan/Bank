using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cartoes.Application.Abstracoes;

/// <summary>Autorização aprovada com a compra, achada pela chave de idempotência (specs/021-modulo-cartoes, research R6).</summary>
internal sealed record AutorizacaoAprovadaPorChave(
    ReferenciaCobranca Cobranca,
    decimal Valor,
    string CodigoBandeira,
    string UltimosDigitos,
    string CodigoAutorizacao,
    string Estabelecimento,
    DateTimeOffset Em,
    int Parcelas,
    decimal Total);

/// <summary>Persistência de cartões, autorizações e compras (specs/014-cartao-credito-cobrancas, US1 e US3).</summary>
internal interface ICartaoRepositorio
{
    /// <summary>Há uma transação aberta na unidade de trabalho do escopo.</summary>
    bool EmTransacao { get; }

    /// <summary>Cartão do usuário, só para leitura.</summary>
    Task<Cartao?> ObterDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken);

    /// <summary>Cartão pelo id, só para leitura.</summary>
    Task<Cartao?> ObterAsync(CartaoId cartaoId, CancellationToken cancellationToken);

    /// <summary>Bloqueia o cartão; exige transação.</summary>
    Task<Cartao?> BloquearAsync(CartaoId cartaoId, CancellationToken cancellationToken);

    void Adicionar(Cartao cartao);

    /// <summary>Registra uma decisão da bandeira (aprovação ou recusa).</summary>
    void Adicionar(AutorizacaoCartao autorizacao);

    /// <summary>Registra a compra de uma aprovação.</summary>
    void Adicionar(CompraCartao compra);

    /// <summary>Autorização aprovada do pagador com a chave e a compra dela, sem rastreamento (FR-019).</summary>
    Task<AutorizacaoAprovadaPorChave?> ObterAprovadoPorChaveAsync(UsuarioId pagador, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// <summary>Total das compras autorizadas ainda não lançadas em fatura (FR-007).</summary>
    Task<decimal> SomarComprasALancarAsync(CartaoId cartaoId, CancellationToken cancellationToken);

    /// <summary>Consumo guardado para o primeiro registro de um cartão antigo, rastreado (specs/025-bandeira-externa, FR-015).</summary>
    Task<RegistroInicialBandeira?> ObterRegistroInicialAsync(CartaoId cartaoId, CancellationToken cancellationToken);

    void Remover(RegistroInicialBandeira registro);

    /// <summary>Cartões pendentes de registro na bandeira, os mais antigos primeiro (R6).</summary>
    Task<IReadOnlyList<CartaoId>> ListarPendentesAsync(int lote, CancellationToken cancellationToken);
}
