/**
 * Caminho único (specs/031-navegacao-faturas, FR-001 e SC-001): só a lista de faturas abre uma fatura. Os demais pontos
 * de entrada (cartão, início, notificações, comprovante e avisos de erro) levam à lista, por `enderecoLista`.
 */

const fontes = import.meta.glob<string>(['../../**/*.{ts,tsx}', '!../../**/*.test.{ts,tsx}', '!../../testes/**'], {
  query: '?raw',
  import: 'default',
  eager: true,
});

// Não são links: a declaração da rota e o padrão de rota da telemetria.
const FORA = ['../../App.tsx', '../../telemetria/ponte.ts', './Faturas.tsx', '../../api/schema.d.ts'];

describe('só a lista abre uma fatura', () => {
  it('encontra os fontes', () => {
    expect(Object.keys(fontes).length).toBeGreaterThan(50);
    expect(Object.keys(fontes)).toContain('./Faturas.tsx');
  });

  it.each(Object.entries(fontes).filter(([caminho]) => !FORA.includes(caminho)))('%s não leva ao detalhe da fatura', (_, texto) => {
    expect(texto).not.toMatch(/enderecoFatura\(/);
    expect(texto).not.toMatch(/['"`]\/cartao\/faturas\/(\$\{|\d)/);
  });

  it('a lista é o único lugar que usa enderecoFatura', () => {
    expect(fontes['./Faturas.tsx']).toMatch(/<Link to=\{enderecoFatura\(fatura\)\}/);
  });
});
