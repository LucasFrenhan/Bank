import { Link } from 'react-router';
import { api } from '../../api/cliente';
import { Cartao } from '../../design/componentes/Feedback';
import { useConsulta } from '../useConsulta';
import estilos from './BlocoCobrancas.module.css';

/**
 * Cobranças recebidas no início da PF (specs/030-cobrancas-recebidas, US2; FR-016, FR-017; R14): consulta própria, e o
 * link continua disponível enquanto ela carrega ou se falhar.
 */
export function BlocoCobrancas() {
  const consulta = useConsulta('cobrancas-pendentes', () => api.listarCobrancasRecebidas({ status: 'Pendente', pagina: 1, tamanhoPagina: 1 }));
  const pendentes = consulta.estado === 'pronto' ? Number(consulta.dados.totalItens) : 0;

  return (
    <Cartao className={estilos.bloco} rotulo="Cobranças">
      <div>
        <h2>Cobranças</h2>
        <p className={pendentes > 0 ? estilos.pendentes : estilos.apoio}>{texto(consulta.estado, pendentes)}</p>
      </div>
      <Link to={pendentes > 0 ? '/cobrancas/recebidas?situacao=pendentes' : '/cobrancas/recebidas'} className={estilos.link}>
        Ver cobranças
      </Link>
    </Cartao>
  );
}

function texto(estado: 'carregando' | 'pronto' | 'erro', pendentes: number): string {
  if (estado === 'carregando') return 'Consultando as cobranças…';
  if (estado === 'erro') return 'Não foi possível consultar as pendentes.';
  if (pendentes === 0) return 'Nenhuma cobrança pendente';
  return pendentes === 1 ? '1 cobrança aguardando a sua resposta' : `${pendentes} cobranças aguardando a sua resposta`;
}
