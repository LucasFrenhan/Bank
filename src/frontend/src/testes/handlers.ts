import { http, HttpResponse } from 'msw';
import type { TipoConta } from '../sessao/claims';
import type { ContaBancaria, Notificacao } from '../api/cliente';

/** Respostas simuladas da API (specs 003, 005 e 006) para testes de componentes (research R3). */

export const TRACE_ID = '4bf92f3577b34da6a3ce929d0e0e4736';

export function problema(codigo: string, status: number, extra: object = {}) {
  return HttpResponse.json(
    { type: `urn:bank:problema:${codigo}`, title: 'Título técnico', status, detail: 'Detalhe técnico', traceId: TRACE_ID, ...extra },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  );
}

function base64Url(valor: object): string {
  return btoa(String.fromCharCode(...new TextEncoder().encode(JSON.stringify(valor))))
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/, '');
}

/** Prazos da sessão na resposta do login e da renovação (specs/016, contrato 1.1.0): 15 min e 8 h. */
export const PRAZOS_SESSAO = { sessaoExpiraPorInatividadeEmSegundos: 900, sessaoExpiraEmSegundos: 28800 };

/** Corpo do login e da renovação. */
export function sessaoEmitida(tipoConta: TipoConta = 'PessoaFisica', prazos: Partial<typeof PRAZOS_SESSAO> = {}) {
  return { tokenAcesso: tokenFalso(tipoConta), tipoToken: 'Bearer', expiraEmSegundos: 300, ...PRAZOS_SESSAO, ...prazos };
}

/** JWT falso (assinatura irrelevante para o frontend) com as claims do contrato. */
export function tokenFalso(tipoConta: TipoConta = 'PessoaFisica', email = 'lucas@exemplo.com.br'): string {
  return [
    base64Url({ alg: 'HS256', typ: 'JWT' }),
    base64Url({ sub: 'usuario-1', email, tipo_conta: tipoConta, carteira_id: 'carteira-1' }),
    'assinatura',
  ].join('.');
}

/** Dados bancários do exemplo do contrato 1.1.0 (specs/012 e specs/013). */
export function contaBancaria(alteracoes: Partial<ContaBancaria> = {}): ContaBancaria {
  return {
    banco: { codigo: '001', nome: 'One Bank' },
    agencia: '0001',
    numero: '00000042',
    digito: '0',
    tipo: 'ContaCorrente',
    ...alteracoes,
  };
}

export function carteira(tipoConta: TipoConta = 'PessoaFisica') {
  return {
    carteiraId: 'carteira-1',
    usuarioId: 'usuario-1',
    nomeTitular: tipoConta === 'PessoaFisica' ? 'Lucas Silva' : 'Empresa Exemplo Ltda',
    tipoConta,
    saldo: tipoConta === 'PessoaFisica' ? 10.0 : 0.0,
    moeda: 'BRL',
    atualizadoEm: '2026-11-17T17:32:00Z',
    contaBancaria: contaBancaria(),
    dividaEmAberto: 0,
  };
}

export function titular(tipoConta: TipoConta = 'PessoaFisica') {
  return {
    usuarioId: 'usuario-1',
    nomeCompleto: tipoConta === 'PessoaFisica' ? 'Lucas Silva' : 'Empresa Exemplo Ltda',
    email: tipoConta === 'PessoaFisica' ? 'lucas@exemplo.com.br' : 'contato@exemplo.com.br',
    documento: tipoConta === 'PessoaFisica' ? '52998224725' : '12ABC34501DE35',
    tipoConta,
    criadoEm: '2026-11-09T12:00:00Z',
  };
}

export const ID_TRANSFERENCIA = '019a8f55-2222-7890-abcd-ef1234567890';

/** Destinatário PJ de exemplo (CNPJ alfanumérico do contrato da spec 006). */
export const CNPJ_DESTINO = '12ABC34501DE35';

export function destinatario(tipoConta: TipoConta = 'PessoaJuridica') {
  return { nome: tipoConta === 'PessoaJuridica' ? 'Padaria Boa Massa Ltda' : 'Mariana Costa', tipoConta };
}

