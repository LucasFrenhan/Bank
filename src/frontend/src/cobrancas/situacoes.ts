/** Filtros por situação das listas da PJ e da PF, com o valor do endereço e o da API (specs/030-cobrancas-recebidas). */
export const FILTROS_SITUACAO = [
  { rotulo: 'Todas', valor: null },
  { rotulo: 'Pendentes', valor: 'pendentes' },
  { rotulo: 'Pagas', valor: 'pagas' },
  { rotulo: 'Recusadas', valor: 'recusadas' },
  { rotulo: 'Canceladas', valor: 'canceladas' },
  { rotulo: 'Expiradas', valor: 'expiradas' },
] as const;

export const SITUACOES = ['pendentes', 'pagas', 'recusadas', 'canceladas', 'expiradas'] as const;

export const STATUS_API = {
  pendentes: 'Pendente',
  pagas: 'Paga',
  recusadas: 'Recusada',
  canceladas: 'Cancelada',
  expiradas: 'Expirada',
} as const;
