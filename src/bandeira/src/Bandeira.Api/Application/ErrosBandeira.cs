using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application;

/// <summary>Erros do contrato v1 (contracts/bandeira-api.md); o código é estável.</summary>
internal static class ErrosBandeira
{
    public static readonly Erro IdempotenciaDivergente = new(
        TipoErro.RegraDeNegocio, "idempotencia-divergente", "Chave de idempotência já usada",
        "A Idempotency-Key já foi usada com outro corpo.");

    public static readonly Erro NumeroJaRegistrado = new(
        TipoErro.Conflito, "numero-ja-registrado", "Número já registrado",
        "Este número de cartão já está registrado com outra chave.");

    public static readonly Erro CartaoNaoEncontrado = new(
        TipoErro.NaoEncontrado, "cartao-nao-encontrado", "Cartão não encontrado",
        "Nenhum cartão do emissor com este id.");

    public static readonly Erro AutorizacaoNaoEncontrada = new(
        TipoErro.NaoEncontrado, "autorizacao-nao-encontrada", "Autorização não encontrada",
        "Nenhuma autorização do emissor com este id.");

    public static readonly Erro AutorizacaoRecusada = new(
        TipoErro.RegraDeNegocio, "autorizacao-recusada", "Autorização recusada",
        "Uma autorização recusada não pode ser confirmada.");

    public static readonly Erro LiberacaoAcimaDoUtilizado = new(
        TipoErro.RegraDeNegocio, "liberacao-acima-do-utilizado", "Liberação acima do utilizado",
        "O valor do pagamento passa do limite utilizado do cartão.");
}
