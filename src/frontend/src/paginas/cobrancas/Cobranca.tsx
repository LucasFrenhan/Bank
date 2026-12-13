import { useState, type ReactNode } from 'react';
import { useParams } from 'react-router';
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
import { CobrancaAguardandoAprovacao } from './CobrancaAguardandoAprovacao';
import { CobrancaSemAcao } from './CobrancaSemAcao';
import { ComprovanteCartao, type Parcelamento } from './ComprovanteCartao';
import { DetalheCobranca } from './DetalheCobranca';
import { PagarCobranca } from './PagarCobranca';

/** Consulta pronta, com as ações de atualização. */
export type CobrancaPronta = Extract<Consulta<DadosCobranca>, { estado: 'pronto' }>;

/**
 * Endereço único da cobrança (specs/015-frontend-cartao-credito, FR-003; research R4): a emissora vê o detalhe; a PF, o
 * pagamento ou o comprovante; outra PJ, os dados sem ação.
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

/** PJ com o menu; PF sem menu, como no pagamento do protótipo. */
export function Moldura({ children }: { children: ReactNode }) {
  const pj = useSessaoAtiva().tipoConta === 'PessoaJuridica';
  return pj ? <Layout>{children}</Layout> : <LayoutEtapas voltar={{ rotulo: 'Voltar ao cartão', para: '/cartao' }}>{children}</LayoutEtapas>;
}

function CobrancaPorCodigo({ codigo }: { codigo: string }) {
  const sessao = useSessaoAtiva();
  const consulta = useConsulta(codigo, () => api.consultarCobranca(codigo));
  // Parcelas e total do pagamento feito nesta tela (a cobrança não os guarda; specs/026-parcelamento-compras, R12).
  const [parcelamento, definirParcelamento] = useState<Parcelamento | null>(null);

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

  return <Moldura>{visao(consulta, sessao.usuarioId, sessao.tipoConta === 'PessoaJuridica', parcelamento, definirParcelamento)}</Moldura>;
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
  // Direcionada a esta PF e pendente: aguarda a aprovação, que ainda não está na interface (specs/029, R10).
  if (cobranca.tipo === 'direcionada' && cobranca.status === 'Pendente' && cobranca.destinatario?.usuarioId === usuarioId) {
    return <CobrancaAguardandoAprovacao cobranca={cobranca} />;
  }
  if (cobranca.status === 'Pendente') return <PagarCobranca consulta={consulta} aoPagar={aoParcelar} />;
  return cobranca.pagamento ? (
    <ComprovanteCartao cobranca={cobranca} parcelamento={parcelamento} />
  ) : (
    <CobrancaSemAcao cobranca={cobranca} motivo="indisponivel" />
  );
}
