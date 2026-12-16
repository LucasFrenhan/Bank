import { expect, test, type Page } from '@playwright/test';
import { criarContaPelaApi, encerrarSessaoDoNavegador, entrar, esperarNotificacoes, semRolagemHorizontal, semViolacoesA11y, tokenPelaApi, transferirPelaApi } from './apoio';
import { criarPfComCartao, criarPj, emitirCobrancaDirecionada, pagarCobranca, emitirCobranca } from './apoioCartao';

// Spec 029 — telas das notificações de 320 a 1920 px, com axe, e as capturas de docs/design/telas
// (só com CAPTURAR_TELAS=1, para não reescrever as imagens a cada execução).
const LARGURAS = [320, 390, 768, 1024, 1440, 1920];
const CAPTURAR = process.env.CAPTURAR_TELAS === '1';

async function verificar(page: Page): Promise<void> {
  for (const largura of LARGURAS) {
    await page.setViewportSize({ width: largura, height: 900 });
    await semRolagemHorizontal(page);
    await semViolacoesA11y(page);
  }
}

/** Captura em desktop (1440) e celular (390); `preparar` refaz o estado da tela depois de trocar a largura. */
async function capturar(page: Page, nome: string, preparar: () => Promise<void> = async () => {}): Promise<void> {
  if (!CAPTURAR) return;
  for (const [largura, prefixo] of [
    [1440, 'desktop'],
    [390, 'mobile'],
  ] as const) {
    await page.setViewportSize({ width: largura, height: largura === 390 ? 844 : 900 });
    await preparar();
    await page.screenshot({ path: `../../docs/design/telas/${prefixo}-${nome}.png`, animations: 'disabled' });
  }
}

const sino = (page: Page) => page.getByRole('button', { name: /^Notificações,/ }).filter({ visible: true });
const painel = (page: Page) => page.getByRole('region', { name: 'Notificações recentes' });

async function abrirPainel(page: Page): Promise<void> {
  if ((await painel(page).count()) > 0) await page.keyboard.press('Escape');
  await sino(page).click();
  await expect(painel(page).getByRole('listitem').first()).toBeVisible();
}

test.describe('Telas de notificações — larguras e acessibilidade', () => {
  test.skip(({ isMobile }) => isMobile, 'executado só no projeto desktop');
  test.setTimeout(240_000);

  test('início PF e PJ com o painel, página e cobrança direcionada', async ({ page }) => {
    const pj = await criarPj(page, 'Cafeteria Grão Especial Ltda');
    const cartao = await criarPfComCartao(page, 'Lucas Silva');
    const pagador = await criarContaPelaApi(page, 'PessoaFisica', 'Mariana Costa');
    await transferirPelaApi(page, await tokenPelaApi(page, pagador), cartao.pf.documento, 5.5);
    const direcionada = await emitirCobrancaDirecionada(page, pj, cartao.pf.documento, 89.9, 'Mensalidade do clube de café');
    const porLink = await emitirCobranca(page, pj, 42.5, 'Kit 3 pacotes');
    await pagarCobranca(page, cartao, porLink);
    await esperarNotificacoes(page, cartao.pf, 2);
    await esperarNotificacoes(page, pj, 1);

    // PF: início com o painel aberto.
    await entrar(page, cartao.pf);
    await expect(sino(page)).toHaveAccessibleName(/[1-9]\d* não lidas?$/);
    await abrirPainel(page);
    await verificar(page);
    await capturar(page, '21-inicio-painel-pf', () => abrirPainel(page));

    // PF: histórico.
    await page.goto('/notificacoes');
    await expect(page.getByRole('region', { name: 'Lista de notificações' }).getByRole('listitem').first()).toBeVisible();
    await verificar(page);
    await capturar(page, '23-notificacoes');

    // PF: cobrança direcionada.
    await page.goto(`/c/${direcionada.codigo}`);
    await expect(page.getByRole('button', { name: /^Aprovar R\$/ })).toBeVisible();
    await verificar(page);
    await capturar(page, '24-cobranca-direcionada');
    await encerrarSessaoDoNavegador(page);

    // PJ: início com o painel aberto.
    await entrar(page, pj);
    await expect(sino(page)).toHaveAccessibleName(/[1-9]\d* não lidas?$/);
    await abrirPainel(page);
    await verificar(page);
    await capturar(page, '22-inicio-painel-pj', () => abrirPainel(page));
  });
});
