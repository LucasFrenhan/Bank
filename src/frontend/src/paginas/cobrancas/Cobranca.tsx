import { useState, type ReactNode } from 'react';
import { useLocation, useParams } from 'react-router';
import { api, type Cobranca as DadosCobranca } from '../../api/cliente';
import { traduzirErro } from '../../api/erros';
import { extrairCodigo } from '../../cobrancas/codigo';
import { AvisoErro, Carregando } from '../../design/componentes/Feedback';
import { Layout } from '../../design/componentes/Layout';
import { LayoutEtapas } from '../../design/componentes/LayoutEtapas';
import { useSessaoAtiva } from '../../sessao/ContextoSessao';
import { useTitulo } from '../comum';
import { useConsulta, type Consulta } from '../useConsulta';
import estilos from './Cobrancas.module.css';
import { AprovarCobranca } from './AprovarCobranca';
import { CobrancaEncerrada } from './CobrancaEncerrada';
import { CobrancaSemAcao } from './CobrancaSemAcao';
import { ComprovanteCartao, type Parcelamento } from './ComprovanteCartao';
import { DetalheCobranca } from './DetalheCobranca';
import { PagarCobranca } from './PagarCobranca';

/** Consulta pronta, com as ações de atualização. */
export type CobrancaPronta = Extract<Consulta<DadosCobranca>, { estado: 'pronto' }>;

/**
 * Endereço único da cobrança (specs/015-frontend-cartao-credito, FR-003; research R4): a emissora vê o detalhe; a PF, o
 * pagamento ou o comprovante; a destinatária, a aprovação ou o encerramento (specs/030-cobrancas-recebidas); outra PJ,
 * os dados sem ação.
 */
export function Cobranca() {
  const { codigo: texto = '' } = useParams();
  const codigo = extrairCodigo(texto);

  return codigo ? <CobrancaPorCodigo key={codigo} codigo={codigo} /> : <NaoEncontrada />;
}

/** "Cobrança não encontrada", também na abertura pelo id (specs/029-notificacoes-frontend, R3). */
export function NaoEncontrada() {
  useTitulo('Cobrança');
  return (
    <Moldura>
      <div className={estilos.pagina}>
        <h1>Cobrança</h1>
        <AvisoErro erro={traduzirErro(404, { type: 'urn:bank:problema:cobranca-nao-encontrada' })} />
      </div>
    </Moldura>
  );
}

const VOLTAR_AO_CARTAO = { rotulo: 'Voltar ao cartão', para: '/cartao' };
const LISTA_RECEBIDAS = '/cobrancas/recebidas';

/** A lista passa o próprio endereço, com filtro e página; quem chega pela notificação volta à lista inteira (specs/030, R13). */
function origemNaLista(estado: unknown): string {
  const { voltarPara } = (estado ?? {}) as { voltarPara?: unknown };
  return typeof voltarPara === 'string' && voltarPara.startsWith(LISTA_RECEBIDAS) ? voltarPara : LISTA_RECEBIDAS;
}

/** PJ com o menu; PF sem menu, como no pagamento do protótipo. */
export function Moldura({ voltar = VOLTAR_AO_CARTAO, children }: { voltar?: typeof VOLTAR_AO_CARTAO; children: ReactNode }) {
  const pj = useSessaoAtiva().tipoConta === 'PessoaJuridica';
  return pj ? <Layout>{children}</Layout> : <LayoutEtapas voltar={voltar}>{children}</LayoutEtapas>;
}

/** Situação em que a cobrança ficou depois que a destinatária agiu, para leitores de tela. */
const ANUNCIOS: Record<string, string> = {
  Recusada: 'Cobrança recusada',
  Expirada: 'Cobrança expirada',
  Cancelada: 'Cobrança cancelada',
};

function CobrancaPorCodigo({ codigo }: { codigo: string }) {
  const sessao = useSessaoAtiva();
  const local = useLocation();
  const consulta = useConsulta(codigo, () => api.consultarCobranca(codigo));
  // Parcelas e total do pagamento feito nesta tela (a cobrança não os guarda; specs/026-parcelamento-compras, R12).
  const [parcelamento, definirParcelamento] = useState<Parcelamento | null>(null);
  // A destinatária agiu nesta tela: a situação nova recebe o foco e é anunciada (specs/030-cobrancas-recebidas).
  const [respondeu, definirRespondeu] = useState(false);

  if (consulta.estado === 'carregando') {
    return (
      <Moldura>
        <Carregando texto="Carregando a cobrança…" />
      </Moldura>
    );
  }

  if (consulta.estado === 'erro') {
    return consulta.erro.codigo === 'cobranca-nao-encontrada' ? (
      <NaoEncontrada />
    ) : (
      <Moldura>
        <div className={estilos.pagina}>
          <h1>Cobrança</h1>
          <AvisoErro erro={consulta.erro} aoTentarDeNovo={consulta.recarregar} />
        </div>
      </Moldura>
    );
  }

  const cobranca = consulta.dados;
  const pj = sessao.tipoConta === 'PessoaJuridica';

  if (!pj && cobranca.tipo === 'direcionada' && cobranca.destinatario?.usuarioId === sessao.usuarioId) {
    return (
      <Moldura voltar={{ rotulo: 'Voltar às cobranças', para: origemNaLista(local.state) }}>
        <p className="apenas-leitor-de-tela" role="status">
          {respondeu ? ANUNCIOS[cobranca.status] : null}
        </p>
        {recebida(consulta, parcelamento, definirParcelamento, respondeu, () => definirRespondeu(true))}
      </Moldura>
    );
  }

  return <Moldura>{visao(consulta, sessao.usuarioId, pj, parcelamento, definirParcelamento)}</Moldura>;
}

/** Cobrança direcionada, para a destinatária (specs/030-cobrancas-recebidas). */
function recebida(
  consulta: CobrancaPronta,
  parcelamento: Parcelamento | null,
  aoParcelar: (parcelamento: Parcelamento) => void,
  respondeu: boolean,
  aoResponder: () => void,
): ReactNode {
  const cobranca = consulta.dados;
  if (cobranca.status === 'Pendente') {
    return <AprovarCobranca consulta={consulta} aoPagar={aoParcelar} aoResponder={aoResponder} />;
  }
  return cobranca.pagamento ? (
    <ComprovanteCartao cobranca={cobranca} parcelamento={parcelamento} />
  ) : (
    <CobrancaEncerrada cobranca={cobranca} focar={respondeu} />
  );
}

function visao(
  consulta: CobrancaPronta,
  usuarioId: string,
  pj: boolean,
  parcelamento: Parcelamento | null,
  aoParcelar: (parcelamento: Parcelamento) => void,
): ReactNode {
  const cobranca = consulta.dados;
  if (cobranca.lojista.usuarioId === usuarioId) return <DetalheCobranca consulta={consulta} />;
  if (pj) return <CobrancaSemAcao cobranca={cobranca} motivo="pj" />;
  if (cobranca.status === 'Pendente') return <PagarCobranca consulta={consulta} aoPagar={aoParcelar} />;
  return cobranca.pagamento ? (
    <ComprovanteCartao cobranca={cobranca} parcelamento={parcelamento} />
  ) : (
    <CobrancaSemAcao cobranca={cobranca} motivo="indisponivel" />
  );
}
