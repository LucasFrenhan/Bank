using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Domain.Transferencias;

public enum StatusTransferencia
{
    Concluida = 1,
}

/// <summary>
/// Fato publicado após cada transferência concluída (evento <c>transferencia.concluida</c> v1;
/// nomes e descrição acrescentados pela specs/010-mensageria-rabbitmq, FR-011).
/// </summary>
public sealed record TransferenciaConcluida(
    EventoId EventoId,
    TransferenciaId TransferenciaId,
    UsuarioId PagadorUsuarioId,
    UsuarioId RecebedorUsuarioId,
    decimal Valor,
    DateTimeOffset OcorridoEm,
    string PagadorNome,
    string RecebedorNome,
    string? Descricao)
{
    public const string Tipo = "transferencia.concluida";
    public const int Versao = 1;
}

/// <summary>
/// Nomes do pagador e do recebedor no momento da transferência, para o evento
/// (specs/010-mensageria-rabbitmq, FR-011). Não fazem parte da transferência gravada.
/// </summary>
public sealed record NomesTitulares(string Pagador, string Recebedor);

/// <summary>
/// O que a transferência grava no núcleo antigo, na mesma transação dos lançamentos de Contas (FR-006;
/// specs/019-modulo-contas, research R5).
/// </summary>
public sealed record ExecucaoTransferencia(Transferencia Transferencia, TransferenciaConcluida Evento);

/// <summary>
/// Transferência imutável entre carteiras (RN-02 a RN-06 da #8). As carteiras chegam já bloqueadas pelo contrato de
/// Contas; aqui ficam a regra de autotransferência, a transferência e o evento. Saldo, débito, crédito e lançamentos são
/// de Contas (specs/019-modulo-contas, research R5).
/// </summary>
public sealed class Transferencia
{
    private Transferencia()
    {
    }

    public TransferenciaId Id { get; private set; }

    public Guid ChaveIdempotencia { get; private set; }

    public CarteiraId CarteiraOrigemId { get; private set; }

    public CarteiraId CarteiraDestinoId { get; private set; }

    public decimal Valor { get; private set; }

    public string? Descricao { get; private set; }

    public StatusTransferencia Status { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public static Resultado<ExecucaoTransferencia> Executar(
        CarteiraBloqueada origem,
        CarteiraBloqueada destino,
        ValorTransferencia valor,
        string? descricao,
        Guid chaveIdempotencia,
        DateTimeOffset agora,
        NomesTitulares titulares)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(destino);
        ArgumentNullException.ThrowIfNull(valor);
        ArgumentNullException.ThrowIfNull(titulares);

        if (origem.CarteiraId == destino.CarteiraId)
        {
            return Resultado.Falha<ExecucaoTransferencia>(ErrosTransferencia.Autotransferencia);
        }

        var transferencia = new Transferencia
        {
            Id = TransferenciaId.Novo(agora),
            ChaveIdempotencia = chaveIdempotencia,
            CarteiraOrigemId = origem.CarteiraId,
            CarteiraDestinoId = destino.CarteiraId,
            Valor = valor.Valor,
            Descricao = descricao,
            Status = StatusTransferencia.Concluida,
            CriadoEm = agora,
        };

        return Resultado.Ok(new ExecucaoTransferencia(
            transferencia,
            new TransferenciaConcluida(
                EventoId.Novo(agora), transferencia.Id, origem.UsuarioId, destino.UsuarioId, valor.Valor, agora,
                titulares.Pagador, titulares.Recebedor, descricao)));
    }
}
