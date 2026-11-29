using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Web;

namespace Bank.Api.ErrorHandling;

/// <summary>
/// Tradução de falhas em <c>ProblemDetails</c> nos endpoints do host (constituição, Princípio III; research R6;
/// contracts/usuarios-carteiras-api.md). A lógica é a comum de <see cref="ResultadoHttp"/>
/// (specs/018-modulo-identidade, research R10); aqui ficam os títulos dos códigos do núcleo antigo, somados aos que
/// Identidade publica no contrato.
/// </summary>
public static class ResultadoHttpExtensions
{
    public const string PrefixoTipo = ResultadoHttp.PrefixoTipo;

    private static readonly TitulosProblema TitulosNucleo = new(new Dictionary<string, string>
    {
        ["carteira-nao-encontrada"] = "Carteira não encontrada",
        ["destinatario-nao-encontrado"] = "Destinatário não encontrado",
        ["autotransferencia"] = "Transferência para a própria conta",
        ["saldo-insuficiente"] = "Saldo insuficiente",
        ["idempotencia-divergente"] = "Chave de idempotência já usada com outros dados",
        ["limite-excedido"] = "Limite de transferência excedido",

        // Cartão de crédito (specs/014-cartao-credito-cobrancas, FR-036)
        ["cartao-ja-existente"] = "Cartão já existente",
        ["cartao-nao-encontrado"] = "Cartão não encontrado",
        ["cartao-nao-autorizado"] = "Cartão não autorizado",
        ["cartao-bloqueado-fatura-vencida"] = "Cartão bloqueado por fatura vencida",
        ["limite-cartao-insuficiente"] = "Limite do cartão insuficiente",
        ["cobranca-nao-encontrada"] = "Cobrança não encontrada",
        ["cobranca-nao-pendente"] = "Cobrança já paga ou cancelada",
        ["fatura-nao-encontrada"] = "Fatura não encontrada",
        ["fatura-nao-disponivel"] = "Fatura não disponível para pagamento",
        ["recebivel-nao-encontrado"] = "Recebível não encontrado",
        ["recebivel-nao-antecipavel"] = "Recebível não pode ser antecipado",
    });

    private static readonly TitulosProblema Titulos = TitulosNucleo.Combinar(ErrosIdentidade.Titulos);

    public static string Tipo(string codigo) => ResultadoHttp.Tipo(codigo);

    /// <summary>Converte os erros de uma falha na resposta HTTP correspondente.</summary>
    public static IResult ParaProblema(this Resultado resultado) => resultado.ParaProblema(Titulos);
}
