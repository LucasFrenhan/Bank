using Bank.SharedKernel;

namespace Bank.Modulos.Transferencias.Domain;

/// <summary>Descrição opcional da transferência: espaços removidos, vazia → nula, até 200 caracteres.</summary>
internal static class DescricaoTransferencia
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
