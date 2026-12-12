using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Erros das transições do estorno (specs/027-pagamento-parcial-estorno, data-model §1).</summary>
internal static class ErrosEstorno
{
    public static readonly Erro JaDecidido =
        new("estorno-ja-decidido", "O estorno já foi decidido.", TipoErro.Conflito);

    public static readonly Erro OutroIdNaBandeira =
        new("estorno-outro-id-na-bandeira", "O estorno já tem outro identificador na bandeira.", TipoErro.Conflito);
}
