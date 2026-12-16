using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

internal enum StatusCobranca
{
    Pendente = 1,
    Paga = 2,
    Cancelada = 3,

    /// <summary>Recusada pela destinatária (specs/030-cobrancas-recebidas); não é a recusa da bandeira.</summary>
    Recusada = 4,

    /// <summary>Prazo encerrado sem resposta (specs/030-cobrancas-recebidas).</summary>
    Expirada = 5,
}

/// <summary>
/// Cobrança emitida por uma PJ (specs/014-cartao-credito-cobrancas, FR-009, FR-010, FR-013).
/// <see cref="StatusCobranca.Paga"/> e <see cref="StatusCobranca.Cancelada"/> são terminais; a recusa
/// mantém <see cref="StatusCobranca.Pendente"/>. Desde a specs/028-notificacoes-clientes (data-model §2; R5, R6), pode ser
/// direcionada a uma PF (<see cref="DestinatarioUsuarioId"/>), que só o lojista e a destinatária veem. A direcionada tem
/// prazo (<see cref="ValidaAte"/>): depois dele, <see cref="StatusEm(DateOnly)"/> é <see cref="StatusCobranca.Expirada"/>,
/// mesmo antes de a rotina registrar (specs/030-cobrancas-recebidas, R1, R2).
/// </summary>
internal sealed class Cobranca
{
    public const string CampoDescricao = DescricaoCobranca.Campo;
    public const int TamanhoMaximoDescricao = DescricaoCobranca.TamanhoMaximo;
    public const string CampoPrazo = "prazoDias";
    public const int PrazoPadraoDias = 7;
    public const int PrazoMinimoDias = 1;
    public const int PrazoMaximoDias = 30;

    private Cobranca()
    {
    }

    public CobrancaId Id { get; private set; }

    /// <summary>Imutável (specs/015-frontend-cartao-credito, FR-009a).</summary>
    public CodigoCobranca Codigo { get; private set; } = null!;

    public UsuarioId LojistaUsuarioId { get; private set; }

    public CarteiraId CarteiraDestinoId { get; private set; }

    public decimal Valor { get; private set; }

    public string Descricao { get; private set; } = string.Empty;

    public StatusCobranca Status { get; private set; }

    public UsuarioId? PagadorUsuarioId { get; private set; }

    public string? CodigoBandeira { get; private set; }

    public string? UltimosDigitosCartao { get; private set; }

    public string? CodigoAutorizacao { get; private set; }

    public DateTimeOffset? PagaEm { get; private set; }

    public MotivoRecusa? UltimaRecusaMotivo { get; private set; }

