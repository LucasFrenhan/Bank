import { useCallback } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router';
import { api, type Fatura, type FaturaDetalhada } from '../../api/cliente';
import type { MensagemErro } from '../../api/erros';
import { AvisoErro, Carregando } from '../../design/componentes/Feedback';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { Trilha } from '../../design/componentes/Trilha';
import { formatarData } from '../../formatacao/data';
import { formatarDiaCurto, tituloCompetencia } from '../../formatacao/dia';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';
import { useTitulo } from '../comum';
import { ListaPaginada } from '../ListaPaginada';
import linhas from '../ListaPaginada.module.css';
import { SomentePerfil } from '../SomentePerfil';
import { useConsulta, type Consulta } from '../useConsulta';
import { consultaDaLista, lerParametrosLista, mesmaFatura, useFaturaAtual } from './faturaAtual';
import estilos from './Faturas.module.css';

/**
 * Faturas da PF por mês, da mais nova para a mais antiga (specs/015-frontend-cartao-credito, US4; FR-019), em seções
 * futuras, atual e passadas (specs/026-parcelamento-compras, FR-014; research R12), com uma fatura em destaque no topo
 * (specs/031-navegacao-faturas, FR-005). Só os itens desta tela abrem uma fatura (FR-001).
 */
export function Faturas() {
  useTitulo('Faturas');

  return (
    <SomentePerfil tipo="PessoaFisica" titulo="Faturas">
      <Conteudo />
    </SomentePerfil>
  );
}

/** Endereço do detalhe; a sequência só acima de 1 (specs/026-parcelamento-compras). */
export function enderecoFatura(fatura: Pick<Fatura, 'competencia' | 'sequencia'>): string {
  const sequencia = Number(fatura.sequencia);
  return `/cartao/faturas/${fatura.competencia}${sequencia > 1 ? `?sequencia=${sequencia}` : ''}`;
}

/** "Maio de 2027" ou, numa competência com fatura adiantada, "Maio de 2027 · 2ª fatura". */
export function tituloFatura(fatura: Pick<Fatura, 'competencia' | 'sequencia'>): string {
  const sequencia = Number(fatura.sequencia);
  return sequencia > 1 ? `${tituloCompetencia(fatura.competencia)} · ${sequencia}ª fatura` : tituloCompetencia(fatura.competencia);
}

const SECOES = [
  { periodo: 'futura', titulo: 'Próximas faturas' },
  { periodo: 'atual', titulo: 'Fatura atual' },
  { periodo: 'passada', titulo: 'Faturas anteriores' },
] as const;

function detalhe(fatura: Fatura): string {
  switch (fatura.situacao) {
    case 'Paga':
      if (fatura.adiantada) return fatura.pagaEm ? `Adiantada em ${formatarData(fatura.pagaEm)}` : 'Adiantada';
      // Pagamento parcial (specs/027-pagamento-parcial-estorno): o restante foi para a fatura seguinte.
      if (fatura.pagamentoParcial) return fatura.pagaEm ? `Paga parcialmente em ${formatarData(fatura.pagaEm)}` : 'Paga parcialmente';
      return fatura.pagaEm ? `Paga em ${formatarData(fatura.pagaEm)}` : 'Paga';
    case 'Encerrada':
      return 'Nada a pagar';
    case 'Vencida':
      return `Venceu em ${formatarDiaCurto(fatura.vencimento)} · ${diasDeAtraso(fatura.diasAtraso)}`;
    default:
      return `Vence em ${formatarDiaCurto(fatura.vencimento)}`;
  }
}

export function diasDeAtraso(dias: number | string): string {
  return Number(dias) === 1 ? '1 dia de atraso' : `${Number(dias)} dias de atraso`;
}

