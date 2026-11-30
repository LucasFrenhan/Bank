# Contrato técnico: registro do bloco de mensageria e cadastro em Identidade

**Feature**: [../spec.md](../spec.md) · FR-001 a FR-010, FR-017 · research R2, R3, R10

## `Bank.SharedKernel.Mensageria` (referenciado só pelos hosts e pelos testes)

```csharp
namespace Bank.SharedKernel.Mensageria;

public static class RegistroMensageria
{
    /// API e Worker: MensageriaDbContext na conexão compartilhada (inscrito na unidade de trabalho) e
    /// ISaidaDeEventos (gravação no outbox).
    public static IServiceCollection AddMensageria(this IServiceCollection servicos, IConfiguration configuracao);

    /// Só API: inscreve MensageriaDbContext nas migrations da inicialização, com o histórico legado
    /// public.__EFMigrationsHistory e a conversão AssumirOutboxDoNucleoAntigo.
    public static IServiceCollection AddMensageriaApi(this IServiceCollection servicos, IConfiguration configuracao);

    /// Só Worker: opções (seção "Mensageria", validadas na partida), conexão, estado, telemetria, topologia,
    /// despachante do outbox e um consumidor por AssinaturaDeEventos registrada pelos módulos.
    public static IServiceCollection AddMensageriaWorker(this IServiceCollection servicos);
}
```

Tipos públicos usados pelo Worker (mesma forma de hoje, namespace novo):

- `MensageriaOptions` (seção `Mensageria`);
- `EstadoMensageria` (`Pronto` e `Consumidores`, para `/health/pronto`);
- `TelemetriaMensageria.Nome` (`"Bank.Mensageria"`, fonte e medidor).

Todo o resto é `internal`.

Composição dos hosts:

```csharp
// Bank.Api/Program.cs
builder.Services
    .AddMensageria(builder.Configuration)
    .AddMensageriaApi(builder.Configuration)
    .AddModulos(builder.Configuration);       // + resto igual

// Bank.Worker/Program.cs
builder.Services
    .AddMensageria(builder.Configuration)
    .AddMensageriaWorker()
    .AddModulos(builder.Configuration);
```

`AddMensageria` vem antes de `AddModulos` nos dois hosts. Assim, a ordem de gravação da unidade de
trabalho e a ordem das migrations ficam como hoje (research R5 e R8).

## Cadastro no módulo Identidade

- Rota, contrato HTTP e respostas: os de `specs/003-usuarios-carteiras/contracts/usuarios-carteiras-api.md`,
  sem mudança.
- `POST /api/v1/autenticacao/registrar` é mapeado por `ModuloIdentidade.MapModuloIdentidade`, no
  grupo `/api/v1/autenticacao` com a tag `Autenticação`, nome `Registrar`, `201` com `Location`
  `/api/v1/carteiras/minha`, `400` de validação e `409`.
- Caso de uso interno: `Bank.Modulos.Identidade.Application.Usuarios.RegistrarUsuario`. Ele usa
  `ICadastroIdentidade` (agora interno) e `IAberturaContas` (contrato de Contas) numa
  `IUnidadeDeTrabalho`.

### Mudança no contrato público de Identidade

| Tipo | Antes | Depois |
| --- | --- | --- |
| `ICadastroIdentidade` | `Bank.Modulos.Identidade.Contratos` (público) | `Bank.Modulos.Identidade.Application.Usuarios` (interno) |
| `NovoUsuario` | público | interno, mesmo namespace acima |
| `UsuarioPreparado` | público | interno, mesmo namespace acima |

Nenhum outro módulo usa esses tipos (verificado em `1918b2e`). Princípio V: contrato interno ao
processo, ajustado no mesmo PR.

### Dependência nova entre módulos

`Bank.Modulos.Identidade` → `Bank.Modulos.Contas.Contratos` (`IAberturaContas`, `NovaConta`,
`ContaAberta`, `CarteiraId`). Contas não ganha nenhuma dependência de Identidade (FR-004).
