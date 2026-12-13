import type { Cobranca } from '../../api/cliente';
import { Aviso } from '../../design/componentes/Feedback';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { formatarDataHora } from '../../formatacao/data';
import { useTitulo } from '../comum';
import estilos from './Cobrancas.module.css';
import { ResumoCobranca } from './ResumoCobranca';

/**
 * Cobrança direcionada à PF, pendente: a aprovação com o cartão ainda não chegou à interface (#70), então a tela mostra
 * a cobrança e explica, sem ação de pagar (specs/029-notificacoes-frontend, FR-021; R10).
 */
export function CobrancaAguardandoAprovacao({ cobranca }: { cobranca: Cobranca }) {
  useTitulo('Cobrança');

  return (
    <div className={estilos.pagina}>
      <div className={estilos.tituloComSelo}>
        <h1>Cobrança</h1>
        <SeloSituacao situacao={cobranca.status} />
      </div>
      <p className={estilos.apoio}>{cobranca.lojista.nome} cobra de você</p>
      <ResumoCobranca cobranca={cobranca}>
        <div>
          <dt>Enviada em</dt>
          <dd>{formatarDataHora(cobranca.criadoEm)}</dd>
        </div>
      </ResumoCobranca>
      <Aviso variante="info" nota titulo="A aprovação desta cobrança ainda não está disponível por aqui">
        <p>
          Esta cobrança foi enviada para você e será aprovada com o seu cartão de crédito. Quando a aprovação chegar à
          interface, ela aparece nesta tela.
        </p>
      </Aviso>
    </div>
  );
}
