import { api, type Fatura, type Resultado } from '../../api/cliente';
import { useConsulta, type Consulta } from '../useConsulta';

/*
 * Regras da navegação das faturas (specs/031-navegacao-faturas, data-model). Só apresentação: o período de cada
 * fatura vem da API, que conhece o dia de fechamento (research R1).
 */

type Identidade = Pick<Fatura, 'competencia' | 'sequencia'>;

const LISTA = '/cartao/faturas';
const POR_REQUISICAO = 100;
const COMPETENCIA = /^\d{4}-(0[1-9]|1[0-2])$/;

/** A do período atual com a maior sequência: com fatura adiantada no mês, a que ainda recebe compras (FR-003). */
export function faturaAtual<T extends Pick<Fatura, 'periodo' | 'sequencia'>>(itens: T[]): T | null {
  return itens.filter((f) => f.periodo === 'atual').reduce<T | null>((maior, f) => (!maior || Number(f.sequencia) > Number(maior.sequencia) ? f : maior), null);
}

/** Mesma fatura: competência e sequência. */
export function mesmaFatura(a: Identidade, b: Identidade): boolean {
  return a.competencia === b.competencia && Number(a.sequencia) === Number(b.sequencia);
}

/** Lista de faturas; com fatura, ela em destaque (research R2). A sequência só acima de 1. */
export function enderecoLista(fatura?: Identidade): string {
  if (!fatura) return LISTA;
  const sequencia = Number(fatura.sequencia);
  return `${LISTA}?destaque=${fatura.competencia}${sequencia > 1 ? `&sequencia=${sequencia}` : ''}`;
}

/** `AAAA-MM`, mês de 01 a 12. */
export function competenciaValida(texto: string): boolean {
  return COMPETENCIA.test(texto);
}

export interface ParametrosLista {
  pagina: number;
  destaque: { competencia: string; sequencia: number } | null;
}

function inteiroPositivo(texto: string | null): number | null {
  if (texto === null || !/^\d+$/.test(texto)) return null;
  const numero = Number(texto);
  return numero >= 1 ? numero : null;
}

/** Query da lista. Destaque inválido é ignorado, sem erro; sequência inválida vale 1 (data-model). */
export function lerParametrosLista(parametros: URLSearchParams): ParametrosLista {
  const competencia = parametros.get('destaque');
  return {
    pagina: inteiroPositivo(parametros.get('pagina')) ?? 1,
    destaque: competencia && COMPETENCIA.test(competencia) ? { competencia, sequencia: inteiroPositivo(parametros.get('sequencia')) ?? 1 } : null,
  };
}

/** Query de volta: página só acima de 1, destaque e sequência só acima de 1. */
export function consultaDaLista({ pagina, destaque }: ParametrosLista): Record<string, string> {
  return {
    ...(pagina > 1 ? { pagina: String(pagina) } : {}),
    ...(destaque ? { destaque: destaque.competencia } : {}),
    ...(destaque && destaque.sequencia > 1 ? { sequencia: String(destaque.sequencia) } : {}),
  };
}

/** Lista de onde a fatura foi aberta (`location.state.lista`, research R4); sem ela, a lista no estado inicial. */
export function origemDaLista(estado: unknown): string {
  const lista = typeof estado === 'object' && estado !== null ? (estado as { lista?: unknown }).lista : undefined;
  return typeof lista === 'string' && (lista === LISTA || lista.startsWith(`${LISTA}?`)) ? lista : LISTA;
}

/**
 * Lê 100 faturas por vez até achar a atual. A API sempre devolve a do ciclo atual e as futuras são poucas (até 24
 * competências), então basta uma chamada no caso comum (research R1). Sem cartão: nenhuma, sem erro.
 */
async function buscarFaturaAtual(): Promise<Resultado<Fatura | null>> {
  for (let pagina = 1; ; pagina++) {
    const resultado = await api.listarFaturas({ pagina, tamanhoPagina: POR_REQUISICAO });
    if (!resultado.ok) {
      return resultado.erro.codigo === 'cartao-nao-encontrado' ? { ok: true, dados: null, status: 200 } : resultado;
    }

    const atual = faturaAtual(resultado.dados.itens);
    if (atual || resultado.dados.itens.length === 0 || pagina * POR_REQUISICAO >= Number(resultado.dados.totalItens)) {
      return { ok: true, dados: atual, status: resultado.status };
    }
  }
}

/** A fatura atual, a mesma no cartão e na lista (FR-003). `chave` muda para buscar de novo. */
export function useFaturaAtual(chave = 'fatura-atual'): Consulta<Fatura | null> {
  return useConsulta(chave, buscarFaturaAtual);
}
