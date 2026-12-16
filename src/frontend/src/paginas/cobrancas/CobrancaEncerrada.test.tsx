import { screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import {
  CODIGO,
  COBRANCA_CANCELADA,
  COBRANCA_EXPIRADA,
  COBRANCA_PAGA,
  COBRANCA_RECUSADA,
  cobranca,
  cobrancaDirecionada,
} from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Cobrança direcionada já encerrada, vista pela destinatária (specs/030-cobrancas-recebidas, US1). */

function abrir(dados: object, sessao: 'PessoaFisica' | 'PessoaJuridica' = 'PessoaFisica') {
  servidor.use(http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(dados)));
  return renderizarApp(`/c/${CODIGO}`, { sessao });
}

describe('Cobrança encerrada para a destinatária', () => {
  it.each([
    ['Recusada', COBRANCA_RECUSADA, 'Você recusou esta cobrança em 25 nov 2026, 07:00.'],
    ['Expirada', COBRANCA_EXPIRADA, 'O prazo para responder terminou em 1 dez 2026.'],
    ['Cancelada', COBRANCA_CANCELADA, 'A loja cancelou esta cobrança em 25 nov 2026, 08:30.'],
  ])('%s: selo, texto e dados, sem ações', async (situacao, encerramento, texto) => {
    abrir(cobrancaDirecionada(encerramento));

    expect(await screen.findByText(texto)).toBeInTheDocument();
    expect(screen.getByText(situacao, { exact: true })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: 'Cobrança' })).not.toHaveFocus();
    expect(screen.getByRole('region', { name: 'Cobrança' })).toHaveTextContent('Kit 3 Pacotes');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('paga: o comprovante, como na cobrança por link', async () => {
    abrir(cobrancaDirecionada(COBRANCA_PAGA));
    expect(await screen.findByRole('heading', { level: 1, name: 'Pagamento aprovado' })).toBeInTheDocument();
  });

  it('por link cancelada: continua "não está mais disponível"', async () => {
    abrir(cobranca(COBRANCA_CANCELADA));
    expect(await screen.findByText('Esta cobrança não está mais disponível')).toBeInTheDocument();
    expect(screen.getByText('Ela já foi paga, recusada, cancelada ou expirou.')).toBeInTheDocument();
  });

  it('lojista emissor: o detalhe, não a tela da destinatária', async () => {
    abrir(cobrancaDirecionada({ lojista: { usuarioId: 'usuario-1', nome: 'Loja', documento: '98765432000199' } }), 'PessoaJuridica');
    expect(await screen.findByRole('heading', { name: /R\$\s299,90/, level: 1 })).toBeInTheDocument();
    expect(screen.queryByText(/cobra de você/)).not.toBeInTheDocument();
  });
});
