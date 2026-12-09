using System.Globalization;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <summary>Uma opção, com a marca de acima do disponível (informativa: continua válida no pagamento).</summary>
internal sealed record OpcaoParcelamento(PlanoParcelamento Plano, bool AcimaDoLimiteDisponivel);

/// <param name="LimiteDisponivel">Cópia guardada da bandeira; nula se o cartão ainda não a recebeu.</param>
internal sealed record OpcoesDoCartao(decimal Valor, decimal? LimiteDisponivel, IReadOnlyList<OpcaoParcelamento> Opcoes);

/// <summary>
/// Opções de parcelamento do cartão do usuário para um valor (specs/026-parcelamento-compras, FR-007, FR-007a; research
/// R9): as mesmas de <see cref="OpcoesParcelamento"/>, que o pagamento usa (SC-003). Só lê o cartão.
/// </summary>
internal sealed class ConsultarOpcoesParcelamento(ICartaoRepositorio cartoes)
{
    public const string CampoValor = "valor";

    public async Task<Resultado<OpcoesDoCartao>> ExecutarAsync(UsuarioId usuarioId, string? valor, CancellationToken cancellationToken)
    {
        var lido = LerValor(valor);
        if (!lido.Sucesso)
        {
            return Resultado.Falha<OpcoesDoCartao>(lido.Erros);
        }

        var cartao = await cartoes.ObterDoUsuarioAsync(usuarioId, cancellationToken);
        if (cartao is null)
        {
            return Resultado.Falha<OpcoesDoCartao>(ErrosCartao.NaoEncontrado);
        }

        decimal? disponivel = cartao.VersaoLimite > 0 ? cartao.LimiteDisponivelInformado : null;
        return Resultado.Ok(new OpcoesDoCartao(
            lido.Valor,
            disponivel,
            [.. OpcoesParcelamento.Para(lido.Valor).Select(p => new OpcaoParcelamento(p, p.Total > disponivel))]));
    }

    private static Resultado<decimal> LerValor(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return Resultado.Falha<decimal>(Erro.Validacao(CampoValor, "Informe o valor."));
        }

        return decimal.TryParse(texto, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor)
            && valor > 0 && Dinheiro.TemAteDuasCasas(valor) && valor <= 999_999_999_999_999.99m
            ? Resultado.Ok(Dinheiro.NormalizarEscala(valor))
            : Resultado.Falha<decimal>(Erro.Validacao(CampoValor, "Informe um valor maior que zero, com até 2 casas decimais."));
    }
}
