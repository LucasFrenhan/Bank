import { expect, test, type Locator, type Page } from '@playwright/test';
import { cpf, criarContaPelaApi, email, entrar, SENHA, esperarNotificacoes, tokenPelaApi, transferirPelaApi } from './apoio';
import { comprar, criarPfComCartao, criarPj, emitirCobrancaDirecionada } from './apoioCartao';

/** Avança com Tab até o elemento receber o foco (no máximo `limite` paradas). */
async function tabAte(page: Page, alvo: Locator, limite = 25): Promise<void> {
  for (let i = 0; i < limite && !(await alvo.evaluate((el) => el === document.activeElement)); i++) {
    await page.keyboard.press('Tab');
  }
  await expect(alvo).toBeFocused();
  const contorno = await alvo.evaluate((el) => getComputedStyle(el).outlineStyle);
  expect(contorno, 'foco visível').not.toBe('none');
}

// Spec 007 US6 / FR-028 — transferência e extrato só com teclado.
test.describe('Teclado — transferências e extrato', () => {
  test.skip(({ isMobile }) => isMobile, 'navegação por teclado verificada no desktop');

  test('transferência completa e filtros/páginas do extrato só pelo teclado', async ({ page }) => {
    const pf = await criarContaPelaApi(page, 'PessoaFisica', 'Lucas Teclado');
    const pj = await criarContaPelaApi(page, 'PessoaJuridica', 'Padaria Teclado Ltda');
    await entrar(page, pf);
    await page.goto('/transferir');
    // A tela só aparece depois de a sessão ser recuperada (specs/016, FR-017).
    await expect(page.getByRole('heading', { level: 1, name: 'Transferir dinheiro' })).toBeVisible();

    await page.keyboard.press('Tab');
    await expect(page.getByRole('link', { name: 'Pular para o conteúdo' })).toBeFocused();
    const documento = page.getByLabel('CPF ou CNPJ de quem vai receber');
    await tabAte(page, documento);
    await page.keyboard.type(pj.documento);
    await expect(page.getByRole('group', { name: 'Destinatário' })).toContainText('Padaria Teclado Ltda');

    await page.keyboard.press('Tab');
    await expect(page.getByLabel('Valor')).toBeFocused();
    await page.keyboard.type('1,25');
    await tabAte(page, page.getByRole('button', { name: 'Continuar' }));
    await page.keyboard.press('Enter');

    await expect(page.getByRole('heading', { name: 'Confira antes de enviar' })).toBeVisible();
    await expect(page.locator('[aria-current="step"]')).toContainText('Confirmar');
    await tabAte(page, page.getByRole('button', { name: /^Transferir R\$/ }));
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: 'Transferência concluída' })).toBeVisible();
    await tabAte(page, page.getByRole('link', { name: 'Voltar ao início' }));

    await page.goto('/extrato');
    await expect(page.getByText('Padaria Teclado Ltda')).toBeVisible();
    await tabAte(page, page.getByRole('button', { name: 'Saídas' }));
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/extrato\?direcao=saidas$/);
    await expect(page.getByText('Saldo inicial', { exact: true })).toHaveCount(0);
    await page.keyboard.press('Space');
    await expect(page.getByRole('button', { name: 'Saídas' })).toHaveAttribute('aria-pressed', 'true');
  });
});

// US5 / FR-001a — cadastro, login e saída só com teclado; foco visível; erros anunciados.
test.describe('Teclado', () => {
  test.skip(({ isMobile }) => isMobile, 'navegação por teclado verificada no desktop');

  test('cadastro com erro, correção, saída e login só pelo teclado', async ({ page }) => {
    const conta = { email: email(), documento: cpf() };
    await page.goto('/criar-conta');

    // Envio vazio: foco no primeiro campo inválido e erros anunciados.
    await page.getByRole('button', { name: 'Criar conta' }).focus();
    await page.keyboard.press('Enter');
    await expect(page.getByLabel('Nome completo')).toBeFocused();
    await expect(page.getByLabel('Nome completo')).toHaveAttribute('aria-invalid', 'true');

    await page.keyboard.type('Lucas Silva');
    await page.keyboard.press('Tab');
    await expect(page.getByLabel('CPF', { exact: true })).toBeFocused();
    await page.keyboard.type(conta.documento);
    await page.keyboard.press('Tab');
    await page.keyboard.type(conta.email);
    await page.keyboard.press('Tab');
    await page.keyboard.type(SENHA);
    await page.keyboard.press('Enter');

    await expect(page.getByRole('heading', { name: 'Olá, Lucas' })).toBeVisible();

    // "Pular para o conteúdo" é a primeira parada e leva ao conteúdo principal.
    await page.keyboard.press('Tab');
    const pular = page.getByRole('link', { name: 'Pular para o conteúdo' });
    await expect(pular).toBeFocused();
    const contorno = await pular.evaluate((el) => getComputedStyle(el).outlineStyle);
    expect(contorno).not.toBe('none');

    // Sair pelo teclado (menu lateral).
    const sair = page.getByRole('navigation', { name: 'Menu principal', exact: true }).getByRole('button', { name: 'Sair' });
    for (let i = 0; i < 15 && !(await sair.evaluate((el) => el === document.activeElement)); i++) {
      await page.keyboard.press('Tab');
    }
    await expect(sair).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/entrar$/);

    // Login pelo teclado.
    await page.getByLabel('E-mail').focus();
    await page.keyboard.type(conta.email);
    await page.keyboard.press('Tab');
    await page.keyboard.type(SENHA);
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: 'Olá, Lucas' })).toBeVisible();
  });
});

