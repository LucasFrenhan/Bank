using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Application.Caixa;

/// <summary>Erros da caixa de notificações (specs/028-notificacoes-clientes, contracts/bank-api.md §3).</summary>
internal static class ErrosNotificacoes
{
    public const string CodigoNaoEncontrada = "notificacao-nao-encontrada";

    /// <summary>Inexistente, de outro usuário ou fora da retenção: mesma resposta (FR-020).</summary>
    public static readonly Erro NaoEncontrada = new(CodigoNaoEncontrada, "Notificação não encontrada.", TipoErro.NaoEncontrado);

    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        [CodigoNaoEncontrada] = "Notificação não encontrada",
    });
}
