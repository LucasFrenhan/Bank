import { expect, test, type Page } from '@playwright/test';
import { encerrarSessaoDoNavegador, entrar, esperarNotificacoes, semRolagemHorizontal, semViolacoesA11y } from './apoio';
import { aprovarCobranca, criarPfComCartao, criarPj, emitirCobrancaDirecionada, expirarCobranca } from './apoioCartao';

/** Cobranças recebidas pela PF (specs/030-cobrancas-recebidas; quickstart, cenários 2 a 6). */

const sino = (page: Page) => page.getByRole('button', { name: /^Notificações,/ }).filter({ visible: true });

async function conferirTela(page: Page): Promise<void> {
  await semViolacoesA11y(page);
  await semRolagemHorizontal(page);
}

/** Abre pelo sino a notificação com este título. */
async function abrirNotificacao(page: Page, titulo: RegExp): Promise<void> {
  await sino(page).click();
  await page.getByRole('region', { name: 'Notificações recentes' }).getByRole('link', { name: titulo }).click();
}

test.describe('Cobranças recebidas', () => {
  test.setTimeout(90_000);

  test('a PF aprova em parcelas pela notificação e a PJ é avisada', async ({ page }) => {
    const pj = await criarPj(page, 'Clube do Café Ltda');
    const { pf, dados } = await criarPfComCartao(page, 'Paula Aprova');
    const cobranca = await emitirCobrancaDirecionada(page, pj, pf.documento, 150);
    await esperarNotificacoes(page, pf, 1);

    await entrar(page, pf);
    await abrirNotificacao(page, /Nova cobrança/);
    await expect(page).toHaveURL(new RegExp(`/c/${cobranca.codigo}$`));
    await expect(page.getByText('Clube do Café Ltda cobra de você')).toBeVisible();
    await expect(page.getByText(`Visa final ${dados.numero.slice(-4)}`)).toBeVisible();
    await conferirTela(page);

    await page.getByLabel('Parcelas').selectOption('3');
    await page.getByRole('button', { name: /^Aprovar R\$\s150,00$/ }).click();
    await expect(page.getByRole('heading', { name: 'Pagamento aprovado', level: 1 })).toBeFocused();
    await expect(page.getByRole('region', { name: 'Comprovante' })).toContainText('Parcelas3x');
    await conferirTela(page);
    await encerrarSessaoDoNavegador(page);

    await esperarNotificacoes(page, pj, 1);
    await entrar(page, pj);
    await abrirNotificacao(page, /Pagamento de cobrança aprovado/);
    await expect(page.getByText('Paga', { exact: true })).toBeVisible();
  });

  test('a PF recusa pela notificação e a PJ é avisada', async ({ page }) => {
    const pj = await criarPj(page, 'Torrefação do Porto Ltda');
    const { pf } = await criarPfComCartao(page, 'Rita Recusa');
    const cobranca = await emitirCobrancaDirecionada(page, pj, pf.documento, 80);
    await esperarNotificacoes(page, pf, 1);

    await entrar(page, pf);
    await abrirNotificacao(page, /Nova cobrança/);
    await page.getByRole('button', { name: 'Recusar cobrança' }).click();
    await expect(page.getByRole('heading', { name: 'Recusar esta cobrança?' })).toBeFocused();
    await conferirTela(page);
    await page.getByRole('button', { name: 'Recusar', exact: true }).click();
    await expect(page.getByText(/^Você recusou esta cobrança em/)).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Cobrança', level: 1 })).toBeFocused();
    await conferirTela(page);
    await encerrarSessaoDoNavegador(page);

    await esperarNotificacoes(page, pj, 1);
    await entrar(page, pj);
    await abrirNotificacao(page, /Cobrança recusada/);
    await expect(page).toHaveURL(new RegExp(`/c/${cobranca.codigo}$`));
    await expect(page.getByText('Recusada', { exact: true })).toBeVisible();
  });

  test('a PJ emite pela tela para a PF e acompanha até "Paga"; em outra, cancela e a PF é avisada', async ({ page }) => {
    const pj = await criarPj(page, 'Grãos da Serra Ltda');
    const { pf } = await criarPfComCartao(page, 'Nina Direta');

    async function emitirPelaTela(valor: string, descricao: string): Promise<void> {
      await page.goto('/cobrancas/nova');
      await page.getByRole('radio', { name: 'Enviar para uma pessoa' }).check();
      await page.getByLabel('CPF de quem vai pagar').fill(pf.documento);
      await page.getByLabel('Prazo (dias)').fill('10');
      await expect(page.getByText(/^Vale até \d{1,2} [a-z]{3} \d{4}$/)).toBeVisible();
      await page.getByLabel('Valor').fill(valor);
      await page.getByLabel('Descrição').fill(descricao);
      await conferirTela(page);
      await page.getByRole('button', { name: 'Emitir cobrança' }).click();
      await expect(page.getByRole('region', { name: 'Detalhes' })).toContainText('Nina Direta · CPF •••.');
    }

    await entrar(page, pj);
    await emitirPelaTela('60,00', 'Assinatura de janeiro');
    const codigo = new URL(page.url()).pathname.split('/').pop()!;
    await expect(page.getByRole('region', { name: 'Link de pagamento' })).toHaveCount(0);
    await conferirTela(page);
    await aprovarCobranca(page, pf, codigo);
    await expect(page.getByText('Paga', { exact: true })).toBeVisible(); // atualização automática

    await emitirPelaTela('70,00', 'Assinatura de fevereiro');
    await page.getByRole('button', { name: 'Cancelar cobrança' }).click();
    await expect(page.getByText('A pessoa será avisada e não dá para desfazer.')).toBeVisible();
    await page.getByRole('region', { name: 'Cancelar esta cobrança?' }).getByRole('button', { name: 'Cancelar cobrança' }).click();
    await expect(page.getByText('Cancelada', { exact: true })).toBeVisible();
    await encerrarSessaoDoNavegador(page);

    await esperarNotificacoes(page, pf, 3); // duas emissões e o cancelamento
    await entrar(page, pf);
    await abrirNotificacao(page, /Cobrança cancelada/);
    await expect(page.getByText(/^A loja cancelou esta cobrança em/)).toBeVisible();
    await expect(page.getByRole('button', { name: /Aprovar|Recusar/ })).toHaveCount(0);
  });

  test('vencida sem resposta: a PF vê "Expirada" sem ações e a PJ é avisada uma vez', async ({ page }) => {
    test.setTimeout(150_000); // a rotina do Worker roda a cada 60 s
    const pj = await criarPj(page, 'Moinho Central Ltda');
    const { pf } = await criarPfComCartao(page, 'Vera Vencida');
    const cobranca = await emitirCobrancaDirecionada(page, pj, pf.documento, 35);
    expirarCobranca(cobranca.cobrancaId);

    // Para a pessoa, expira na hora, sem esperar a rotina (FR-003).
    await entrar(page, pf);
    await page.goto(`/c/${cobranca.codigo}`);
    await expect(page.getByText(/^O prazo para responder terminou em/)).toBeVisible();
    await expect(page.getByRole('button', { name: /Aprovar|Recusar/ })).toHaveCount(0);
    await conferirTela(page);
    await encerrarSessaoDoNavegador(page);

    await esperarNotificacoes(page, pj, 1, 90_000);
    await entrar(page, pj);
    await abrirNotificacao(page, /Cobrança expirada/);
    await expect(page).toHaveURL(new RegExp(`/c/${cobranca.codigo}$`));
    await expect(page.getByText('Expirada', { exact: true })).toBeVisible();
  });

  test('a PF vai do Início à lista e à cobrança, e volta com o filtro', async ({ page, isMobile }) => {
    const pj = await criarPj(page, 'Escola de Baristas Ltda');
    const { pf } = await criarPfComCartao(page, 'Lia Lista');
    await emitirCobrancaDirecionada(page, pj, pf.documento, 30, 'Aula de dezembro');
    const segunda = await emitirCobrancaDirecionada(page, pj, pf.documento, 45, 'Aula de janeiro');

    await entrar(page, pf);
    const bloco = page.getByRole('region', { name: 'Cobranças', exact: true });
    await expect(bloco).toContainText('2 cobranças aguardando a sua resposta');
    await conferirTela(page);
    const doMenu = page.getByRole('navigation', { name: 'Menu principal', exact: true }).getByRole('link', { name: 'Cobranças' });
    await expect(doMenu).toHaveCount(isMobile ? 0 : 1);

    await bloco.getByRole('link', { name: 'Ver cobranças' }).click();
    await expect(page).toHaveURL(/\/cobrancas\/recebidas\?situacao=pendentes$/);
    const lista = page.getByRole('region', { name: 'Lista de cobranças recebidas' });
    await expect(lista.getByRole('listitem')).toHaveCount(2);
    await expect(lista.getByRole('listitem').first()).toContainText('Aula de janeiro');
    await conferirTela(page);

    await lista.getByRole('link', { name: /Aula de janeiro/ }).click();
    await expect(page).toHaveURL(new RegExp(`/c/${segunda.codigo}$`));
    await page.getByRole('link', { name: 'Voltar às cobranças' }).click();
    await expect(page).toHaveURL(/\/cobrancas\/recebidas\?situacao=pendentes$/);
    await expect(lista.getByRole('listitem')).toHaveCount(2);
  });
});