// Spec 013 US3 — copiar os dados da conta só pelo teclado.
test.describe('Teclado — dados da conta', () => {
  test.skip(({ isMobile }) => isMobile, 'navegação por teclado verificada no desktop');

  test('chega a "Copiar dados da conta" com Tab e copia com Enter', async ({ page, context }) => {
    await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    await entrar(page, await criarContaPelaApi(page));

    const cartao = page.getByRole('region', { name: 'Dados da conta' });
    await tabAte(page, cartao.getByRole('button', { name: 'Copiar dados da conta' }));
    await page.keyboard.press('Enter');
    await expect(cartao.getByRole('status')).toHaveText('Dados da conta copiados');
  });
});

// Spec 029 — sino, painel e página de notificações só pelo teclado.
test.describe('Teclado — notificações', () => {
  test.skip(({ isMobile }) => isMobile, 'navegação por teclado verificada no desktop');

  test('sino → painel → notificação; Esc devolve o foco; filtros, páginas e "Marcar todas"', async ({ page }) => {
    test.setTimeout(150_000);
    const pagador = await criarContaPelaApi(page, 'PessoaFisica', 'Ana Teclado');
    const recebedor = await criarContaPelaApi(page, 'PessoaFisica', 'Bruno Teclado');
    const token = await tokenPelaApi(page, pagador);
    // 21 notificações: a página tem 20 por vez.
    for (let i = 0; i < 21; i++) await transferirPelaApi(page, token, recebedor.documento, 0.01);
    await esperarNotificacoes(page, recebedor, 21);
    await entrar(page, recebedor);

    const sino = page.getByRole('button', { name: /^Notificações,/ }).filter({ visible: true });
    await expect(sino).toHaveAccessibleName('Notificações, 21 não lidas');
    await tabAte(page, sino);
    await page.keyboard.press('Enter');
    const painel = page.getByRole('region', { name: 'Notificações recentes' });
    await expect(painel.getByRole('heading', { name: 'Notificações' })).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(painel).toHaveCount(0);
    await expect(sino).toBeFocused();

    await page.keyboard.press('Enter');
    await expect(painel.getByRole('listitem')).toHaveCount(5);
    await page.keyboard.press('Tab');
    await expect(painel.getByRole('link').first()).toBeFocused();
    const marcacao = page.waitForResponse((r) => r.url().endsWith('/lida') && r.request().method() === 'POST');
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/transferencias\//);
    await marcacao;

    await page.goto('/notificacoes');
    await expect(sino).toHaveAccessibleName('Notificações, 20 não lidas');
    const filtros = page.getByRole('group', { name: 'Mostrar' });
    await tabAte(page, filtros.getByRole('button', { name: /^Não lidas/ }));
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/situacao=nao-lidas/);
    await tabAte(page, page.getByRole('button', { name: 'Marcar todas como lidas' }));
    await tabAte(page, filtros.getByRole('button', { name: 'Todas', exact: true }), 40);
    await page.keyboard.press('Enter');
    await tabAte(page, page.getByRole('button', { name: 'Próxima' }), 60);
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/pagina=2/);
    await tabAte(page, page.getByRole('button', { name: 'Marcar todas como lidas' }), 60);
    await page.keyboard.press('Enter');
    await expect(page.getByText('20 notificações marcadas como lidas.')).toBeVisible();
    await expect(sino).toHaveAccessibleName('Notificações, nenhuma não lida');
  });
});

