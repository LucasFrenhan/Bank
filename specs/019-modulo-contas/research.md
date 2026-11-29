# Research: Módulo Contas

**Spec**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md)

Decisões técnicas da extração de Contas. Cada item traz a decisão, o porquê e as alternativas
rejeitadas. O ponto de partida é a `main` depois do PR #77 (spec 018), que já tem:

- a unidade de trabalho genérica, com transação compartilhada;
- o formato de módulo 1.1.0;
- as regras MOD-01 a MOD-07;
- o padrão de migração por módulo.

## R1. Ordem: as fases da origem do lançamento acontecem antes da extração

**Decisão**: as quatro fases da RN-03 rodam primeiro, ainda no núcleo antigo, com
`BankDbContext`. Só depois começa a extração para o módulo. As fases são migrations e commits do
núcleo antigo, e a suíte fica verde ao fim de cada uma.

**Por quê**:

- Durante as fases 1 a 3, o lançamento ainda precisa conhecer `TransferenciaId`, `FaturaId` e
  `RecebivelId`, porque grava nas colunas antigas. No núcleo antigo isso é permitido. Dentro do
  módulo seria uma violação MOD-03 sem exceção possível.
- A extração fica igual à da spec 018: tirar FKs, criar a linha de base e mover o schema. Não se
  misturam duas mudanças de dados na mesma migration.
- Cada fase é verificável isoladamente: suíte verde e teste de migração do passo.

**Alternativas rejeitadas**:

- Fases dentro do módulo, como migrations de `ContasDbContext`: o módulo teria de referenciar tipos
  do núcleo antigo nas fases 1 a 3, o que viola o MOD-03.
- Extrair primeiro e fazer as fases depois: o módulo nasceria dependente dos três tipos.

## R2. As quatro fases: o que muda em cada uma

| Fase | Migration (núcleo antigo) | Código |
| --- | --- | --- |
| 1. Expandir | `AdicionarOrigemAosLancamentos`: adiciona `tipo_origem varchar(20) NULL` e `origem_id uuid NULL`. Preenche a origem a partir das três colunas e cria `ux_lancamentos_origem` | `Lancamento` ganha `TipoOrigem?` e `OrigemId?`, ainda não preenchidos pelas fábricas |
| 2. Gravar nos dois formatos | nenhuma | As fábricas preenchem a origem e as colunas antigas. O extrato passa a achar a transferência por `origem_id` |
| 3. Parar de gravar nas antigas | `DeixarDeExigirColunasAntigasDeOrigem`: troca `ck_lancamentos_origem_coerente`, a restrição que exige as colunas antigas, por `ck_lancamentos_origem` e `ck_lancamentos_tipo_origem` | As fábricas deixam de preencher as colunas antigas. As propriedades continuam mapeadas, sem escrita |
| 4. Contrair | `RemoverColunasAntigasDeOrigem`: remove as 3 FKs, os índices `ix_lancamentos_transferencia_id`, `ux_lancamentos_fatura_id` e `ux_lancamentos_recebivel_id` e as 3 colunas | As propriedades antigas saem do `Lancamento`. `InserirLancamentoDeAbertura.sql` deixa de citar `transferencia_id` |

Detalhes:

- **Preenchimento e imutabilidade**: o trigger `tg_lancamentos_imutavel` barra o `UPDATE`. Por
  isso, o arquivo `Sql/Migracoes/PreencherOrigemDosLancamentos.sql`, lido pela migration da fase 1,
  executa `ALTER TABLE lancamentos DISABLE TRIGGER tg_lancamentos_imutavel`, o `UPDATE` e o `ENABLE
  TRIGGER`. Nada disso fica como string no C# (constituição, Restrições Técnicas), e tudo roda na
  transação da migration, porque o Npgsql aplica cada migration numa transação. Se algo falhar, o
  rollback restaura o trigger: ele nunca fica desligado depois da migration (FR-018). Os `Down` das
  fases 3 e 4 preenchem as colunas antigas do mesmo jeito, com
  `Sql/Migracoes/PreencherColunasAntigasDeOrigem.sql`.
- **Fase 1, unicidade**: `ux_lancamentos_origem` (`tipo_origem`, `origem_id`, `direcao`) com
  `WHERE origem_id IS NOT NULL` nasce já na expansão, porque o preenchimento é completo. Os índices
  antigos continuam até a fase 4, e as duas regras convivem sem conflito.
