namespace Bank.SharedKernel;

/// <summary>
/// Valor monetário positivo informado pelo cliente (spec 006, FR-004): ≥ R$ 0,01, no máximo 2 casas decimais (sem
/// arredondar) e dentro de <c>numeric(18,2)</c>. Regra de dinheiro usada por Transferências e Cobranças
/// (specs/020-modulo-transferencias, FR-017; research R3).
/// </summary>
public sealed record ValorMonetario
{
    public const string Campo = "valor";
    public const decimal Minimo = 0.01m;
    public const decimal Maximo = 9_999_999_999_999_999.99m;

    private ValorMonetario(decimal valor)
    {
        Valor = valor;
    }

    public decimal Valor { get; }

    public static Resultado<ValorMonetario> Criar(decimal? valor)
    {
        if (valor is null)
        {
            return Resultado.Falha<ValorMonetario>(Erro.Validacao(Campo, "Informe o valor."));
        }

        if (valor < Minimo)
        {
            return Resultado.Falha<ValorMonetario>(Erro.Validacao(Campo, "O valor deve ser de pelo menos R$ 0,01."));
        }

        if (!Dinheiro.TemAteDuasCasas(valor.Value))
        {
            return Resultado.Falha<ValorMonetario>(Erro.Validacao(Campo, "O valor deve ter no máximo 2 casas decimais."));
        }

        return valor > Maximo
            ? Resultado.Falha<ValorMonetario>(Erro.Validacao(Campo, "O valor excede o máximo permitido."))
            : Resultado.Ok(new ValorMonetario(Dinheiro.NormalizarEscala(valor.Value)));
    }
}
