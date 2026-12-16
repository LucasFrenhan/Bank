import { screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { CODIGO, COBRANCA_PAGA, cartaoCredito, cobranca, DADOS_CARTAO } from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Cobrança direcionada à PF, ainda sem a aprovação na interface (specs/029-notificacoes-frontend, US4; FR-021; R10). */

const PARA_MIM = { tipo: 'direcionada', destinatario: { usuarioId: 'usuario-1', nome: 'Lucas Silva', documento: '52998224725' } };

function servir(dados: object) {
  servidor.use(
    http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(dados)),
    http.get('*/api/v1/cartoes/meu', () => HttpResponse.json(cartaoCredito())),
    http.get('*/api/v1/cartoes/meu/dados', () => HttpResponse.json(DADOS_CARTAO)),
  );
}

describe('Cobrança direcionada para a PF (US4)', () => {
  it('pendente para mim: resumo, aviso e nenhuma ação de pagar', async () => {
    servir(cobranca(PARA_MIM));
    renderizarApp(`/c/${CODIGO}`, { sessao: 'PessoaFisica' });

    expect(await screen.findByRole('heading', { name: 'Cobrança', level: 1 })).toBeInTheDocument();
    await waitFor(() => expect(document.title).toBe('Cobrança · One Bank'));
    expect(screen.getByText('Pendente')).toBeInTheDocument();
    expect(screen.getByText('Cafeteria Grão Especial LTDA cobra de você')).toBeInTheDocument();
    expect(screen.getByText(/R\$\s299,90/)).toBeInTheDocument();
    expect(screen.getByText('Kit 3 Pacotes')).toBeInTheDocument();
    expect(screen.getByText('Enviada em')).toBeInTheDocument();
    expect(screen.getByText('24 nov 2026, 13:30')).toBeInTheDocument();

    const aviso = screen.getByRole('note');
    expect(within(aviso).getByText('A aprovação desta cobrança ainda não está disponível por aqui')).toBeInTheDocument();
    expect(
      within(aviso).getByText(
        'Esta cobrança foi enviada para você e será aprovada com o seu cartão de crédito. Quando a aprovação chegar à interface, ela aparece nesta tela.',
      ),
    ).toBeInTheDocument();

    expect(screen.queryByRole('button', { name: /Pagar/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Menu principal' })).not.toBeInTheDocument();
  });

  it('direcionada já paga: o caso de hoje (sem ação)', async () => {
    servir(cobranca({ ...PARA_MIM, ...COBRANCA_PAGA }));
    renderizarApp(`/c/${CODIGO}`, { sessao: 'PessoaFisica' });

    expect(await screen.findByRole('heading', { level: 1 })).toBeInTheDocument();
    expect(screen.queryByText(/cobra de você/)).not.toBeInTheDocument();
    expect(screen.queryByRole('note')).not.toBeInTheDocument();
  });

  it('direcionada cancelada: o caso de hoje', async () => {
    servir(cobranca({ ...PARA_MIM, status: 'Cancelada', canceladaEm: '2026-11-25T10:00:00Z' }));
    renderizarApp(`/c/${CODIGO}`, { sessao: 'PessoaFisica' });

    expect(await screen.findByText('Esta cobrança não está mais disponível')).toBeInTheDocument();
    expect(screen.queryByText(/cobra de você/)).not.toBeInTheDocument();
  });

  it('cobrança por link pendente: pagamento como hoje', async () => {
    servir(cobranca());
    renderizarApp(`/c/${CODIGO}`, { sessao: 'PessoaFisica' });

    expect(await screen.findByRole('heading', { name: 'Pagar cobrança', level: 1 })).toBeInTheDocument();
    expect(screen.queryByRole('note')).not.toBeInTheDocument();
  });

  it('lojista emissor: detalhe como hoje', async () => {
    servir(cobranca({ ...PARA_MIM, lojista: { usuarioId: 'usuario-1', nome: 'Loja', documento: '98765432000199' } }));
    renderizarApp(`/c/${CODIGO}`, { sessao: 'PessoaJuridica' });

    expect(await screen.findByRole('heading', { name: /R\$\s299,90/, level: 1 })).toBeInTheDocument();
    expect(screen.queryByText(/cobra de você/)).not.toBeInTheDocument();
  });
});
