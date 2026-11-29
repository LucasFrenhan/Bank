using Bank.Domain.Cobrancas;
using Bank.Domain.Recebiveis;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Cartões, cobranças e pagamentos para os testes da spec 014.</summary>
internal static class CartoesDeTeste
{
    public static readonly DateTimeOffset Agora = new(2026, 11, 24, 15, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Hoje = new(2026, 11, 24);
    public static readonly NumeroCartao Numero = NumeroCartao.DePrefixo("400000123456789");

    public static Cartao Cartao(decimal limite = 5000m, UsuarioId? usuario = null) => Bank.Modulos.Cartoes.Domain.Cartao.Emitir(
        CartaoId.Novo(Agora), usuario ?? UsuarioId.Novo(Agora), Bandeira.Visa, "Lucas Silva", ValidadeCartao.DaEmissao(Hoje), 0,
        Numero.UltimosDigitos, "impressao", limite, Agora);

    public static Cobranca Cobranca(decimal valor = 299.90m, string descricao = "Café Especial", UsuarioId? lojista = null) =>
        Bank.Domain.Cobrancas.Cobranca.Emitir(lojista ?? UsuarioId.Novo(Agora), CarteiraId.Novo(Agora), ValorMonetario.Criar(valor).Valor, descricao, CodigoCobranca.Novo(), Agora);

    public static Fatura Fatura(Cartao cartao, DateOnly? dataCompra = null) =>
        Bank.Modulos.Cartoes.Domain.Fatura.Abrir(cartao.Id, CompetenciaFatura.De(dataCompra ?? Hoje), Agora);

    public static PagamentoComCartao Pagar(Cobranca cobranca, Cartao cartao, Fatura fatura, DateOnly? dataCompra = null) =>
        PagamentoComCartao.Executar(cobranca, cartao, fatura, "Cafeteria Ltda", dataCompra ?? Hoje, Guid.NewGuid(), Agora).Valor;
}

/// <summary>
/// Pagamento aprovado inteiro, como os testes da spec 014 o montavam num só passo: a parte de Cartões (limite,
/// autorização e compra, como faz <c>PagamentosCartoes</c>) e a de Cobranças (<see cref="PagamentoCobranca"/>), que
/// passaram a ser separadas pelo contrato de Cartões (specs/021-modulo-cartoes, research R7).
/// </summary>
internal sealed record PagamentoComCartao(AutorizacaoCartao Autorizacao, CompraCartao Compra, Recebivel Recebivel, CobrancaPaga Evento)
{
    public static Resultado<PagamentoComCartao> Executar(
        Cobranca cobranca, Cartao cartao, Fatura fatura, string lojistaNome, DateOnly dataCompra, Guid chaveIdempotencia, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        ArgumentNullException.ThrowIfNull(cartao);

        if (cobranca.Status != StatusCobranca.Pendente)
        {
            return Resultado.Falha<PagamentoComCartao>(ErrosCobranca.NaoPendente);
        }

        var limite = cartao.ConsumirLimite(cobranca.Valor);
        if (!limite.Sucesso)
        {
            return Resultado.Falha<PagamentoComCartao>(limite.Erros);
        }

        var referencia = ReferenciaCobranca.De(cobranca.Id.Valor);
        var autorizacao = AutorizacaoCartao.Aprovar(referencia, cobranca.Valor, cartao, chaveIdempotencia, agora);
        var compra = CompraCartao.De(autorizacao, referencia, cobranca.Descricao, cobranca.Valor, fatura, lojistaNome, dataCompra, agora);
        var decisao = new DecisaoBandeira(
            ResultadoDecisao.Aprovada, null, autorizacao.CodigoBandeira, autorizacao.UltimosDigitos, autorizacao.CodigoAutorizacao,
            cartao.Id.Valor, dataCompra, agora);
        var execucao = PagamentoCobranca.Executar(cobranca, cartao.UsuarioId, decisao, lojistaNome).Valor;

        return Resultado.Ok(new PagamentoComCartao(autorizacao, compra, execucao.Recebivel, execucao.Evento));
    }
}
