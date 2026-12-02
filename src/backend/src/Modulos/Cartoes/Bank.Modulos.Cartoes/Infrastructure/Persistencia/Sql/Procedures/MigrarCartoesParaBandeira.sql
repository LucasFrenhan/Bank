-- Origem: specs/025-bandeira-externa (FR-015; research R6, R8; data-model §1, "Migration"). Executado pela migration
-- BandeiraExterna de Cartões, depois de criar as colunas novas e antes de remover limite_utilizado.
-- Todos os cartões existentes passam a pendentes de registro na bandeira, com a cópia do limite igual ao disponível de
-- hoje (a tela não muda até o registro) e o consumo guardado para o primeiro registro.

UPDATE cartoes.cartoes
SET limite_disponivel_informado = limite_total - limite_utilizado,
    versao_limite = 0,
    estado = 'PendenteRegistro',
    registrado_em = NULL,
    cartao_bandeira_id = NULL;

INSERT INTO cartoes.registro_inicial_bandeira (cartao_id, limite_utilizado)
SELECT id, limite_utilizado
FROM cartoes.cartoes
ON CONFLICT (cartao_id) DO NOTHING;
