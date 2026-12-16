import estilos from './SeloSituacao.module.css';

export type TomSituacao = 'atencao' | 'entrada' | 'info' | 'erro' | 'neutro';

/** Rótulo e cor por situação (specs/015, data-model "Situações e rótulos"). */
const SITUACOES: Record<string, { rotulo: string; tom: TomSituacao }> = {
  Pendente: { rotulo: 'Pendente', tom: 'atencao' },
  Paga: { rotulo: 'Paga', tom: 'entrada' },
  Cancelada: { rotulo: 'Cancelada', tom: 'neutro' },
  // Cobrança direcionada (specs/030-cobrancas-recebidas).
  Recusada: { rotulo: 'Recusada', tom: 'erro' },
  Expirada: { rotulo: 'Expirada', tom: 'neutro' },
  Aberta: { rotulo: 'Aberta', tom: 'info' },
  Fechada: { rotulo: 'Fechada', tom: 'neutro' },
  Disponivel: { rotulo: 'Disponível', tom: 'info' },
  Vencida: { rotulo: 'Vencida', tom: 'erro' },
  Liquidado: { rotulo: 'Liquidado', tom: 'entrada' },
  Antecipado: { rotulo: 'Antecipado', tom: 'info' },
  // Pagamento parcial e estorno (specs/027-pagamento-parcial-estorno).
  Encerrada: { rotulo: 'Encerrada', tom: 'neutro' },
  Cancelado: { rotulo: 'Cancelado', tom: 'neutro' },
  Suspenso: { rotulo: 'Suspenso', tom: 'atencao' },
  AguardandoBandeira: { rotulo: 'Aguardando a bandeira', tom: 'atencao' },
  Aprovado: { rotulo: 'Estornado', tom: 'info' },
  Recusado: { rotulo: 'Recusado', tom: 'erro' },
  Expirado: { rotulo: 'Expirado', tom: 'neutro' },
};

/** Situação com texto e cor (nunca só a cor). Desconhecida: o próprio texto da API, sem cor. */
export function SeloSituacao({ situacao }: { situacao: string }) {
  const { rotulo, tom } = SITUACOES[situacao] ?? { rotulo: situacao, tom: 'neutro' as const };
  return <span className={[estilos.selo, estilos[tom]].join(' ')}>{rotulo}</span>;
}