    public DateTimeOffset? UltimaRecusaEm { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? CanceladaEm { get; private set; }

    /// <summary>Último dia em que a direcionada vale, em Brasília; definido na emissão e imutável (specs/030-cobrancas-recebidas, R1).</summary>
    public DateOnly? ValidaAte { get; private set; }

    /// <summary>Recusa pela destinatária; a da bandeira é <see cref="UltimaRecusaEm"/>.</summary>
    public DateTimeOffset? RecusadaEm { get; private set; }

    /// <summary>Quando a rotina registrou a expiração; o fim do prazo é <see cref="ValidaAte"/>.</summary>
    public DateTimeOffset? ExpiradaEm { get; private set; }

    /// <summary>PF a quem a cobrança é direcionada; definida na emissão e imutável. Nula na cobrança por link.</summary>
    public UsuarioId? DestinatarioUsuarioId { get; private set; }

    /// <summary>Tipo derivado: com destinatário é direcionada; sem, é por link (R5).</summary>
    public bool Direcionada => DestinatarioUsuarioId is not null;

    /// <summary>Evento da emissão, para a saída de eventos; não é persistido na cobrança (R8).</summary>
    public CobrancaEmitida? Emissao { get; private set; }

    /// <summary>Evento do encerramento sem pagamento, para a saída de eventos; não é persistido (specs/030-cobrancas-recebidas).</summary>
    public EncerramentoCobranca? Encerramento { get; private set; }

    /// <summary>Por link: qualquer usuário; direcionada: só o lojista e a destinatária (R6).</summary>
    public bool PodeSerVistaPor(UsuarioId usuario) => PodeSerVista(LojistaUsuarioId, DestinatarioUsuarioId, usuario);

    /// <summary>A mesma regra de <see cref="PodeSerVistaPor"/>, para quem lê só os dados da cobrança.</summary>
    public static bool PodeSerVista(UsuarioId lojista, UsuarioId? destinatario, UsuarioId usuario) =>
        destinatario is null || usuario == lojista || usuario == destinatario;

    /// <summary>Descrição obrigatória: 1 a 200 caracteres após remover espaços das pontas.</summary>
    public static Resultado<string> ValidarDescricao(string? descricao)
    {
        var normalizada = DescricaoCobranca.Normalizar(descricao);
        if (!normalizada.Sucesso)
        {
            return Resultado.Falha<string>(normalizada.Erros);
        }

        return normalizada.Valor is { } texto
            ? Resultado.Ok(texto)
            : Resultado.Falha<string>(Erro.Validacao(CampoDescricao, "Informe a descrição da cobrança."));
    }

    /// <summary>Prazo da direcionada, em dias corridos (specs/030-cobrancas-recebidas, FR-001); ausente, o padrão.</summary>
    public static Resultado<int> ValidarPrazo(int? prazoDias) =>
        prazoDias is null ? Resultado.Ok(PrazoPadraoDias)
        : prazoDias is >= PrazoMinimoDias and <= PrazoMaximoDias ? Resultado.Ok(prazoDias.Value)
        : Resultado.Falha<int>(Erro.Validacao(CampoPrazo, $"Informe um prazo de {PrazoMinimoDias} a {PrazoMaximoDias} dias."));

    /// <summary>Situação efetiva no dia de Brasília: a pendente com o prazo encerrado é expirada (R2).</summary>
    public StatusCobranca StatusEm(DateOnly hoje) => StatusEm(Status, ValidaAte, hoje);

    /// <summary>A mesma regra de <see cref="StatusEm(DateOnly)"/>, para quem lê só os dados da cobrança.</summary>
    public static StatusCobranca StatusEm(StatusCobranca status, DateOnly? validaAte, DateOnly hoje) =>
        status == StatusCobranca.Pendente && validaAte < hoje ? StatusCobranca.Expirada : status;

    /// <param name="hoje">Dia da emissão em Brasília, de onde conta o prazo (specs/030-cobrancas-recebidas, R1).</param>
    /// <param name="lojistaNome">Nome do lojista para o evento <c>cobranca.emitida</c> (R8).</param>
    /// <param name="destinatario">PF da cobrança direcionada; nulo na cobrança por link (R5).</param>
    /// <param name="prazoDias">Prazo da direcionada, já validado; a cobrança por link não tem prazo.</param>
    public static Cobranca Emitir(
        UsuarioId lojista,
        CarteiraId carteiraDestino,
        ValorMonetario valor,
        string descricao,
        CodigoCobranca codigo,
        DateTimeOffset agora,
        DateOnly hoje,
        string lojistaNome,
        UsuarioId? destinatario = null,
        int prazoDias = PrazoPadraoDias)
    {
        ArgumentNullException.ThrowIfNull(valor);
        ArgumentNullException.ThrowIfNull(codigo);
        ArgumentException.ThrowIfNullOrWhiteSpace(descricao);
        ArgumentException.ThrowIfNullOrWhiteSpace(lojistaNome);
        ArgumentOutOfRangeException.ThrowIfLessThan(prazoDias, PrazoMinimoDias);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(prazoDias, PrazoMaximoDias);
        if (destinatario == lojista)
        {
            throw new ArgumentException("O lojista não pode ser o destinatário da própria cobrança.", nameof(destinatario));
        }

        var cobranca = new Cobranca
        {
            Id = CobrancaId.Novo(agora),
            Codigo = codigo,
            LojistaUsuarioId = lojista,
            CarteiraDestinoId = carteiraDestino,
            Valor = valor.Valor,
            Descricao = descricao,
            Status = StatusCobranca.Pendente,
            CriadoEm = agora,
            DestinatarioUsuarioId = destinatario,
            ValidaAte = destinatario is null ? null : hoje.AddDays(prazoDias),
        };
        cobranca.Emissao = new CobrancaEmitida(EventoId.Novo(agora), cobranca.Id, lojista, lojistaNome, destinatario, cobranca.Valor, agora);
        return cobranca;
    }

    /// <param name="hoje">Dia em Brasília: a vencida já não pode ser cancelada.</param>
    /// <param name="lojistaNome">Nome da loja para o evento <c>cobranca.cancelada</c>.</param>
    public Resultado Cancelar(DateTimeOffset agora, DateOnly hoje, string lojistaNome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lojistaNome);

        if (StatusEm(hoje) != StatusCobranca.Pendente)
        {
            return Resultado.Falha(ErrosCobranca.NaoPendente);
        }

        Status = StatusCobranca.Cancelada;
        CanceladaEm = agora;
        Encerramento = new CobrancaCancelada(EventoId.Novo(agora), Id, LojistaUsuarioId, lojistaNome, DestinatarioUsuarioId, Valor, agora);
        return Resultado.Ok();
    }