- **Fase 3**: sem remover a restrição antiga, um lançamento de transferência sem
  `transferencia_id` violaria `ck_lancamentos_origem_coerente`. Ela sai antes de o código parar de
  gravar, e na mesma migration entram `ck_lancamentos_origem` e `ck_lancamentos_tipo_origem`. A
  migration valida as linhas existentes ao criar os `CHECK`: todo lançamento já tem origem desde a
  fase 1 (preenchimento) e a fase 2 (escrita dupla). Se houver uma linha sem origem, ela falha e
  nada muda.
- **Ajuste da implementação**: o plano punha as duas restrições novas na fase 4 (RN-03, passo 4).
  Isso deixaria a coerência sem nenhuma restrição entre as fases 3 e 4, e `RestricoesCartoesTests`
  mostrou o buraco. Elas foram antecipadas para a fase 3 (Princípio IV). A fase 4 fica só com a
  contração: colunas, FKs e índices antigos.
- **Commits**: um por fase, nesta ordem. É assim que as fases 2 e 3 aparecem no histórico, como
  decidido na clarificação.

**Alternativas rejeitadas**:

- Criar o `CHECK` novo já na fase 1: os lançamentos gravados pelo código da fase 1, antes da fase
  2, ficariam sem origem.
- Preencher com `session_replication_role = replica` na migration: isso também desliga as FKs e
  exige superusuário. `DISABLE TRIGGER` desliga só o trigger da tabela.

## R3. Modelo da origem

**Decisão** (clarificação: coluna própria):

- `tipo_origem varchar(20)` com os valores `Transferencia`, `Fatura` e `Recebivel` (enum
  `TipoOrigem`, gravado como texto como os outros enums) e `origem_id uuid`.
- `ck_lancamentos_tipo_origem`: `tipo_origem IS NULL OR tipo_origem IN ('Transferencia', 'Fatura',
  'Recebivel')`.
- `ck_lancamentos_origem`, com `IS NOT DISTINCT FROM` para não aceitar `NULL` por acidente:
  - `(tipo = 'Abertura') = (origem_id IS NULL)`;
  - `(tipo_origem IS NULL) = (origem_id IS NULL)`;
  - `(tipo = 'Transferencia') = (tipo_origem IS NOT DISTINCT FROM 'Transferencia')`;
  - `(tipo = 'PagamentoFatura') = (tipo_origem IS NOT DISTINCT FROM 'Fatura')`;
  - `(tipo IN ('LiquidacaoRecebivel', 'AntecipacaoRecebivel')) = (tipo_origem IS NOT DISTINCT FROM
    'Recebivel')`.
- `ux_lancamentos_origem` (`tipo_origem`, `origem_id`, `direcao`) com `WHERE origem_id IS NOT NULL`.
  Cobre:
  - uma saída por fatura;
  - uma entrada por recebível (liquidação e antecipação são excludentes: mesma origem e mesma
    direção);
  - uma saída e uma entrada por transferência.
- O identificador da origem é tipado (`OrigemId`), como as demais referências entre agregados (constituição,
  identificadores tipados). `TipoOrigem` diz de que operação ele é. Ajustado na implementação, porque
  `IdentificadoresTipadosTests` recusa `Guid` cru em propriedades de domínio terminadas em `Id`.
- No contrato, o tipo de origem é **derivado** do tipo da movimentação (`TipoLancamento`), e quem
  chama informa só o identificador. O banco guarda os dois, e a restrição confere a coerência.

**Duplicidade** (clarificação: avisa duplicidade): uma repetição viola `ux_lancamentos_origem` na
confirmação. A unidade genérica devolve `Confirmacao.Duplicidade("ux_lancamentos_origem")`. O nome
fica público em `RestricoesContas.OrigemDuplicada`, no contrato. Hoje nenhum chamador espera essa
duplicidade, porque o estado da própria operação já impede a repetição. Por isso, os adaptadores do
núcleo antigo continuam tratando-a como falha inesperada (500), o mesmo comportamento atual para
`ux_lancamentos_fatura_id` e `ux_lancamentos_recebivel_id`.

**Alternativas rejeitadas**:

- Deduzir o tipo de origem de `tipo`: descartada na clarificação.
- Um índice por tipo de origem: seriam três regras para uma só.

## R4. Contrato de movimentação

