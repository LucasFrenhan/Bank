using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Domain;

/// <summary>
/// Notificação na caixa de um cliente (specs/028-notificacoes-clientes, FR-001–FR-004, FR-018; data-model §1; research
/// R1). Título e mensagem são montados na criação, pelas fábricas de cada tipo, e não mudam depois; só
/// <see cref="LidaEm"/> passa de nulo para preenchido, uma vez. Os textos nunca levam documento, número de conta ou de
/// cartão (no máximo os 4 últimos dígitos).
/// </summary>
internal sealed class NotificacaoCliente
{
    public const int TamanhoMaximoTipo = 30;
    public const int TamanhoMaximoTitulo = 80;
    public const int TamanhoMaximoMensagem = 300;
    public const int TamanhoMaximoRecursoTipo = 20;

    public const string RecursoTransferencia = "transferencia";
    public const string RecursoCobranca = "cobranca";
    public const string RecursoFatura = "fatura";

    private NotificacaoCliente()
    {
        Titulo = string.Empty;
        Mensagem = string.Empty;
        RecursoTipo = string.Empty;
    }

    private NotificacaoCliente(
        EventoId eventoId,
        UsuarioId usuarioId,
        TipoNotificacaoCliente tipo,
        string titulo,
        string mensagem,
        string recursoTipo,
        RecursoNotificacaoId recursoId,
        DateTimeOffset agora)
    {
        Id = NotificacaoClienteId.Novo(agora);
        EventoId = eventoId;
        UsuarioId = usuarioId;
        Tipo = tipo;
        Titulo = titulo;
        Mensagem = mensagem;
        RecursoTipo = recursoTipo;
        RecursoId = recursoId;
        CriadoEm = agora;
    }

    public NotificacaoClienteId Id { get; private set; }

    public UsuarioId UsuarioId { get; private set; }

    public TipoNotificacaoCliente Tipo { get; private set; }

    public string Titulo { get; private set; }

    public string Mensagem { get; private set; }

    /// <summary><c>transferencia</c>, <c>cobranca</c> ou <c>fatura</c>.</summary>
    public string RecursoTipo { get; private set; }

    /// <summary>Id do recurso no módulo dono; sem chave estrangeira.</summary>
    public RecursoNotificacaoId RecursoId { get; private set; }

