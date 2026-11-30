using Bank.Modulos.Identidade.Application.Abstracoes;
using Bank.Modulos.Identidade.Application.Observabilidade;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Identidade.Application.Usuarios;

/// <summary>
/// Parte de Identidade do cadastro (US1 da spec 003; specs/018-modulo-identidade, research R6): valida todos os
/// campos, garante unicidade de e-mail e documento e inclui o usuário na unidade de trabalho do escopo.
/// <see cref="RegistrarUsuario"/> abre a conta e confirma tudo numa transação (RN-04; specs/024-remover-nucleo-antigo, R2).
/// </summary>
internal sealed partial class CadastroIdentidade(
    IUsuarioRepositorio repositorio,
    IHasherSenha hasherSenha,
    TimeProvider relogio,
    MetricasUsuarios metricas,
    ILogger<CadastroIdentidade> logger) : ICadastroIdentidade
{
    /// <summary>Restrições únicas de <c>usuarios</c> (mesmos nomes do mapeamento).</summary>
    internal const string IndiceEmail = "ux_usuarios_email";
    internal const string IndiceDocumento = "ux_usuarios_documento";

    public async Task<Resultado<UsuarioPreparado>> PrepararAsync(NovoUsuario novo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(novo);

        var validacao = Validar(novo);
        if (!validacao.Sucesso)
        {
            return Resultado.Falha<UsuarioPreparado>(validacao.Erros);
        }

        var (nome, email, documento) = validacao.Valor;

        if (await repositorio.ExisteEmailAsync(email.Valor, cancellationToken))
        {
            return Resultado.Falha<UsuarioPreparado>(ErrosUsuario.EmailJaCadastrado);
        }

        if (await repositorio.ExisteDocumentoAsync(documento.Valor, cancellationToken))
        {
            return Resultado.Falha<UsuarioPreparado>(ErrosUsuario.DocumentoJaCadastrado);
        }

        var usuario = Usuario.Criar(nome, email, documento, hasherSenha.GerarHash(novo.Senha!), relogio.GetUtcNow());

        // A verificação prévia não cobre cadastros simultâneos; a base é a garantia final (FR-008), na confirmação.
        repositorio.Adicionar(usuario);

        return Resultado.Ok(new UsuarioPreparado(
            usuario.Id, usuario.NomeCompleto, usuario.Email, usuario.Documento, usuario.TipoConta, usuario.CriadoEm));
    }

    public Erro? ErroDeDuplicidade(string restricao) => restricao switch
    {
        IndiceEmail => ErrosUsuario.EmailJaCadastrado,
        IndiceDocumento => ErrosUsuario.DocumentoJaCadastrado,
        _ => null,
    };

    public void RegistrarConcluido(UsuarioPreparado usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        metricas.RegistrarCadastro(usuario.TipoConta);
        LogUsuarioRegistrado(logger, usuario.UsuarioId.Valor, usuario.TipoConta);
    }

    /// <summary>Acumula os erros de todos os campos em uma única resposta (FR-011).</summary>
    private static Resultado<(string Nome, Email Email, Documento Documento)> Validar(NovoUsuario novo)
    {
        var erros = new List<Erro>();

        var nome = Usuario.ValidarNome(novo.NomeCompleto);
        erros.AddRange(nome.Erros);

        var email = Email.Criar(novo.Email);
        erros.AddRange(email.Erros);

        var tipoConta = TiposConta.Converter(novo.TipoConta);
        erros.AddRange(tipoConta.Erros);

        Resultado<Documento>? documento = null;
        if (tipoConta.Sucesso)
        {
            documento = Documento.Criar(novo.Documento, tipoConta.Valor);
            erros.AddRange(documento.Erros);
        }
        else
        {
            erros.AddRange(Documento.ValidarSemTipo(novo.Documento).Erros);
        }

        erros.AddRange(PoliticaSenha.Validar(novo.Senha));

        return erros.Count > 0
            ? Resultado.Falha<(string, Email, Documento)>(erros)
            : Resultado.Ok((nome.Valor, email.Valor, documento!.Valor));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Usuário {UsuarioId} cadastrado com conta {TipoConta}")]
    private static partial void LogUsuarioRegistrado(ILogger logger, Guid usuarioId, TipoConta tipoConta);
}