**Decisão**: `IMovimentacaoContas`, no contrato (detalhes em
[contracts/contrato-publico-contas.md](contracts/contrato-publico-contas.md)):

- `BloquearAsync(IReadOnlyCollection<CarteiraId>)`:
  - executa `FOR UPDATE` em ordem de identificador e devolve as carteiras encontradas
    (identificador, usuário e saldo);
  - a transferência usa para bloquear as duas carteiras antes de mexer em qualquer uma (FR-004).
- `DebitarAsync(Movimentacao)`: devolve `Resultado` (falha com `ErrosContas.SaldoInsuficiente`,
  sem alterar nada).
- `CreditarAsync(Movimentacao)`.
- `Movimentacao(CarteiraId, decimal Valor, TipoLancamento Tipo, OrigemId OrigemId, string? Descricao,
  DateTimeOffset Em)`:
  - `Tipo` não pode ser `Abertura`;
  - `Descricao` tem no máximo `Movimentacao.TamanhoMaximoDescricao` (200, o tamanho da coluna);
  - violar essas regras é erro de programação (`ArgumentException`).
- Débito e crédito exigem uma unidade de trabalho iniciada (`InvalidOperationException` sem ela).
  Eles bloqueiam a carteira se ela ainda não estiver bloqueada naquela transação (`FOR UPDATE`, que
  é reentrante), aplicam a regra de saldo na entidade `Carteira` e acrescentam o lançamento ao
  `ContasDbContext`, que a unidade grava na confirmação. Nada é gravado antes de `ConfirmarAsync`.
- A ordem de bloqueio de cada caso de uso não muda. O débito ou crédito é chamado no mesmo ponto
  em que hoje se chama `ICarteiraRepositorio.BloquearAsync`, então a sequência cobrança → cartão →
  recebível → carteira (spec 014, R8) continua igual.
- A concorrência otimista por `xmin` continua no mapeamento da carteira, agora no módulo.

**Alternativas rejeitadas**:

- Expor a entidade `Carteira` no contrato: o contrato usaria o domínio, o que viola o MOD-01.
- Movimentação que abre e confirma a própria transação: quebra o Princípio IV.
- Exigir que quem chama bloqueie antes de debitar: seria uma chamada a mais em três casos de uso,
  sem ganho. Só a transferência precisa bloquear duas carteiras em ordem.

## R5. Transferência pelo contrato

**Decisão**:

- `Transferencia.Executar` deixa de receber `Carteira`. Ele passa a receber os identificadores e
  os usuários das duas carteiras, checa a autotransferência e devolve transferência e evento.
- `ExecucaoTransferencia` perde `Saida` e `Entrada`. `Lancamento.DeTransferencia` sai do domínio
  do núcleo antigo.
- `RealizarTransferencia`, dentro da transação:
  1. `contas.BloquearAsync([origem, destino])`;
  2. `Transferencia.Executar`;
  3. `contas.DebitarAsync`, com tipo `Transferencia` e origem igual ao id da transferência; se
     falhar, devolve o erro de saldo;
  4. `contas.CreditarAsync`;
  5. `unidade.Adicionar(transferência, evento)`;
  6. `ConfirmarAsync`.
- `UnidadeDeTransferencia` vira adaptador da unidade genérica, como a unidade do núcleo na spec
  018:
  - inicia e confirma pela genérica;
  - traduz `TransferenciaConfiguracao.IndiceChave` em `ResultadoConfirmacao.ChaveDuplicada`;
  - qualquer outra restrição é falha inesperada;
  - `BloquearCarteirasAsync` sai da interface.
- Hoje a transação dela é só do `BankDbContext` (`BeginTransactionAsync`). Com carteiras e
  lançamentos em outro contexto, ela precisa ser a compartilhada, senão a transferência deixa de ser
  atômica.

**Ordem e isolamento**:

- `ReadCommitted`, como antes.
- Bloqueio das duas carteiras em ordem de identificador antes de qualquer leitura de soma diária,
  como hoje.
- A soma do limite diário continua depois do bloqueio da origem (spec 009, R3).

**Alternativas rejeitadas**: manter `Carteira` no domínio de Transferências, por meio de um tipo do
contrato que imitasse a entidade, porque a regra de saldo ficaria duplicada.

## R6. Fatura, antecipação e liquidação

**Decisão**:

- `PagarFatura` troca `carteiras.BloquearAsync` + `carteira.Debitar` + `Lancamento.DePagamentoFatura`
  por `contas.DebitarAsync`:
  - tipo `PagamentoFatura`, origem igual ao id da fatura;
  - a descrição "Pagamento da fatura MM/AAAA" passa a ser montada em Cartões (`Fatura`);
  - a falha continua virando `ErrosFatura.SaldoInsuficiente`, com o `detail` da fatura.
- `AnteciparRecebivel` e `ProcessarDia.LiquidarAsync` trocam por `contas.CreditarAsync`:
  - tipo `AntecipacaoRecebivel` ou `LiquidacaoRecebivel`, origem igual ao id do recebível;
  - a descrição ("Antecipação: …" ou "Recebimento: …", cortada em 200) passa a ser montada em
    `Recebivel`.
- `ICarteiraRepositorio` desaparece do núcleo antigo.
- `ErrosFatura.SaldoInsuficiente` passa a usar `ErrosContas.SaldoInsuficiente.Codigo`, com o mesmo
  código e o mesmo texto.

## R7. Abertura de conta no cadastro

**Decisão**: `IAberturaContas.AbrirAsync(NovaConta(UsuarioId, TipoConta, DateTimeOffset CriadoEm))`
devolve `ContaAberta(CarteiraId, decimal Saldo, string Moeda)`. Exige unidade iniciada. Por dentro:

1. pega o próximo número da sequência;
2. monta `ContaBancaria.Nova(001, 0001, número, ContaCorrente)`;
3. cria a `Carteira` com o saldo de demonstração por perfil;
4. cria o lançamento de abertura, se o saldo for maior que zero;
5. adiciona tudo ao contexto, sem gravar.

- `RegistrarUsuario` continua no núcleo antigo, orquestrando: `ICadastroIdentidade.PrepararAsync`
  → `IniciarAsync` → `contas.AbrirAsync` (o número só sai depois das validações) → `ConfirmarAsync`.
  A tradução das duplicidades de Identidade não muda.
- `SaldoInicialOptions`, o validador e a seção `Carteiras:SaldoInicial` vão para o módulo, sem
  mudar nome de chave nem validação.
- `IGeradorNumeroConta` e `ObterProximoNumeroConta.sql` vão para o módulo, como internos.

## R8. Consultas e extrato

**Decisão**: `IConsultasContas`, no contrato:

- `ObterCarteiraDoUsuarioAsync(UsuarioId)` devolve `CarteiraDoUsuario(CarteiraId, UsuarioId,
  Saldo, Moeda, AtualizadoEm, DadosContaBancaria)`. São só dados de Contas, sem o nome do titular.
- `ObterUsuariosDasCarteirasAsync(IReadOnlyCollection<CarteiraId>)` devolve um dicionário
  carteira → usuário. Substitui os joins com `carteiras` do comprovante (`TransferenciaRepositorio`)
  e do extrato.
- `ObterRazaoAsync(CarteiraId, DirecaoLancamento?, deslocamento, quantidade)` devolve
  `PaginaRazao(Itens, TotalItens)`, com `ItemRazao(LancamentoId, Tipo, Direcao, OrigemLancamento?,
  Valor, Descricao, CriadoEm)`. A ordem e o total são os de hoje (índice `ix_lancamentos_extrato`).

**Contraparte do extrato**: o caso de uso `ObterExtrato` continua em Transferências, no núcleo
antigo, e na rota `/transferencias/extrato`. `ExtratoConsultas`, também no núcleo antigo, compõe:

1. a página do razão vem de `IConsultasContas.ObterRazaoAsync`;
2. os itens com origem `Transferencia` buscam as transferências da página em `transferencias`, em
   lote;
3. a carteira da contraparte é a outra ponta;
4. o usuário dela vem de `ObterUsuariosDasCarteirasAsync`;
5. o titular vem de `IConsultasIdentidade.ObterTitularesAsync`.

O resultado (`ItemExtrato`, com `TransferenciaId` e `Contraparte`) é idêntico ao de hoje. Contas não
conhece transferências (FR-009).