// Spec 030 — cobranças recebidas e nova cobrança para uma pessoa só pelo teclado.
test.describe('Teclado — cobranças recebidas', () => {
  test.skip(({ isMobile }) => isMobile, 'navegação por teclado verificada no desktop');
  test.setTimeout(90_000);

  test('lista, filtro, aprovação e recusa', async ({ page }) => {
    const pj = await criarPj(page, 'Padaria Teclado Ltda');
    const { pf } = await criarPfComCartao(page, 'Ana Teclado');
    await emitirCobrancaDirecionada(page, pj, pf.documento, 150, 'Para aprovar');
    await emitirCobrancaDirecionada(page, pj, pf.documento, 13, 'Para recusar');
    await entrar(page, pf);

    const lista = page.getByRole('region', { name: 'Lista de cobranças recebidas' });
    await tabAte(page, page.getByRole('region', { name: 'Cobranças', exact: true }).getByRole('link', { name: 'Ver cobranças' }));
    await page.keyboard.press('Enter');
    await expect(lista.getByRole('listitem')).toHaveCount(2);

    await tabAte(page, lista.getByRole('link', { name: /Para aprovar/ }));
    await page.keyboard.press('Enter');
    const parcelas = page.getByLabel('Parcelas');
    await expect(parcelas).toBeVisible();
    await tabAte(page, parcelas);
    await page.keyboard.press('ArrowDown');
    await expect(parcelas).toHaveValue('2');
    await tabAte(page, page.getByRole('button', { name: /^Aprovar R\$/ }));
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: 'Pagamento aprovado', level: 1 })).toBeFocused();

    await page.goto('/cobrancas/recebidas');
    await expect(lista.getByRole('listitem')).toHaveCount(2);
    await tabAte(page, page.getByRole('button', { name: 'Pendentes' }));
    await page.keyboard.press('Enter');
    await expect(lista.getByRole('listitem')).toHaveCount(1);
    await tabAte(page, lista.getByRole('link', { name: /Para recusar/ }));
    await page.keyboard.press('Enter');

    const recusar = page.getByRole('button', { name: 'Recusar cobrança' });
    await expect(recusar).toBeVisible();
    await tabAte(page, recusar);
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: 'Recusar esta cobrança?' })).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(recusar).toBeFocused();
    await page.keyboard.press('Enter');
    await tabAte(page, page.getByRole('button', { name: 'Recusar', exact: true }));
    await page.keyboard.press('Enter');
    await expect(page.getByText(/^Você recusou esta cobrança em/)).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Cobrança', level: 1 })).toBeFocused();
  });

  test('nova cobrança para uma pessoa', async ({ page }) => {
    const pj = await criarPj(page, 'Padaria Teclado Ltda');
    const { pf } = await criarPfComCartao(page, 'Bia Teclado');
    await entrar(page, pj);
    await page.goto('/cobrancas/nova');
    const porLink = page.getByRole('radio', { name: 'Gerar um link' });
    await expect(porLink).toBeChecked();
    for (let i = 0; i < 25 && !(await porLink.evaluate((el) => el === document.activeElement)); i++) await page.keyboard.press('Tab');
    await page.keyboard.press('ArrowDown');
    await expect(page.getByRole('radio', { name: 'Enviar para uma pessoa' })).toBeChecked();

    await tabAte(page, page.getByLabel('CPF de quem vai pagar'));
    await page.keyboard.type(pf.documento);
    await tabAte(page, page.getByLabel('Valor'));
    await page.keyboard.type('1500');
    await tabAte(page, page.getByLabel('Descrição'));
    await page.keyboard.type('Assinatura');
    await tabAte(page, page.getByRole('button', { name: 'Emitir cobrança' }));
    await page.keyboard.press('Enter');
    await expect(page.getByRole('region', { name: 'Detalhes' })).toContainText('Bia Teclado');
  });
});

// Spec 031 — o caminho cartão → faturas → fatura → faturas → cartão só pelo teclado, passando pela trilha (FR-015, SC-005).
test.describe('Teclado — navegação das faturas', () => {
  test.skip(({ isMobile }) => isMobile, 'navegação por teclado verificada no desktop');

  test('cartão, lista, destaque, trilha e voltar', async ({ page }) => {
    const pj = await criarPj(page);
    const cartao = await criarPfComCartao(page);
    await comprar(page, cartao, pj, 3, 'Teclado');
    await entrar(page, cartao.pf);
    await page.goto('/cartao');
    await expect(page.getByRole('heading', { level: 1, name: 'Cartão' })).toBeVisible();

    await tabAte(page, page.getByRole('region', { name: 'Fatura atual' }).getByRole('link', { name: 'Ver faturas' }), 40);
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/cartao\/faturas$/);

    await tabAte(page, page.getByRole('region', { name: 'Fatura em destaque' }).getByRole('link'), 40);
    await page.keyboard.press('Enter');
    await expect(page.getByRole('region', { name: 'Lançamentos' })).toContainText('Cafeteria Grão Ltda');

    // Pela trilha: "Faturas" leva à lista; dela, "Cartão" leva ao cartão.
    await tabAte(page, page.getByRole('navigation', { name: 'Caminho' }).getByRole('link', { name: 'Faturas' }), 40);
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/cartao\/faturas$/);
    await tabAte(page, page.getByRole('navigation', { name: 'Caminho' }).getByRole('link', { name: 'Cartão' }), 40);
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/cartao$/);
  });
});
