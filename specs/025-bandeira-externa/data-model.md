# Data Model: API externa de bandeira

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md)

Dois donos de dados: o módulo **Cartões** do Bank (schema `cartoes`, mais uma restrição no schema
`cobrancas`) e o **serviço de bandeira** (banco próprio). Nenhum dado é compartilhado. Cada lado gera
os próprios identificadores: o Bank guarda o id que a bandeira devolve no registro
(`cartao_bandeira_id`), e o `CartaoId` do Bank só chega à bandeira como `Idempotency-Key` do registro.

---

## 1. Bank: módulo Cartões

### Cartao (`cartoes.cartoes`) — alterada

| Campo | Tipo | Mudança | Regra |
| --- | --- | --- | --- |
| `estado` | `varchar(20)` | **nova** | `PendenteRegistro` ou `Ativo`; check constraint |
| `limite_total` | `numeric(18,2)` | mantida | limite escolhido pelo cliente (FR-012); vai no registro |
| `limite_disponivel_informado` | `numeric(18,2)` | **nova** | cópia para exibição (R8); pode ser negativa (confirmação tardia, R4) |
| `versao_limite` | `bigint` | **nova** | versão da cópia; só aumenta |
| `registrado_em` | `timestamptz null` | **nova** | preenchida na ativação; `(estado = 'Ativo') = (registrado_em IS NOT NULL)` |
| `cartao_bandeira_id` | `uuid null` | **nova** | id do cartão na bandeira (gerado por ela); único; `(estado = 'Ativo') = (cartao_bandeira_id IS NOT NULL)` |
| `limite_utilizado` | `numeric(18,2)` | **removida** | o consumo é da bandeira (RN-08) |

Transições:

```text
            solicitação
                │
                ▼
      ┌──────────────────┐   registro confirmado (API ou rotina)   ┌───────┐
      │ PendenteRegistro │ ───────────────────────────────────────▶ │ Ativo │
      └──────────────────┘                                          └───────┘
```

Não há volta de `Ativo` para `PendenteRegistro`. Bloqueio de cartão não existe no Bank (premissa da
spec).

Domínio:

- `Cartao.Emitir(...)` cria pendente, com `limite_disponivel_informado = limite_total` e
  `versao_limite = 0`.
- `Cartao.Ativar(CartaoBandeiraId, LimiteInformado, agora)`: só a partir de pendente; grava o id da
  bandeira, a cópia e `registrado_em`.
- `CartaoBandeiraId` é um identificador tipado interno de Cartões (UUID gerado pela bandeira; não tem
  `Novo`, só `De`).
- `Cartao.AtualizarLimite(LimiteInformado)`: aplica só se `versao > versao_limite`.
- Saem `ConsumirLimite` e `LiberarLimite`.

`LimiteInformado` é um value object interno: `Total`, `Disponivel`, `Versao`.

**Migration** (`BandeiraExterna` em Cartões):

1. adiciona as colunas com padrão;
2. `limite_disponivel_informado = limite_total - limite_utilizado`, `versao_limite = 0`,
   `estado = 'PendenteRegistro'` para todos os cartões existentes (FR-015);
3. guarda o `limite_utilizado` antigo em `cartoes.registro_inicial_bandeira` (abaixo) e então
   remove a coluna.

### RegistroInicialBandeira (`cartoes.registro_inicial_bandeira`) — nova

Só para cartões emitidos antes desta spec: o consumo que o Bank tinha e que precisa ir no primeiro
registro.

| Campo | Tipo | Regra |
| --- | --- | --- |
| `cartao_id` | `uuid` PK | um por cartão |
| `limite_utilizado` | `numeric(18,2)` | `>= 0` |

A rotina de pendentes lê essa linha (se houver) e a apaga na mesma transação da ativação. Cartões
novos não têm linha: o registro vai com `limiteUtilizado = 0`.

**Cartão antigo ainda pendente** (sem `cartao_bandeira_id`, então sem para onde mandar avisos):

- `PagarFatura` não grava `cartoes.fatura-paga`; subtrai o `Total` da fatura de
  `registro_inicial_bandeira.limite_utilizado`, na mesma transação e com o cartão bloqueado;
- a rotina diária não gera `cartoes.fatura-vencida` para ele;
- as `faturasEmAtraso` do registro são calculadas na hora do registro (faturas vencidas e não pagas)
  e essas faturas recebem `inadimplencia_avisada_em` na transação da ativação.

Assim o registro leva o estado do momento, e nenhum aviso fica sem destino. Cartões novos não têm
compras nem faturas enquanto estão pendentes (pagamento recusado, FR-017).

### Fatura (`cartoes.faturas`) — alterada

| Campo | Tipo | Mudança | Regra |
| --- | --- | --- | --- |
| `inadimplencia_avisada_em` | `timestamptz null` | **nova** | preenchida quando a rotina diária grava `cartoes.fatura-vencida` |

Índice parcial para a rotina: `(vencimento) WHERE paga_em IS NULL AND inadimplencia_avisada_em IS NULL
AND liberada_em IS NOT NULL`.