export function comprovante(extra: object = {}) {
  return {
    transferenciaId: ID_TRANSFERENCIA,
    chaveIdempotencia: '019a8f50-1111-4890-abcd-ef1234567890',
    pagador: { usuarioId: 'usuario-1', nome: 'Lucas Silva', documento: '•••.982.247-••' },
    recebedor: { usuarioId: 'usuario-2', nome: 'Padaria Boa Massa Ltda', documento: CNPJ_DESTINO, tipoConta: 'PessoaJuridica' },
    valor: 4.5,
    descricao: 'Café',
    status: 'Concluida',
    criadoEm: '2026-11-17T11:10:00Z',
    ...extra,
  };
}

export function itemExtrato(indice: number, extra: object = {}) {
  return {
    lancamentoId: `019a8f55-4444-7890-abcd-${String(indice).padStart(12, '0')}`,
    tipo: 'Transferencia',
    direcao: indice % 2 === 0 ? 'Entrada' : 'Saida',
    transferenciaId: `019a8f55-2222-7890-abcd-${String(indice).padStart(12, '0')}`,
    contraparte: { nome: `Contraparte ${indice}`, documento: '•••.982.247-••', tipoConta: 'PessoaFisica' },
    valor: 1 + indice,
    descricao: `Descrição ${indice}`,
    criadoEm: new Date(Date.UTC(2026, 10, 17, 12, 0, 0) - indice * 3_600_000).toISOString(),
    ...extra,
  };
}

export const ITEM_ABERTURA = {
  lancamentoId: '019a8f12-5555-7890-abcd-ef1234567890',
  tipo: 'Abertura',
  direcao: 'Entrada',
  transferenciaId: null,
  contraparte: null,
  valor: 10,
  descricao: 'Saldo inicial de demonstração',
  criadoEm: '2026-11-09T12:00:00Z',
};

/** Extrato paginado como a API: aplica direcao, pagina e tamanhoPagina sobre os itens dados. */
export function extratoDe(itens: object[]) {
  return http.get('*/api/v1/transferencias/extrato', ({ request }) => {
    const url = new URL(request.url);
    const pagina = Number(url.searchParams.get('pagina') ?? '1');
    const tamanho = Number(url.searchParams.get('tamanhoPagina') ?? '20');
    const direcao = url.searchParams.get('direcao');
    const filtrados = direcao ? itens.filter((i) => (i as { direcao: string }).direcao === direcao) : itens;
    return HttpResponse.json({
      itens: filtrados.slice((pagina - 1) * tamanho, pagina * tamanho),
      paginaAtual: pagina,
      tamanhoPagina: tamanho,
      totalItens: filtrados.length,
    });
  });
}

/** Limites da PF (spec 009, GET /limites). Rota literal antes de /:transferenciaId. */
export function limitesDe(extra: { porOperacao?: number | null; diario?: number | null; transferidoHoje?: number; disponivelHoje?: number | null } = {}) {
  return http.get('*/api/v1/transferencias/limites', () =>
    HttpResponse.json({ porOperacao: 1000, diario: 5000, transferidoHoje: 0, disponivelHoje: 5000, dia: '2026-11-18', ...extra }),
  );
}

/** Sobrescreve uma rota da spec 006 com um problema (ou falha de rede). */
export function falhaEm(metodo: 'get' | 'post', caminho: string, codigo: string, status = 400, extra: object = {}) {
  return http[metodo](`*${caminho}`, () => (codigo === 'rede' ? HttpResponse.error() : problema(codigo, status, extra)));
}

/* ---------- Cartão, cobranças, faturas e recebíveis (specs/014 e specs/015) ---------- */

export const VISA = { codigo: '001', nome: 'Visa' };
export const DADOS_CARTAO = { nomeImpresso: 'LUCAS SILVA', numero: '4000001234567899', validade: '11/31', cvv: '123', bandeira: VISA };
export const CODIGO = '7K3F-9QXM';
export const ID_COBRANCA = '019a8f77-1111-7890-abcd-ef1234567890';

export function cartaoCredito(extra: object = {}) {
  return {
    cartaoId: '019a8f77-5555-7890-abcd-ef1234567890',
    bandeira: VISA,
    nomeImpresso: 'LUCAS SILVA',
    ultimosDigitos: '7899',
    validade: '11/31',
    limiteTotal: 5000,
    limiteDisponivel: 4700.1,
    comprasALancar: 299.9,
    criadoEm: '2026-11-24T12:00:00Z',
    estado: 'ativo',
    ...extra,
  };
}

