import { expect, test, type Page } from '@playwright/test';
import { encerrarSessaoDoNavegador, entrar, semRolagemHorizontal, semViolacoesA11y } from './apoio';
import { aprovarCobranca, criarPfComCartao, criarPj, emitirCobrancaDirecionada, expirarCobranca } from './apoioCartao';

// Spec 030 — telas das cobranças recebidas em desktop e celular, com axe, e as capturas de docs/design/telas (só com
// CAPTURAR_TELAS=1, para não reescrever as imagens a cada execução). As larguras de 320 a 1920 px ficam em responsividade.
const CAPTURAR = process.env.CAPTURAR_TELAS === '1';

async function conferir(page: Page, nome: string): Promise<void> {
  for (const [largura, altura, prefixo] of [
    [1440, 900, 'desktop'],
    [390, 844, 'mobile'],
  ] as const) {
    await page.setViewportSize({ width: largura, height: altura });
    await semRolagemHorizontal(page);
    await semViolacoesA11y(page);
    if (CAPTURAR) {
      await page.screenshot({ path: `../../docs/design/telas/${prefixo}-${nome}.png`, animations: 'disabled' });
    }
  }
}

test.describe('Telas de cobranças recebidas', () => {
  test.skip(({ isMobile }) => isMobile, 'executado só no projeto desktop');
  test.setTimeout(120_000);

  test('início com o bloco, lista, encerrada e nova cobrança', async ({ page }) => {
    const pj = await criarPj(page, 'Cafeteria Grão Especial Ltda');
    const { pf } = await criarPfComCartao(page, 'Lucas Silva');
    const paga = await emitirCobrancaDirecionada(page, pj, pf.documento, 42.5, 'Kit 3 pacotes');
    const expirada = await emitirCobrancaDirecionada(page, pj, pf.documento, 120, 'Curso de barista');
    await emitirCobrancaDirecionada(page, pj, pf.documento, 89.9, 'Mensalidade do clube de café');
    await aprovarCobranca(page, pf, paga.codigo);
    expirarCobranca(expirada.cobrancaId);

    await entrar(page, pf);
    await expect(page.getByRole('region', { name: 'Cobranças', exact: true })).toContainText('1 cobrança aguardando a sua resposta');
    await conferir(page, '25-inicio-cobrancas');

    await page.goto('/cobrancas/recebidas');
    const lista = page.getByRole('region', { name: 'Lista de cobranças recebidas' });
    await expect(lista.getByRole('listitem')).toHaveCount(3);
    await conferir(page, '26-cobrancas-recebidas');

    await page.goto(`/c/${expirada.codigo}`);
    await expect(page.getByText(/^O prazo para responder terminou em/)).toBeVisible();
    await conferir(page, '27-cobranca-encerrada');
    await encerrarSessaoDoNavegador(page);

    await entrar(page, pj);
    await page.goto('/cobrancas/nova');
    await page.getByRole('radio', { name: 'Enviar para uma pessoa' }).check();
    await page.getByLabel('CPF de quem vai pagar').fill('529.982.247-25');
    await page.getByLabel('Valor').fill('89,90');
    await page.getByLabel('Descrição').fill('Mensalidade do clube de café');
    await conferir(page, '28-nova-cobranca-pessoa');
  });
});