A rotina diária só gera o aviso para cartões `Ativo`; para os pendentes, a inadimplência vai no
registro (acima).

### AutorizacaoCartao (`cartoes.autorizacoes_cartao`) — alterada

| Campo | Mudança | Regra |
| --- | --- | --- |
| `motivo` | check constraint ampliado | inclui `CartaoPendenteRegistro`, `ServicoPagamentoIndisponivel`, `CartaoBloqueado`, `RecusadaPelaBandeira` |
| `codigo_autorizacao` | origem muda | vem da bandeira (6 caracteres alfanuméricos, como hoje) |
| `autorizacao_bandeira_id` | **nova**, `uuid null` | id da reserva na bandeira; obrigatório na aprovação; usado na confirmação |
| `codigo_recusa_bandeira` | **nova**, `varchar(40) null` | código recebido quando o motivo é `RecusadaPelaBandeira` (FR-022) |
| `origem_decisao` | **nova**, `varchar(10)` | `Banco` (autorizações anteriores a esta spec, decididas pelo `AutorizadorBandeira`) ou `Bandeira`; check |

O check de coerência ganha:
`autorizacao_bandeira_id IS NULL OR resultado = 'Aprovada'` e
`resultado <> 'Aprovada' OR origem_decisao = 'Banco' OR autorizacao_bandeira_id IS NOT NULL`.

**Autorizações antigas**: as aprovadas antes desta spec não têm `autorizacao_bandeira_id`, e
`autorizacoes_cartao` é imutável (trigger `tg_autorizacoes_cartao_imutavel`), então não podem ser
preenchidas. A migration adiciona `origem_decisao` com padrão `'Banco'` (`ADD COLUMN ... DEFAULT`
não dispara o trigger de `UPDATE`) e depois troca o padrão para `'Bandeira'`; o domínio sempre grava
`Bandeira` nas autorizações novas. Assim o check vale para tudo o que a bandeira decide sem reescrever
o histórico.

`CodigoAutorizacao.Novo()` sai do domínio: o código é da bandeira.

### Eventos de integração de Cartões — novos

Gravados no outbox (`ISaidaDeEventos`) e consumidos pelo próprio módulo no Worker. Formato em
[contracts/eventos-cartoes-bandeira.md](contracts/eventos-cartoes-bandeira.md).

| Tipo | Versão | Chave natural | Gerado por |
| --- | --- | --- | --- |
| `cartoes.compra-registrada` | 1 | `autorizacaoBandeiraId` | `PagamentosCartoes.AutorizarAsync` (aprovação) |
| `cartoes.fatura-paga` | 1 | `faturaId` | `PagarFatura` |
| `cartoes.fatura-vencida` | 1 | `faturaId` | `ProcessarCartoesDoDia` |

### Cobranças (`cobrancas.cobrancas`) — restrição alterada

`ck_cobrancas_recusa_motivo` passa a aceitar os novos nomes de `MotivoRecusa`. A coluna
`ultima_recusa_motivo` tem `varchar(30)`; `ServicoPagamentoIndisponivel` tem 28 caracteres, então cabe.
Migration `MotivosBandeiraExterna` em Cobranças.

### Contrato público de Cartões — alterado

- `MotivoRecusa`: novos valores 4 a 7 (R9).
- `ErrosCartoes`: novos erros e títulos; `ServicoPagamentoIndisponivel` é `TipoErro.Indisponivel`
  (novo valor no Shared Kernel, mapeado para 503 em `ResultadoHttp`), os outros são `RegraDeNegocio`.
- `IPagamentosCartoes.AutorizarAsync`: mesma assinatura; a documentação passa a dizer que a
  chamada pode esperar a bandeira até o orçamento do R5.

Detalhes em [contracts/contrato-publico-cartoes.md](contracts/contrato-publico-cartoes.md).

---

## 2. Serviço de bandeira

Banco próprio (`bandeira`), schema `bandeira`, migrations da própria solução.

**Identificadores tipados**: a bandeira tem a própria abstração `IIdentificador<TSelf>`
(`Domain/Comum/`, sem referência ao Shared Kernel do Bank). `CartaoBandeiraId` e
`AutorizacaoBandeiraId` são gerados como UUIDv7; `FaturaEmissorId` guarda o id da fatura no emissor
(só `De`). Nas fronteiras HTTP, todos viram UUID. Um teste de arquitetura verifica a regra.

### Emissor (configuração)

Cada chave de API (`Autenticacao:Emissores`) pertence a um emissor com um código estável (o Bank é
`bank`). Não há tabela: o código vem da configuração e é gravado nas linhas abaixo. Idempotência e
visibilidade de cartões são por emissor (contrato, "Emissor").

