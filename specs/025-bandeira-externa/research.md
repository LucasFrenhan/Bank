# Research: API externa de bandeira

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md) | **Issue**: #68

Cada item tem a decisão, o motivo e as alternativas rejeitadas.

---

## R1. Onde fica a bandeira e como ela se separa do Bank

**Decisão**: a bandeira é uma solução .NET independente em `src/bandeira/` (`Bandeira.slnx`), com o
próprio `Directory.Build.props`, o próprio `Directory.Packages.props`, Dockerfile, projeto de
produção (`Bandeira.Api`) e projeto de testes (`Bandeira.Tests`). Ela não referencia nenhum projeto
de `src/backend/` (nem o Shared Kernel), e o Bank não referencia nada dela. Os dados ficam num
PostgreSQL próprio no Compose (`bandeira-postgres`), com volume próprio.

**Motivo**: RN-01 / FR-001 pedem processo, container e dados próprios, sem código de domínio nem
banco compartilhados. Um contêiner de banco separado deixa a independência visível: derrubar o banco
da bandeira não afeta o Bank e vice-versa. Repetir as versões dos pacotes no
`Directory.Packages.props` da bandeira é o preço de não compartilhar build.

**Alternativas rejeitadas**:

- Projeto dentro de `Bank.slnx` ou referência ao Shared Kernel: acopla o build e convida a
  compartilhar tipos, o que a RN-01 proíbe.
- Outro database no mesmo contêiner PostgreSQL: separa os dados, mas a bandeira cai junto com o
  banco do Bank, o que esconde justamente a falha que a US2 quer exercitar.
- Outra linguagem: mostraria a independência de stack, mas dobra o custo de manutenção num projeto
  de estudo sem ganho para os critérios de aceite.

**Constituição**: a estrutura obrigatória do repositório só prevê `src/backend/` e
`src/frontend/`. É preciso uma emenda (MINOR, 1.5.0) que acrescente `src/bandeira/` e diga quais
princípios valem para ela (R15). A emenda vai em issue, branch e PR próprios e é mesclada antes da
implementação, como na spec 024.

---

## R2. Stack e organização interna da bandeira

**Decisão**: .NET 10, Minimal APIs, EF Core com Npgsql, migrations versionadas, OpenTelemetry por
OTLP e OpenAPI nativo com Scalar em ambiente não produtivo. É um único contexto de negócio, então
não há módulos: as pastas `Domain`, `Application`, `Infrastructure` e `Endpoints` ficam num só
projeto, com testes de arquitetura (ArchUnitNET) para a direção das dependências (Princípio II).
Erros em `ProblemDetails` (Princípio III).

**Motivo**: mesma stack do Bank, os mesmos pacotes já justificados nas specs 002, 003 e 010, e as
mesmas regras de qualidade. Um projeto só basta para um contexto pequeno; separar em quatro
projetos seria cerimônia.

**Alternativas rejeitadas**: quatro projetos por camada (mais arquivos sem ganho de verificação, já
que o ArchUnitNET verifica por namespace); sem testes de arquitetura (o Princípio II exige).

---

## R3. Contrato HTTP da bandeira

**Decisão**: API REST versionada no caminho (`/v1`), documentada em
[contracts/bandeira-api.md](contracts/bandeira-api.md). Recursos:

| Operação | Rota | Idempotência |
| --- | --- | --- |
| Registrar cartão | `POST /v1/cartoes` | `Idempotency-Key` = `CartaoId` do Bank |
| Consultar cartão | `GET /v1/cartoes/{cartaoId}` | leitura |
| Autorizar compra | `POST /v1/autorizacoes` | `Idempotency-Key` |
| Confirmar autorização | `POST /v1/autorizacoes/{autorizacaoId}/confirmacao` | natural |
| Pagamento de fatura | `POST /v1/cartoes/{cartaoId}/pagamentos-fatura` | `Idempotency-Key` = id da fatura |
| Inadimplência | `POST /v1/cartoes/{cartaoId}/inadimplencias` | `Idempotency-Key` = id da fatura |

- **Cada serviço gera os próprios identificadores.** O `cartaoId` do contrato é gerado pela bandeira
  no registro e devolvido ao Bank, que o guarda em `cartoes.cartao_bandeira_id` e o usa nas rotas
  seguintes e nos avisos. O `CartaoId` do Bank só chega à bandeira como `Idempotency-Key` do
  registro: estável por cartão, para que a nova tentativa depois de uma resposta perdida receba o
  mesmo registro e o mesmo id.
