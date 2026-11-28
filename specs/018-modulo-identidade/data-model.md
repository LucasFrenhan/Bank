# Data Model: Módulo Identidade

**Spec**: [spec.md](spec.md) · **Research**: [research.md](research.md)

Esta é uma refatoração: as regras de cada entidade não mudam. O documento registra onde cada
coisa passa a morar, o que muda de forma e o estado do banco depois da migração.

## Entidades de Identidade (módulo, internas)

### Usuario (raiz de agregado)

`Bank.Modulos.Identidade.Domain.Usuarios.Usuario`, tabela `identidade.usuarios`.

| Campo | Tipo | Coluna | Regras (inalteradas) |
| --- | --- | --- | --- |
| `Id` | `UsuarioId` (contrato) | `id uuid` PK `pk_usuarios` | UUIDv7 pelo instante do cadastro |
| `NomeCompleto` | `string` | `nome_completo varchar(150)` | 1 a 150 caracteres após o trim |
| `Email` | `string` | `email` | normalizado; único `ux_usuarios_email` |
| `Documento` | `string` | `documento` | CPF/CNPJ normalizado; único `ux_usuarios_documento` |
| `TipoConta` | `TipoConta` (contrato) | `tipo_conta varchar(20)` | imutável; `ck_usuarios_tipo_conta` |
| `SenhaHash` | `string` | `senha_hash text` | hash do ASP.NET Core Identity; rehash no login |
| `CriadoEm` | `DateTimeOffset` | `criado_em` | instante do cadastro, o mesmo da carteira |

**Muda**:
- saem `Carteira` e `LancamentoDeAbertura`;
- `Criar(nome, email, documento, senhaHash, agora)` perde `conta` e `saldoInicial`;
- a FK `fk_carteiras_usuarios` deixa de ser configurada aqui.

Os value objects `Email`, `Documento`, `Cpf`, `Cnpj` e `PoliticaSenha`, os erros `ErrosUsuario` e
o `TiposConta.Converter` vêm junto, internos.

### Sessao e CredencialRenovacao

`Bank.Modulos.Identidade.Domain.Sessoes`, tabelas `identidade.sessoes` e
`identidade.credenciais_renovacao`. Mudam de lugar sem nenhuma outra mudança: colunas, índices
(`ix_sessoes_usuario_id`, `ix_sessoes_expira_em`, `ix_sessoes_revogada_em`,
`ux_credenciais_renovacao_hash`, `ux_credenciais_renovacao_ativa`), checks e FKs
(`fk_sessoes_usuarios` com cascade e `fk_credenciais_renovacao_sessoes` com cascade), todos dentro
do schema `identidade`. `SessaoId`, `HashCredencial`, `LimitesSessao`, `MotivoRevogacao` e
`ErrosSessao` vêm junto.

### Permissões

`Permissao` e `PermissoesPorPerfil` vão para o contrato, com a mesma matriz.

| Perfil | Permissões |
| --- | --- |
| `PessoaFisica` | `RealizarTransferencia`, `ReceberTransferencia`, `PagarCobrancaCartao`, `UsarCartaoCredito` |
| `PessoaJuridica` | `ReceberTransferencia`, `GerarCobrancaCartao`, `GerenciarRecebiveis` |

## Contrato público (DTOs)

Detalhes em [contracts/contrato-publico-identidade.md](contracts/contrato-publico-identidade.md).

| DTO | Campos | Substitui |
| --- | --- | --- |
| `TitularIdentidade` | `UsuarioId`, `NomeCompleto`, `Email`, `Documento`, `TipoConta`, `CriadoEm` | `DadosTitular` |
| `UsuarioEncontrado` | `UsuarioId`, `Nome`, `Documento`, `TipoConta` | `Destinatario` (sem a carteira) |
| `NovoUsuario` | `NomeCompleto?`, `Email?`, `Documento?`, `TipoConta?`, `Senha?` | `RegistrarUsuarioComando` (só a parte de Identidade) |
| `UsuarioPreparado` | `UsuarioId`, `NomeCompleto`, `Email`, `Documento`, `TipoConta`, `CriadoEm` | parte de `UsuarioRegistrado` |

