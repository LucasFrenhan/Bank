using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;

namespace Bank.Modulos.Identidade.Application.Usuarios;

/// <summary>
/// Consulta dos dados cadastrais do titular autenticado (specs/005-usuarios-me, US1). Sem logs:
/// e-mail e documento não podem ir para a telemetria (FR-006).
/// </summary>
internal sealed class ObterTitular(IConsultasIdentidade consultas)
{
    public async Task<Resultado<TitularIdentidade>> ExecutarAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        var titular = await consultas.ObterTitularAsync(usuarioId, cancellationToken);

        return titular is null
            ? Resultado.Falha<TitularIdentidade>(ErrosUsuario.NaoEncontrado)
            : Resultado.Ok(titular);
    }
}