/** Cobrança da PJ da sessão de teste (`usuario-1`) por padrão não é: o lojista é `loja-1`. */
export function cobranca(extra: object = {}) {
  return {
    cobrancaId: ID_COBRANCA,
    codigo: CODIGO,
    lojista: { usuarioId: 'loja-1', nome: 'Cafeteria Grão Especial LTDA', documento: '98765432000199' },
    valor: 299.9,
    descricao: 'Kit 3 Pacotes',
    status: 'Pendente',
    criadoEm: '2026-11-24T16:30:00Z',
    pagaEm: null,
    canceladaEm: null,
    pagamento: null,
    ultimaRecusa: null,
    estorno: null,
    estornoDisponivel: null,
    ...extra,
  };
}

export const COBRANCA_PAGA = {
  status: 'Paga',
  pagaEm: '2026-11-24T16:35:00Z',
  pagamento: { bandeira: VISA, ultimosDigitosCartao: '7899', codigoAutorizacao: 'AUT84K' },
};

/** Cobrança direcionada à pessoa da sessão de teste (`usuario-1`), pendente e no prazo (specs/030-cobrancas-recebidas). */
export function cobrancaDirecionada(extra: object = {}) {
  return cobranca({
    tipo: 'direcionada',
    destinatario: { usuarioId: 'usuario-1', nome: 'Lucas Silva', documento: '•••.982.247-••' },
    validaAte: '2099-12-22',
    recusadaEm: null,
    ...extra,
  });
}

/** Situação e data de cada encerramento da direcionada; a paga é `COBRANCA_PAGA`. */
export const COBRANCA_RECUSADA = { status: 'Recusada', recusadaEm: '2026-11-25T10:00:00Z' };
export const COBRANCA_EXPIRADA = { status: 'Expirada', validaAte: '2026-12-01' };
export const COBRANCA_CANCELADA = { status: 'Cancelada', canceladaEm: '2026-11-25T11:30:00Z' };

/** Aprovação com o cartão da destinatária (specs/030, US1): registra parcelas e chaves; `respostas` valem na ordem. */
export function aprovacaoDe(...respostas: (() => Response)[]) {
  const pedidos: { parcelas: unknown; chave: string | null }[] = [];
  const handler = http.post('*/api/v1/cobrancas/:cobrancaId/aprovar', async ({ request }) => {
    const corpo = (await request.json()) as { parcelas?: number };
    pedidos.push({ parcelas: corpo.parcelas, chave: request.headers.get('Idempotency-Key') });
    const parcelas = corpo.parcelas ?? 1;
    return respostas[pedidos.length - 1]?.() ?? HttpResponse.json(pagamento({ parcelas }));
  });
  return { pedidos, handler };
}

export function pagamento(extra: object = {}) {
  return {
    cobrancaId: ID_COBRANCA,
    status: 'Paga',
    valor: 299.9,
    bandeira: VISA,
    ultimosDigitosCartao: '7899',
    codigoAutorizacao: 'AUT84K',
    lojistaNome: 'Cafeteria Grão Especial LTDA',
    pagaEm: '2026-11-24T16:35:00Z',
    parcelas: 1,
    total: 299.9,
    ...extra,
  };
}

export function fatura(extra: object = {}) {
  return {
    competencia: '2026-12',
    inicio: '2026-11-08',
    fechamento: '2026-12-07',
    vencimento: '2026-12-10',
    situacao: 'Aberta',
    total: 0,
    diasAtraso: 0,
    juros: 0,
    valorAPagar: null,
    pagaEm: null,
    valorPago: null,
    sequencia: 1,
    periodo: 'atual',
    adiantada: false,
    adiantamento: { disponivel: false, motivo: 'sem-valor' },
    pagamentoMinimo: null,
    pagamentoParcial: false,
    creditoDisponivel: 0,
    ...extra,
  };
}

/** Lançamento à vista; o parcelado passa `parcela` e `restante` (specs/026-parcelamento-compras). */
export function lancamento(extra: object = {}) {
  return {
    estabelecimento: 'Cafeteria Grão Especial LTDA',
    descricao: 'Kit 3 Pacotes',
    valor: 299.9,
    dataCompra: '2026-11-24',
    parcela: null,
    restante: null,
    tipo: 'Compra',
    taxaPercentual: null,
    estorno: null,
    ...extra,
  };
}

