using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Contas.Contratos;

/// <summary>Dados bancários da carteira, com o nome do banco (specs/012-dados-bancarios-carteira, FR-009).</summary>
public sealed record DadosContaBancaria(
    string CodigoBanco,
    string NomeBanco,
    string Agencia,
    string Numero,
    string Digito,
    TipoContaBancaria Tipo);

/// <summary>
/// Carteira de um usuário, só com dados de Contas (o nome do titular vem de Identidade). <see cref="DividaEmAberto"/> é a soma
/// dos restantes das dívidas abertas (specs/027-pagamento-parcial-estorno, R9).
/// </summary>
public sealed record CarteiraDoUsuario(
    CarteiraId CarteiraId,
    UsuarioId UsuarioId,
    decimal Saldo,
    string Moeda,
    DateTimeOffset AtualizadoEm,
    DadosContaBancaria ContaBancaria,
    decimal DividaEmAberto = 0m);

/// <summary>Lançamento do razão como o extrato o lê (specs/006-transferencias, FR-012).</summary>
public sealed record ItemRazao(
    LancamentoId LancamentoId,
    TipoLancamento Tipo,
    DirecaoLancamento Direcao,
    OrigemLancamento? Origem,
    decimal Valor,
    string? Descricao,
    DateTimeOffset CriadoEm);

public sealed record PaginaRazao(IReadOnlyList<ItemRazao> Itens, int TotalItens);

/// <summary>
/// Consultas de Contas para outros contextos (specs/019-modulo-contas, research R8; contracts/contrato-publico-contas.md):
/// leituras sem rastreamento que só tocam o schema de Contas.
/// </summary>
public interface IConsultasContas
{
    Task<CarteiraDoUsuario?> ObterCarteiraDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken);

    /// <summary>Usuário de cada carteira (comprovante e contraparte do extrato); ids inexistentes ficam de fora.</summary>
    Task<IReadOnlyDictionary<CarteiraId, UsuarioId>> ObterUsuariosDasCarteirasAsync(
        IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken);

    /// <summary>Mais recente primeiro (criado_em desc, id desc); o total respeita o filtro de direção (spec 006, FR-013).</summary>
    Task<PaginaRazao> ObterRazaoAsync(
        CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken);
}
