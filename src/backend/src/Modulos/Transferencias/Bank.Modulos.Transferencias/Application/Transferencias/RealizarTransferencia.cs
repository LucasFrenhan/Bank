using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Transferencias.Application.Abstracoes;
using Bank.Modulos.Transferencias.Application.Observabilidade;
using Bank.Modulos.Transferencias.Domain;
using Bank.SharedKernel;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Transferencias.Application.Transferencias;

/// <summary>Pedido de transferência; campos opcionais para que ausências virem erros por campo.</summary>
internal sealed record RealizarTransferenciaComando(
    UsuarioId PagadorUsuarioId,
    string? ChaveIdempotencia,
    string? DocumentoDestino,
    decimal? Valor,
    string? Descricao);

/// <param name="Replay">Reenvio idempotente: comprovante original, nada foi debitado de novo.</param>
internal sealed record TransferenciaRealizada(Comprovante Comprovante, bool Replay);

/// <summary>
/// Caso de uso de transferência (specs/006-transferencias US1–US3): validação, idempotência por
/// pagador (R4), limites (spec 009), bloqueio ordenado das carteiras e gravação atômica (R3). A autotransferência fica
/// no domínio; saldo, débito, crédito e lançamentos ficam em Contas, pelo contrato (specs/019-modulo-contas, research R5).
/// </summary>
internal partial class RealizarTransferencia(
    IConsultasContas contas,
    IMovimentacaoContas movimentacao,
    IConsultasIdentidade identidade,
    ITransferenciaRepositorio transferencias,
    IUnidadeDeTransferencia unidade,
    IOptionsMonitor<LimitesTransferenciaOptions> limites,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasTransferencias metricas,
    ILogger<RealizarTransferencia> logger)
{
    public const string CampoChave = "Idempotency-Key";
    public const string CampoDocumento = "documentoDestino";

    private const long TicksPorMicrossegundo = TimeSpan.TicksPerMillisecond / 1000;

    public async Task<Resultado<TransferenciaRealizada>> ExecutarAsync(RealizarTransferenciaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var validacao = Validar(comando);
        if (!validacao.Sucesso)
        {
            return Recusar(validacao.Erros);
        }

        var (chave, documento, valor, descricao) = validacao.Valor;

        var pagador = await contas.ObterCarteiraDoUsuarioAsync(comando.PagadorUsuarioId, cancellationToken);
        if (pagador is null)
        {
            return Recusar([ErrosIdentidade.UsuarioNaoEncontrado]);
        }

        // Idempotência antes de qualquer bloqueio (R4, passo 1).
        var existente = await transferencias.ObterComprovantePorChaveAsync(pagador.CarteiraId, chave, cancellationToken);
        if (existente is not null)
        {
            return ResolverExistente(existente, documento, valor);
        }

        // Usuário pelo contrato de Identidade e carteira por Contas, sem join entre schemas (specs/018-modulo-identidade, R7).
        var destino = await identidade.ObterPorDocumentoAsync(documento, cancellationToken) is { } usuarioDestino
            && await contas.ObterCarteiraDoUsuarioAsync(usuarioDestino.UsuarioId, cancellationToken) is { } carteiraDoDestino
            ? new Destinatario(usuarioDestino, carteiraDoDestino.CarteiraId)
            : null;
        if (destino is null)
        {
            return Recusar([ErrosTransferencia.DestinatarioNaoEncontrado]);
        }

        if (destino.CarteiraId == pagador.CarteiraId)
        {
            return Recusar([ErrosTransferencia.Autotransferencia]);
        }

        // Limite por operação antes do bloqueio: não depende do histórico (spec 009, FR-008).
        var limitesPf = limites.CurrentValue.ParaPessoaFisica();
        var porOperacao = limitesPf.VerificarOperacao(valor.Valor);
        if (!porOperacao.Sucesso)
        {
            return RecusarPorLimite(porOperacao.Erros, pagador.CarteiraId, valor.Valor);
        }

        // Documento do pagador para o comprovante (spec 008, FR-002a), lido antes da transação para
        // não alongar o bloqueio das carteiras.
        var titular = await identidade.ObterTitularAsync(comando.PagadorUsuarioId, cancellationToken);
        if (titular is null)
        {
            return Recusar([ErrosIdentidade.UsuarioNaoEncontrado]);
        }

        await unidade.IniciarAsync(cancellationToken);
        try
        {
            // As duas carteiras bloqueadas em ordem de identificador, antes de mexer em qualquer uma (research R3;
            // specs/019-modulo-contas, research R5).
            var bloqueadas = await movimentacao.BloquearAsync([pagador.CarteiraId, destino.CarteiraId], cancellationToken);
            var origem = bloqueadas.FirstOrDefault(c => c.CarteiraId == pagador.CarteiraId);
            var carteiraDestino = bloqueadas.FirstOrDefault(c => c.CarteiraId == destino.CarteiraId);
            if (origem is null || carteiraDestino is null)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Recusar([ErrosTransferencia.DestinatarioNaoEncontrado]);
            }

            // Requisições simultâneas com a mesma chave esperam no bloqueio da origem (R4, passo 2).
            existente = await transferencias.ObterComprovantePorChaveAsync(pagador.CarteiraId, chave, cancellationToken);
            if (existente is not null)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return ResolverExistente(existente, documento, valor);
            }

            // Precisão de microssegundos, a mesma do timestamptz: o comprovante do envio sai igual ao
            // lido depois no reenvio e na consulta (spec 008, SC-001).
            var relogioAgora = relogio.GetUtcNow();
            var agora = relogioAgora.AddTicks(-(relogioAgora.Ticks % TicksPorMicrossegundo));

            // Limite diário sob o bloqueio da origem: em ReadCommitted, a soma (novo comando) já vê
            // as transferências confirmadas por quem segurava o bloqueio antes (spec 009, R3, FR-009).
            if (limitesPf.Diario is not null)
            {
                var dia = calendario.Hoje(agora);
                var transferidoHoje = await transferencias.SomarEnviadasAsync(pagador.CarteiraId, dia.InicioUtc, dia.FimUtc, cancellationToken);
                var diario = limitesPf.VerificarDiario(valor.Valor, transferidoHoje);
                if (!diario.Sucesso)
                {
                    await unidade.DesfazerAsync(cancellationToken);
                    return RecusarPorLimite(diario.Erros, pagador.CarteiraId, valor.Valor);
                }
            }

            var execucao = Transferencia.Executar(origem, carteiraDestino, valor, descricao, chave, agora, new NomesTitulares(titular.NomeCompleto, destino.Usuario.Nome));
            if (!execucao.Sucesso)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Recusar(execucao.Erros);
            }

            // Saldo, débito, crédito e lançamentos por Contas, na mesma transação (specs/019-modulo-contas, research R5).
            var transferenciaId = OrigemId.De(execucao.Valor.Transferencia.Id.Valor);
            var debito = await movimentacao.DebitarAsync(
                new Movimentacao(origem.CarteiraId, valor.Valor, TipoLancamento.Transferencia, transferenciaId, descricao, agora), cancellationToken);
            if (!debito.Sucesso)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Recusar(debito.Erros);
            }

            await movimentacao.CreditarAsync(
                new Movimentacao(carteiraDestino.CarteiraId, valor.Valor, TipoLancamento.Transferencia, transferenciaId, descricao, agora), cancellationToken);

            unidade.Adicionar(execucao.Valor);
            if (await unidade.ConfirmarAsync(cancellationToken) == ResultadoConfirmacao.ChaveDuplicada)
            {
                // Rede de segurança (R4, passo 3): outra requisição gravou a mesma chave.
                existente = await transferencias.ObterComprovantePorChaveAsync(pagador.CarteiraId, chave, cancellationToken);
                return existente is null
                    ? throw new InvalidOperationException("Chave de idempotência duplicada sem transferência correspondente.")
                    : ResolverExistente(existente, documento, valor);
            }

            var transferencia = execucao.Valor.Transferencia;
            metricas.RegistrarConcluida(destino.Usuario.TipoConta, transferencia.Valor);
            LogConcluida(logger, transferencia.Id.Valor, transferencia.CarteiraOrigemId.Valor, transferencia.CarteiraDestinoId.Valor);

            return Resultado.Ok(new TransferenciaRealizada(
                new Comprovante(
                    transferencia.Id,
                    chave,
                    new PagadorComprovante(comando.PagadorUsuarioId, titular.NomeCompleto, identidade.OcultarDocumento(titular.Documento)),
                    new RecebedorComprovante(destino.Usuario.UsuarioId, destino.Usuario.Nome, destino.Usuario.Documento, destino.Usuario.TipoConta),
                    transferencia.Valor,
                    transferencia.Descricao,
                    transferencia.Status,
                    transferencia.CriadoEm),
                Replay: false));
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    private Resultado<TransferenciaRealizada> ResolverExistente(Comprovante existente, string documento, ValorMonetario valor)
    {
        // Mesmos destinatário e valor = mesma requisição (a descrição não entra, como na #13).
        if (existente.Recebedor.Documento == documento && existente.Valor == valor.Valor)
        {
            metricas.RegistrarReplay();
            var comPagadorMascarado = existente with { Pagador = existente.Pagador with { Documento = identidade.OcultarDocumento(existente.Pagador.Documento) } };
            return Resultado.Ok(new TransferenciaRealizada(comPagadorMascarado, Replay: true));
        }

        return Recusar([ErrosTransferencia.IdempotenciaDivergente]);
    }

    private Resultado<TransferenciaRealizada> Recusar(IReadOnlyList<Erro> erros)
    {
        metricas.RegistrarRecusa(erros[0]);
        return Resultado.Falha<TransferenciaRealizada>(erros);
    }

    /// <summary>Acumula os erros de todos os campos (400 com todos de uma vez).</summary>
    private Resultado<(Guid Chave, string Documento, ValorMonetario Valor, string? Descricao)> Validar(RealizarTransferenciaComando comando)
    {
        var erros = new List<Erro>();

        if (!Guid.TryParse(comando.ChaveIdempotencia, out var chave) || chave == Guid.Empty)
        {
            erros.Add(Erro.Validacao(CampoChave, "Informe no cabeçalho Idempotency-Key um UUID que identifique esta transferência."));
        }

        var documento = identidade.NormalizarDocumento(comando.DocumentoDestino, CampoDocumento);
        erros.AddRange(documento.Erros);

        var valor = ValorMonetario.Criar(comando.Valor);
        erros.AddRange(valor.Erros);

        var descricao = DescricaoTransferencia.Normalizar(comando.Descricao);
        erros.AddRange(descricao.Erros);

        return erros.Count > 0
            ? Resultado.Falha<(Guid, string, ValorMonetario, string?)>(erros)
            : Resultado.Ok((chave, documento.Valor, valor.Valor, descricao.Valor));
    }

    /// <summary>Recusa por limite com log de auditoria (spec 009, FR-016): só identificadores e valores.</summary>
    private Resultado<TransferenciaRealizada> RecusarPorLimite(IReadOnlyList<Erro> erros, CarteiraId carteiraOrigemId, decimal valor)
    {
        var detalhes = erros[0].Detalhes!;
        LogRecusaPorLimite(logger, (string)detalhes["tipoLimite"]!, carteiraOrigemId.Valor, valor, (decimal)detalhes["limite"]!, (decimal)detalhes["valorDisponivel"]!);
        return Recusar(erros);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Transferência recusada por limite {TipoLimite} na carteira {CarteiraOrigemId}: valor {Valor}, limite {Limite}, disponível {ValorDisponivel}")]
    private static partial void LogRecusaPorLimite(ILogger logger, string tipoLimite, Guid carteiraOrigemId, decimal valor, decimal limite, decimal valorDisponivel);

    [LoggerMessage(Level = LogLevel.Information, Message = "Transferência {TransferenciaId} concluída da carteira {CarteiraOrigemId} para {CarteiraDestinoId}")]
    private static partial void LogConcluida(ILogger logger, Guid transferenciaId, Guid carteiraOrigemId, Guid carteiraDestinoId);

    /// <summary>Destinatário encontrado: usuário (Identidade) e carteira (Contas).</summary>
    private sealed record Destinatario(UsuarioEncontrado Usuario, CarteiraId CarteiraId);
}
