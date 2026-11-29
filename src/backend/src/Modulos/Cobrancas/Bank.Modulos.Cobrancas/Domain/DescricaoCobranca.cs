using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>
/// Normalização da descrição da cobrança: espaços removidos, vazia → nula, até 200 caracteres. Regra própria de
/// Cobranças, com o mesmo campo e a mesma mensagem de antes (specs/020-modulo-transferencias, FR-017; research R3). A
/// obrigatoriedade fica em <see cref="Cobranca.ValidarDescricao"/>.
/// </summary>
internal static class DescricaoCobranca
{
    public const string Campo = "descricao";
    public const int TamanhoMaximo = 200;

    public static Resultado<string?> Normalizar(string? descricao)
    {
        var normalizada = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim();

        return normalizada is { Length: > TamanhoMaximo }
            ? Resultado.Falha<string?>(Erro.Validacao(Campo, $"A descrição deve ter no máximo {TamanhoMaximo} caracteres."))
            : Resultado.Ok(normalizada);
    }
}
