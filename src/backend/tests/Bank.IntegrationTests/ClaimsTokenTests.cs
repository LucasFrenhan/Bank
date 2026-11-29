using Microsoft.IdentityModel.JsonWebTokens;

namespace Bank.IntegrationTests;

/// <summary>
/// O token emitido pelo módulo Identidade tem as mesmas claims, nomes e valores de antes da extração
/// (specs/018-modulo-identidade, FR-007, SC-002; contracts/usuarios-carteiras-api.md e specs/016-sessao-refresh-token).
/// A carteira vem da porta implementada pelo núcleo antigo (research R5).
/// </summary>
public class ClaimsTokenTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static readonly string[] ChavesEsperadas = ["aud", "carteira_id", "email", "exp", "iat", "iss", "jti", "nbf", "sid", "sub", "tipo_conta"];

    [Fact]
    public async Task LoginERenovacao_EmitemAsMesmasClaimsComOsValoresDoCadastro()
    {
        using var client = factory.CreateClient();
        var email = Dados.Email();
        var cadastro = await ApiBank.RegistrarAsync(client, Dados.CadastroPf(email));

        var login = await ApiSessao.EntrarAsync(client, email);
        var renovacao = await ApiSessao.RenovarComSucessoAsync(client, login.Cookie.Valor);

        foreach (var token in new[] { new JsonWebToken(login.Token), new JsonWebToken(renovacao.Token) })
        {
            Assert.Equal(ChavesEsperadas, token.Claims.Select(c => c.Type).Distinct().Order(StringComparer.Ordinal));
            Assert.Equal(cadastro.GetProperty("usuarioId").GetGuid().ToString(), token.Subject);
            Assert.Equal(cadastro.GetProperty("carteiraId").GetGuid().ToString(), token.GetClaim("carteira_id").Value);
            Assert.Equal(email, token.GetClaim("email").Value);
            Assert.Equal("PessoaFisica", token.GetClaim("tipo_conta").Value);
        }
    }
}