/**
 * Opções como a API calcula (specs/026-parcelamento-compras, research R3): sem juros até 12x, 2% por parcela acima, a
 * 1ª parcela com os centavos e as demais com pelo menos R$ 30,00.
 */
export function opcoesParcelamento(valor: number, limiteDisponivel: number | null = 4700.1) {
  const centavos = Math.round(valor * 100);
  const opcoes = [];
  for (let parcelas = 1; parcelas <= 24; parcelas++) {
    const jurosPercentual = parcelas <= 12 ? 0 : (parcelas - 12) * 2;
    const total = centavos + arredondarBancario((centavos * jurosPercentual) / 100);
    const demais = Math.floor(total / parcelas);
    if (parcelas > 1 && demais < 3000) break;
    opcoes.push({
      parcelas,
      valorPrimeiraParcela: (total - demais * (parcelas - 1)) / 100,
      valorDemaisParcelas: demais / 100,
      jurosPercentual,
      total: total / 100,
      acimaDoLimiteDisponivel: limiteDisponivel !== null && total / 100 > limiteDisponivel,
    });
  }
  return { valor, moeda: 'BRL', limiteDisponivel, opcoes };
}

function arredondarBancario(centavos: number): number {
  const inteiro = Math.floor(centavos);
  const resto = centavos - inteiro;
  if (Math.abs(resto - 0.5) < 1e-9) return inteiro % 2 === 0 ? inteiro : inteiro + 1;
  return Math.round(centavos);
}

export function faturaDetalhada(extra: object = {}) {
  return { ...fatura(), lancamentos: [], ...extra };
}

/*
 * Massas da navegação das faturas (specs/031-navegacao-faturas), na ordem da API: competência e sequência
 * decrescentes. A atual é dezembro de 2026, como em `fatura()`.
 */

/** 3 futuras (parcelas), a atual e 2 passadas. */
export const FATURAS_COM_FUTURAS = [
  fatura({ competencia: '2027-03', periodo: 'futura', total: 100, vencimento: '2027-03-10' }),
  fatura({ competencia: '2027-02', periodo: 'futura', total: 100, vencimento: '2027-02-10' }),
  fatura({ competencia: '2027-01', periodo: 'futura', total: 100, vencimento: '2027-01-11' }),
  fatura({ competencia: '2026-12', periodo: 'atual', total: 412.3 }),
  fatura({ competencia: '2026-11', periodo: 'passada', situacao: 'Vencida', total: 1000, diasAtraso: 10, juros: 50, valorAPagar: 1050, vencimento: '2026-11-10' }),
  fatura({ competencia: '2026-10', periodo: 'passada', situacao: 'Paga', total: 300, valorPago: 300, pagaEm: '2026-10-09T12:00:00Z', vencimento: '2026-10-10' }),
];

/** A competência atual com uma fatura adiantada (sequência 1) e a que ainda recebe compras (sequência 2). */
export const FATURAS_ATUAL_COM_SEGUNDA = [
  fatura({ competencia: '2027-01', periodo: 'futura', total: 100 }),
  fatura({ competencia: '2026-12', sequencia: 2, periodo: 'atual', total: 87.5 }),
  fatura({ competencia: '2026-12', sequencia: 1, periodo: 'atual', situacao: 'Paga', adiantada: true, total: 200, valorPago: 200, pagaEm: '2026-11-20T12:00:00Z' }),
  fatura({ competencia: '2026-11', periodo: 'passada', situacao: 'Paga', total: 300, valorPago: 300 }),
];

/** Mais de 100 faturas, com a atual só na segunda página de 100 (caso extremo de research R1). */
export const FATURAS_DUAS_PAGINAS = [
  ...Array.from({ length: 100 }, (_, i) => {
    const mes = 2127 * 12 - i;
    const competencia = `${Math.floor((mes - 1) / 12)}-${String(((mes - 1) % 12) + 1).padStart(2, '0')}`;
    return fatura({ competencia, periodo: 'futura', total: 10 });
  }),
  fatura({ competencia: '2026-12', periodo: 'atual', total: 55 }),
  fatura({ competencia: '2026-11', periodo: 'passada', situacao: 'Paga', total: 300, valorPago: 300 }),
];