- **Emissor**: cada chave de API pertence a um emissor; idempotência e visibilidade de cartões são
  separadas por emissor (R11). Hoje só existe o Bank, mas o contrato não depende disso.
- A autorização identifica o cartão pelo **número** no corpo (nunca na URL, para não cair em logs de
  acesso). A bandeira guarda só um HMAC do número (chave própria dela) e os 4 últimos dígitos.
- Uma recusa é resposta de negócio: `200 OK` com `resultado = "recusada"` e `motivo`. Erros de
  protocolo usam `ProblemDetails` (400, 401, 404, 409, 422).
- Toda resposta que mexe no limite devolve `limiteTotal`, `limiteDisponivel` e `versaoLimite`
  (número crescente por cartão), usados pela cópia do Bank (R8).

**Motivo**: numa bandeira real, com vários emissores, quem cria o id do cartão é a bandeira; usar o
id do Bank como chave a acoplaria ao modo como o Bank gera ids e permitiria colisão entre emissores.
O custo é uma coluna no Bank e o estado pendente sem id (já existe por causa do R6). O
`Idempotency-Key` nas operações que criam efeito segue o padrão já usado pelo Bank (Princípio IV).
Recusa como `200` separa "a bandeira decidiu não" de "a bandeira falhou", que o Bank trata de forma
oposta (FR-018 x FR-019).

