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

    // specs/027-pagamento-parcial-estorno (contracts/bandeira-api.md).
    public static readonly Erro AutorizacaoNaoConfirmada = new(
        TipoErro.RegraDeNegocio, "autorizacao-nao-confirmada", "Autorização não confirmada",
        "Só uma compra aprovada e confirmada pode ser estornada.");

    public static readonly Erro EstornoNaoEncontrado = new(
        TipoErro.NaoEncontrado, "estorno-nao-encontrado", "Estorno não encontrado",
        "Nenhum estorno com este id.");

    public static readonly Erro EstornoJaDecidido = new(
        TipoErro.Conflito, "estorno-ja-decidido", "Estorno já decidido",
        "O estorno já foi decidido de outra forma; a decisão não muda.");

    public static readonly Erro AvisoNaoEncontrado = new(
        TipoErro.NaoEncontrado, "aviso-nao-encontrado", "Aviso não encontrado",
        "Nenhum aviso de estorno do emissor com este id.");
}