/** `GET /api/v1/faturas/:competencia` a partir de uma massa: a fatura da competência e da sequência pedidas, ou 404. */
export function detalhesDe(itens: ReturnType<typeof fatura>[]) {
  return http.get('*/api/v1/faturas/:competencia', ({ params, request }) => {
    const sequencia = Number(new URL(request.url).searchParams.get('sequencia') ?? '1');
    const achada = itens.find((f) => f.competencia === params.competencia && Number(f.sequencia) === sequencia);
    return achada ? HttpResponse.json(faturaDetalhada(achada)) : problema('fatura-nao-encontrada', 404);
  });
}

export function recebivel(extra: object = {}) {
  return {
    recebivelId: '019a8f77-9999-7890-abcd-ef1234567890',
    cobrancaId: ID_COBRANCA,
    descricao: 'Kit 3 Pacotes',
    situacao: 'Pendente',
    valorBruto: 299.9,
    taxa: 0,
    valorLiquido: 299.9,
    dataPrevista: '2099-01-07',
    recebidoEm: null,
    criadoEm: '2026-11-24T16:35:00Z',
    suspenso: false,
    ...extra,
  };
}

/** Lista paginada como a API: aplica o filtro, a página e o tamanho. */
export function paginado(caminho: string, itens: object[], filtro?: { parametro: string; campo: string }) {
  return http.get(`*${caminho}`, ({ request }) => {
    const url = new URL(request.url);
    const pagina = Number(url.searchParams.get('pagina') ?? '1');
    const tamanho = Number(url.searchParams.get('tamanhoPagina') ?? '20');
    const valor = filtro ? url.searchParams.get(filtro.parametro) : null;
    const filtrados = valor && filtro ? itens.filter((i) => (i as Record<string, unknown>)[filtro.campo] === valor) : itens;
    return HttpResponse.json({
      itens: filtrados.slice((pagina - 1) * tamanho, pagina * tamanho),
      paginaAtual: pagina,
      tamanhoPagina: tamanho,
      totalItens: filtrados.length,
    });
  });
}

/* ---------- Notificações (specs/028 e specs/029-notificacoes-frontend) ---------- */

export const ID_FATURA = '019a8f77-3333-7890-abcd-ef1234567890';

/** Notificação de transferência recebida, não lida, com os textos do backend (`NotificacaoCliente.cs`). */
export function notificacao(extra: Partial<Notificacao> = {}): Notificacao {
  return {
    notificacaoId: '019a8f88-0000-7000-8000-000000000001',
    tipo: 'TransferenciaRecebida',
    titulo: 'Transferência recebida',
    mensagem: 'Você recebeu R$ 150,00 de Maria Souza.',
    recurso: { tipo: 'transferencia', id: ID_TRANSFERENCIA, competencia: null, sequencia: null },
    criadoEm: '2026-12-13T14:55:00Z',
    lidaEm: null,
    ...extra,
  };
}

function idNotificacao(indice: number): string {
  return `019a8f88-0000-7000-8000-${String(indice).padStart(12, '0')}`;
}