- O razão paginado (o extrato sem a contraparte) é de Contas. A contraparte é um dado de
  Transferências e fica com ela. Quando Transferências virar módulo (#64), essa composição vai junto.
- `ConsultarLimites`, `EmitirCobranca`, `PagarFatura` e `RealizarTransferencia` trocam
  `ICarteiraConsultas` por `IConsultasContas`. Antes, a consulta da carteira voltava vazia também quando o titular não
  existia em Identidade; agora isso só é conferido onde o titular é lido (transferência e `/carteiras/minha`). Como
  usuários não são excluídos, o caso não acontece pelos fluxos atuais (ajuste da implementação). A transferência já lê o titular por Identidade e passa
  a usar `titular.NomeCompleto` no lugar de `NomeTitular`. `ICarteiraConsultas` desaparece do núcleo
  antigo.

**Alternativas rejeitadas**:

- Uma porta de contrapartes declarada em Contas e implementada pelo núcleo antigo: o razão de
  Contas dependeria de um dado que não é dele, e a porta teria de migrar com Transferências.
  Compor do lado de Transferências é mais simples e segue a direção de dependência.
- Guardar a carteira da contraparte no lançamento: seria um dado de Transferências no razão, além
  de uma coluna nova sem necessidade.

## R9. Porta `ICarteiraDoTitular` passa a ser de Contas

**Decisão**: a porta de Identidade que fornece a claim `carteira_id` (spec 018, R5) passa a ser
implementada pelo módulo Contas (`Infrastructure/Identidade/CarteiraDoTitular.cs`), registrada em
`AddModuloContasApi`. O núcleo antigo deixa de implementá-la. Um módulo usar o contrato de outro é
permitido (MOD-01 só barra o que está fora de `.Contratos`).

## R10. Endpoints

**Decisão**:

- `GET /api/v1/carteiras/minha` vai para o módulo (`Endpoints/CarteirasEndpoints.cs`), com o caso
  de uso `ObterMinhaCarteira`, que compõe a carteira (Contas) com nome e tipo de conta (contrato de
  Identidade). O resultado é o de hoje.
- Os records de resposta mantêm os nomes (`MinhaCarteiraResposta`, `ContaBancariaResposta`,
  `BancoResposta`), a tag `Carteiras`, o `WithName` e os `Produces`.
- `/transferencias/extrato`, `/limites` e os outros endpoints de Transferências ficam no host
  (R8).
- O OpenAPI é comparado normalizado com o da `main`, com chaves e tags ordenadas, como na spec 018
  (R9 de lá).

## R11. Erros e títulos

**Decisão**:

- `ErrosContas`, no contrato, com:
  - `SaldoInsuficiente`: código `saldo-insuficiente`, mesmo texto de hoje ("O saldo disponível não
    cobre o valor da transferência."), `RegraDeNegocio`;
  - `CarteiraNaoEncontrada`: código `carteira-nao-encontrada`, mesmo texto, `NaoEncontrado`.
- `ErrosContas.Titulos` publica os dois títulos.
- O host tira os dois do `TitulosNucleo` e combina `TitulosNucleo.Combinar(ErrosIdentidade.Titulos)
  .Combinar(ErrosContas.Titulos)`. O módulo usa os mesmos títulos nos próprios endpoints.
- `ErrosTransferencia.SaldoInsuficiente` e `ErrosCarteira` deixam de existir.
- A métrica de recusa de transferência continua com `motivo=saldo-insuficiente`.

## R12. Registro, inicialização e hosts

| Ponto | Registra |
| --- | --- |
| `AddModuloContas` (API e Worker) | `AddBancoCompartilhado`, `AddContextoDeDados<ContasDbContext>` com histórico em `contas.__EFMigrationsHistory`, `IConsultasContas`, `IMovimentacaoContas`, `IAberturaContas`, `SaldoInicialOptions` + validador |
| `AddModuloContasApi` | `ObterMinhaCarteira`, `ICarteiraDoTitular`, `MigracoesContasNaInicializacao`, `LancamentosDeAberturaNaInicializacao` (nesta ordem) |
| `AddModuloContasWorker` | nada próprio por enquanto; existe pelo formato 1.1.0 |
| `MapModuloContas` | `/carteiras/minha` |

- **Ordem dos serviços hospedados na API**: migrations do núcleo antigo → migrations de Identidade
  → migrations de Contas → aberturas pendentes. Os `RegistroModulos` registram Identidade antes de
  Contas, e os serviços hospedados iniciam em sequência (spec 018, R11).
- O validador de `SaldoInicialOptions` precisa saber se o ambiente é `Production`. Ele é registrado
  por fábrica, com `IHostEnvironment.IsProduction()`, já que `AddModuloContas` não recebe o
  ambiente. A regra é a mesma de hoje.
- `PersistenciaOptions.CriarLancamentosDeAberturaNaInicializacao` é lida pelo módulo, na mesma
  seção `Persistencia`.
- **Worker**: `ProcessarDia` precisa da movimentação, por isso o Worker registra
  `AddModuloContas().AddModuloContasWorker()`.
- O `TelemetryExtensions` não muda: Contas não tem meter próprio (R16).

## R13. Migração dos dados para o schema `contas`

**Decisão**, seguindo a spec 018:

1. Migration do núcleo antigo `RemoverDependenciasDeContas`: remove `fk_transferencias_carteira_origem`,
   `fk_transferencias_carteira_destino`, `fk_cobrancas_carteiras` e `fk_recebiveis_carteiras`. Os
   índices já existem (`ux_transferencias_chave…` com a origem como prefixo,
   `ix_transferencias_carteira_destino_id`, `ix_cobrancas_carteira_destino_id`,
   `ix_recebiveis_carteira_id`). As entidades `Carteira`, `Lancamento`, `Banco` e `ContaExterna`
   saem do `BankDbContext`. A migration gerada é **editada** para tirar os `DropTable`, a sequência e
   os dados de semente: as tabelas passam a ser de Contas.
2. Migration `LinhaDeBase` do módulo, **vazia**: registra as tabelas existentes no histórico de
   Contas. Banco novo e banco populado chegam ao mesmo estado, porque as migrations do núcleo antigo
   criam as tabelas antes.
3. Migration `MoverParaSchemaContas` do módulo:
   - `EnsureSchema("contas")` e `RenameTable(…, newSchema: "contas")` para `bancos`, `carteiras`,
     `lancamentos` e `contas_externas`. Linhas, índices, checks e as FKs internas
     (`fk_carteiras_bancos_codigo_banco`, `fk_contas_externas_bancos_codigo_banco` e
     `fk_lancamentos_carteiras`) vão junto;
   - `RenameSequence("seq_numero_conta_one_bank", newSchema: "contas")`, que mantém o valor atual;
   - `ALTER FUNCTION calcular_digito_conta(text, text) SET SCHEMA contas`, em
     `Sql/Procedures/MoverFuncaoDigitoParaContas.sql` do módulo. Functions, triggers e o `Down`
     (`DevolverFuncaoDigitoParaPublic.sql` e `RemoverProtecaoLancamentosEmContas.sql`) ficam em
     `Sql/Procedures/`, lidos pela migration, nunca como string no C#. Os checks
     `ck_carteiras_digito_conta` e `ck_contas_externas_digito_conta` passam a citar
     `contas.calcular_digito_conta(…)` no modelo. A migration os recria com o texto qualificado,
     porque num banco novo a busca sem schema não acharia a função;
   - cria `contas.impedir_alteracao_de_lancamento()` e recria `tg_lancamentos_imutavel` apontando
     para ela. A função de `public` continua, só para `transferencias`;
   - `Down` explícito com `newSchema: "public"`, como na spec 018.
4. **Ordem**: sempre o núcleo antigo antes do módulo (R12). `RemoverDependenciasDeContas` roda antes
   de `MoverParaSchemaContas` num banco novo e num populado.

**Alternativas rejeitadas**:

- Copiar as tabelas: demora e arrisca a imutabilidade.
- Deixar a função de dígito em `public`: o módulo dependeria de um objeto fora do próprio schema
  (FR-019).

## R14. SQL, scripts e testes que citam as tabelas

**Decisão**:

- `BloquearCarteirasParaTransferencia.sql`, `ObterProximoNumeroConta.sql`, `CarteirasSemAbertura.sql`
  e `InserirLancamentoDeAbertura.sql` vão para `Modulos/Contas/…/Sql/Consultas/`, qualificados com
  `contas.`, e são lidos por `LeitorSqlEmbutido`. As SQL de migrations antigas
  (`PreencherDadosBancariosCarteiras.sql`, `CalcularDigitoConta.sql` e outras) ficam onde estão,
  porque fazem parte do histórico.
- `scripts/sql/dados-bancarios/*.sql` passam a usar `contas.carteiras`, `contas.contas_externas`,
  `contas.bancos` e `contas.calcular_digito_conta`.
- O SQL de apoio dos testes e2e (`apoio.ts`, `apoioCartao.ts`, `inicio.spec.ts` e
  `telemetria.spec.ts`) e o SQL dos testes de integração passam a qualificar as tabelas de Contas.
  Só muda a referência, nunca a asserção (FR-025).

## R15. Testes

**Novos**:

- `MigracaoOrigemLancamentoTests` (integração): banco migrado até antes da fase 1 e populado por
  SQL com lançamentos dos cinco tipos (as FKs exigem transferência, fatura e recebível reais, criados
  pelo mesmo SQL). Depois, as migrations rodam passo a passo (`IMigrator.MigrateAsync(alvo)`). A cada
  fase, o teste confere:
  - a origem de cada lançamento;
  - a contagem de linhas;
  - o saldo calculado (entradas menos saídas) e o extrato de cada carteira;
  - o trigger de imutabilidade ativo;
  - o `Down` de cada fase.
- `MigracaoContasTests` (integração): banco vazio e banco populado na versão anterior a
  `RemoverDependenciasDeContas`. Confere:
  - tabelas, sequência e funções em `contas`;
  - linhas preservadas e o valor da sequência;
  - nenhuma FK cruzando schemas;
  - o trigger ativo;
  - o número da próxima conta.
- `AtomicidadeMovimentacaoTests` (integração), no padrão de `AtomicidadeCadastroTests`: um trigger
  de teste recusa o `INSERT` em `lancamentos`, o último participante a gravar. O teste confere que,
  em transferência, fatura, antecipação e liquidação, nada do outro contexto fica gravado (SC-005).
  Ele roda verde antes da extração (linha de base) e depois dela.
- `MovimentacaoContasTests` (integração):
  - débito e crédito na unidade de quem chama;
  - saldo insuficiente sem efeito;
  - falha depois do débito sem deixar nada (SC-005);
  - repetição da mesma origem devolvendo `Duplicidade(ux_lancamentos_origem)`;
  - exceção sem unidade iniciada.
- `ContratoHttpContasTests`: `/carteiras/minha` e extrato comparados com o OpenAPI normalizado da
  `main`.
- `CarteiraTests` (unitário, novo no módulo): débito, crédito e saldo insuficiente, com as asserções
  de saldo que hoje estão em `TransferenciaTests` (unidade dividida, FR-025).

**Movidos ou adaptados**:

- `LancamentoAberturaTests` e `ContaBancariaTests`: passam a testar os tipos do módulo e mudam só as
  referências.
- `RealizarTransferenciaTests` (com `DublesTransferencia`), `PagarFaturaTests`, `ProcessarDiaTests` e
  `RegistrarUsuarioTests`: os dublês passam a ser das interfaces do contrato.
- `TransferenciaTests`: ficam a autotransferência e o evento. As asserções de saldo vão para
  `CarteiraTests`.
- `AberturaNaInicializacaoTests`, `CarteiraDoTitularTests`, `ObterMinhaCarteiraTests`,
  `MinhaCarteiraTests`, `ExtratoTests` e `DadosBancariosMigracaoTests`: só as referências mudam
  (contexto e schema).

**Arquitetura**:

- `IdentificadoresTipadosTests`, `SqlEmbutidoTests` e `PontoDeRegistroTests` passam a carregar os
  assemblies de Contas.
- `ExcecoesConhecidas` continua vazia. A prova de detecção das regras não muda, porque nenhuma regra
  nova entra.

## R16. Observabilidade

Contas não tem métricas próprias hoje. As de transferência, fatura e recebível ficam nos casos de
uso, que continuam no núcleo antigo. Nada muda em meter, instrumentos ou tags. O único log que vai
para o módulo é o das aberturas na inicialização ("Carteira {CarteiraId} sem titular…"), com o mesmo
texto e a mesma categoria de namespace novo (spec 018, R13). Nenhum dado sensível novo.

## R17. Ajustes na spec feitos por este plano

- **FR-006**: troca "extrato" por "o razão paginado do extrato" e registra que a contraparte das
  transferências é composta por Transferências (R8).
- **FR-012**: a porta da carteira do titular deixa de ser consumidora do contrato de Contas e passa
  a ser implementada por Contas (R9).
- **Assumptions**: as decisões deixadas para o plano (contraparte e mapeamento dos endpoints)
  passam a apontar para R8 e R10.

## R18. Pacotes

Nenhum pacote novo. O módulo usa os mesmos pacotes de EF/Npgsql do módulo Identidade, e o
`Dockerfile` ganha a cópia dos dois `.csproj` novos antes do `restore`.
