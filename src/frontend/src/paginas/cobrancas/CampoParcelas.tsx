import type { OpcaoParcelamento } from '../../api/cliente';
import { CampoSelecao } from '../../design/componentes/Campos';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';

const formatar = (valor: number | string) => formatarCentavos(saldoEmCentavos(valor));

/**
 * "3x de R$ 100,00 sem juros" ou "14x de R$ 74,28 (1ª R$ 74,36), juros de 4% (total R$ 1.040,00)"; a marca de acima do
 * limite é informativa: a opção continua selecionável (specs/026-parcelamento-compras, FR-007a; research R12).
 */
export function rotuloOpcao(opcao: OpcaoParcelamento): string {
  const parcelas = Number(opcao.parcelas);
  const acima = opcao.acimaDoLimiteDisponivel ? ' · acima do limite disponível' : '';
  if (parcelas === 1) return `À vista, ${formatar(opcao.total)}${acima}`;

  const demais = formatar(opcao.valorDemaisParcelas);
  const primeira = formatar(opcao.valorPrimeiraParcela);
  const valores = primeira === demais ? `${parcelas}x de ${demais}` : `${parcelas}x de ${demais} (1ª ${primeira})`;
  const juros = Number(opcao.jurosPercentual) > 0 ? `, juros de ${Number(opcao.jurosPercentual)}% (total ${formatar(opcao.total)})` : ' sem juros';
  return `${valores}${juros}${acima}`;
}

/** Parcelas da cobrança, no pagamento por link e na aprovação da direcionada; sem opções da API, só à vista. */
export function CampoParcelas({
  valor,
  opcoes,
  parcelas,
  aoEscolher,
  erros,
}: {
  valor: number | string;
  opcoes: OpcaoParcelamento[];
  parcelas: number;
  aoEscolher: (parcelas: number) => void;
  erros?: string[] | undefined;
}) {
  return (
    <CampoSelecao
      rotulo="Parcelas"
      value={parcelas}
      onChange={(e) => aoEscolher(Number(e.target.value))}
      erros={erros}
      disabled={opcoes.length <= 1}
      dica={opcoes.length === 1 && Number(valor) < 60 ? 'Parcelas de pelo menos R$ 30,00: este valor é só à vista.' : undefined}
    >
      {opcoes.length === 0 ? <option value={1}>À vista, {formatar(valor)}</option> : null}
      {opcoes.map((o) => (
        <option key={o.parcelas} value={Number(o.parcelas)}>
          {rotuloOpcao(o)}
        </option>
      ))}
    </CampoSelecao>
  );
}
