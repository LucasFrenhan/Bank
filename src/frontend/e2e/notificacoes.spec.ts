import { expect, test, type Page } from '@playwright/test';
import { criarContaPelaApi, entrar, esperarNotificacoes, voltarParaAba, semRolagemHorizontal, semViolacoesA11y, tokenPelaApi, transferirPelaApi } from './apoio';
import { criarPfComCartao, criarPj, emitirCobranca, pagarCobranca } from './apoioCartao';

/** Notificações no frontend (specs/029-notificacoes-frontend; quickstart, cenários 2 a 5). */

/** O sino da barra (celular) ou do menu (desktop): só um está na tela. */
const sino = (page: Page) => page.getByRole('button', { name: /^Notificações,/ }).filter({ visible: true });


test.describe('Notificações', () => {
  test.setTimeout(60_000);

  test('transferência recebida: sino, painel, comprovante e o sino zera', async ({ page }) => {
    const pagador = await criarContaPelaApi(page, 'PessoaFisica', 'Ana Pagadora');
    const recebedor = await criarContaPelaApi(page, 'PessoaFisica', 'Bruno Recebedor');
    await entrar(page, recebedor);
    await expect(sino(page)).toHaveAccessibleName('Notificações, nenhuma não lida');

    const { transferenciaId } = await transferirPelaApi(page, await tokenPelaApi(page, pagador), recebedor.documento, 2.5);
    await esperarNotificacoes(page, recebedor, 1);

    // Sem recarregar: a consulta de quando a aba volta a ficar visível traz a notificação.
    await voltarParaAba(page);
    await expect(sino(page)).toHaveAccessibleName('Notificações, 1 não lida');
    await sino(page).click();
    const painel = page.getByRole('region', { name: 'Notificações recentes' });
    await expect(painel.getByRole('heading', { name: 'Notificações' })).toBeFocused();
    await expect(painel.getByRole('link', { name: /Transferência recebida/ })).toBeVisible();
    await semViolacoesA11y(page);
    await semRolagemHorizontal(page);

    // A marcação não segura a navegação; a página só recarrega depois que ela termina.
    const marcacao = page.waitForResponse((r) => r.url().endsWith('/lida') && r.request().method() === 'POST');
    await painel.getByRole('link', { name: /Transferência recebida/ }).click();
    await expect(page).toHaveURL(new RegExp(`/transferencias/${transferenciaId}$`));
    await marcacao;
    await page.goto('/');
    await expect(sino(page)).toHaveAccessibleName('Notificações, nenhuma não lida');
  });

  test('pagamento de cobrança aprovado: a PJ abre pelo painel e chega à cobrança', async ({ page }) => {
    const pj = await criarPj(page, 'Padaria Avisos Ltda');
    const cartao = await criarPfComCartao(page, 'Carla Compradora');
    const cobranca = await emitirCobranca(page, pj, 5, 'Pão de fermentação natural');
    await entrar(page, pj);
    await expect(sino(page)).toHaveAccessibleName('Notificações, nenhuma não lida');

    await pagarCobranca(page, cartao, cobranca);
    await esperarNotificacoes(page, pj, 1);

    await voltarParaAba(page);
    await expect(sino(page)).toHaveAccessibleName('Notificações, 1 não lida');
    await sino(page).click();
    await page.getByRole('region', { name: 'Notificações recentes' }).getByRole('link', { name: /Pagamento de cobrança aprovado/ }).click();

    await expect(page).toHaveURL(new RegExp(`/c/${cobranca.codigo}$`));
    await expect(page.getByText('Paga', { exact: true })).toBeVisible();
    await expect(sino(page)).toHaveAccessibleName('Notificações, nenhuma não lida');
  });

  test('página: "Ver todas", filtro "Não lidas" e "Marcar todas como lidas"', async ({ page }) => {
    const pagador = await criarContaPelaApi(page, 'PessoaFisica', 'Ana Pagadora');
    const recebedor = await criarContaPelaApi(page, 'PessoaFisica', 'Bruno Recebedor');
    const token = await tokenPelaApi(page, pagador);
    await transferirPelaApi(page, token, recebedor.documento, 1);
    await transferirPelaApi(page, token, recebedor.documento, 2);
    await esperarNotificacoes(page, recebedor, 2);
    await entrar(page, recebedor);

    await expect(sino(page)).toHaveAccessibleName('Notificações, 2 não lidas');
    await sino(page).click();
    await page.getByRole('region', { name: 'Notificações recentes' }).getByRole('link', { name: 'Ver todas' }).click();

    await expect(page).toHaveURL(/\/notificacoes$/);
    await expect(page.getByRole('heading', { name: 'Notificações', level: 1 })).toBeVisible();
    await page.getByRole('group', { name: 'Mostrar' }).getByRole('button', { name: 'Não lidas (2)' }).click();
    await expect(page).toHaveURL(/situacao=nao-lidas/);
    await expect(page.getByRole('region', { name: 'Lista de notificações' }).getByRole('listitem')).toHaveCount(2);
    await semViolacoesA11y(page);
    await semRolagemHorizontal(page);

    await page.getByRole('button', { name: 'Marcar todas como lidas' }).click();
    await expect(page.getByText('2 notificações marcadas como lidas.')).toBeVisible();
    await expect(page.locator('#conteudo').getByText('Nenhuma notificação não lida')).toBeVisible();
    await expect(sino(page)).toHaveAccessibleName('Notificações, nenhuma não lida');
    await expect(page.getByRole('button', { name: 'Marcar todas como lidas' })).toHaveCount(0);
  });
});
