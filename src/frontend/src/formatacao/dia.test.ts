import { formatarCompetencia, formatarDia, formatarDiaCurto, hojeBrasilia, nomeMes, somarDias, tituloCompetencia } from './dia';

/** Datas de regra sem fuso (specs/015, FR-024). */
describe('dia', () => {
  const fuso = process.env.TZ;
  afterEach(() => {
    if (fuso === undefined) delete process.env.TZ;
    else process.env.TZ = fuso;
  });

  it.each(['America/Sao_Paulo', 'UTC', 'Pacific/Kiritimati', 'Pacific/Pago_Pago'])('mesmo dia em %s', (tz) => {
    process.env.TZ = tz;
    expect(formatarDia('2026-12-07')).toBe('7 dez 2026');
    expect(formatarDia('2027-01-01')).toBe('1 jan 2027');
    expect(formatarDiaCurto('2026-03-31')).toBe('31 mar');
    expect(nomeMes('2026-12')).toBe('dezembro');
    expect(formatarCompetencia('2027-01')).toBe('janeiro de 2027');
    expect(tituloCompetencia('2026-12')).toBe('Dezembro de 2026');
    expect(somarDias('2026-12-16', 7)).toBe('2026-12-23');
  });

  it.each([
    ['2026-04-30', 1, '2026-05-01'],
    ['2026-12-30', 7, '2027-01-06'],
    ['2028-02-28', 1, '2028-02-29'],
    ['2026-02-15', 30, '2026-03-17'],
  ])('soma de dias: %s + %i = %s', (dia, dias, esperado) => {
    expect(somarDias(dia, dias)).toBe(esperado);
  });

  it('hoje em Brasília vira à meia-noite de lá', () => {
    expect(hojeBrasilia(new Date('2026-12-11T02:59:59Z'))).toBe('2026-12-10');
    expect(hojeBrasilia(new Date('2026-12-11T03:00:00Z'))).toBe('2026-12-11');
  });
});