function Conteudo() {
  const [parametros, definirParametros] = useSearchParams();
  const local = useLocation();
  const { pagina, destaque } = lerParametrosLista(parametros);
  const irParaPagina = useCallback(
    (p: number, substituir?: boolean) => definirParametros(consultaDaLista({ pagina: p, destaque }), { replace: substituir }),
    [definirParametros, destaque],
  );
  const atual = useFaturaAtual();
  const indicada = useConsulta(destaque ? `${destaque.competencia}-${destaque.sequencia}` : 'sem-destaque', () =>
    destaque ? api.obterFatura(destaque.competencia, destaque.sequencia) : Promise.resolve({ ok: true as const, dados: null, status: 200 }),
  );
  const daAtual = atual.estado === 'pronto' ? atual.dados : null;
  const destaqueEstado = estadoDoDestaque(indicada, daAtual);
  const emDestaque = destaqueEstado.estado === 'pronto' ? destaqueEstado.fatura : null;
  // Os itens levam a lista de origem: a fatura volta para a mesma página e o mesmo destaque (research R4).
  const origem = { lista: local.pathname + local.search };

  return (
    <div className={estilos.pagina}>
      <div>
        <Link to="/cartao" className={estilos.link}>
          Voltar ao cartão
        </Link>
        <Trilha niveis={[{ rotulo: 'Cartão', para: '/cartao' }, { rotulo: 'Faturas' }]} />
        <h1>Faturas</h1>
      </div>
      {(destaqueEstado.estado === 'carregando' && destaque) || destaqueEstado.estado === 'erro' || emDestaque ? (
        <section aria-label="Fatura em destaque" className={estilos.destaque}>
          {destaqueEstado.estado === 'carregando' ? <Carregando texto="Carregando a fatura em destaque…" /> : null}
          {destaqueEstado.estado === 'erro' ? <AvisoErro erro={destaqueEstado.erro} aoTentarDeNovo={indicada.recarregar} /> : null}
          {emDestaque ? <Destaque fatura={emDestaque} atual={daAtual !== null && mesmaFatura(emDestaque, daAtual)} origem={origem} /> : null}
        </section>
      ) : null}
      <ListaPaginada
          rotulo="Lista de faturas"
          chave="faturas"
          buscar={(p, tamanhoPagina) => api.listarFaturas({ pagina: p, tamanhoPagina })}
          idDe={(f) => `${f.competencia}-${f.sequencia}`}
          pagina={pagina}
          irParaPagina={irParaPagina}
          carregando="Carregando faturas…"
          vazio={{ titulo: 'Nenhuma fatura ainda' }}
        >
          {(todos) => {
            // A fatura em destaque não se repete na lista (FR-006).
            const itens = emDestaque ? todos.filter((f) => !mesmaFatura(f, emDestaque)) : todos;
            return itens.length === 0 ? (
              <p className={estilos.semOutras}>Nenhuma outra fatura.</p>
            ) : (
              <div className={estilos.secoes}>
                {SECOES.map(({ periodo, titulo }) => {
                  const daSecao = itens.filter((f) => f.periodo === periodo);
                  return daSecao.length === 0 ? null : (
                    <section key={periodo} aria-label={titulo} className={estilos.secao}>
                      <h2>{titulo}</h2>
                      <ul className={linhas.linhas}>
                        {daSecao.map((f) => (
                          <li key={`${f.competencia}-${f.sequencia}`}>
                            <LinhaFatura fatura={f} origem={origem} />
                          </li>
                        ))}
                      </ul>
                    </section>
                  );
                })}
              </div>
            );
          }}
      </ListaPaginada>
    </div>
  );
}

interface Origem {
  lista: string;
}

type EstadoDestaque = { estado: 'carregando' } | { estado: 'erro'; erro: MensagemErro } | { estado: 'pronto'; fatura: Fatura | null };

/**
 * Qual fatura fica em destaque (research R3): a indicada, se existir; inexistente ou inválida para a API, a atual, sem
 * mensagem; outra falha, erro só na região. Sem indicação, a atual (uma falha nela não repete o erro da lista).
 */
function estadoDoDestaque(indicada: Consulta<FaturaDetalhada | null>, atual: Fatura | null): EstadoDestaque {
  if (indicada.estado === 'carregando') return { estado: 'carregando' };
  if (indicada.estado === 'erro') {
    return indicada.erro.codigo === 'fatura-nao-encontrada' || indicada.erro.codigo === 'validacao'
      ? { estado: 'pronto', fatura: atual }
      : { estado: 'erro', erro: indicada.erro };
  }
  return { estado: 'pronto', fatura: indicada.dados ?? atual };
}

function LinhaFatura({ fatura, origem }: { fatura: Fatura; origem: Origem }) {
  return (
    <Link to={enderecoFatura(fatura)} state={origem} className={linhas.linha}>
      <span className={linhas.texto}>
        <span className={linhas.nome}>{tituloFatura(fatura)}</span>
        <span className={linhas.detalhe}>{detalhe(fatura)}</span>
      </span>
      <SeloSituacao situacao={fatura.situacao} />
      <span className={linhas.valor}>{formatarCentavos(saldoEmCentavos(fatura.valorPago ?? fatura.valorAPagar ?? fatura.total))}</span>
    </Link>
  );
}

/**
 * Fatura no topo da lista, antes das seções (specs/031-navegacao-faturas, FR-005 a FR-008). A região se chama sempre
 * "Fatura em destaque"; o título visível diz se é a atual. Borda e fundo marcam o destaque, além do título (FR-007).
 */
function Destaque({ fatura, atual, origem }: { fatura: Fatura; atual: boolean; origem: Origem }) {
  return (
    <>
      <h2>{atual ? 'Fatura atual' : 'Fatura em destaque'}</h2>
      <LinhaFatura fatura={fatura} origem={origem} />
    </>
  );
}
