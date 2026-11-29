# Research: Módulo Cartões

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md) | **Data**: 2026-11-29

O ponto de partida é a `main` depois da spec 020 (PR #80). O pagamento de fatura já debita pelo
contrato de Contas (spec 019), o calendário e o valor já estão no Shared Kernel e o titular vem de
Identidade. As decisões abaixo cobrem o que ainda liga Cartões ao núcleo antigo.

## R1. Ordem do trabalho

**Decisão**: primeiro desfazer, ainda no núcleo antigo, o acoplamento entre Cobranças e Cartões
(pagamento de cobrança, processamento diário e métricas). Depois extrair o módulo e, por último,
mudar o schema.

1. Separar o processamento diário em duas rotinas, ainda no núcleo antigo, com a base de agendamento
   no Shared Kernel (R9, R10).
2. Separar as métricas de cobranças e recebíveis das de cartões (R11).
3. Esqueleto do módulo e contrato público, com a implementação do contrato ainda sobre o
   `BankDbContext` (R2 a R6).
4. Pagamento de cobrança pelo contrato: a cobrança deixa de conhecer `AutorizacaoCartao`, `Cartao` e
   `Fatura` (R7, R8).
5. Domínio, aplicação, infraestrutura e endpoints no módulo, com `CartoesDbContext` ainda em
   `public` (R12 a R15).
6. Schema `cartoes` (R16, R17).
7. Documentação, prova final e comentário na #67.

**Racional**: os passos 1, 2 e 4 são as mudanças com risco de comportamento (agendamento,
idempotência, ordem de bloqueio, métricas). Fazê-los com o código ainda no núcleo antigo isola esse
risco das mudanças de lugar. O passo 5 é a extração propriamente dita, como nas specs 019 e 020.

**Alternativa rejeitada**: mover tudo para o módulo e depois corrigir as dependências. Isso deixaria
vários commits sem build e misturaria mudança de regra com mudança de lugar.

## R2. Contrato público

**Decisão**: `Bank.Modulos.Cartoes.Contratos` expõe só o que Cobranças usa (FR-015). O detalhe está
em [contracts/contrato-publico-cartoes.md](contracts/contrato-publico-cartoes.md).

| Tipo | Uso |
| --- | --- |
| `IPagamentosCartoes` | `ValidarDados` (FR-007), `AutorizarAsync` (FR-006), `ObterAprovadoPorChaveAsync` (FR-009) |
| `IConsultasCartoes` | `ObterBandeira` (FR-010) |
| `ReferenciaCobranca` | identificador próprio de Cartões para a cobrança (FR-008) |
| `DadosCartaoInformados` | número, validade e CVV já validados, com saída de texto mascarada |
| `PedidoAutorizacao`, `DecisaoBandeira`, `PagamentoAprovadoCartao` | entrada e saídas das operações |
| `MotivoRecusa` | motivo da recusa, gravado também na cobrança |
| `ErrosCartoes` | os três erros de recusa e os títulos de ProblemDetails deles |
| `RestricoesCartoes` | reconhece a chave duplicada de pagamento na confirmação (FR-019) |
| `BandeiraResposta` | formato HTTP da bandeira, usado pelas rotas de Cartões e de Cobranças (R14) |

Não há contrato para o processamento diário (FR-014a) nem para cartão, fatura ou compra: nenhum
código fora do módulo lê essas tabelas depois da extração.

**Alternativa rejeitada**: uma operação de "conferir dados" separada, chamada antes da transação.
Ela seria uma quinta operação, fora da lista do FR-015. A conferência só é usada para resolver o
reenvio idempotente, então entra como campo do pagamento aprovado (R6).

## R3. Referência da cobrança

**Decisão**: `ReferenciaCobranca(Guid Valor) : IIdentificador<ReferenciaCobranca>` no contrato de
Cartões. `AutorizacaoCartao.CobrancaId` e `CompraCartao.CobrancaId` passam a ser
`ReferenciaCobranca`, com a mesma coluna (`cobranca_id`), o mesmo conversor genérico
(`IdentificadorConverter`) e os mesmos índices. O núcleo antigo converte com
`ReferenciaCobranca.De(cobranca.Id.Valor)` e, na volta, `CobrancaId.De(referencia.Valor)`.

**Racional**: cumpre o comentário de 2026-11-27 na #58 e a regra de identificadores tipados. Cartões
não conhece `CobrancaId` nem `Cobranca`. Quando Cobranças virar módulo (#65), o tipo pode passar a vir
do contrato dela.

**Alternativa rejeitada**: `Guid` cru. Viola a regra de identificadores tipados da constituição e o
teste `IdentificadoresTipadosTests`.

## R4. Validação dos dados do cartão

**Decisão**: `IPagamentosCartoes.ValidarDados(nomeTitular, numero, validade, cvv)` devolve
`Resultado<DadosCartaoInformados>`, acumulando os erros na ordem de hoje: titular, número, validade,
cartão vencido (no dia de Brasília, pelo calendário e relógio do módulo) e CVV. `PagarCobranca`
continua lendo antes a chave e o identificador e junta as duas listas na mesma ordem de hoje (chave,
identificador e depois os campos do cartão). Os campos (`nomeTitularCartao`, `numeroCartao`,
`validade`, `cvv`) e as mensagens não mudam.

`DadosCartaoInformados` guarda o número, a validade e o CVV normalizados. O `ToString` mascara o
conteúdo, como os value objects de hoje (spec 014, research R2). Só o módulo cria instâncias
válidas: o construtor é interno ao contrato, com `InternalsVisibleTo` para o módulo.

**Racional**: a regra de formato do cartão é de Cartões (FR-007) e continua acumulando todos os erros
numa única resposta.

## R5. Autorização e registro da compra

**Decisão**: `IPagamentosCartoes.AutorizarAsync(PedidoAutorizacao, CancellationToken)` exige a unidade
de trabalho iniciada (como `IMovimentacaoContas`) e faz, na ordem de hoje:

1. lê o cartão do pagador e confere número, validade e CVV em tempo constante;
2. se conferem, bloqueia o cartão (`BloquearCartao.sql`, `FOR UPDATE`);
3. lê o relógio com o cartão bloqueado (spec 014, research R6) e o dia de Brasília;
4. verifica fatura vencida e decide pela bandeira (`AutorizadorBandeira`: dados, fatura vencida,
   limite);
5. aprovada: consome o limite, cria a autorização aprovada e a compra na fatura do ciclo (com a
   virada para o ciclo seguinte se a fatura do dia já foi liberada);
6. recusada: cria a autorização recusada, sem cartão se os dados não conferem, com a bandeira
   deduzida do número informado e os 4 últimos dígitos;
7. emite `bank.cobrancas.autorizacoes` (R11) e devolve `DecisaoBandeira`.

Nada é gravado antes da confirmação de quem chamou. `DecisaoBandeira` traz resultado, motivo,
código da bandeira, últimos dígitos, código de autorização, dia da compra e o instante da decisão
(`Em`), que o pagamento de cobrança usa como `agora` da cobrança paga, do recebível e do evento.

**Ordem de bloqueio**: cobrança (pelo núcleo antigo) e depois cartão (dentro de `AutorizarAsync`),
como hoje (FR-011). A releitura da chave de idempotência que hoje acontece depois do bloqueio do
cartão passa a acontecer depois do bloqueio da cobrança e antes de `AutorizarAsync` (R7). Duas
requisições com a mesma chave e cobranças diferentes, que antes se encontravam no bloqueio do
cartão, passam a se encontrar no índice `ux_autorizacoes_cartao_chave` na confirmação. O resultado
é o mesmo (erro de idempotência divergente, sem segundo consumo de limite nem segunda compra), e o
caminho da chave duplicada já existe hoje.

**Alternativa rejeitada**: expor o bloqueio do cartão no contrato para manter a releitura entre os
dois bloqueios. Isso mostraria a Cobranças um detalhe de concorrência de Cartões, sem diferença de
resultado.

## R6. Idempotência do pagamento de cobrança

**Decisão** (clarificação de 2026-11-29): a chave continua em `autorizacoes_cartao`, com o índice
único por pagador e chave nas aprovadas.

- `IPagamentosCartoes.ObterAprovadoPorChaveAsync(pagador, chave, dados)` devolve
  `PagamentoAprovadoCartao` (referência da cobrança, valor, bandeira, últimos dígitos, código de
  autorização, estabelecimento, data) e `DadosConferem`, calculado com os dados informados. A
  consulta junta autorização e compra, as duas de Cartões.
- `PagarCobranca.ResolverExistente` continua igual: reenvio só quando a cobrança e os dados conferem;
  senão, `idempotencia-divergente`.
- Na confirmação, `RestricoesCartoes.EhPagamentoDuplicado(restricao)` reconhece
  `ux_autorizacoes_cartao_chave`. O núcleo antigo traduz isso em `ResultadoGravacao.ChaveDuplicada`
  sem conhecer o nome. O nome fica escrito só no contrato, numa constante interna
  (`RestricoesCartoes.IndicePagamentoAprovado`), que o mapeamento do módulo usa pelo
  `InternalsVisibleTo`. Um reenvio feito antes da migração continua sendo achado, porque a tabela e o
  índice só mudam de schema.

**Alternativa rejeitada**: chave copiada na cobrança. Duplicaria o dado e precisaria de migração de
dados (rejeitada na clarificação).

## R7. Pagamento de cobrança pelo contrato

**Decisão**: `PagarCobranca` continua no núcleo antigo, com estas dependências: `ICobrancaRepositorio`,
`IPagamentosCartoes`, `IConsultasIdentidade`, `IUnidadeDeTrabalhoNucleo` e o logger. Calendário,
relógio e métricas saem: a validade é conferida por Cartões, o instante vem da decisão e o contador de
autorizações é de Cartões. Fluxo:

1. `Validar`: chave e identificador (núcleo), depois `ValidarDados` (Cartões).
2. `ObterAprovadoPorChaveAsync` antes da transação; se existe, `ResolverExistente` com
   `DadosConferem` do resultado.
3. Transação: bloqueia a cobrança; releitura da chave; cobrança pendente; titular do lojista
   (Identidade); `AutorizarAsync`.
4. Recusa: `cobranca.RegistrarRecusa(motivo, em)`, confirma, log "recusado pela bandeira" e erro
   `ErrosCartoes.De(motivo)`.
5. Aprovação: `PagamentoCobranca.Executar(cobranca, pagador, decisao, lojistaNome)` marca a cobrança paga e cria
   o recebível e o evento. Confirma; numa chave duplicada, relê e resolve como hoje; senão, log
   "paga com o cartão" e resposta.

O nome do lojista passa a ser lido antes da decisão, porque a compra guarda o estabelecimento. Uma
recusa faz uma leitura a mais em Identidade, sem efeito no resultado.

**Mudanças no núcleo antigo**:

- `Cobranca.RegistrarRecusa(MotivoRecusa, DateTimeOffset)` e `Cobranca.MarcarPaga(UsuarioId pagador,
  DecisaoBandeira aprovada)`. `UltimaRecusaMotivo` passa a ser o `MotivoRecusa` do contrato, gravado
  como texto, com os mesmos nomes (`ck_cobrancas_recusa_motivo` não muda).
- `ExecucaoPagamento` fica só com `Recebivel` e `CobrancaPaga`. `PagamentoCobranca.Executar` não
  consome limite nem cria autorização ou compra.
- `ICobrancaRepositorio` perde `Adicionar(AutorizacaoCartao)` e `ObterPagamentoPorChaveAsync`;
  `Adicionar(ExecucaoPagamento)` grava o recebível e o evento.
- O log "cobrança paga com o cartão" mantém o campo `{CartaoId}`. O valor vem de
  `DecisaoBandeira.CartaoId` (`Guid?`, preenchido na aprovação), porque `CartaoId` é interno ao módulo.
  Mensagem e campos iguais (FR-018).

**Racional**: é a RN-03 e o que quebra o ciclo Cartões ↔ Cobranças. A atomicidade continua sendo a da
unidade compartilhada (Princípio IV): cobrança, recebível e evento no `BankDbContext`; autorização,
compra e limite no `CartoesDbContext`; um único commit.

## R8. Bandeira no detalhe da cobrança

**Decisão**: a FK `fk_cobrancas_bandeiras_codigo_bandeira` sai (FR-022). `DetalheCobranca` e o
pagamento (`CobrancasEndpoints`) usam `IConsultasCartoes.ObterBandeira(codigo)`, que lê o catálogo em
memória (`Bandeira.Todas`) e devolve `BandeiraResposta`. O índice `ix_cobrancas_codigo_bandeira`
continua.

**Racional**: o catálogo é fixo (Visa e Mastercard) e já está no código. Não há consulta ao banco nem
join entre schemas.

## R9. Processamento diário em duas rotinas

**Decisão** (clarificação de 2026-11-29):

| Rotina | Dono | Faz |
| --- | --- | --- |
| `ProcessarCartoesDoDia` + `ProcessamentoCartoesHospedado` | módulo Cartões | lança compras de dias anteriores e libera faturas fechadas, com o cartão bloqueado e uma transação por cartão |
| `ProcessarDia` + `ProcessamentoDiarioHospedado` | núcleo antigo | liquida recebíveis devidos, com crédito por Contas e uma transação por recebível |

- As duas só trabalham em dia útil de Brasília e saem sem registrar nada quando não há trabalho.
- `ResumoProcessamento` do núcleo antigo fica com `RecebiveisLiquidados` e `Falhas`; o do módulo, com
  `ComprasLancadas`, `FaturasLiberadas` e `Falhas`.
- Cada rotina tem o próprio span (`processamento diario`, fonte `Bank.Processamento`), o próprio
  registro de execução e duração e o próprio log de conclusão com os campos da sua parte. A mensagem
  de falha por item ("Falha no processamento diário, etapa {Etapa}, item {ItemId}…") não muda.
- Nenhuma chama a outra nem publica evento para ela. Uma falha de uma não impede a outra (são
  serviços hospedados diferentes).
- O agendamento é o mesmo: seção `ProcessamentoDiario` (`Habilitado`, `IntervaloSegundos`), lida
  pelas duas rotinas, na partida, à 00:00 de Brasília e a cada intervalo.

**Racional**: separa por dono (RN-02) sem contrato de processamento nem evento novo.

## R10. Base de agendamento no Shared Kernel

**Decisão**: `RotinaDiariaHospedada` (abstrata, `BackgroundService`) e `RotinaDiariaOptions` +
validador vão para `Bank.SharedKernel.Infrastructure/Hospedagem`. A base faz o laço, cria o escopo,
captura a falha da rodada e calcula `EsperaAteAProximaRodada` com o `CalendarioBrasilia`. Cada rotina
herda e implementa `ExecutarRodadaAsync(IServiceProvider, CancellationToken)`, com o próprio log de
falha (mesma mensagem). `ProcessamentoDiarioOptions` passa a ser `RotinaDiariaOptions`, com a mesma
seção, os mesmos padrões e a mesma mensagem de validação.

**Racional**: a mesma lógica de agendamento seria copiada no módulo, e a #65 vai precisar dela de
novo para Recebíveis. É uma abstração técnica de hospedagem, sem regra de contexto.

**Alternativa rejeitada**: copiar o `ProcessamentoDiarioHospedado` no módulo. Funciona, mas deixa
duas cópias da regra da 00:00 de Brasília para manter.

## R11. Métricas

**Decisão**:

- **Módulo Cartões**, `MetricasCartoes` (medidor `Bank.Cartoes`): `bank.cartoes.emitidos`,
  `bank.cobrancas.autorizacoes` e `bank.faturas.pagamentos`.
- **Núcleo antigo**, `MetricasCobrancas` (mesmo medidor `Bank.Cartoes`): `bank.cobrancas.emitidas`,
  `bank.cobrancas.canceladas` e `bank.recebiveis.antecipados`.
- **Módulo Cartões**, `MetricasProcessamentoCartoes` (medidor `Bank.Processamento`):
  `bank.processamento.execucoes`, `compras_lancadas`, `faturas_liberadas`, `falhas` (etapa
  `lancamento`) e `duracao`.
- **Núcleo antigo**, `MetricasProcessamento` (mesmo medidor): `execucoes`, `recebiveis_liquidados`,
  `falhas` (etapa `liquidacao`) e `duracao`.

Dois tipos criando instrumentos com o mesmo nome no mesmo medidor: o `IMeterFactory` devolve o mesmo
`Meter` para o mesmo nome, e o `Meter` do .NET 10 devolve o instrumento já criado quando nome, tipo,
unidade e descrição coincidem. As descrições ficam iguais nos dois lados. A exportação continua por
nome de medidor: `ModuloCartoes.NomeMedidor` e `ModuloCartoes.NomeMedidorProcessamento` substituem
`MetricasCartoes.NomeMeter` e `MetricasProcessamento.NomeMeter` na API e no Worker, com os mesmos
valores.

**Contagens**: nomes de medidor, instrumentos e tags não mudam, mas `bank.processamento.execucoes` e
`bank.processamento.duracao` passam a ter um registro por rotina com trabalho (até dois por rodada, em
vez de um), consequência direta da clarificação 1 (FR-014a).

**Contador de autorizações** (clarificação de 2026-11-29): emitido por Cartões em `AutorizarAsync`,
no momento da decisão, com as mesmas tags (`resultado`: `aprovada` ou o código do erro; `bandeira`:
código ou `nenhuma`). Consequência: na corrida de duas requisições com a mesma chave, a perdedora,
que hoje não conta, passa a contar a decisão que a bandeira tomou antes de o índice desfazer a
gravação. Nenhum teste depende disso; o caso fica registrado no `docs/desenvolvimento.md`.

**Logs**: "cartão emitido" e "fatura paga" ficam no módulo; "cobrança paga com o cartão" e "pagamento
recusado pela bandeira" ficam em `PagarCobranca`. Mensagens e campos iguais; a categoria acompanha o
namespace novo (specs 018 a 020).

## R12. Persistência no módulo

**Decisão**:

- `CartoesDbContext` com `Bandeiras`, `Cartoes`, `AutorizacoesCartao`, `ComprasCartao`, `Faturas` e
  `LancamentosFatura`, conversores dos identificadores e as seis configurações movidas sem mudança de
  nomes (tabelas, colunas, índices, checks, FKs internas, `HasData` das bandeiras).
  `HasDefaultSchema("cartoes")` entra só no passo 6 (R1).
- Saem do mapeamento as FKs para `cobrancas` (autorizações e compras). A FK de `cobrancas` para
  `bandeiras` sai do mapeamento do núcleo antigo.
- `CartaoRepositorio`, `FaturaRepositorio`, `FaturaConsultas` e `BloquearCartao.sql` passam ao
  módulo. A consulta de pagamento aprovado por chave sai do `CobrancaRepositorio` e vira
  `PagamentosCartoes` (implementação do contrato).
- `UnidadeDeCartoes` (adaptador da unidade genérica, interno) traduz `ux_autorizacoes_cartao_chave` e
  `ux_faturas_chave` em chave duplicada, `ux_cartoes_usuario_id` em cartão duplicado e
  `ux_cartoes_impressao_digital` em número duplicado, para `SolicitarCartao`, `PagarFatura` e o
  processamento do módulo.
- `UnidadeDeTrabalho` do núcleo antigo passa a traduzir só `RestricoesCartoes.EhPagamentoDuplicado`,
  `ux_recebiveis_chave` e `ux_cobrancas_codigo`.
- `BankDbContext` perde os seis `DbSet`, as configurações e os conversores de identificadores de
  Cartões.

## R13. Dados do cartão, opções e registro

**Decisão**:

- `DadosCartaoHmac`, `ChaveCartoesOptions` (seção e validação iguais), `IDadosCartao` e
  `DadosDerivados` vão para o módulo, internos.
- `CartoesOptions` (limite, dia de vencimento, juros) vai para o módulo, com a mesma seção e a mesma
  validação na inicialização.

| Ponto | Registra |
| --- | --- |
| `AddModuloCartoes` (API e Worker) | `AddBancoCompartilhado`, `AddContextoDeDados<CartoesDbContext>` com histórico em `cartoes.__EFMigrationsHistory`, repositórios, `UnidadeDeCartoes`, `IDadosCartao` e `ChaveCartoesOptions` (validada na partida nos dois hosts, como hoje) |
| `AddModuloCartoesApi` | `CartoesOptions` + validador, `CalendarioBrasilia`, `MetricasCartoes`, os casos de uso (solicitar, obter, exibir dados, listar e obter faturas, pagar fatura), `IPagamentosCartoes`, `IConsultasCartoes` e as migrations do módulo |
| `AddModuloCartoesWorker` | `CalendarioBrasilia`, `MetricasProcessamentoCartoes`, `ProcessarCartoesDoDia`, `RotinaDiariaOptions` e `ProcessamentoCartoesHospedado` |
| `MapModuloCartoes` | as rotas de `/cartoes` e `/faturas` |

- Ordem dos serviços hospedados na API: núcleo antigo → Identidade → Contas → Transferências →
  Cartões.
- O `DependencyInjection` do núcleo antigo perde os registros de Cartões. `AddProcessamento` fica só
  com `ProcessarDia` e `MetricasProcessamento`.

## R14. Endpoints, erros e títulos

**Decisão**:

- `CartoesEndpoints` e `FaturasEndpoints` vão para `Modulos/Cartoes/…/Endpoints/`, com os mesmos
  grupos, tags, nomes de operação, resumos, políticas e DTOs (mesmos nomes de tipo, para os ids de
  schema do OpenAPI não mudarem).
- `BandeiraResposta` sai do `EndpointsComuns` do host e vai para o contrato de Cartões. As rotas de
  Cartões e as de Cobranças usam o mesmo tipo, e o OpenAPI continua com um único schema
  `BandeiraResposta`. Dois tipos com o mesmo nome em assemblies diferentes gerariam dois schemas.
- `ErrosCartoes` (contrato) tem `NaoAutorizado`, `BloqueadoPorFaturaVencida`, `LimiteInsuficiente`,
  `De(MotivoRecusa)` e `Titulos` dos três códigos, que saem do `TitulosNucleo` do host e são
  combinados por ele e pelo módulo.
- `ErrosCartao` (sem os três) e `ErrosFatura` ficam internos no módulo, com `Titulos` próprios para
  `cartao-ja-existente`, `cartao-nao-encontrado`, `fatura-nao-encontrada` e
  `fatura-nao-disponivel`. O módulo responde com os seus títulos combinados com `ErrosCartoes`,
  `ErrosIdempotencia`, `ErrosIdentidade` e `ErrosContas`.

## R15. Domínio no módulo

Vão para `Modulos/Cartoes/…/Domain`, internos: `Cartao`, `Bandeira`, `AutorizacaoCartao` (com
`AutorizadorBandeira` e `ResultadoAutorizacao`), `CompraCartao`, `Fatura`, `LancamentoFatura`,
`CompetenciaFatura`, `JurosAtraso`, `NumeroCartao`, `ValidadeCartao`, `Cvv`, `CodigoAutorizacao`,
`ErrosCartao`, `ErrosFatura` e os identificadores (`CartaoId`, `AutorizacaoCartaoId`,
`CompraCartaoId`, `FaturaId`, `LancamentoFaturaId`). `MotivoRecusa` vai para o contrato.

`AutorizacaoCartao.Aprovar` e `Recusar` e `CompraCartao.De` deixam de receber `Cobranca` e passam a
receber referência, valor e descrição.

## R16. Migração para o schema `cartoes`

**Decisão**, seguindo as specs 018 a 020:

0. Migration do núcleo antigo `RemoverFksDeCartoesParaCobrancas`, junto com a troca de `CobrancaId` por
   `ReferenciaCobranca` (R3): remove as FKs `autorizacoes_cartao → cobrancas` e
   `compras_cartao → cobrancas`. O EF não aceita FK cujo tipo CLR difere do da chave principal
   (`ReferenciaCobranca` × `CobrancaId`), então as duas saem no mesmo commit da troca de tipo. `Down`
   recria as duas.
1. Migration do núcleo antigo `RemoverCartoesDoNucleo`: tira as seis entidades do modelo do
   `BankDbContext`. A migration gerada é **editada**:
   - sem `DropTable` e sem `DeleteData` das bandeiras: as tabelas passam a ser do módulo;
   - mantém só a remoção da FK `cobrancas → bandeiras` (FR-022). As FKs internas a Cartões ficam;
   - `Down` recria essa FK.
2. Migration `LinhaDeBase` do módulo, **vazia**: registra as tabelas existentes no histórico de
   Cartões. Banco novo e banco populado chegam ao mesmo estado.
3. Migration `MoverParaSchemaCartoes` do módulo:
   - `EnsureSchema("cartoes")` e `RenameTable` das seis tabelas para `cartoes`. Linhas, índices,
     checks, FKs internas e triggers vão junto;
   - cria `cartoes.impedir_alteracao_de_registro_de_cartao()` e recria os três triggers
     (`tg_autorizacoes_cartao_imutavel`, `tg_compras_cartao_imutavel`, `tg_lancamentos_fatura_imutavel`)
     apontando para ela (`Sql/Procedures/ProtegerRegistrosDeCartao.sql`);
   - `Down` explícito: devolve as tabelas a `public` e os triggers à função de `public`
     (`Sql/Procedures/RemoverProtecaoRegistrosDeCartao.sql`).
4. **Ordem**: o núcleo antigo sempre antes do módulo (R13).

**Função de `public`**: depois desta spec, nenhum trigger usa
`public.impedir_alteracao_de_registro_imutavel()`. Transferências e lançamentos já têm a sua (specs 019
e 020), e cobranças e recebíveis não são imutáveis. A função fica, sem trigger, porque os `Down` das
migrations antigas dependem dela. O FR-023 fica atendido sem tabela restante a proteger; isso entra
no comentário da #67 como sobra.

**Alternativas rejeitadas**: copiar as tabelas (demora e arrisca a imutabilidade) e manter os
triggers na função de `public` (o módulo dependeria de objeto fora do próprio schema).

## R17. SQL fora do módulo

**Decisão**:

- Produção: o único SQL sobre tabelas de Cartões é `BloquearCartao.sql`, que vai para o módulo
  (`cartoes.cartoes`). O `CobrancaRepositorio` deixa de ler `autorizacoes_cartao` e `compras_cartao`.
- Testes de integração que preparam dados por SQL (`ProcessamentoDiarioTests`, `FaturasTests`,
  `RestricoesCartoesTests`, `ConcorrenciaPagamentoTests`, `AtomicidadeMovimentacaoTests`,
  `SegurancaCartoesTests`, `VolumeProcessamentoTests`, `DadosSensiveisCartaoTests`, `ApiCartoes`)
  passam a usar `cartoes.<tabela>`. Os testes de migração antigos (`MigracaoIdentidadeTests`,
  `MigracaoOrigemLancamentoTests`, `MigracaoTransferenciasTests`) rodam numa versão anterior do
  banco, com as tabelas em `public`, e não mudam.
- e2e: `src/frontend/e2e/apoioCartao.ts` (`prepararFatura`) passa a usar `cartoes.faturas`,
  `cartoes.cartoes`, `cartoes.compras_cartao` e `cartoes.lancamentos_fatura`. O join com
  `identidade.usuarios` continua: é SQL de preparação de teste, fora da regra de SQL de produção da
  constituição, como na spec 018.
- `scripts/sql/` não cita tabelas de Cartões.

## R18. Testes

**Novos**:

- `MigracaoCartoesTests` (integração): banco vazio e banco populado na versão anterior a
  `RemoverFksDeCartoesParaCobrancas` (a da `main`). Confere as seis tabelas em `cartoes`, as linhas preservadas, índices e
  checks, nenhuma FK cruzando schemas, os três triggers ativos com a função nova, as bandeiras
  semeadas, um reenvio de pagamento de cobrança com a chave de antes devolvendo o pagamento original
  e o detalhe de uma cobrança paga antes com o nome da bandeira.
- `ContratoHttpCartoesTests`: as rotas de `/cartoes` e `/faturas` e o schema `BandeiraResposta`
  comparados com o OpenAPI normalizado da `main`, no padrão do `ContratoHttpTransferenciasTests`.
- `PagamentosCartoesTests` (unitário, módulo): validação, conferência, decisão por motivo, virada de
  ciclo, recusa sem cartão e métrica emitida na decisão.
- `ProcessarCartoesDoDiaTests` (unitário, módulo) e `RotinaDiariaHospedadaTests` (unitário, kernel,
  com os casos de agendamento de hoje).

**Divididos** (exceção do FR-026): `PagarCobrancaTests` passa a usar um dublê de `IPagamentosCartoes`;
`ProcessarDiaTests` fica só com recebíveis, e os casos de lançamento e liberação vão para
`ProcessarCartoesDoDiaTests`. As asserções de cada caso continuam as mesmas.

**Movidos ou adaptados (só referências)**: `SolicitarCartaoTests`, `PagarFaturaTests`,
`CartoesOptionsTests`, `CartaoTests`, `FaturaTests`, `LancamentoCartaoTests`, `DadosDeCartaoTests`,
`CobrancasTests`, `CobrancaTests` e os dublês de `DublesCartoes`. Os testes de concorrência
(`ConcorrenciaPagamentoTests`), idempotência, atomicidade, processamento (`ProcessamentoDiarioTests`,
`VolumeProcessamentoTests`), segurança e dados sensíveis não mudam asserções.

**Arquitetura**: o `CarregadorArquitetura` já carrega todo `Bank.Modulos.*.dll`.
`IdentificadoresTipadosTests`, `SqlEmbutidoTests` e `PontoDeRegistroTests` passam a incluir Cartões.
`ExcecoesConhecidas` continua vazia.

## R19. Pacotes e build

- Nenhum pacote novo na solução. `Bank.SharedKernel.Infrastructure` ganha
  `<FrameworkReference Include="Microsoft.AspNetCore.App" />`, como os módulos, para usar
  `BackgroundService` (R10). É o framework compartilhado que API e Worker já carregam, não um pacote.
- `Bank.slnx` e `Dockerfile` ganham os dois `.csproj` novos.
- Os projetos de teste ganham a referência ao módulo; o módulo e o contrato ganham `InternalsVisibleTo`
  dos três projetos de teste, e o contrato também do módulo (R4).

## R20. Ajustes na spec

Nenhum requisito muda. Precisões que entram na spec no mesmo PR:

- FR-015: o contrato também tem os tipos de apoio das quatro operações (`ReferenciaCobranca`,
  `DadosCartaoInformados`, `MotivoRecusa`, `ErrosCartoes`, `RestricoesCartoes`) e `BandeiraResposta`
  (R2, R14). A conferência dos dados entra no pagamento aprovado por chave (R6).
- FR-005 e clarificação 3: o contador conta a decisão da corrida de chave duplicada (R11).
- FR-014a: a base de agendamento vai para o Shared Kernel (R10).
- FR-023: nenhuma tabela do núcleo antigo continua protegida; a função de `public` fica sem trigger
  (R16).
- SC-002: a "diferença zero" nas métricas vale para nomes de medidor, instrumentos e tags; as contagens
  de execuções e duração do processamento e o contador de autorizações na corrida de chave duplicada
  mudam como descrito no R11.
