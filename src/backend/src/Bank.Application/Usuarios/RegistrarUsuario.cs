using Bank.Application.Abstracoes;
using Bank.Domain.Transferencias;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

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
/// (specs/018-modulo-identidade, research R6): Identidade valida e prepara o usuário; Contas abre a conta, com a carteira
/// e o lançamento de abertura (specs/019-modulo-contas, research R7); a unidade de trabalho confirma tudo junto (RN-04).
/// </summary>
public sealed class RegistrarUsuario(
    ICadastroIdentidade identidade,
    IUnidadeDeTrabalho unidade,
    IAberturaContas contas)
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
        await unidade.IniciarAsync(cancellationToken);

        // Só depois das validações e das verificações de duplicidade, para não gastar números à toa: Contas abre a conta
        // (número, carteira e lançamento de abertura) na mesma unidade de trabalho (specs/019-modulo-contas, research R7).
        var conta = await contas.AbrirAsync(new NovaConta(usuario.UsuarioId, usuario.TipoConta, usuario.CriadoEm), cancellationToken);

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
            conta.CarteiraId,
            usuario.NomeCompleto,
            usuario.Email,
            usuario.Documento,
            usuario.TipoConta,
            Dinheiro.NormalizarEscala(conta.Saldo),
            conta.Moeda));
    }
}
