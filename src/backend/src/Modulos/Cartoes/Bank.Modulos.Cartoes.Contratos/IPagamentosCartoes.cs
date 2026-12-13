using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Número, validade (MM/AA) e CVV já validados por <see cref="IPagamentosCartoes.ValidarDados"/> (specs/021-modulo-cartoes,
/// research R4). Só o módulo cria instâncias (construtor interno). Nunca é gravado nem escrito em log: o
/// <see cref="ToString"/> sai mascarado (specs/014-cartao-credito-cobrancas, FR-008; research R2).
/// </summary>
public sealed class DadosCartaoInformados
{
    internal DadosCartaoInformados(string numero, string validade, string cvv)
    {
        Numero = numero;
        Validade = validade;
        Cvv = cvv;
    }

    /// <summary>Os 16 dígitos, sem espaços.</summary>
    internal string Numero { get; }

    /// <summary>Validade no formato MM/AA.</summary>
    internal string Validade { get; }

    internal string Cvv { get; }

    public override string ToString() => "**** **** **** ****, **/**, ***";
}

/// <summary>Pedido de autorização de um pagamento com o cartão (specs/021-modulo-cartoes, FR-006; research R5).</summary>
/// <param name="Valor">Valor da cobrança, sem juros.</param>
/// <param name="Estabelecimento">Nome do lojista no momento da compra.</param>
/// <param name="Parcelas">Já validada por <see cref="IPagamentosCartoes.ValidarParcelas"/> (specs/026-parcelamento-compras, R7).</param>
public sealed record PedidoAutorizacao(
    UsuarioId PagadorUsuarioId,
    DadosCartaoInformados Dados,
    ReferenciaCobranca Cobranca,
    decimal Valor,
    string Descricao,
    string Estabelecimento,
    Guid ChaveIdempotencia,
    int Parcelas = 1);

/// <summary>
/// Pedido de autorização com o cartão do próprio titular, sem dados digitados: aprovação da cobrança direcionada
/// (specs/028-notificacoes-clientes, R7; contrato 1.3.0). Igual a <see cref="PedidoAutorizacao"/>, sem os dados do cartão.
/// </summary>
public sealed record PedidoAutorizacaoTitular(
    UsuarioId PagadorUsuarioId,
    ReferenciaCobranca Cobranca,
    decimal Valor,
    string Descricao,
    string Estabelecimento,
    Guid ChaveIdempotencia,
    int Parcelas = 1);

/// <summary>Decisão da bandeira sobre um pedido de autorização (specs/021-modulo-cartoes, research R5).</summary>
/// <param name="Motivo">Só na recusa.</param>
/// <param name="CodigoBandeira">Nulo se o número não for de bandeira conhecida.</param>
/// <param name="CodigoAutorizacao">Só na aprovação.</param>
/// <param name="CartaoId">Só na aprovação; usado apenas no log de cobrança paga (research R7).</param>
/// <param name="DataCompra">Dia do ciclo da compra (pode ser o 1º dia do ciclo seguinte).</param>
/// <param name="Em">Instante da decisão, lido com o cartão bloqueado.</param>
/// <param name="Parcelas">Quantidade pedida, aprovada ou recusada (specs/026-parcelamento-compras).</param>
/// <param name="Total">Total com juros enviado à bandeira; igual ao valor da cobrança até 12x.</param>
public sealed record DecisaoBandeira(
    ResultadoDecisao Resultado,
    MotivoRecusa? Motivo,
    string? CodigoBandeira,
    string UltimosDigitos,
    string? CodigoAutorizacao,
    Guid? CartaoId,
    DateOnly DataCompra,
    DateTimeOffset Em,
    int Parcelas,
    decimal Total);

/// <summary>Pagamento aprovado do pagador com uma chave de idempotência (specs/021-modulo-cartoes, FR-009; research R6).</summary>
/// <param name="DadosConferem">Os dados informados são do cartão do pagador.</param>
/// <param name="Parcelas">Quantidade aprovada: outra quantidade com a mesma chave é divergência (specs/026-parcelamento-compras, R7).</param>
/// <param name="Total">Total com juros no cartão.</param>
public sealed record PagamentoAprovadoCartao(
    ReferenciaCobranca Cobranca,
    decimal Valor,
    string CodigoBandeira,
    string UltimosDigitos,
    string CodigoAutorizacao,
    string Estabelecimento,
    DateTimeOffset Em,
    bool DadosConferem,
    int Parcelas,
    decimal Total);

/// <summary>
/// Pagamento com o cartão, usado pelo pagamento de cobrança (specs/021-modulo-cartoes, FR-006, FR-007, FR-009, FR-015;
/// contracts/contrato-publico-cartoes.md). Quem chama bloqueia a própria entidade antes de
/// <see cref="AutorizarAsync"/>, que bloqueia o cartão (FR-011).
/// </summary>
public interface IPagamentosCartoes
{
    /// <summary>
    /// Titular, número, validade, cartão vencido (dia de Brasília) e CVV, acumulando os erros nessa ordem, com os campos
    /// nomeTitularCartao, numeroCartao, validade e cvv (FR-007).
    /// </summary>
    Resultado<DadosCartaoInformados> ValidarDados(string? nomeTitular, string? numero, string? validade, string? cvv);

    /// <summary>
    /// Quantidade de parcelas válida para o valor (1 se nula), ou erro de validação no campo <c>parcelas</c>: de 1 a 24 e
    /// nenhuma parcela abaixo de R$ 30,00 (specs/026-parcelamento-compras, FR-002, FR-005). Não consulta a bandeira.
    /// </summary>
    Resultado<int> ValidarParcelas(decimal valor, int? parcelas);

    /// <summary>
    /// Pagamento aprovado do pagador com a chave, se houver, e se os dados informados conferem. Leitura sem
    /// rastreamento, sem transação (FR-009).
    /// </summary>
    Task<PagamentoAprovadoCartao?> ObterAprovadoPorChaveAsync(
        UsuarioId pagador, Guid chaveIdempotencia, DadosCartaoInformados dados, CancellationToken cancellationToken);

    /// <summary>
    /// Confere os dados, recusa localmente o cartão pendente de registro, bloqueia o cartão e consulta a bandeira externa
    /// (contrato público 1.2.0, specs/025-bandeira-externa e specs/026-parcelamento-compras): a chamada pode esperar até o orçamento do cliente HTTP (4,5 s
    /// por padrão; zero com o circuito aberto) e nunca lança exceção por falha da bandeira, que vira recusa
    /// <see cref="MotivoRecusa.ServicoPagamentoIndisponivel"/>. O código de autorização vem da bandeira, que recebe o
    /// total com juros e a quantidade de parcelas. Acrescenta à unidade de trabalho de quem chama a autorização aprovada,
    /// a compra, uma parcela lançada na fatura de cada competência e o evento <c>cartoes.compra-registrada</c> (valor =
    /// total), ou a autorização recusada. Com <see cref="PedidoAutorizacao.Parcelas"/> inválida para o valor, lança
    /// <see cref="ArgumentException"/>. Emite bank.cobrancas.autorizacoes. Nada é gravado antes da confirmação da unidade de
    /// trabalho; um pagamento aprovado repetido aparece na confirmação como duplicidade reconhecida por
    /// <see cref="RestricoesCartoes.EhPagamentoDuplicado"/>. Sem unidade de trabalho iniciada, lança
    /// <see cref="InvalidOperationException"/> (FR-006).
    /// </summary>
    Task<DecisaoBandeira> AutorizarAsync(PedidoAutorizacao pedido, CancellationToken cancellationToken);

    /// <summary>
    /// Pagamento aprovado do titular com a chave, se houver; <see cref="PagamentoAprovadoCartao.DadosConferem"/> é sempre
    /// verdadeiro. Leitura sem rastreamento, sem transação (contrato 1.3.0; specs/028-notificacoes-clientes, R7).
    /// </summary>
    Task<PagamentoAprovadoCartao?> ObterAprovadoDoTitularPorChaveAsync(UsuarioId pagador, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// <summary>
    /// Como <see cref="AutorizarAsync"/>, mas com o cartão do próprio titular (contrato 1.3.0; specs/028-notificacoes-clientes,
    /// R7): sem cartão → recusa local <see cref="MotivoRecusa.SemCartao"/>; pendente de registro →
    /// <see cref="MotivoRecusa.CartaoPendenteRegistro"/>; vencido no dia de Brasília → <see cref="MotivoRecusa.CartaoVencido"/>.
    /// Recupera número e validade no módulo e segue o mesmo caminho de <see cref="AutorizarAsync"/> (bloqueio do cartão,
    /// bandeira, compra, parcelas, <c>cartoes.compra-registrada</c>). As recusas sem cartão e de cartão vencido não gravam
    /// autorização (não passam pela bandeira) e vêm com <see cref="DecisaoBandeira.UltimosDigitos"/> do cartão, ou vazio
    /// sem cartão. Exige unidade de trabalho iniciada por quem chama.
    /// </summary>
    Task<DecisaoBandeira> AutorizarComCartaoDoTitularAsync(PedidoAutorizacaoTitular pedido, CancellationToken cancellationToken);
}
