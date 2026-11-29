using Bank.Domain.Carteiras;
using Bank.Domain.Transferencias;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Bank.IntegrationTests;

/// <summary>
/// Abertura das carteiras anteriores ao razão ao iniciar a aplicação (spec 006, FR-016; research
/// R5): idempotente e só com a flag ligada.
/// </summary>
public class AberturaNaInicializacaoTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CarteiraSemAbertura_RecebeAoReiniciar_SemDuplicar_ESoComAFlag()
    {
        // Carteira gravada sem o lançamento, como as criadas pela spec 003.
        // Usuário em Identidade e carteira no núcleo antigo, cada um no seu contexto (specs/018-modulo-identidade, R12).
        Carteira legado;
        var criadoEm = DateTimeOffset.UtcNow;
        await using (var identidade = factory.CriarContextoIdentidade())
        await using (var contexto = factory.CriarContexto())
        {
            var usuario = Usuario.Criar(
                "Conta Antiga",
                Email.Criar(Dados.Email()).Valor,
                Documento.Criar(Dados.Cpf(), TipoConta.PessoaFisica).Valor,
                "hash",
                criadoEm);
            identidade.Usuarios.Add(usuario);
            await identidade.SaveChangesAsync(Ct);

            legado = Carteira.Criar(usuario.Id, await ContasDeTeste.ProximaCorrenteAsync(contexto, Ct), 10m, criadoEm);
            contexto.Carteiras.Add(legado);
            await contexto.SaveChangesAsync(Ct);
        }

        await ReiniciarAsync(flag: false);
        Assert.Equal(0, await AberturasAsync(legado.Id));

        await ReiniciarAsync(flag: true);
        await ReiniciarAsync(flag: true);

        await using var verificacao = factory.CriarContexto();
        var abertura = await verificacao.Lancamentos.SingleAsync(l => l.CarteiraId == legado.Id, Ct);
        Assert.Equal((TipoLancamento.Abertura, DirecaoLancamento.Entrada, 10m, Lancamento.DescricaoAbertura),
            (abertura.Tipo, abertura.Direcao, abertura.Valor, abertura.Descricao));

        // A data é a do cadastro do titular, lida pelo contrato de Identidade (antes, por join com usuarios; R12).
        await using var leituraIdentidade = factory.CriarContextoIdentidade();
        var cadastradoEm = await leituraIdentidade.Usuarios.Where(u => u.Id == legado.UsuarioId).Select(u => u.CriadoEm).SingleAsync(Ct);
        Assert.Equal(cadastradoEm, abertura.CriadoEm);
    }

    private async Task ReiniciarAsync(bool flag)
    {
        await using var reiniciada = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
            new Dictionary<string, string?> { ["Persistencia:CriarLancamentosDeAberturaNaInicializacao"] = flag ? "true" : "false" })));
        _ = reiniciada.Server;
    }

    private async Task<int> AberturasAsync(CarteiraId carteiraId)
    {
        await using var contexto = factory.CriarContexto();
        return await contexto.Lancamentos.CountAsync(l => l.CarteiraId == carteiraId && l.Tipo == TipoLancamento.Abertura, Ct);
    }
}
