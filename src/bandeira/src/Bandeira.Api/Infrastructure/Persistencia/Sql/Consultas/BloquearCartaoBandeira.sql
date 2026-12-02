-- Origem: specs/025-bandeira-externa (FR-006; data-model §2, "Concorrência"; Princípio IV).
-- Bloqueia o cartão para mudar o limite utilizado ou a inadimplência: autorização, confirmação,
-- expiração e avisos. É o único controle de concorrência do limite (nada de concorrência otimista).
-- Devolve todas as colunas mapeadas da entidade CartaoBandeira.
-- Parâmetro: @id (uuid). Executado dentro de uma transação explícita.

SELECT id, emissor, chave_registro, hash_requisicao_registro, impressao_numero, ultimos_digitos, rede,
       validade, limite_total, limite_utilizado, estado, versao_limite, criado_em
FROM bandeira.cartoes
WHERE id = @id
FOR UPDATE
