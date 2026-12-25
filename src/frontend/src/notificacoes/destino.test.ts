import type { Notificacao } from '../api/cliente';
import { destinoDe } from './destino';

const ID = '019a8f77-1111-7890-abcd-ef1234567890';

function notificacao(recurso: Partial<Notificacao['recurso']>): Notificacao {
  return {
    notificacaoId: '019a8f88-0000-7000-8000-000000000001',
    tipo: 'Qualquer',
    titulo: 'Título',
    mensagem: 'Mensagem',
    recurso: { tipo: 'transferencia', id: ID, competencia: null, sequencia: null, ...recurso },
    criadoEm: '2026-12-13T12:00:00Z',
    lidaEm: null,
  };
}

// A fatura leva à lista com ela em destaque (specs/031-navegacao-faturas, FR-010), não mais ao detalhe (spec 029, R2).
describe('destino de uma notificação (specs/029-notificacoes-frontend, R5)', () => {
  it.each([
    [{ tipo: 'transferencia' }, `/transferencias/${ID}`],
    [{ tipo: 'cobranca' }, `/cobrancas/id/${ID}`],
    [{ tipo: 'fatura', competencia: '2026-12', sequencia: 1 }, '/cartao/faturas?destaque=2026-12'],
    [{ tipo: 'fatura', competencia: '2026-12', sequencia: 2 }, '/cartao/faturas?destaque=2026-12&sequencia=2'],
    [{ tipo: 'fatura', competencia: '2026-12', sequencia: '3' }, '/cartao/faturas?destaque=2026-12&sequencia=3'],
    [{ tipo: 'fatura', competencia: '2026-12', sequencia: null }, '/cartao/faturas?destaque=2026-12'],
    [{ tipo: 'fatura' }, '/cartao/faturas'],
  ])('%o → %s', (recurso, esperado) => {
    expect(destinoDe(notificacao(recurso))).toBe(esperado);
  });

  it('tipo de recurso desconhecido não tem destino', () => {
    expect(destinoDe(notificacao({ tipo: 'emprestimo' }))).toBeNull();
  });

  it('identificador vai codificado no caminho', () => {
    expect(destinoDe(notificacao({ tipo: 'transferencia', id: 'a/b' }))).toBe('/transferencias/a%2Fb');
  });
});
