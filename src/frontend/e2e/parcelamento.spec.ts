import { expect, test } from '@playwright/test';
import { acumularSaldo, entrar } from './apoio';
import { comprar, criarPfComCartao, criarPj, emitirCobranca, limiteDisponivel, prepararFatura } from './apoioCartao';

// Spec 026 US5 — pagamento parcelado, faturas futuras, parcela no detalhe e adiantamento (FR-023, SC-007).
test.describe('Parcelamento', () => {
  test('paga em 3x, vê as futuras e a parcela, e adianta a fatura da última', async ({ page }) => {
    const pj = await criarPj(page);
    const cartao = await criarPfComCartao(page);
    const { codigo } = await emitirCobranca(page, pj, 300, 'Cadeira');
    await acumularSaldo(page, cartao.pf, 10); // R$ 10,00 iniciais + R$ 100,00
    await entrar(page, cartao.pf);

    await page.goto(`/c/${codigo}`);
    const parcelas = page.getByLabel('Parcelas');
    await expect(parcelas.locator('option')).toHaveCount(10);
    await parcelas.selectOption('3');
    await expect(parcelas.locator('option:checked')).toHaveText(/^3x de R\$\s100,00 sem juros$/);
    await page.getByRole('button', { name: 'Usar meu cartão' }).click();
    await page.getByLabel('CVV').fill(cartao.dados.cvv);
    await page.getByRole('button', { name: /^Pagar R\$\s300,00$/ }).click();
    const comprovante = page.getByRole('region', { name: 'Comprovante' });
    await expect(comprovante).toContainText(/Parcelas\s*3x/);
    await expect(comprovante).toContainText(/Total no cartão\s*R\$\s300,00/);

    await page.goto('/cartao/faturas');
    const futuras = page.getByRole('region', { name: 'Próximas faturas' });
    await expect(futuras.getByRole('link')).toHaveCount(2);
    await expect(page.getByRole('region', { name: 'Fatura em destaque' }).getByRole('link')).toContainText(/R\$\s100,00/);

    // Spec 031 US1-4: com faturas futuras, o cartão mostra a mesma fatura atual que o destaque da lista.
    await page.goto('/cartao');
    const resumo = page.getByRole('region', { name: 'Fatura atual' });
    await expect(resumo).toContainText(/R\$\s100,00/);
    await expect(resumo).toContainText('Aberta');
    await resumo.getByRole('link', { name: 'Ver faturas' }).click();
    await expect(page.getByRole('region', { name: 'Fatura em destaque' })).toContainText(/AbertaR\$\s100,00/);

    await page.getByRole('region', { name: 'Fatura em destaque' }).getByRole('link').click();
    await expect(page.getByRole('region', { name: 'Lançamentos' })).toContainText(/Parcela 1 de 3 · faltam R\$\s200,00 \(2 parcelas\)/);

    await page.goto('/cartao/faturas');
    await futuras.getByRole('link').first().click(); // a mais distante: parcela 3
    await expect(page.getByRole('region', { name: 'Lançamentos' })).toContainText('Parcela 3 de 3 · última parcela');
    const limite = await limiteDisponivel(page, cartao.pf);
    await page.getByRole('button', { name: 'Adiantar pagamento' }).click();
    const confirmacao = page.getByRole('region', { name: 'Confira antes de adiantar' });
    await expect(confirmacao).toContainText('Compras feitas depois do pagamento vão para outra fatura');
    await confirmacao.getByRole('button', { name: /^Adiantar R\$\s100,00$/ }).click();
    await expect(page.getByText('Paga', { exact: true })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Resumo' })).toContainText('Adiantada em');

    // O limite volta pelo aviso cartoes.fatura-paga, entregue pelo Worker (FR-017).
    await expect.poll(() => limiteDisponivel(page, cartao.pf), { timeout: 30_000 }).toBe(limite + 100);
    await page.goto('/cartao/faturas');
    await page.getByRole('region', { name: 'Fatura em destaque' }).getByRole('link').click();
    await expect(page.getByRole('region', { name: 'Lançamentos' })).toContainText(
      /Parcela 1 de 3 · faltam R\$\s100,00 \(1 parcela\) · 1 parcela já adiantada/,
    );
  });

  test('com fatura vencida, o adiantamento fica desabilitado com o motivo', async ({ page }) => {
    const pj = await criarPj(page);
    const cartao = await criarPfComCartao(page);
    await comprar(page, cartao, pj, 90, 'Curso', 3);
    prepararFatura(cartao.pf.email, 'Vencida'); // só a da parcela 1
    await entrar(page, cartao.pf);

    await page.goto('/cartao/faturas');
    await page.getByRole('region', { name: 'Próximas faturas' }).getByRole('link').first().click();
    const botao = page.getByRole('button', { name: 'Adiantar pagamento' });
    await expect(botao).toBeDisabled();
    await expect(page.getByText('Pague a fatura vencida antes de adiantar esta.')).toBeVisible();
  });
});
