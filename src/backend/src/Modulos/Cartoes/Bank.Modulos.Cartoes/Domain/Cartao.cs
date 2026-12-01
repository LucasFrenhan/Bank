using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Cartão de crédito da Pessoa Física, um por usuário e com bandeira imutável
/// (specs/014-cartao-credito-cobrancas, FR-002 a FR-006). Número e CVV não são gravados: são
/// derivados quando necessários (research R1). O limite é da bandeira externa (specs/025-bandeira-externa, RN-08): o Bank
/// guarda só a cópia versionada do disponível, para exibir (R8). O cartão nasce pendente de registro na bandeira (R6).
/// </summary>
internal sealed class Cartao
{
    public const int MaximoVariacao = 4;

    private Cartao()
    {
    }

    public CartaoId Id { get; private set; }

    public UsuarioId UsuarioId { get; private set; }

    public string CodigoBandeira { get; private set; } = string.Empty;

    public string NomeImpresso { get; private set; } = string.Empty;

    public string UltimosDigitos { get; private set; } = string.Empty;

    public int ValidadeAno { get; private set; }

    public int ValidadeMes { get; private set; }

    /// <summary>Entra na derivação do número; cresce se o número anterior já existir (R1).</summary>
    public int Variacao { get; private set; }

    /// <summary>HMAC do número: garante unicidade sem permitir recuperá-lo (R1).</summary>
    public string ImpressaoDigital { get; private set; } = string.Empty;

    /// <summary>Limite escolhido pelo cliente (specs/025-bandeira-externa, FR-012); vai no registro na bandeira.</summary>
    public decimal LimiteTotal { get; private set; }

    public EstadoCartao Estado { get; private set; }

    /// <summary>Cópia do disponível informado pela bandeira, só para exibir (R8); pode ser negativa (confirmação tardia).</summary>
    public decimal LimiteDisponivelInformado { get; private set; }

    /// <summary>Versão da cópia; só aumenta (R8).</summary>
    public long VersaoLimite { get; private set; }

    public DateTimeOffset? RegistradoEm { get; private set; }

    /// <summary>Id do cartão na bandeira, gerado por ela no registro (R3).</summary>
    public CartaoBandeiraId? CartaoBandeiraId { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public ValidadeCartao Validade => ValidadeCartao.Reconstituir(ValidadeAno, ValidadeMes);

    public static Cartao Emitir(
        CartaoId id,
        UsuarioId usuarioId,
        Bandeira bandeira,
        string nomeTitular,
        ValidadeCartao validade,
        int variacao,
        string ultimosDigitos,
        string impressaoDigital,
        decimal limiteTotal,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(bandeira);
        ArgumentException.ThrowIfNullOrWhiteSpace(nomeTitular);
        ArgumentNullException.ThrowIfNull(validade);
        ArgumentException.ThrowIfNullOrWhiteSpace(ultimosDigitos);
        ArgumentException.ThrowIfNullOrWhiteSpace(impressaoDigital);
        ArgumentOutOfRangeException.ThrowIfNegative(variacao);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(variacao, MaximoVariacao);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limiteTotal);

        return new Cartao
        {
            Id = id,
            UsuarioId = usuarioId,
            CodigoBandeira = bandeira.Codigo,
            NomeImpresso = nomeTitular.Trim().ToUpperInvariant(),
            UltimosDigitos = ultimosDigitos,
            ValidadeAno = validade.Ano,
            ValidadeMes = validade.Mes,
            Variacao = variacao,
            ImpressaoDigital = impressaoDigital,
            LimiteTotal = Dinheiro.NormalizarEscala(limiteTotal),
            Estado = EstadoCartao.PendenteRegistro,
            LimiteDisponivelInformado = Dinheiro.NormalizarEscala(limiteTotal),
            VersaoLimite = 0,
            CriadoEm = agora,
        };
    }

    /// <summary>Registrado na bandeira: grava o id dela, a cópia do limite e o instante; só a partir de pendente (R6).</summary>
    public void Ativar(CartaoBandeiraId cartaoBandeiraId, LimiteInformado limite, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(limite);
        if (Estado != EstadoCartao.PendenteRegistro)
        {
            throw new InvalidOperationException("Só um cartão pendente de registro pode ser ativado.");
        }

        Estado = EstadoCartao.Ativo;
        CartaoBandeiraId = cartaoBandeiraId;
        RegistradoEm = agora;
        LimiteDisponivelInformado = Dinheiro.NormalizarEscala(limite.Disponivel);
        VersaoLimite = limite.Versao;
    }

    /// <summary>Atualiza a cópia só com uma versão maior que a guardada (R8); devolve se aplicou.</summary>
    public bool AtualizarLimite(LimiteInformado limite)
    {
        ArgumentNullException.ThrowIfNull(limite);
        if (limite.Versao <= VersaoLimite)
        {
            return false;
        }

        LimiteDisponivelInformado = Dinheiro.NormalizarEscala(limite.Disponivel);
        VersaoLimite = limite.Versao;
        return true;
    }
}