## Núcleo antigo: o que muda

| Elemento | Mudança |
| --- | --- |
| `Carteira`, `Cartao`, `Cobranca` (lojista e pagador), `AutorizacaoCartao`, `Recebivel`, `NotificacaoAuditoria` | só o `using` de `UsuarioId`; as configurações perdem `HasOne<Usuario>()`; colunas e índices continuam |
| `RegistrarUsuario` | orquestra o cadastro (research R6); `UsuarioRegistrado` com os mesmos campos |
| `IUsuarioRepositorio`, `IUsuarioConsultas`, `DadosTitular`, `Destinatario`, `IEmissorToken`, `IHasherSenha`, `ISessaoRepositorio`, `IGeradorCredencial`, `ILimpezaSessoes` | saem do núcleo antigo (vão para o módulo ou são substituídas pelo contrato) |
| `IUnidadeDeTrabalho` (núcleo) | passa a se chamar `IUnidadeDeTrabalhoNucleo` e vira adaptador da genérica (research R3) |
| `ICarteiraRepositorio` | ganha a inclusão da carteira nova e do lançamento de abertura no cadastro |
| `CarteiraDoTitular` (novo) | implementa `ICarteiraDoTitular` (research R5) |
| `BankDbContext` | perde `Usuarios`, `Sessoes` e `CredenciaisRenovacao` e é registrado por `AddContextoDeDados` |

## Unidade de trabalho genérica

`Bank.SharedKernel.Aplicacao`:

```text
IUnidadeDeTrabalho
  IniciarAsync(ct)
  ConfirmarAsync(ct) → Confirmacao
  DesfazerAsync(ct)

Confirmacao
  Sucesso: bool
  Restricao: string?      // nome da restrição única violada; null quando Sucesso
  Ok                      // instância de sucesso
  Duplicidade(restricao)  // fábrica
```

Estados: `Sem transação` → `IniciarAsync` → `Em andamento` → (`ConfirmarAsync` ok → `Sem
transação`) | (`ConfirmarAsync` com duplicidade → desfeita → `Sem transação`) | (`DesfazerAsync`
→ `Sem transação`). `IniciarAsync` em andamento e `ConfirmarAsync` sem transação lançam
`InvalidOperationException`, como hoje.

Contrato em [contracts/unidade-de-trabalho.md](contracts/unidade-de-trabalho.md).

## Banco depois da migração

```text
schema identidade
├── usuarios                 (pk_usuarios, ux_usuarios_email, ux_usuarios_documento, ck_usuarios_tipo_conta)
├── sessoes                  (fk_sessoes_usuarios → identidade.usuarios, cascade)
├── credenciais_renovacao    (fk_credenciais_renovacao_sessoes → identidade.sessoes, cascade)
└── __EFMigrationsHistory    (LinhaDeBase, MoverParaSchemaIdentidade)

schema public (núcleo antigo)
├── carteiras.usuario_id                 ux_carteiras_usuario_id         (sem FK)
├── cartoes.usuario_id                   ux_cartoes_usuario_id           (sem FK)
├── cobrancas.lojista_usuario_id         ix_cobrancas_lojista            (sem FK)
├── cobrancas.pagador_usuario_id         ix_cobrancas_pagador_usuario_id (sem FK)
├── autorizacoes_cartao.pagador_usuario_id  índice composto atual        (sem FK)
├── recebiveis.lojista_usuario_id        índices compostos atuais        (sem FK)
├── notificacoes_auditoria.usuario_destino_id  ix_..._usuario_destino_id (sem FK)
├── ... demais tabelas sem mudança
└── __EFMigrationsHistory    (+ RemoverDependenciasDeIdentidade)
```

Nenhuma FK liga `identidade` a outro schema (SC-006). Os nomes de restrição de Identidade não
mudam, então a tradução de duplicidade (`ux_usuarios_email`, `ux_usuarios_documento`) continua
estável.
