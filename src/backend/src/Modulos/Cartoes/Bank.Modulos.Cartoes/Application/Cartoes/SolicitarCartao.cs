using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <param name="Limite">Limite escolhido; nulo = <see cref="CartoesOptions.LimitePadrao"/> (specs/025-bandeira-externa, FR-012).</param>
internal sealed record SolicitarCartaoComando(UsuarioId UsuarioId, string? Bandeira, decimal? Limite = null);

/// <summary>Cartão e o total das compras ainda não lançadas em fatura (FR-007).</summary>
internal sealed record MeuCartao(Cartao Cartao, Bandeira Bandeira, decimal ComprasALancar);

/// <summary>
/// Emite o cartão da PF com a bandeira e o limite escolhidos (specs/014-cartao-credito-cobrancas, US1; FR-002 a FR-005;
/// specs/025-bandeira-externa, R6, FR-012 a FR-014). O cartão é gravado pendente; o registro na bandeira é tentado na
/// hora, fora da transação, e o cartão ativado numa segunda transação curta. Se a bandeira não confirmar, o cartão
/// volta pendente e a rotina do Worker o registra depois. O número derivado que já existir muda de variação (R1).
/// </summary>
internal sealed partial class SolicitarCartao(
    ICartaoRepositorio cartoes,
    IConsultasIdentidade usuarios,
    IDadosCartao dadosCartao,
    IUnidadeDeCartoes unidade,
    RegistroNaBandeira registro,
    IOptionsMonitor<CartoesOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCartoes metricas,
    ILogger<SolicitarCartao> logger)
{
    public const string CampoBandeira = "bandeira";
    public const string CampoLimite = "limite";

    public async Task<Resultado<MeuCartao>> ExecutarAsync(SolicitarCartaoComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var configuracao = opcoes.CurrentValue;
        List<Erro> erros = [];
        var bandeira = Bandeira.DeCodigo(comando.Bandeira);
        if (bandeira is null)
        {
            erros.Add(Erro.Validacao(CampoBandeira, "Escolha a bandeira: 001 (Visa) ou 002 (Mastercard)."));
        }

        var limite = comando.Limite ?? configuracao.LimitePadrao;
        if (limite < configuracao.LimiteMinimo || limite > configuracao.LimiteMaximo || !Dinheiro.TemAteDuasCasas(limite))
        {
            erros.Add(Erro.Validacao(
                CampoLimite,
                $"Escolha um limite entre {configuracao.LimiteMinimo:N2} e {configuracao.LimiteMaximo:N2}, com no máximo 2 casas decimais."));
        }

        if (erros.Count > 0)
        {
            return Resultado.Falha<MeuCartao>(erros);
        }

        if (await cartoes.ObterDoUsuarioAsync(comando.UsuarioId, cancellationToken) is not null)
        {
            return Resultado.Falha<MeuCartao>(ErrosCartao.JaExistente);
        }

        var titular = await usuarios.ObterTitularAsync(comando.UsuarioId, cancellationToken);
        if (titular is null)
        {
            return Resultado.Falha<MeuCartao>(ErrosIdentidade.UsuarioNaoEncontrado);
        }

        var emitido = await EmitirPendenteAsync(comando.UsuarioId, bandeira!, titular.NomeCompleto, limite, cancellationToken);
        if (!emitido.Sucesso)
        {
            return emitido;
        }

        // Fora da transação: o cartão já existe pendente, e a bandeira pode demorar ou falhar (R6).
        var (cartao, _) = await registro.RegistrarAsync(emitido.Valor.Cartao, cancellationToken);
        return Resultado.Ok(emitido.Valor with { Cartao = cartao ?? emitido.Valor.Cartao });
    }

    private async Task<Resultado<MeuCartao>> EmitirPendenteAsync(
        UsuarioId usuarioId, Bandeira bandeira, string nomeTitular, decimal limite, CancellationToken cancellationToken)
    {
        var agora = relogio.AgoraEmMicrossegundos();
        var validade = ValidadeCartao.DaEmissao(calendario.Hoje(agora).Data);
        var id = CartaoId.Novo(agora);

        for (var variacao = 0; variacao <= Cartao.MaximoVariacao; variacao++)
        {
            var dados = dadosCartao.Derivar(id, bandeira, variacao, validade);
            var cartao = Cartao.Emitir(
                id, usuarioId, bandeira, nomeTitular, validade, variacao, dados.Numero.UltimosDigitos, dados.ImpressaoDigital, limite, agora);

            await unidade.IniciarAsync(cancellationToken);
            cartoes.Adicionar(cartao);
            switch (await ConfirmarAsync(cancellationToken))
            {
                case ResultadoGravacaoCartoes.Ok:
                    metricas.RegistrarEmitido(bandeira.Codigo);
                    LogEmitido(logger, cartao.Id.Valor, bandeira.Codigo);
                    return Resultado.Ok(new MeuCartao(cartao, bandeira, 0.00m));
                case ResultadoGravacaoCartoes.CartaoDoUsuarioDuplicado:
                    return Resultado.Falha<MeuCartao>(ErrosCartao.JaExistente);
                default:
                    continue; // número já usado: próxima variação
            }
        }

        throw new InvalidOperationException("Não foi possível gerar um número de cartão inédito.");
    }

    private async Task<ResultadoGravacaoCartoes> ConfirmarAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await unidade.ConfirmarAsync(cancellationToken);
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cartão {CartaoId} emitido com a bandeira {Bandeira}, pendente de registro")]
    private static partial void LogEmitido(ILogger logger, Guid cartaoId, string bandeira);
}
