using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

/// <param name="DestinatarioDocumento">CPF da PF da cobrança direcionada; ausente, a cobrança é por link (specs/028-notificacoes-clientes).</param>
/// <param name="PrazoDias">Prazo da direcionada, em dias corridos; ausente, 7 (specs/030-cobrancas-recebidas, R10).</param>
internal sealed record EmitirCobrancaComando(
    UsuarioId LojistaUsuarioId, decimal? Valor, string? Descricao, string? DestinatarioDocumento = null, int? PrazoDias = null);

/// <summary>
/// Emite uma cobrança na carteira do lojista (specs/014-cartao-credito-cobrancas, US2; FR-009). O código sorteado que já
/// existir é trocado (specs/015-frontend-cartao-credito, research R1). Com <see cref="EmitirCobrancaComando.DestinatarioDocumento"/>,
/// a cobrança é direcionada a uma PF com cartão ativo, e os erros desse campo somam-se aos outros
/// (specs/028-notificacoes-clientes, FR-025, FR-026; research R5). Toda emissão grava <c>cobranca.emitida</c> (R8). A
/// direcionada tem prazo, contado do dia da emissão em Brasília (specs/030-cobrancas-recebidas, FR-001, FR-002).
/// </summary>
internal sealed partial class EmitirCobranca(
    ICobrancaRepositorio cobrancas,
    ICobrancaConsultas consultas,
    IConsultasCartoes catalogo,
    InformacoesEstorno informacoes,
    IConsultasContas carteiras,
    IConsultasIdentidade identidade,
    IUnidadeDeCobrancas unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCobrancas metricas,
    ILogger<EmitirCobranca> logger)
{
    public const int MaximoTentativas = 5;

    public const string CampoDestinatario = "destinatarioDocumento";

    public async Task<Resultado<DetalheCobranca>> ExecutarAsync(EmitirCobrancaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var valor = ValorMonetario.Criar(comando.Valor);
        var descricao = Cobranca.ValidarDescricao(comando.Descricao);
        var destinatario = await ValidarDestinatarioAsync(comando.DestinatarioDocumento, cancellationToken);
        var prazo = ValidarPrazo(comando);
        if (!valor.Sucesso || !descricao.Sucesso || !destinatario.Sucesso || !prazo.Sucesso)
        {
            return Resultado.Falha<DetalheCobranca>([.. valor.Erros, .. descricao.Erros, .. destinatario.Erros, .. prazo.Erros]);
        }

        var carteira = await carteiras.ObterCarteiraDoUsuarioAsync(comando.LojistaUsuarioId, cancellationToken);
        var lojista = await identidade.ObterTitularAsync(comando.LojistaUsuarioId, cancellationToken);
        if (carteira is null || lojista is null)
        {
            return Resultado.Falha<DetalheCobranca>(ErrosIdentidade.UsuarioNaoEncontrado);
        }

        for (var tentativa = 1; tentativa <= MaximoTentativas; tentativa++)
        {
            var agora = relogio.AgoraEmMicrossegundos();
            var cobranca = Cobranca.Emitir(
                comando.LojistaUsuarioId, carteira.CarteiraId, valor.Valor, descricao.Valor, CodigoCobranca.Novo(), agora, calendario.Hoje(agora).Data,
                lojista.NomeCompleto, destinatario.Valor, prazo.Valor);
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

    /// <summary>Com destinatário, de 1 a 30 dias ou o padrão; a cobrança por link não aceita prazo (specs/030-cobrancas-recebidas, FR-006).</summary>
    private static Resultado<int> ValidarPrazo(EmitirCobrancaComando comando) =>
        comando.PrazoDias is not null && string.IsNullOrWhiteSpace(comando.DestinatarioDocumento)
            ? Resultado.Falha<int>(Erro.Validacao(Cobranca.CampoPrazo, "O prazo só vale para cobrança enviada a uma pessoa."))
            : Cobranca.ValidarPrazo(comando.PrazoDias);

    /// <summary>
    /// Ausente: por link (nulo). Presente: documento válido de uma PF cadastrada e com cartão ativo (R5), com a mensagem de
    /// cada caso no campo <see cref="CampoDestinatario"/>.
    /// </summary>
    private async Task<Resultado<UsuarioId?>> ValidarDestinatarioAsync(string? documento, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(documento))
        {
            return Resultado.Ok<UsuarioId?>(null);
        }

        var normalizado = identidade.NormalizarDocumento(documento, CampoDestinatario);
        if (!normalizado.Sucesso)
        {
            return Resultado.Falha<UsuarioId?>(normalizado.Erros);
        }

        var usuario = await identidade.ObterPorDocumentoAsync(normalizado.Valor, cancellationToken);
        if (usuario is null)
        {
            return Resultado.Falha<UsuarioId?>(Erro.Validacao(CampoDestinatario, "Nenhum cliente encontrado com este CPF."));
        }

        if (usuario.TipoConta != TipoConta.PessoaFisica)
        {
            return Resultado.Falha<UsuarioId?>(Erro.Validacao(CampoDestinatario, "A cobrança direcionada só pode ser emitida para pessoa física."));
        }

        return await catalogo.PossuiCartaoAtivoAsync(usuario.UsuarioId, cancellationToken)
            ? Resultado.Ok<UsuarioId?>(usuario.UsuarioId)
            : Resultado.Falha<UsuarioId?>(Erro.Validacao(CampoDestinatario, "Este cliente não tem cartão de crédito ativo."));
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
