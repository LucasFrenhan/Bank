import { Navigate, useParams } from 'react-router';
import { api } from '../../api/cliente';
import { AvisoErro, Carregando } from '../../design/componentes/Feedback';
import { useTitulo } from '../comum';
import { useConsulta } from '../useConsulta';
import { Moldura, NaoEncontrada } from './Cobranca';
import estilos from './Cobrancas.module.css';

/**
 * Abre a cobrança pelo id, como chega na notificação (specs/029-notificacoes-frontend, FR-020; R3): consulta e troca o
 * endereço por `/c/{codigo}` sem guardar esta rota no histórico. Quem vê a cobrança direcionada a API decide.
 */
export function CobrancaPorId() {
  const { cobrancaId = '' } = useParams();
  return <Abrir key={cobrancaId} cobrancaId={cobrancaId} />;
}

function Abrir({ cobrancaId }: { cobrancaId: string }) {
  useTitulo('Cobrança');
  const consulta = useConsulta(cobrancaId, () => api.consultarCobrancaPorId(cobrancaId));

  if (consulta.estado === 'pronto') {
    return <Navigate to={`/c/${encodeURIComponent(consulta.dados.codigo)}`} replace />;
  }

  if (consulta.estado === 'erro' && consulta.erro.codigo === 'cobranca-nao-encontrada') {
    return <NaoEncontrada />;
  }

  return (
    <Moldura>
      {consulta.estado === 'carregando' ? (
        <Carregando texto="Carregando a cobrança…" />
      ) : (
        <div className={estilos.pagina}>
          <h1>Cobrança</h1>
          <AvisoErro erro={consulta.erro} aoTentarDeNovo={consulta.recarregar} />
        </div>
      )}
    </Moldura>
  );
}