/** Os cinco tipos e um tipo e recurso desconhecidos, das mais novas para as mais antigas; as três primeiras não lidas. */
export function notificacoesExemplo(): Notificacao[] {
  return [
    notificacao({
      notificacaoId: idNotificacao(1),
      tipo: 'NovaCobranca',
      titulo: 'Nova cobrança',
      mensagem: 'Padaria Pão Quente enviou uma cobrança de R$ 48,90 para você aprovar.',
      recurso: { tipo: 'cobranca', id: ID_COBRANCA, competencia: null, sequencia: null },
      criadoEm: '2026-12-13T14:55:00Z',
    }),
    notificacao({ notificacaoId: idNotificacao(2), criadoEm: '2026-12-13T13:02:00Z' }),
    notificacao({
      notificacaoId: idNotificacao(3),
      tipo: 'FaturaFechada',
      titulo: 'Fatura fechada',
      mensagem: 'A fatura de dezembro do cartão final 7899 fechou em R$ 299,90, com vencimento em 17/12/2026.',
      recurso: { tipo: 'fatura', id: ID_FATURA, competencia: '2026-12', sequencia: 1 },
      criadoEm: '2026-12-12T09:00:00Z',
    }),
    notificacao({
      notificacaoId: idNotificacao(4),
      tipo: 'PagamentoCobrancaAprovado',
      titulo: 'Pagamento de cobrança aprovado',
      mensagem: 'A sua cobrança de R$ 89,90 foi paga.',
      recurso: { tipo: 'cobranca', id: ID_COBRANCA, competencia: null, sequencia: null },
      criadoEm: '2026-12-10T21:41:00Z',
      lidaEm: '2026-12-10T22:00:00Z',
    }),
    notificacao({
      notificacaoId: idNotificacao(5),
      tipo: 'FaturaAVencer',
      titulo: 'Fatura perto do vencimento',
      mensagem: 'A fatura do cartão final 7899, de R$ 412,30, vence em 10/11/2026.',
      recurso: { tipo: 'fatura', id: ID_FATURA, competencia: '2026-11', sequencia: 2 },
      criadoEm: '2026-11-07T12:00:00Z',
      lidaEm: '2026-11-07T13:00:00Z',
    }),
    notificacao({
      notificacaoId: idNotificacao(6),
      tipo: 'EmprestimoAprovado',
      titulo: 'Novidade',
      mensagem: 'Um aviso de um tipo que esta versão ainda não conhece.',
      recurso: { tipo: 'emprestimo', id: '019a8f77-6666-7890-abcd-ef1234567890', competencia: null, sequencia: null },
      criadoEm: '2026-11-01T12:00:00Z',
      lidaEm: '2026-11-01T13:00:00Z',
    }),
  ];
}

/** `quantidade` transferências recebidas, das mais novas para as mais antigas, todas não lidas por padrão. */
export function muitasNotificacoes(quantidade: number, lidas = false): Notificacao[] {
  return Array.from({ length: quantidade }, (_, i) =>
    notificacao({
      notificacaoId: idNotificacao(100 + i),
      mensagem: `Você recebeu R$ ${i + 1},00 de Pessoa ${i + 1}.`,
      criadoEm: new Date(Date.UTC(2026, 11, 13, 12, 0, 0) - i * 3_600_000).toISOString(),
      lidaEm: lidas ? '2026-12-13T14:00:00Z' : null,
    }),
  );
}

/**
 * Caixa de notificações como a API (specs/028, contracts/bank-api.md §1): lista paginada com `somenteNaoLidas`, contagem,
 * marcação de uma (404 para id desconhecido) e de todas, sobre uma cópia dos itens dados. `estado` expõe a caixa.
 */
export function caixaDe(itens: Notificacao[]) {
  const estado = { itens: itens.map((n) => ({ ...n })), marcadas: [] as string[], listagens: [] as URLSearchParams[] };
  const naoLidas = () => estado.itens.filter((n) => n.lidaEm === null);
  const handlers = [
    http.get('*/api/v1/notificacoes/nao-lidas/contagem', () => HttpResponse.json({ naoLidas: naoLidas().length })),
    http.post('*/api/v1/notificacoes/lidas', () => {
      const marcadas = naoLidas();
      for (const n of marcadas) n.lidaEm = '2026-12-13T15:00:00Z';
      return HttpResponse.json({ marcadas: marcadas.length });
    }),
    http.post('*/api/v1/notificacoes/:notificacaoId/lida', ({ params }) => {
      const id = String(params.notificacaoId);
      estado.marcadas.push(id);
      const n = estado.itens.find((i) => i.notificacaoId === id);
      if (!n) return problema('notificacao-nao-encontrada', 404);
      n.lidaEm ??= '2026-12-13T15:00:00Z';
      return HttpResponse.json(n);
    }),
    http.get('*/api/v1/notificacoes', ({ request }) => {
      const url = new URL(request.url);
      estado.listagens.push(url.searchParams);
      const pagina = Number(url.searchParams.get('pagina') ?? '1');
      const tamanho = Number(url.searchParams.get('tamanhoPagina') ?? '20');
      const filtrados = url.searchParams.get('somenteNaoLidas') === 'true' ? naoLidas() : estado.itens;
      return HttpResponse.json({
        itens: filtrados.slice((pagina - 1) * tamanho, pagina * tamanho),
        paginaAtual: pagina,
        tamanhoPagina: tamanho,
        totalItens: filtrados.length,
      });
    }),
  ];
  return { estado, handlers };
}

