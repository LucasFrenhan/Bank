using System.Diagnostics;
using Bank.Modulos.Contas.Contratos;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>10.000 compras em 1.000 cartões em até 5 minutos (specs/014-cartao-credito-cobrancas, SC-005, SC-007). Dados por SQL de teste.</summary>
public class VolumeProcessamentoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DezMilCompras_EmAteCincoMinutos()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        await using var contexto = factory.CriarContextoCartoes();
        await contexto.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO identidade.usuarios (id, nome_completo, email, documento, tipo_conta, senha_hash, criado_em)
            SELECT uuidv7(), 'PF ' || i, 'volume' || i || '@exemplo.com.br', lpad(i::text, 11, '0'), 'PessoaFisica', 'x', now() FROM generate_series(1, 1000) i;

            INSERT INTO cartoes.cartoes (id, usuario_id, codigo_bandeira, nome_impresso, ultimos_digitos, validade_ano, validade_mes, variacao, impressao_digital, limite_total, criado_em, estado, limite_disponivel_informado, versao_limite, registrado_em, cartao_bandeira_id)
            SELECT uuidv7(), id, '001', upper(nome_completo), '0000', 2040, 1, 0, documento, 5000, now(), 'Ativo', 4990, 1, now(), gen_random_uuid() FROM identidade.usuarios WHERE email LIKE 'volume%';

            INSERT INTO cartoes.faturas (id, cartao_id, competencia, inicio, fechamento, vencimento, total, debitos)
            SELECT uuidv7(), id, '2027-03-01', '2027-02-08', '2027-03-07', '2027-03-10', 0, 0 FROM cartoes.cartoes;

            INSERT INTO cobrancas.cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, pagador_usuario_id, codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em, criado_em)
            SELECT uuidv7(), 'VVV' || translate(lpad((row_number() OVER ())::text, 5, '0'), '01', 'AB'), {0}, {1}, 1, 'Volume', 'Paga', c.usuario_id, '001', '0000', 'ABC123', '2027-03-01T12:00:00Z', '2027-03-01T12:00:00Z' FROM cartoes.cartoes c CROSS JOIN generate_series(1, 10);

            INSERT INTO cartoes.autorizacoes_cartao (id, cobranca_id, pagador_usuario_id, cartao_id, codigo_bandeira, ultimos_digitos, valor, total, resultado, codigo_autorizacao, chave_idempotencia, criado_em, autorizacao_bandeira_id)
            SELECT uuidv7(), b.id, b.pagador_usuario_id, c.id, '001', '0000', 1, 1, 'Aprovada', 'ABC123', gen_random_uuid(), b.paga_em, gen_random_uuid() FROM cobrancas.cobrancas b JOIN cartoes.cartoes c ON c.usuario_id = b.pagador_usuario_id;

            INSERT INTO cartoes.compras_cartao (id, cartao_id, cobranca_id, autorizacao_id, fatura_id, estabelecimento, descricao, valor, total, data_compra, autorizada_em)
            SELECT uuidv7(), a.cartao_id, a.cobranca_id, a.id, f.id, 'Loja', 'Volume', 1, 1, '2027-03-01', a.criado_em FROM cartoes.autorizacoes_cartao a JOIN cartoes.faturas f ON f.cartao_id = a.cartao_id;
            """, [pj.UsuarioId, pj.CarteiraId], Ct);

        factory.Relogio.Agora = Brasilia(2027, 3, 8, 0, 0, 0);
        var inicio = Stopwatch.GetTimestamp();
        var resumo = await factory.ProcessarAsync();
        var duracao = Stopwatch.GetElapsedTime(inicio);

        Assert.Equal((10_000, 1_000, 0), (resumo.ComprasLancadas, resumo.FaturasLiberadas, resumo.Falhas));
        Assert.True(duracao < TimeSpan.FromMinutes(5), $"Levou {duracao}.");
        Assert.Equal(10_000, await contexto.LancamentosFatura.CountAsync(Ct));
        Assert.True(await contexto.Faturas.AllAsync(f => f.Total == 10m && f.LiberadaEm != null, Ct));
        Assert.Equal(0, (await factory.ProcessarAsync()).ComprasLancadas);
    }
}
