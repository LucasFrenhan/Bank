import { expect, test, type Locator, type Page } from '@playwright/test';
import { entrar, semRolagemHorizontal, semViolacoesA11y } from './apoio';
import { comprar, criarPfComCartao, criarPj, prepararFatura } from './apoioCartao';

// Spec 031 — navegação das faturas de 320 a 1920 px, com axe, alvos de toque e a ordem de "Layout por tela"
// (contracts/frontend.md), e as capturas de docs/design/telas (só com CAPTURAR_TELAS=1).
const LARGURAS = [320, 390, 768, 1024, 1440, 1920];
const CAPTURAR = process.env.CAPTURAR_TELAS === '1';

/** Como em telasCartao.spec.ts: links dentro de parágrafo e o "pular para o conteúdo" ficam de fora. */
async function alvosDeToqueAdequados(page: Page): Promise<void> {
  const pequenos = await page.evaluate(() =>
    Array.from(document.querySelectorAll<HTMLElement>('a, button, input, textarea'))
      .filter((el) => el.offsetParent !== null && !el.classList.contains('apenas-leitor-de-tela'))
      .filter((el) => !(el.tagName === 'A' && el.closest('p')))
      .filter((el) => el.getAttribute('href') !== '#conteudo')
      .map((el) => ({ el, r: el.getBoundingClientRect() }))
      .filter(({ r }) => r.width < 43.5 || r.height < 43.5)
      .map(({ el, r }) => `${el.tagName} "${(el.textContent ?? '').trim().slice(0, 30)}" ${Math.round(r.width)}x${Math.round(r.height)}`),
  );
  expect(pequenos).toEqual([]);
}

async function verificar(page: Page): Promise<void> {
  for (const largura of LARGURAS) {
    await page.setViewportSize({ width: largura, height: 900 });
    await semRolagemHorizontal(page);
    await alvosDeToqueAdequados(page);
    await semViolacoesA11y(page);
  }
  await page.setViewportSize({ width: 1440, height: 900 });
}

/** Os elementos aparecem nessa ordem, de cima para baixo, em 320 e em 1440 px. */
async function emOrdem(page: Page, elementos: Locator[]): Promise<void> {
  for (const largura of [320, 1440]) {
    await page.setViewportSize({ width: largura, height: 900 });
    const topos: number[] = [];
    for (const elemento of elementos) {
      topos.push((await elemento.boundingBox())?.y ?? Number.NaN);
    }
    expect(topos, `ordem em ${largura} px`).toEqual([...topos].sort((a, b) => a - b));
    expect(new Set(topos).size, `um abaixo do outro em ${largura} px`).toBe(topos.length);
  }
  await page.setViewportSize({ width: 1440, height: 900 });
}

/** Captura em desktop (1440) e celular (390). */
async function capturar(page: Page, nome: string): Promise<void> {
  if (!CAPTURAR) return;
  for (const [largura, prefixo] of [
    [1440, 'desktop'],
    [390, 'mobile'],
  ] as const) {
    await page.setViewportSize({ width: largura, height: largura === 390 ? 844 : 900 });
    await page.screenshot({ path: `../../docs/design/telas/${prefixo}-${nome}.png`, animations: 'disabled' });
  }
  await page.setViewportSize({ width: 1440, height: 900 });
}

test.describe('Telas da navegação das faturas — larguras e acessibilidade', () => {
  test.skip(({ isMobile }) => isMobile, 'executado só no projeto desktop');
  test.setTimeout(180_000);

  test('cartão, lista com a atual, lista pelo aviso e fatura com a trilha', async ({ page }) => {
    const pj = await criarPj(page);
    const cartao = await criarPfComCartao(page, 'Maria Faturas');
    await comprar(page, cartao, pj, 412.3, 'Cadeira de escritório');
    // Disponível (e não vencida): a vencida bloquearia a segunda compra, que vai para a fatura atual.
    const anterior = prepararFatura(cartao.pf.email, 'Disponivel');
    await comprar(page, cartao, pj, 89.9, 'Livros');
    await entrar(page, cartao.pf);

    // Início com o aviso da fatura a pagar.
    const aviso = page.getByRole('region', { name: 'Aviso de fatura' });
    await expect(aviso.getByRole('link', { name: 'Ver faturas' })).toBeVisible();
    await capturar(page, '15-inicio-aviso-fatura');

    // Cartão: o resumo da atual e o único link para as faturas.
    await page.goto('/cartao');
    const resumo = page.getByRole('region', { name: 'Fatura atual' });
    await expect(resumo).toContainText(/R\$\s89,90/);
    await verificar(page);
    await capturar(page, '11-cartao');

    // Lista pelo cartão: a atual em destaque e a anterior na seção dela.
    await resumo.getByRole('link', { name: 'Ver faturas' }).click();
    const destaque = page.getByRole('region', { name: 'Fatura em destaque' });
    await expect(destaque.getByRole('heading', { level: 2 })).toHaveText('Fatura atual');
    await expect(page.getByRole('region', { name: 'Faturas anteriores' })).toContainText('Disponível');
    await emOrdem(page, [
      page.getByRole('link', { name: 'Voltar ao cartão' }),
      page.getByRole('navigation', { name: 'Caminho' }),
      page.getByRole('heading', { level: 1, name: 'Faturas' }),
      destaque,
      page.getByRole('region', { name: 'Lista de faturas' }),
    ]);
    await verificar(page);
    await capturar(page, '14-faturas');

    // Lista pelo aviso do início: a anterior em destaque.
    await page.goto('/');
    await aviso.getByRole('link', { name: 'Ver faturas' }).click();
    await expect(page).toHaveURL(new RegExp(`destaque=${anterior}$`));
    await expect(destaque.getByRole('heading', { level: 2 })).toHaveText('Fatura em destaque');
    await expect(destaque).toContainText('Disponível');
    await verificar(page);
    await capturar(page, '29-faturas-destaque');

    // Fatura aberta pelo destaque: trilha com o mês.
    await destaque.getByRole('link').click();
    const caminho = page.getByRole('navigation', { name: 'Caminho' });
    await expect(caminho.getByRole('link', { name: 'Faturas' })).toHaveAttribute('href', `/cartao/faturas?destaque=${anterior}`);
    await expect(page.getByRole('button', { name: 'Pagar fatura' })).toBeVisible();
    await emOrdem(page, [page.getByRole('link', { name: 'Voltar às faturas' }), caminho, page.getByRole('heading', { level: 1 })]);
    await verificar(page);
    await capturar(page, '16-fatura');
  });
});
