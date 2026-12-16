import type { Cobranca } from '../api/cliente';
import { formatarDiaCurto } from '../formatacao/dia';

/** "vale até 22 dez" ou "expirou em 22 dez" nas listas; nulo quando o prazo já não importa (specs/030-cobrancas-recebidas). */
export function textoDoPrazo({ status, validaAte }: Pick<Cobranca, 'status' | 'validaAte'>): string | null {
  if (!validaAte) return null;
  if (status === 'Pendente') return `vale até ${formatarDiaCurto(validaAte)}`;
  return status === 'Expirada' ? `expirou em ${formatarDiaCurto(validaAte)}` : null;
}
