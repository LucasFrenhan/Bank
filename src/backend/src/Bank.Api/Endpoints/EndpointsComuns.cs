namespace Bank.Api.Endpoints;

/// <summary>Código e nome da bandeira (specs/014-cartao-credito-cobrancas).</summary>
public sealed record BandeiraResposta(string Codigo, string Nome)
{
    public static BandeiraResposta De(Domain.Cartoes.Bandeira bandeira)
    {
        ArgumentNullException.ThrowIfNull(bandeira);
        return new BandeiraResposta(bandeira.Codigo, bandeira.Nome);
    }
}