    /// <summary>Recusa definitiva pela destinatária (specs/030-cobrancas-recebidas, FR-018 a FR-020); só a direcionada.</summary>
    /// <param name="hoje">Dia em Brasília: a vencida já não pode ser recusada.</param>
    /// <param name="destinatarioNome">Nome da destinatária para o evento <c>cobranca.recusada</c>.</param>
    public Resultado Recusar(DateTimeOffset agora, DateOnly hoje, string destinatarioNome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatarioNome);
        if (DestinatarioUsuarioId is not { } destinatario)
        {
            throw new InvalidOperationException("A cobrança por link não pode ser recusada.");
        }

        if (StatusEm(hoje) != StatusCobranca.Pendente)
        {
            return Resultado.Falha(ErrosCobranca.NaoPendente);
        }

        Status = StatusCobranca.Recusada;
        RecusadaEm = agora;
        Encerramento = new CobrancaRecusada(EventoId.Novo(agora), Id, LojistaUsuarioId, destinatario, destinatarioNome, Valor, agora);
        return Resultado.Ok();
    }

    /// <summary>
    /// Registra a expiração da direcionada vencida e ainda pendente (specs/030-cobrancas-recebidas, FR-004); nos outros casos
    /// não faz nada e devolve falso.
    /// </summary>
    /// <param name="hoje">Dia em Brasília.</param>
    /// <param name="destinatarioNome">Nome da destinatária para o evento <c>cobranca.expirada</c>.</param>
    public bool Expirar(DateTimeOffset agora, DateOnly hoje, string destinatarioNome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatarioNome);
        if (Status != StatusCobranca.Pendente || StatusEm(hoje) != StatusCobranca.Expirada)
        {
            return false;
        }

        Status = StatusCobranca.Expirada;
        ExpiradaEm = agora;
        Encerramento = new CobrancaExpirada(
            EventoId.Novo(agora), Id, LojistaUsuarioId, DestinatarioUsuarioId!.Value, destinatarioNome, Valor, ValidaAte!.Value, agora);
        return true;
    }

    /// <summary>Registra a recusa da bandeira; a cobrança continua pendente.</summary>
    public void RegistrarRecusa(MotivoRecusa motivo, DateTimeOffset em)
    {
        ExigirPendente();
        UltimaRecusaMotivo = motivo;
        UltimaRecusaEm = em;
    }

    internal void MarcarPaga(UsuarioId pagador, DecisaoBandeira aprovada)
    {
        ArgumentNullException.ThrowIfNull(aprovada);
        ExigirPendente();
        if (aprovada.Resultado != ResultadoDecisao.Aprovada)
        {
            throw new ArgumentException("A decisão da bandeira não é uma aprovação.", nameof(aprovada));
        }

        if (Direcionada && pagador != DestinatarioUsuarioId)
        {
            throw new ArgumentException("A cobrança direcionada só pode ser paga pela destinatária.", nameof(pagador));
        }

        Status = StatusCobranca.Paga;
        PagadorUsuarioId = pagador;
        CodigoBandeira = aprovada.CodigoBandeira;
        UltimosDigitosCartao = aprovada.UltimosDigitos;
        CodigoAutorizacao = aprovada.CodigoAutorizacao;
        PagaEm = aprovada.Em;
    }

    private void ExigirPendente()
    {
        if (Status != StatusCobranca.Pendente)
        {
            throw new InvalidOperationException("A cobrança não está pendente.");
        }
    }
}
