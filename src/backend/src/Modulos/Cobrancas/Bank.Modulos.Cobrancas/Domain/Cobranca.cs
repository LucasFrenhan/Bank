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
}

/// <summary>
/// Cobrança emitida por uma PJ (specs/014-cartao-credito-cobrancas, FR-009, FR-010, FR-013).
/// <see cref="StatusCobranca.Paga"/> e <see cref="StatusCobranca.Cancelada"/> são terminais; a recusa
/// mantém <see cref="StatusCobranca.Pendente"/>. Desde a specs/028-notificacoes-clientes (data-model §2; R5, R6), pode ser
/// direcionada a uma PF (<see cref="DestinatarioUsuarioId"/>), que só o lojista e a destinatária veem.
/// </summary>
internal sealed class Cobranca
{
    public const string CampoDescricao = DescricaoCobranca.Campo;
    public const int TamanhoMaximoDescricao = DescricaoCobranca.TamanhoMaximo;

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

    /// <summary>PF a quem a cobrança é direcionada; definida na emissão e imutável. Nula na cobrança por link.</summary>
    public UsuarioId? DestinatarioUsuarioId { get; private set; }

    /// <summary>Tipo derivado: com destinatário é direcionada; sem, é por link (R5).</summary>
    public bool Direcionada => DestinatarioUsuarioId is not null;

    /// <summary>Evento da emissão, para a saída de eventos; não é persistido na cobrança (R8).</summary>
    public CobrancaEmitida? Emissao { get; private set; }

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

    /// <param name="lojistaNome">Nome do lojista para o evento <c>cobranca.emitida</c> (R8).</param>
    /// <param name="destinatario">PF da cobrança direcionada; nulo na cobrança por link (R5).</param>
    public static Cobranca Emitir(
        UsuarioId lojista,
        CarteiraId carteiraDestino,
        ValorMonetario valor,
        string descricao,
        CodigoCobranca codigo,
        DateTimeOffset agora,
        string lojistaNome,
        UsuarioId? destinatario = null)
    {
        ArgumentNullException.ThrowIfNull(valor);
        ArgumentNullException.ThrowIfNull(codigo);
        ArgumentException.ThrowIfNullOrWhiteSpace(descricao);
        ArgumentException.ThrowIfNullOrWhiteSpace(lojistaNome);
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
        };
        cobranca.Emissao = new CobrancaEmitida(EventoId.Novo(agora), cobranca.Id, lojista, lojistaNome, destinatario, cobranca.Valor, agora);
        return cobranca;
    }

    public Resultado Cancelar(DateTimeOffset agora)
    {
        if (Status != StatusCobranca.Pendente)
        {
            return Resultado.Falha(ErrosCobranca.NaoPendente);
        }

        Status = StatusCobranca.Cancelada;
        CanceladaEm = agora;
        return Resultado.Ok();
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