**Alternativas rejeitadas**: `PUT /v1/cartoes/{CartaoId do Bank}` (idempotente sem cabeçalho, mas a
bandeira passaria a usar o id de outro serviço como chave primária); recusa como `402`/`422` (o cliente HTTP do Bank teria que distinguir
erro de decisão pelo corpo); identificar o cartão por um token na autorização (exigiria o Bank
guardar o token, e a spec registra que a bandeira recebe o número; o token pode vir com a #87).

---

## R4. Autorização: reserva, confirmação e expiração

**Decisão**: a autorização aprovada cria uma **reserva** do valor no limite. O Bank confirma a
reserva depois de gravar a compra; a bandeira desfaz sozinha as reservas não confirmadas. A
reserva vale **14 minutos** e a rotina de expiração roda a cada 60 s, então o limite volta em até
15 minutos (FR-007, SC-006). A confirmação sai pelo outbox (R7). Uma confirmação que chega depois da
expiração é **aceita** e consome o limite de novo, mesmo que o disponível fique negativo, com
métrica própria (`bandeira.confirmacoes.tardias`).

Fluxo no Bank, dentro de `PagamentosCartoes.AutorizarAsync` (mesma unidade de trabalho do pagamento
de cobrança, como hoje):

1. confere os dados do cartão do pagador (FR-016) e o estado do cartão (pendente → recusa local,
   FR-017);
2. bloqueia o cartão (serializa pagamentos do mesmo cartão e a atualização da cópia do limite);
3. chama `POST /v1/autorizacoes` com `Idempotency-Key` derivada da chave do pagamento;
4. sem resposta válida → recusa `ServicoPagamentoIndisponivel` (FR-019);
5. recusa da bandeira → autorização recusada com o motivo traduzido (R9);
6. aprovação → compra na fatura com o código da bandeira, cópia do limite atualizada e evento
   `cartoes.compra-registrada` no outbox, tudo no commit do pagamento.

A `Idempotency-Key` enviada é um UUIDv5 de (`pagador`, `chave do pagamento`), para que a mesma chave
do cliente gere a mesma chave na bandeira e chaves de clientes diferentes nunca colidam.

**Motivo**: a chamada HTTP fica dentro de uma transação do Bank que pode falhar depois da aprovação
(confirmação, unicidade, queda do processo). Sem reserva, essa aprovação consumiria limite sem
compra. Com reserva, o pior caso é o limite ficar preso por até 15 minutos (SC-006), e a repetição do
cliente com a mesma chave recebe a mesma aprovação e a registra (edge case da spec). Aceitar a
confirmação tardia mantém a bandeira coerente com uma compra que de fato existe no Bank (equivale à
"captura forçada" das redes reais).

**Bloqueio durante a chamada**: o pagamento segura as linhas da cobrança e do cartão enquanto espera
a bandeira, no máximo pelo orçamento total de 4,5 s (R5). Com o circuito aberto, a espera cai para
zero. Mudar Cobranças para autorizar antes da transação exigiria trocar o contrato público de
Cartões e a ordem de bloqueios das specs 021/022, e fica para a #70 (novo fluxo de cobrança).

**Alternativas rejeitadas**:

- Autorização em uma fase só e estorno pelo outbox quando o commit falha: o estorno precisaria ser
  gravado justamente na transação que falhou.
- Saga no Bank (pagamento "em autorização" e conclusão assíncrona): muda o contrato do pagamento de
  cobrança e a experiência do cliente; é escopo da #70.
- Recusar a confirmação tardia: deixaria uma compra existente fora do limite da bandeira.

---

## R5. Resiliência do cliente HTTP

**Decisão**: `HttpClient` tipado (`ClienteBandeira`) na Infrastructure de Cartões, com o pipeline do
pacote **`Microsoft.Extensions.Http.Resilience`** (dependência nova):

| Estratégia | Valor padrão (configurável em `Cartoes:Bandeira`) |
| --- | --- |
| Tempo limite total da operação | 4,5 s |
| Tempo limite por tentativa | 2 s |
| Nova tentativa | 1, com espera de 200 ms e jitter, só em falha transitória (rede, 408, 429, 5xx, tempo esgotado) |
| Circuit breaker | abre com 50% de falhas em 30 s e no mínimo 5 chamadas; fica aberto 15 s; depois deixa passar uma chamada de teste |

Todas as operações do Bank na bandeira são idempotentes (GET, `Idempotency-Key` ou confirmação pelo id), então a
nova tentativa vale para todas (RN-05). O circuito é por processo (API e Worker têm o seu).

Qualquer falha que esgote o pipeline (incluindo circuito aberto, TLS inválido, 401, resposta que não
desserializa) vira `ResultadoBandeira.Indisponivel` na Application. Nunca uma aprovação.

**Motivo**: SC-002 pede recusa em até 5 s (4,5 s de orçamento + folga) e em menos de 1 s com o
circuito aberto. O pacote é o caminho oficial do .NET para resiliência de `HttpClient`, usa Polly v8
por baixo, emite métricas e eventos para o OpenTelemetry e evita escrever circuit breaker à mão.

**Justificativa da dependência** (constituição, Restrições Técnicas): `Microsoft.Extensions.Http.Resilience`
(Microsoft, mesma família de versão do .NET 10). Traz `Polly.Core` e `Polly.Extensions` como
transitivas. Só a Infrastructure de Cartões a referencia. Implementar timeout, retry e circuit
breaker à mão seria mais código para testar e com mais chances de erro de concorrência.

**Alternativas rejeitadas**: Polly direto (mais configuração para o mesmo resultado); só timeout,
sem circuit breaker (a bandeira lenta consumiria conexões do pool do Postgres por 4,5 s em cada
pagamento, violando FR-028).

---

## R6. Registro do cartão e cartões pendentes

**Decisão**:

- `Cartao` ganha `Estado` (`PendenteRegistro`, `Ativo`). `SolicitarCartao` grava o cartão como
  pendente (commit), chama `POST /v1/cartoes` (`Idempotency-Key` = `CartaoId`) fora da transação e, com sucesso, ativa o cartão com o id devolvido pela bandeira
  e grava a cópia do limite em uma segunda transação curta. Sem sucesso, responde `201` com o
  cartão pendente (FR-013, FR-014).
- Uma rotina periódica no Worker (`RegistrarCartoesPendentes`, a cada 30 s, configurável) registra
  os pendentes, um por vez, com o cartão bloqueado, até 50 por rodada. Usa o mesmo cliente com
  circuit breaker: com a bandeira fora, a rodada termina rápido.
- Cartões existentes: a migration põe todos como `PendenteRegistro`; a rotina os registra com o
  limite total, o **limite utilizado** (hoje gravado) e as faturas vencidas não pagas (FR-015). O
  limite utilizado do registro inicial é o único momento em que o Bank informa consumo à bandeira.
- Enquanto um cartão antigo está pendente, ele não tem id na bandeira, então não há para onde mandar
  avisos: o pagamento de fatura abate o consumo guardado para o registro, e as faturas vencidas são
  calculadas na hora do registro ([data-model.md](data-model.md), "Cartão antigo ainda pendente").
- O número enviado é derivado na hora (`IDadosCartao`), como hoje; por isso o Worker passa a ter a
  chave de derivação (`Cartoes:ChaveDerivacao`).

**Motivo**: o cliente não espera a rotina quando a bandeira está no ar (SC-005 só vale para a
recuperação). Estado em tabela é mais simples que um evento de outbox para o registro: o
"pendente" já é o que a tela precisa mostrar e o que a rotina precisa selecionar.

**Alternativas rejeitadas**: evento `cartao.solicitado` no outbox com consumidor que registra (duas
fontes de verdade para o "pendente"); recusar a solicitação (descartado na clarificação).

---

## R7. Avisos à bandeira pelo outbox

**Decisão**: três eventos de integração de Cartões, gravados com `ISaidaDeEventos` no mesmo commit
da operação que os gera, publicados pelo despachante do outbox existente e consumidos **pelo próprio
módulo Cartões** no Worker, que chama a bandeira:

| Evento | Gerado em | Chamada à bandeira |
| --- | --- | --- |
| `cartoes.compra-registrada` v1 | pagamento de cobrança aprovado | confirmar autorização |
| `cartoes.fatura-paga` v1 | `PagarFatura` | pagamento de fatura (libera `Total`, sem juros) |
| `cartoes.fatura-vencida` v1 | rotina diária, ao achar fatura vencida não paga e ainda não avisada | inadimplência |

Cada evento tem fila própria (`cartoes.bandeira.<evento>.fila`) com filas de espera e DLQ, pela
`AssinaturaDeEventos` (spec 024). O manipulador chama a bandeira; se ela falhar, lança exceção e a
mensageria aplica a nova tentativa já existente. O registro do evento processado só é confirmado
depois da resposta da bandeira; uma reentrega após resposta perdida é absorvida pela idempotência da
bandeira (FR-008).

A fatura ganha `InadimplenciaAvisadaEm` para a rotina diária não gerar o aviso duas vezes.

**Ordem**: um `fatura-paga` pode chegar antes do `fatura-vencida` da mesma fatura (filas
diferentes). A bandeira guarda as faturas pagas por cartão e ignora a inadimplência de fatura já
paga (edge case da spec).

**Nova tentativa longa**: a política atual do Worker (`IntervalosNovaTentativaMs` = 1 s, 2 s e 4 s,
depois DLQ) foi feita para erros de processamento, não para uma dependência fora do ar: com a
bandeira parada por mais de 7 s, os avisos iriam para a DLQ e o limite nunca seria liberado
(contra FR-024). Por isso a `AssinaturaDeEventos` (Shared Kernel, spec 024) ganha um campo opcional
`IntervalosNovaTentativaMs`, que substitui o padrão só para aquela fila. As filas da bandeira usam
5 s, 30 s, 2 min, 10 min, 30 min e depois 1 h repetido até completar 24 h; só então a mensagem vai
para a DLQ, com alerta pela métrica de DLQ existente. A mensageria já cria uma fila de espera por
intervalo distinto, então são 6 filas de espera por assinatura.

Justificativa do acréscimo ao Shared Kernel: é técnico (política de entrega), sem regra de contexto;
o padrão continua igual para as outras filas.

**Confirmação dentro do prazo**: os primeiros intervalos (5 s, 30 s, 2 min, 10 min) somam cerca de
12,5 min, menos que os 14 min da reserva, então uma confirmação só passa do prazo se a bandeira ficar fora mais que isso; nesse caso
vale a confirmação tardia (R4).

**Motivo**: reaproveita outbox, despachante, filas de espera, DLQ, telemetria de mensageria e
idempotência de consumo, tudo já testado (specs 010 e 023). Pagar a fatura não depende da bandeira
(FR-024).

**Alternativas rejeitadas**:

- A bandeira consumir o RabbitMQ do Bank: compartilharia infraestrutura e formato de mensagem, contra
  a RN-01 ("só o contrato HTTP").
- Um outbox HTTP próprio de Cartões, com despachante dedicado: duplicaria o que a mensageria já faz.
- Avisar a inadimplência só no pagamento (sem evento de vencimento): a bandeira não saberia recusar
  compras de quem está em atraso.

---

## R8. Cópia do limite no Bank

**Decisão**: `Cartao` troca `LimiteUtilizado` por `LimiteDisponivelInformado` e `VersaoLimite`
(`LimiteTotal` fica, porque é o limite escolhido e vai no registro). A cópia é atualizada com o que a
bandeira devolve no registro, na autorização (aprovada ou recusada) e na resposta dos avisos de
pagamento de fatura e de inadimplência, **só se a `versaoLimite` recebida for maior que a guardada**.
`ConsumirLimite` e `LiberarLimite` saem do domínio. A tela do cartão mostra a cópia (FR-026).

A migration preenche `LimiteDisponivelInformado = LimiteTotal - LimiteUtilizado` e `VersaoLimite = 0`
antes de apagar `limite_utilizado`, para a tela não mudar até o registro.

**Motivo**: os avisos chegam pelo Worker em qualquer ordem em relação às autorizações da API; a
versão impede que uma resposta antiga sobrescreva uma nova sem exigir bloqueio entre processos.

**Alternativas rejeitadas**: consultar a bandeira a cada exibição (descartado na clarificação);
atualizar a cópia sem versão (regride com reordenação).

---

## R9. Motivos de recusa

**Decisão**: `MotivoRecusa` (contrato de Cartões) ganha valores; os existentes mantêm número e nome:

| Motivo | Origem | Erro (`type`) | Status |
| --- | --- | --- | --- |
| `CartaoNaoAutorizado` (1) | Bank (dados não conferem) ou bandeira (`cartao-nao-registrado`) | `cartao-nao-autorizado` | 422 |
| `FaturaVencida` (2) | bandeira (`inadimplencia`) | `cartao-bloqueado-fatura-vencida` | 422 |
| `LimiteInsuficiente` (3) | bandeira (`limite-insuficiente`) | `limite-cartao-insuficiente` | 422 |
| `CartaoPendenteRegistro` (4) | Bank | `cartao-pendente-registro` | 422 |
| `ServicoPagamentoIndisponivel` (5) | Bank (falha da bandeira) | `servico-pagamento-indisponivel` | 503 |
| `CartaoBloqueado` (6) | bandeira (`cartao-bloqueado`) | `cartao-bloqueado` | 422 |
| `RecusadaPelaBandeira` (7) | bandeira (código desconhecido) | `recusada-pela-bandeira` | 422 |

- O código desconhecido fica em `autorizacoes_cartao.codigo_recusa_bandeira` (FR-022).
- "Inadimplência" reaproveita `FaturaVencida`: mesmo sentido, mesma mensagem, nenhum consumidor
  quebra (FR-036).
- `ServicoPagamentoIndisponivel` usa 503 com `Retry-After: 5`, porque não é decisão sobre o cartão e o
  cliente pode tentar de novo com a mesma chave (FR-021). A recusa é registrada na cobrança como as
  outras.
- Para o 503, o `TipoErro` do Shared Kernel ganha `Indisponivel`, mapeado em `ResultadoHttp` para
  503 com `Retry-After`. Justificativa do acréscimo: é técnico (categoria de falha HTTP), sem regra
  de contexto, e serve a qualquer dependência externa futura.
- Os check constraints de motivo em `cartoes.autorizacoes_cartao` e `cobrancas.cobrancas` ganham os
  novos nomes (uma migration em cada módulo).

**Idempotência (FR-021)**: hoje só o pagamento aprovado é "resultado final da chave"
(`ObterAprovadoPorChaveAsync`); recusas não bloqueiam a chave. Então repetir com a mesma chave após
`ServicoPagamentoIndisponivel` já consulta a bandeira de novo, sem mudança.

**Alternativas rejeitadas**: renomear `FaturaVencida` para `Inadimplencia` (muda o valor gravado e o
contrato sem ganho); 422 para indisponibilidade (o cliente não saberia que pode repetir).

---

## R10. TLS entre Bank e bandeira

**Decisão**:

- A bandeira serve **só HTTPS** (Kestrel), com certificado e chave lidos de arquivos montados
  (`Kestrel:Certificates:Default:Path/KeyPath`). O healthcheck do Compose usa HTTPS.
- Uma autoridade certificadora de desenvolvimento é gerada por `scripts/gerar-certificados-bandeira.ps1`
  (e `.sh`), com `openssl` rodando numa imagem de contêiner para não exigir instalação local, em
  `docker/certs/bandeira/` (no `.gitignore`). O certificado do servidor tem SAN `bandeira` e
  `localhost`, validade de 1 ano.
- O Bank lê o certificado da AC de `Cartoes:Bandeira:CertificadoAc` e valida a cadeia **só contra
  ela** (`X509ChainPolicy` com `CustomTrustStore` e `TrustMode = CustomRootTrust`), mais o nome do
  host. Sem AC configurada em produção, a validação usa o repositório do sistema. Esquema `http://`
  na URL da bandeira é rejeitado na validação das opções (FR-031a).
- CI: o job e2e roda o script antes do `docker compose up`.

**Motivo**: confiar só na AC de desenvolvimento evita aceitar qualquer certificado (o erro comum de
`DangerousAcceptAnyServerCertificateValidator`) e evita instalar a AC na máquina. Gerar fora do
repositório atende FR-032.

**Alternativas rejeitadas**: `dotnet dev-certs` (não serve o nome `bandeira` dentro do Compose);
desligar a validação em desenvolvimento (o teste de "certificado não confiável" perderia sentido);
mTLS (fora do escopo).

---

## R11. Autenticação Bank → bandeira

**Decisão**: cabeçalho `X-Api-Key`. A bandeira tem uma lista de emissores, cada um com código e uma ou mais chaves (`Autenticacao:Emissores`,
para trocar sem parar) e compara em tempo constante (`CryptographicOperations.FixedTimeEquals` sobre
os bytes). Sem chave ou chave errada → `401` `ProblemDetails`, antes de qualquer processamento
(FR-011). A chave aceita identifica o emissor, que separa idempotência e cartões (R3). O Bank lê a
chave de `Cartoes:Bandeira:ChaveApi`. As chaves de desenvolvimento ficam como
padrão no `docker-compose.yml`, como a chave JWT, e em user-secrets fora do Compose (FR-032).

**Motivo**: simples, suficiente sobre TLS e com rotação sem indisponibilidade.

**Alternativas rejeitadas**: JWT entre serviços (exigiria emissor e chaves; nenhum ganho com um só
cliente); mTLS (fora do escopo).

---

## R12. Observabilidade e dados sensíveis

**Decisão**:

- **Trace**: a instrumentação de `HttpClient` do OpenTelemetry (já na API) propaga `traceparent`;
  o Worker passa a registrá-la (`AddHttpClientInstrumentation`, pacote já existente). A bandeira usa
  a instrumentação ASP.NET Core e exporta para o mesmo coletor. Nos avisos, o trace já atravessa o
  outbox (cabeçalhos da spec 010) e segue na chamada HTTP do manipulador (FR-029, SC-007).
- **Métricas no Bank** (medidor `Bank.Cartoes`, exportado pela API e agora também pelo Worker):
  - `bank.cartoes.bandeira.duracao` (histograma, s): `operacao` (`registrar`, `autorizar`,
    `confirmar`, `pagamento_fatura`, `inadimplencia`) e `resultado` (`sucesso`, `recusa`,
    `indisponivel`);
  - `bank.cobrancas.autorizacoes` (existente): a dimensão de resultado ganha os novos códigos de erro;
  - o estado do circuit breaker vem das métricas do Polly (`resilience.polly.strategy.events`,
    medidor `Polly`), adicionado à exportação.
- **Métricas na bandeira** (medidor `Bandeira`): `bandeira.autorizacoes` (`resultado`, `motivo`),
  `bandeira.reservas.expiradas`, `bandeira.confirmacoes.tardias`, `bandeira.avisos` (`tipo`,
  `repetido`).
- **Dados sensíveis**: o número completo só existe no corpo da requisição e na memória. Nenhum dos
  dois serviços registra corpo HTTP; o `HttpClient` não loga URL com dados (número nunca em URL, R3);
  o DTO de autorização sobrescreve `ToString()` mascarado (como `DadosCartaoInformados`); a bandeira
  só loga cartão por id, bandeira e 4 últimos dígitos. Um teste por serviço captura logs e spans de
  um fluxo completo e procura o número e o CVV (SC-008). O CVV não está no contrato.

**Alternativas rejeitadas**: métricas de circuito próprias (duplicariam as do Polly).

---

## R13. Testes e testes de contrato

**Decisão**:

- **Bandeira** (`src/bandeira/tests/Bandeira.Tests`): unitários do domínio (decisão, reserva,
  expiração, inadimplência, idempotência), integração com `WebApplicationFactory` + Testcontainers
  PostgreSQL (cada rota, 401, concorrência de autorizações no mesmo cartão, avisos repetidos e fora
  de ordem) e arquitetura (camadas por namespace).
- **Bank**:
  - unitários de `PagamentosCartoes`, `SolicitarCartao`, rotina de pendentes e manipuladores com um
    `IBandeira` falso;
  - integração com uma **bandeira simulada em processo** (`BandeiraSimulada`, um `HttpMessageHandler`
    programável) para os cenários de recusa, indisponibilidade, lentidão e circuito;
  - um teste de TLS que sobe a bandeira real com Kestrel e certificados gerados no teste
    (`CertificateRequest`): AC confiável passa, AC desconhecida vira indisponível sem enviar o corpo.
- **Contrato** (FR-034): exemplos de requisição e resposta em JSON, versionados em
  `specs/025-bandeira-externa/contracts/exemplos/`, lidos pelos dois lados:
  - na bandeira, cada exemplo de requisição é enviado e a resposta é comparada ao exemplo (campos e
    tipos, ignorando valores marcados como variáveis);
  - no Bank, o `ClienteBandeira` serializa os pedidos e o resultado tem que bater com os exemplos de
    requisição, e desserializa os exemplos de resposta sem perda.
- **CI**: novo job `bandeira` (restore, build, testes de `src/bandeira/Bandeira.slnx`); o job e2e
  gera os certificados e sobe a bandeira junto.

**Motivo**: os exemplos são o contrato compartilhado permitido (RN-01: só o contrato HTTP) e não
exigem servidor de contrato. Testar o Bank contra a bandeira real em todo teste de integração
acoplaria as suítes; o simulador cobre as falhas, e o e2e cobre a integração real.

**Alternativas rejeitadas**: Pact (dependência e broker de contratos para dois serviços do mesmo
repositório); Testcontainers da imagem da bandeira nos testes do Bank (build de imagem dentro do
teste, lento e frágil no CI).

---

## R14. Frontend

**Decisão**:

- `SolicitarCartao.tsx`: campo de limite (valor em reais, com a faixa mostrada e validação local de
  mínimo, máximo e centavos; o servidor continua sendo a fonte da regra). A faixa vem de
  `GET /api/v1/cartoes/limites` (novo, sem autenticação extra além da sessão), para não duplicar a
  configuração.
- `Cartao.tsx`: aviso de cartão pendente de registro; limite disponível vindo da cópia.
- `PagarCobranca.tsx` / `ComprovanteCartao.tsx`: mensagens para os novos `type` (R9). Para `503`,
  a tela oferece "tentar de novo", que reenvia com a mesma chave de idempotência.
- Todas as telas validadas em desktop e celular (Playwright, como as specs 015 e 016).

**Motivo**: a faixa no servidor mantém uma fonte só da regra (FR-012).

**Alternativas rejeitadas**: faixa fixa no frontend (diverge quando a configuração mudar).

---

## R15. Emenda da constituição (1.5.0)

**Decisão**: abrir uma issue e um PR `docs/<issue>-constituicao-bandeira` antes da implementação,
com:

- `src/bandeira/` na estrutura obrigatória do repositório, descrito como serviço externo simulado,
  com solução, dados e implantação próprios, sem referência a `src/backend/`;
- os Princípios I a VII valem para a bandeira; o Princípio VIII (módulos) não, porque ela é um único
  contexto; o Princípio II vale por namespace dentro de um projeto;
- na seção de arquitetura, um parágrafo dizendo que a integração com serviços fora do processo usa
  contrato HTTP versionado, resiliência explícita e outbox para efeitos posteriores, e que a reserva
  com confirmação da bandeira não é uma saga sobre saldo do Bank (o Princípio IV continua valendo
  para o dinheiro do Bank, que segue numa transação).

Versão MINOR (nova seção normativa e expansão da estrutura).

**Motivo**: a governança exige emenda em PR próprio, separado da implementação.

**Alternativas rejeitadas**: registrar só no Complexity Tracking (a estrutura é "obrigatória", então
desviar dela sem emenda seria violação permanente).
