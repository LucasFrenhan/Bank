using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Transferencias.Contratos;
using Bank.Modulos.Transferencias.Domain;

namespace Bank.Modulos.Transferencias.Application.Abstracoes;

/// <summary>Pagador; o documento sai mascarado nas respostas (specs/008, FR-002a).</summary>
internal sealed record PagadorComprovante(UsuarioId UsuarioId, string Nome, string Documento);

internal sealed record RecebedorComprovante(UsuarioId UsuarioId, string Nome, string Documento, TipoConta TipoConta);

/// <summary>
/// Comprovante de uma transferência concluída (spec 006, FR-009; contrato v1.1.0 da spec 008).
/// A chave é sempre preenchida no envio e nula na consulta feita pelo recebedor (spec 008, FR-003).
/// </summary>
internal sealed record Comprovante(
    TransferenciaId TransferenciaId,
    Guid? ChaveIdempotencia,
    PagadorComprovante Pagador,
    RecebedorComprovante Recebedor,
    decimal Valor,
    string? Descricao,
    StatusTransferencia Status,
    DateTimeOffset CriadoEm);

/// <summary>
/// Leitura de transferências já gravadas (idempotência e consulta). Os documentos do pagador e do
/// recebedor vêm sem máscara; a Application aplica a máscara de exibição.
/// </summary>
internal interface ITransferenciaRepositorio
{
    /// <summary>Transferência do pagador com a chave informada, se existir (spec 006, FR-011).</summary>
    Task<Comprovante?> ObterComprovantePorChaveAsync(CarteiraId carteiraOrigemId, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// <summary>Transferência pelo identificador, se existir (specs/008-consulta-transferencia).</summary>
    Task<Comprovante?> ObterComprovantePorIdAsync(TransferenciaId transferenciaId, CancellationToken cancellationToken);

    /// <summary>
    /// Soma das transferências concluídas enviadas pela carteira com <c>criado_em</c> em
    /// <c>[inicioUtc, fimUtc)</c>; 0 se não houver (specs/009-limite-transferencia, R3). No envio, é
    /// chamada dentro da transação, depois do bloqueio da carteira de origem.
    /// </summary>
    Task<decimal> SomarEnviadasAsync(CarteiraId carteiraOrigemId, DateTimeOffset inicioUtc, DateTimeOffset fimUtc, CancellationToken cancellationToken);
}

internal enum ResultadoConfirmacao
{
    Ok,

    /// <summary>A chave de idempotência foi gravada por outra requisição simultânea.</summary>
    ChaveDuplicada,
}

/// <summary>
/// Transação de uma transferência (specs/006-transferencias, research R3), agora a unidade de trabalho compartilhada com
/// Contas (specs/019-modulo-contas, research R5): o bloqueio das carteiras, o débito e o crédito vêm do contrato de
/// Contas; aqui ficam a gravação da transferência e do evento e a confirmação. Implementada na Infrastructure.
/// </summary>
internal interface IUnidadeDeTransferencia
{
    Task IniciarAsync(CancellationToken cancellationToken);

    /// <summary>Registra a transferência e o evento (outbox) para gravação.</summary>
    void Adicionar(ExecucaoTransferencia execucao);

    Task<ResultadoConfirmacao> ConfirmarAsync(CancellationToken cancellationToken);

    /// <summary>Desfaz a transação em andamento (sem efeito se não houver).</summary>
    Task DesfazerAsync(CancellationToken cancellationToken);
}
