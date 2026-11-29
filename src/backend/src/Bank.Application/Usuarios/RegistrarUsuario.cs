using Bank.Application.Abstracoes;
using Bank.Domain.Bancos;
using Bank.Domain.Carteiras;
using Bank.Domain.Transferencias;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Options;

namespace Bank.Application.Usuarios;

/// <summary>Dados de cadastro; todos opcionais para que ausências virem erros por campo (research R6).</summary>
public sealed record RegistrarUsuarioComando(
    string? NomeCompleto,
    string? Email,
    string? Documento,
    string? TipoConta,
    string? Senha);

public sealed record UsuarioRegistrado(
    UsuarioId UsuarioId,
    CarteiraId CarteiraId,
    string NomeCompleto,
    string Email,
    string Documento,
    TipoConta TipoConta,
    decimal SaldoInicial,
    string Moeda);

/// <summary>
/// Caso de uso de cadastro (US1 da spec 003), orquestrado entre Identidade e Contas numa única transação
/// (specs/018-modulo-identidade, research R6): Identidade valida e prepara o usuário; aqui nascem a carteira e o
/// lançamento de abertura; a unidade de trabalho confirma tudo junto (RN-04). A carteira nasce sempre como conta
/// corrente no banco 001, agência 0001, com o próximo número sequencial (specs/012-dados-bancarios-carteira, FR-005,
/// FR-006).
/// </summary>
public sealed class RegistrarUsuario(
    ICadastroIdentidade identidade,
    IUnidadeDeTrabalho unidade,
    IGeradorNumeroConta geradorNumeroConta,
    ICarteiraRepositorio carteiras,
    IOptions<SaldoInicialOptions> saldoInicial)
{
    public async Task<Resultado<UsuarioRegistrado>> ExecutarAsync(RegistrarUsuarioComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var preparado = await identidade.PrepararAsync(
            new NovoUsuario(comando.NomeCompleto, comando.Email, comando.Documento, comando.TipoConta, comando.Senha),
            cancellationToken);
        if (!preparado.Sucesso)
        {
            return Resultado.Falha<UsuarioRegistrado>(preparado.Erros);
        }

        var usuario = preparado.Valor;
        var saldo = usuario.TipoConta == TipoConta.PessoaFisica
            ? saldoInicial.Value.PessoaFisica
            : saldoInicial.Value.PessoaJuridica;

        await unidade.IniciarAsync(cancellationToken);

        // Só depois das validações e das verificações de duplicidade, para não gastar números à toa.
        var numeroConta = await geradorNumeroConta.ProximoAsync(cancellationToken);
        var conta = ContaBancaria.Nova(Banco.OneBank, ContaBancaria.AgenciaPadrao, numeroConta, TipoContaBancaria.ContaCorrente);
        var carteira = Carteira.Criar(usuario.UsuarioId, conta, saldo, usuario.CriadoEm);

        // Saldo de demonstração coberto por um lançamento, gravado junto (specs/006-transferencias, FR-016).
        var abertura = carteira.Saldo > 0 ? Lancamento.Abertura(carteira.Id, carteira.Saldo, usuario.CriadoEm) : null;
        carteiras.AdicionarNova(carteira, abertura);

        // A verificação prévia não cobre cadastros simultâneos; a base é a garantia final (FR-008).
        var confirmacao = await unidade.ConfirmarAsync(cancellationToken);
        if (!confirmacao.Sucesso)
        {
            var erro = identidade.ErroDeDuplicidade(confirmacao.Restricao!)
                ?? throw new InvalidOperationException($"Violação de unicidade inesperada ao cadastrar usuário: {confirmacao.Restricao}.");
            return Resultado.Falha<UsuarioRegistrado>(erro);
        }

        identidade.RegistrarConcluido(usuario);

        return Resultado.Ok(new UsuarioRegistrado(
            usuario.UsuarioId,
            carteira.Id,
            usuario.NomeCompleto,
            usuario.Email,
            usuario.Documento,
            usuario.TipoConta,
            Dinheiro.NormalizarEscala(carteira.Saldo),
            carteira.Moeda));
    }
}
