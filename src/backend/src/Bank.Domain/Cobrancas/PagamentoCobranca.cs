using Bank.Domain.Recebiveis;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Domain.Cobrancas;

/// <summary>
/// Fato publicado após cada cobrança paga (evento <c>cobranca.paga</c> v1; specs/014-cartao-credito-cobrancas,
/// FR-021; contracts/evento-cobranca-paga.md).
/// </summary>
public sealed record CobrancaPaga(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    UsuarioId PagadorUsuarioId,
    decimal Valor,
    string UltimosDigitosCartao,
    DateTimeOffset OcorridoEm,
    string LojistaNome)
{
    public const string Tipo = "cobranca.paga";
    public const int Versao = 1;
}

/// <summary>
/// O que um pagamento aprovado grava do lado de Cobranças (FR-018): o recebível e o evento. Autorização, compra e limite
/// são de Cartões, na mesma transação (specs/021-modulo-cartoes, research R7).
/// </summary>
public sealed record ExecucaoPagamento(Recebivel Recebivel, CobrancaPaga Evento);

/// <summary>
/// Efeitos de uma aprovação da bandeira em Cobranças (FR-018; specs/021-modulo-cartoes, research R7): cobrança paga,
/// recebível do lojista e evento, no instante e no dia de compra da decisão. Nenhum saldo muda. A cobrança chega
/// bloqueada.
/// </summary>
public static class PagamentoCobranca
{
    public static Resultado<ExecucaoPagamento> Executar(Cobranca cobranca, UsuarioId pagador, DecisaoBandeira aprovada, string lojistaNome)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        ArgumentNullException.ThrowIfNull(aprovada);

        if (cobranca.Status != StatusCobranca.Pendente)
        {
            return Resultado.Falha<ExecucaoPagamento>(ErrosCobranca.NaoPendente);
        }

        cobranca.MarcarPaga(pagador, aprovada);

        return Resultado.Ok(new ExecucaoPagamento(
            Recebivel.Criar(cobranca, aprovada.DataCompra, aprovada.Em),
            new CobrancaPaga(
                EventoId.Novo(aprovada.Em), cobranca.Id, cobranca.LojistaUsuarioId, pagador, cobranca.Valor,
                aprovada.UltimosDigitos, aprovada.Em, lojistaNome)));
    }
}