### CartaoBandeira (`cartoes`)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` PK | gerado pela bandeira (UUIDv7); é o `cartaoId` do contrato |
| `emissor` | `varchar(30)` | dono do cartão |
| `chave_registro` | `uuid` | `Idempotency-Key` do registro; único com `emissor` |
| `hash_requisicao_registro` | `varchar(64)` | SHA-256 do corpo do registro; mesma chave com corpo diferente → `422` |
| `impressao_numero` | `varchar(64)` único | HMAC-SHA256 do número com a chave da bandeira (R3) |
| `ultimos_digitos` | `char(4)` | |
| `rede` | `varchar(12)` | `visa` ou `mastercard`, derivada do primeiro dígito e conferida com o informado |
| `validade` | `char(5)` | `MM/AA` |
| `limite_total` | `numeric(18,2)` | `> 0` |
| `limite_utilizado` | `numeric(18,2)` | inclui reservas ativas e compras confirmadas; pode passar do total só por confirmação tardia |
| `estado` | `varchar(12)` | `Ativo` ou `Bloqueado` (bloqueio sem rota nesta spec) |
| `versao_limite` | `bigint` | +1 a cada mudança de `limite_utilizado` |
| `criado_em` | `timestamptz` | |

**Concorrência (Princípio IV)**: toda mudança de `limite_utilizado` (reserva, confirmação, expiração,
pagamento de fatura) e de inadimplência acontece numa transação com o cartão bloqueado por
`SELECT ... FOR UPDATE` (`Infrastructure/Persistencia/Sql/Consultas/BloquearCartaoBandeira.sql`).
Não há concorrência otimista. O teste de concorrência (FR-006) prova a regra.

Regra de registro (FR-003): a mesma (`emissor`, `chave_registro`) com o mesmo corpo devolve o
registro atual, com o mesmo `id`; com corpo diferente, `422`. Número já registrado com outra chave,
`409`. Uma autorização ou aviso de um emissor para cartão de outro emissor recebe `404` (ou
`cartao-nao-registrado`, na autorização).

### AutorizacaoBandeira (`autorizacoes`)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` PK | `autorizacaoId` devolvido ao Bank |
| `cartao_id` | `uuid` FK → `cartoes` | nulo quando o número não é de cartão registrado |
| `emissor` | `varchar(30)` | quem pediu |
| `chave_idempotencia` | `uuid` | `Idempotency-Key` do emissor; único com `emissor` |
| `hash_requisicao` | `varchar(64)` | SHA-256 do corpo normalizado; mesma chave com corpo diferente → `422` |
| `valor` | `numeric(18,2)` | `> 0` |
| `moeda` | `char(3)` | só `BRL` |
| `estabelecimento` | `varchar(120)` | |
| `parcelas` | `smallint` | `>= 1`; nesta spec, sempre 1 |
| `resultado` | `varchar(10)` | `Aprovada` ou `Recusada` |
| `motivo` | `varchar(30) null` | só na recusa |
| `codigo_autorizacao` | `char(6) null` | só na aprovação |
| `estado` | `varchar(12) null` | só na aprovação: `Reservada`, `Confirmada`, `Desfeita` |
| `reservada_ate` | `timestamptz null` | `criada_em + 14 min` na aprovação (a rotina de 60 s devolve o limite em até 15 min, SC-006) |
| `confirmada_em` | `timestamptz null` | |
| `criada_em` | `timestamptz` | |

Transições da aprovação:

```text
 Reservada ──confirmação──▶ Confirmada
     │
     └──prazo vencido (rotina)──▶ Desfeita ──confirmação tardia──▶ Confirmada (consome de novo)
```

- Reservar: `limite_utilizado += valor` (só se cabe, FR-006).
- Desfazer: `limite_utilizado -= valor`.
- Confirmação tardia: `limite_utilizado += valor` sem checar o limite; métrica
  `bandeira.confirmacoes.tardias`.
- Ordem da decisão (FR-004): cartão registrado → não bloqueado → sem fatura em atraso → limite.

### FaturaEmAtraso (`faturas_em_atraso`)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `cartao_id` | `uuid` | PK composta |
| `fatura_id` | `uuid` | PK composta; `FaturaEmissorId` no domínio |
| `avisada_em` | `timestamptz` | |

O cartão está inadimplente se tem alguma linha aqui.

### PagamentoFatura (`pagamentos_fatura`)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `cartao_id` | `uuid` | PK composta |
| `fatura_id` | `uuid` | PK composta; é a idempotência (FR-008); `FaturaEmissorId` no domínio |
| `valor_liberado` | `numeric(18,2)` | `> 0` |
| `recebido_em` | `timestamptz` | |

Ao receber: grava a linha, apaga a fatura de `faturas_em_atraso` (se houver) e faz
`limite_utilizado -= valor`. Se `valor > limite_utilizado`, `422` sem gravar nada (edge case da spec;
o aviso fica na nova tentativa e depois na DLQ do Bank, para diagnóstico).

Inadimplência de uma fatura que já está em `pagamentos_fatura` é ignorada (`200`, sem efeito).

### Rotina de expiração

`BackgroundService` a cada 60 s: desfaz em lotes as autorizações `Reservada` com `reservada_ate <
agora`, cada uma com o cartão bloqueado. SC-006: reserva de 14 min + até 60 s da rotina = até 15 min.
