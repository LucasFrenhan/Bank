using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

internal sealed record EmitirCobrancaComando(UsuarioId LojistaUsuarioId, decimal? Valor, string? Descricao);

/// <summary>
/// Emite uma cobrança na carteira do lojista (specs/014-cartao-credito-cobrancas, US2; FR-009). O código sorteado que já
/// existir é trocado (specs/015-frontend-cartao-credito, research R1).
/// </summary>
internal sealed partial class EmitirCobranca(
    ICobrancaRepositorio cobrancas,
    ICobrancaConsultas consultas,
    IConsultasCartoes catalogo,
    InformacoesEstorno informacoes,
    IConsultasContas carteiras,
    IUnidadeDeCobrancas unidade,
    TimeProvider relogio,
    MetricasCobrancas metricas,
    ILogger<EmitirCobranca> logger)
{
    public const int MaximoTentativas = 5;

    public async Task<Resultado<DetalheCobranca>> ExecutarAsync(EmitirCobrancaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var valor = ValorMonetario.Criar(comando.Valor);
        var descricao = Cobranca.ValidarDescricao(comando.Descricao);
        if (!valor.Sucesso || !descricao.Sucesso)
        {
            return Resultado.Falha<DetalheCobranca>([.. valor.Erros, .. descricao.Erros]);
        }

        var carteira = await carteiras.ObterCarteiraDoUsuarioAsync(comando.LojistaUsuarioId, cancellationToken);
        if (carteira is null)
        {
            return Resultado.Falha<DetalheCobranca>(ErrosIdentidade.UsuarioNaoEncontrado);
        }

        for (var tentativa = 1; tentativa <= MaximoTentativas; tentativa++)
        {
            var cobranca = Cobranca.Emitir(
                comando.LojistaUsuarioId, carteira.CarteiraId, valor.Valor, descricao.Valor, CodigoCobranca.Novo(), relogio.AgoraEmMicrossegundos());
            if (!await GravarAsync(cobranca, cancellationToken))
            {
                continue;
            }

            metricas.RegistrarCobrancaEmitida();
            LogEmitida(logger, cobranca.Id.Valor, comando.LojistaUsuarioId.Valor, cobranca.Valor);

            var dados = await consultas.ObterAsync(cobranca.Id, cancellationToken)
                ?? throw new InvalidOperationException("A cobrança emitida não foi encontrada.");
            return Resultado.Ok(await informacoes.CompletarAsync(comando.LojistaUsuarioId, DetalheCobranca.Para(comando.LojistaUsuarioId, dados, catalogo), cancellationToken));
        }

        throw new InvalidOperationException("Não foi possível gerar um código de cobrança inédito.");
    }

    /// <summary>Falso se o código sorteado já existe.</summary>
    private async Task<bool> GravarAsync(Cobranca cobranca, CancellationToken cancellationToken)
    {
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            cobrancas.Adicionar(cobranca);
            return await unidade.ConfirmarAsync(cancellationToken) != ResultadoGravacao.CodigoDeCobrancaDuplicado;
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cobrança {CobrancaId} emitida pelo lojista {LojistaUsuarioId}: valor {Valor}")]
    private static partial void LogEmitida(ILogger logger, Guid cobrancaId, Guid lojistaUsuarioId, decimal valor);
}