/** Cobrança pelo id (specs/029, R3): conhecidas → 200; demais → 404. */
export function cobrancaPorIdDe(cobrancas: Record<string, object>) {
  return http.get('*/api/v1/cobrancas/:cobrancaId', ({ params }) => {
    const id = String(params.cobrancaId);
    if (id === 'minhas' || id === 'recebidas') return undefined; // rota literal: segue para os handlers dela
    return cobrancas[id] ? HttpResponse.json(cobrancas[id]) : problema('cobranca-nao-encontrada', 404);
  });
}

export const handlersPadrao = [
  http.post('*/api/v1/autenticacao/login', () =>
    HttpResponse.json({ tokenAcesso: tokenFalso(), tipoToken: 'Bearer', expiraEmSegundos: 300, ...PRAZOS_SESSAO }),
  ),
  // Sem sessão no servidor por padrão: a renovação na carga leva ao login (specs/016, FR-017).
  http.post('*/api/v1/autenticacao/renovar', () => problema('nao-autenticado', 401)),
  http.post('*/api/v1/autenticacao/sair', () => new HttpResponse(null, { status: 204 })),
  http.post('*/api/v1/autenticacao/registrar', () =>
    HttpResponse.json(
      {
        usuarioId: 'usuario-1',
        carteiraId: 'carteira-1',
        nomeCompleto: 'Lucas Silva',
        email: 'lucas@exemplo.com.br',
        documento: '52998224725',
        tipoConta: 'PessoaFisica',
        saldoInicial: 10.0,
        moeda: 'BRL',
      },
      { status: 201 },
    ),
  ),
  http.get('*/api/v1/carteiras/minha', () => HttpResponse.json(carteira())),
  http.get('*/api/v1/usuarios/me', () => HttpResponse.json(titular())),
  http.post('*/api/v1/transferencias/destinatarios/consultar', () => HttpResponse.json(destinatario())),
  http.post('*/api/v1/transferencias', () => HttpResponse.json(comprovante(), { status: 201 })),
  // Sem limites por padrão (a dica fica como na spec 007); os testes da spec 009 usam limitesDe.
  limitesDe({ porOperacao: null, diario: null, transferidoHoje: 0, disponivelHoje: null }),
  extratoDe([ITEM_ABERTURA]),
  // Sem cartão por padrão: o início e as telas da PF ficam como antes da specs/015.
  http.get('*/api/v1/cartoes/meu', () => problema('cartao-nao-encontrado', 404)),
  // Faixa do limite da solicitação (specs/025-bandeira-externa, R14).
  http.get('*/api/v1/cartoes/limites', () => HttpResponse.json({ minimo: 100, maximo: 5000, padrao: 5000, moeda: 'BRL' })),
  http.get('*/api/v1/faturas', () => problema('cartao-nao-encontrado', 404)),
  // Opções de parcelamento pelo valor pedido (specs/026-parcelamento-compras).
  http.get('*/api/v1/cartoes/meu/opcoes-parcelamento', ({ request }) =>
    HttpResponse.json(opcoesParcelamento(Number(new URL(request.url).searchParams.get('valor')))),
  ),
  // Depois do extrato: a rota literal /extrato tem precedência, como na API (spec 008).
  consultaDe({ [ID_TRANSFERENCIA]: comprovante() }),
  // Caixa vazia por padrão: o sino fica sem número nas telas das specs anteriores (specs/029).
  ...caixaDe([]).handlers,
  // Nenhuma cobrança recebida por padrão: o bloco do Início fica sem pendentes (specs/030-cobrancas-recebidas).
  paginado('/api/v1/cobrancas/recebidas', [], { parametro: 'status', campo: 'status' }),
  // Depois das rotas literais de /cobrancas (minhas, recebidas, codigo): a cobrança pelo id.
  cobrancaPorIdDe({ [ID_COBRANCA]: cobranca() }),
];

/** Consulta por identificador (spec 008): comprovantes conhecidos → 200; demais → 404. */
export function consultaDe(comprovantes: Record<string, object>) {
  return http.get('*/api/v1/transferencias/:transferenciaId', ({ params }) => {
    const id = String(params.transferenciaId);
    return comprovantes[id] ? HttpResponse.json(comprovantes[id]) : problema('transferencia-nao-encontrada', 404);
  });
}
