using Bank.Modulos.Transferencias.Domain;
using Bank.Modulos.Contas.Domain.Bancos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;

namespace Bank.UnitTests;

/// <summary>
/// Usuário (Identidade) e carteira (Contas) de teste, criados juntos como no cadastro (specs/018-modulo-identidade,
/// research R6). Mantém para os dublês a forma que o <see cref="Usuario"/> tinha antes da extração (FR-022).
/// </summary>
internal sealed class UsuarioComCarteira
{
    private UsuarioComCarteira(Usuario usuario, Carteira carteira, Lancamento? lancamentoDeAbertura)
    {
        Usuario = usuario;
        Carteira = carteira;
        LancamentoDeAbertura = lancamentoDeAbertura;
    }

    public Usuario Usuario { get; }

    public Carteira Carteira { get; }

    /// <summary>Lançamento de abertura gravado pelo cadastro quando o saldo inicial é maior que zero.</summary>
    public Lancamento? LancamentoDeAbertura { get; }

    public UsuarioId Id => Usuario.Id;

    public string NomeCompleto => Usuario.NomeCompleto;

    public string Email => Usuario.Email;

    public string Documento => Usuario.Documento;

    public TipoConta TipoConta => Usuario.TipoConta;

    public string SenhaHash => Usuario.SenhaHash;

    public DateTimeOffset CriadoEm => Usuario.CriadoEm;

    public static UsuarioComCarteira Criar(
        string nomeCompleto, Email email, Documento documento, string senhaHash, ContaBancaria conta, decimal saldoInicial, DateTimeOffset agora)
    {
        var usuario = Usuario.Criar(nomeCompleto, email, documento, senhaHash, agora);
        var carteira = Carteira.Criar(usuario.Id, conta, saldoInicial, agora);
        var abertura = carteira.Saldo > 0 ? Lancamento.Abertura(carteira.Id, carteira.Saldo, agora) : null;
        return new UsuarioComCarteira(usuario, carteira, abertura);
    }

    /// <summary>Titular como o contrato de Identidade devolve.</summary>
    public TitularIdentidade ParaTitular() => new(Id, NomeCompleto, Email, Documento, TipoConta, CriadoEm);
}
