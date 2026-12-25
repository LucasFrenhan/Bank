import { expect, test } from '@playwright/test';
import { entrar } from './apoio';
import { aprovarEstornosPendentes, comprar, criarPfComCartao, criarPj, estadoEstorno } from './apoioCartao';

// Spec 027 US2 e US4 — o cobrador pede o estorno, acompanha a decisão da bandeira e o cliente vê a fatura abatida.
test.describe('Estorno', () => {
  test.setTimeout(180_000);

  test('pedido com recebível suspenso, aprovação pelo operador da bandeira e compra estornada na fatura', async ({ page }) => {
    const pj = await criarPj(page);
    const cartao = await criarPfComCartao(page);
    const { cobrancaId, codigo } = await comprar(page, cartao, pj, 12, 'Caneca');
    await entrar(page, pj);

    await page.goto(`/c/${codigo}`);
    const secao = page.getByRole('region', { name: 'Estorno' });
    await expect(secao).toContainText('Nada é debitado agora: o recebível fica suspenso até a decisão.');
    await secao.getByRole('button', { name: 'Pedir estorno' }).click();
    await secao.getByRole('region', { name: 'Pedir o estorno desta venda?' }).getByRole('button', { name: 'Pedir estorno' }).click();
    await expect(secao.getByText('Aguardando a bandeira')).toBeVisible();

    await page.goto('/cobrancas/recebiveis');
    await expect(page.getByRole('region', { name: 'Lista de recebíveis' })).toContainText('Suspenso até a decisão do estorno');

    // O Worker entrega o pedido à bandeira; o operador aprova; o Worker busca o aviso.
    await expect.poll(() => aprovarEstornosPendentes(), { timeout: 60_000, intervals: [1000, 2000, 5000] }).toBeGreaterThan(0);
    await expect.poll(() => estadoEstorno(page, pj, cobrancaId), { timeout: 90_000, intervals: [2000, 5000] }).toBe('Aprovado');

    // A espera passa da inatividade da sessão do e2e (25 s): entra de novo.
    await entrar(page, pj);
    await page.goto(`/c/${codigo}`);
    await expect(secao.getByText('Estornado')).toBeVisible();
    await page.goto('/cobrancas/recebiveis');
    await expect(page.getByRole('region', { name: 'Lista de recebíveis' })).toContainText('Cancelado pelo estorno da venda');

    await entrar(page, cartao.pf);
    await page.goto('/cartao/faturas');
    await page.getByRole('region', { name: 'Fatura em destaque' }).getByRole('link').click();
    const lancamentos = page.getByRole('region', { name: 'Lançamentos' });
    await expect(lancamentos).toContainText('Estorno: Estornado');
    await expect(lancamentos).toContainText(/-R\$\s12,00/);
  });
});