    public EventoId EventoId { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? LidaEm { get; private set; }

    /// <summary>"Você recebeu R$ {valor} de {pagador}." para o recebedor de uma transferência.</summary>
    public static NotificacaoCliente TransferenciaRecebida(
        EventoId eventoId, UsuarioId recebedor, Guid transferenciaId, decimal valor, string? pagadorNome, DateTimeOffset agora)
    {
        var nome = FormatoTexto.Nome(pagadorNome, TitularIdentidade.TamanhoMaximoNome);
        var mensagem = nome is null
            ? $"Você recebeu R$ {FormatoTexto.Reais(valor)}."
            : $"Você recebeu R$ {FormatoTexto.Reais(valor)} de {nome}.";
        return new(eventoId, recebedor, TipoNotificacaoCliente.TransferenciaRecebida, "Transferência recebida", mensagem,
            RecursoTransferencia, RecursoNotificacaoId.De(transferenciaId), agora);
    }

    /// <summary>"A sua cobrança de R$ {valor} foi paga." para o lojista; sem o nome do pagador.</summary>
    public static NotificacaoCliente PagamentoCobrancaAprovado(
        EventoId eventoId, UsuarioId lojista, Guid cobrancaId, decimal valor, DateTimeOffset agora) =>
        new(eventoId, lojista, TipoNotificacaoCliente.PagamentoCobrancaAprovado, "Pagamento de cobrança aprovado",
            $"A sua cobrança de R$ {FormatoTexto.Reais(valor)} foi paga.", RecursoCobranca, RecursoNotificacaoId.De(cobrancaId), agora);

    /// <summary>"{loja} enviou uma cobrança de R$ {valor} para você aprovar." para a PF destinatária.</summary>
    public static NotificacaoCliente NovaCobranca(
        EventoId eventoId, UsuarioId destinatario, Guid cobrancaId, decimal valor, string? lojistaNome, DateTimeOffset agora)
    {
        var nome = FormatoTexto.Nome(lojistaNome, TitularIdentidade.TamanhoMaximoNome);
        var mensagem = nome is null
            ? $"Você recebeu uma cobrança de R$ {FormatoTexto.Reais(valor)} para aprovar."
            : $"{nome} enviou uma cobrança de R$ {FormatoTexto.Reais(valor)} para você aprovar.";
        return new(eventoId, destinatario, TipoNotificacaoCliente.NovaCobranca, "Nova cobrança", mensagem,
            RecursoCobranca, RecursoNotificacaoId.De(cobrancaId), agora);
    }

    /// <summary>"{pessoa} recusou a sua cobrança de R$ {valor}." para o lojista (specs/030-cobrancas-recebidas).</summary>
    public static NotificacaoCliente CobrancaRecusada(
        EventoId eventoId, UsuarioId lojista, Guid cobrancaId, decimal valor, string? destinatarioNome, DateTimeOffset agora)
    {
        var nome = FormatoTexto.Nome(destinatarioNome, TitularIdentidade.TamanhoMaximoNome);
        var mensagem = nome is null
            ? $"A sua cobrança de R$ {FormatoTexto.Reais(valor)} foi recusada."
            : $"{nome} recusou a sua cobrança de R$ {FormatoTexto.Reais(valor)}.";
        return new(eventoId, lojista, TipoNotificacaoCliente.CobrancaRecusada, "Cobrança recusada", mensagem,
            RecursoCobranca, RecursoNotificacaoId.De(cobrancaId), agora);
    }

    /// <summary>"A sua cobrança de R$ {valor} para {pessoa} expirou sem resposta." para o lojista (specs/030-cobrancas-recebidas).</summary>
    public static NotificacaoCliente CobrancaExpirada(
        EventoId eventoId, UsuarioId lojista, Guid cobrancaId, decimal valor, string? destinatarioNome, DateTimeOffset agora)
    {
        var nome = FormatoTexto.Nome(destinatarioNome, TitularIdentidade.TamanhoMaximoNome);
        var mensagem = nome is null
            ? $"A sua cobrança de R$ {FormatoTexto.Reais(valor)} expirou sem resposta."
            : $"A sua cobrança de R$ {FormatoTexto.Reais(valor)} para {nome} expirou sem resposta.";
        return new(eventoId, lojista, TipoNotificacaoCliente.CobrancaExpirada, "Cobrança expirada", mensagem,
            RecursoCobranca, RecursoNotificacaoId.De(cobrancaId), agora);
    }

    /// <summary>"{loja} cancelou a cobrança de R$ {valor}." para a PF destinatária (specs/030-cobrancas-recebidas).</summary>
    public static NotificacaoCliente CobrancaCancelada(
        EventoId eventoId, UsuarioId destinatario, Guid cobrancaId, decimal valor, string? lojistaNome, DateTimeOffset agora)
    {
        var nome = FormatoTexto.Nome(lojistaNome, TitularIdentidade.TamanhoMaximoNome);
        var mensagem = nome is null
            ? $"A cobrança de R$ {FormatoTexto.Reais(valor)} foi cancelada."
            : $"{nome} cancelou a cobrança de R$ {FormatoTexto.Reais(valor)}.";
        return new(eventoId, destinatario, TipoNotificacaoCliente.CobrancaCancelada, "Cobrança cancelada", mensagem,
            RecursoCobranca, RecursoNotificacaoId.De(cobrancaId), agora);
    }

    /// <summary>Fatura liberada com valor, para o titular.</summary>
    public static NotificacaoCliente FaturaFechada(
        EventoId eventoId,
        UsuarioId titular,
        Guid faturaId,
        string ultimosDigitosCartao,
        DateOnly competencia,
        decimal valor,
        DateOnly vencimento,
        DateTimeOffset agora)
    {
        GarantirUltimosDigitos(ultimosDigitosCartao);
        var mensagem = $"A fatura de {FormatoTexto.Mes(competencia)} do cartão final {ultimosDigitosCartao} fechou em " +
            $"R$ {FormatoTexto.Reais(valor)}, com vencimento em {FormatoTexto.Data(vencimento)}.";
        return new(eventoId, titular, TipoNotificacaoCliente.FaturaFechada, "Fatura fechada", mensagem, RecursoFatura, RecursoNotificacaoId.De(faturaId), agora);
    }

    /// <summary>Fatura liberada e não paga perto do vencimento, para o titular.</summary>
    public static NotificacaoCliente FaturaAVencer(
        EventoId eventoId,
        UsuarioId titular,
        Guid faturaId,
        string ultimosDigitosCartao,
        decimal valor,
        DateOnly vencimento,
        DateTimeOffset agora)
    {
        GarantirUltimosDigitos(ultimosDigitosCartao);
        var mensagem = $"A fatura do cartão final {ultimosDigitosCartao}, de R$ {FormatoTexto.Reais(valor)}, " +
            $"vence em {FormatoTexto.Data(vencimento)}.";
        return new(eventoId, titular, TipoNotificacaoCliente.FaturaAVencer, "Fatura perto do vencimento", mensagem,
            RecursoFatura, RecursoNotificacaoId.De(faturaId), agora);
    }

    /// <summary>Marca como lida; repetir preserva a primeira data (FR-018).</summary>
    public void MarcarLida(DateTimeOffset agora) => LidaEm ??= agora;

    private static void GarantirUltimosDigitos(string ultimosDigitos)
    {
        if (ultimosDigitos is not { Length: 4 } || !ultimosDigitos.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("Os últimos dígitos do cartão devem ter exatamente 4 dígitos.", nameof(ultimosDigitos));
        }
    }
}
