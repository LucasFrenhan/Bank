import { expect, test } from '@playwright/test';
import { entrar } from './apoio';
import { comprar, criarPfComCartao, criarPj, prepararFatura, saldoDe } from './apoioCartao';

// Spec 027 US1 e US4 — pagar parte da fatura vendo o restante e os juros; a fatura seguinte com o saldo anterior.
test.describe('Pagamento parcial', () => {
  test('paga o mínimo, vê restante, juros e destino, e a fatura seguinte traz o saldo anterior', async ({ page }) => {
    const pj = await criarPj(page);
    const cartao = await criarPfComCartao(page);
    await comprar(page, cartao, pj, 10, 'Curso');
    const competencia = prepararFatura(cartao.pf.email, 'Disponivel');
    await entrar(page, cartao.pf);

    await page.goto(`/cartao/faturas/${competencia}`);
    await page.getByRole('button', { name: 'Pagar fatura' }).click();
    const confirmacao = page.getByRole('region', { name: 'Confira antes de pagar' });
    const campo = confirmacao.getByLabel('Quanto você quer pagar');
    await expect(campo).toHaveValue('10,00');
    await expect(confirmacao).toContainText(/Mínimo R\$\s3,00/);

    await campo.fill('2,99');
    await expect(confirmacao.getByRole('button', { name: /^Pagar/ })).toBeDisabled();
    await expect(campo).toHaveAttribute('aria-invalid', 'true');

    await campo.fill('3');
    await expect(confirmacao).toContainText(/Restante\s*R\$\s7,00/);
    await expect(confirmacao).toContainText(/Juros do mês \(15%\)\s*R\$\s1,05/);
    await confirmacao.getByRole('button', { name: /^Pagar R\$\s3,00$/ }).click();

    await expect(page.getByText('Paga', { exact: true })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Resumo' })).toContainText('Parcial: o restante foi para a fatura seguinte');
    expect(await saldoDe(page, cartao.pf)).toBe(7);

    await page.goto('/cartao/faturas');
    await expect(page.getByRole('region', { name: 'Lista de faturas' })).toContainText('Paga parcialmente');
    await page.getByRole('region', { name: 'Fatura em destaque' }).getByRole('link').click();
    const lancamentos = page.getByRole('region', { name: 'Lançamentos' });
    await expect(lancamentos).toContainText(/Saldo anterior/);
    await expect(lancamentos).toContainText(/Juros do saldo anterior.*Taxa de 15% ao mês/);
  });
});
