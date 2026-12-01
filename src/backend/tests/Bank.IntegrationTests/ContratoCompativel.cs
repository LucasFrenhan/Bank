using System.Text.Json.Nodes;

namespace Bank.IntegrationTests;

/// <summary>
/// Compatibilidade de contrato HTTP (constituição, Princípio V; specs/025-bandeira-externa, FR-036): todo valor do
/// recorte da main existe no documento atual com o mesmo valor. Objetos podem ganhar membros; listas (status, enums,
/// required de respostas) podem ganhar itens; nada pode sumir nem mudar.
/// </summary>
internal static class ContratoCompativel
{
    public static void Conferir(JsonNode? esperado, JsonNode? atual, string caminho, List<string> diferencas)
    {
        switch (esperado)
        {
            case null:
                return;
            case JsonObject objeto:
                if (atual is not JsonObject atualObjeto)
                {
                    diferencas.Add($"{caminho}: era objeto");
                    return;
                }

                foreach (var (chave, valor) in objeto)
                {
                    if (chave is "description" or "summary")
                    {
                        continue; // texto de documentação, não contrato
                    }

                    if (!atualObjeto.ContainsKey(chave))
                    {
                        diferencas.Add($"{caminho}.{chave}: removido");
                        continue;
                    }

                    Conferir(valor, atualObjeto[chave], $"{caminho}.{chave}", diferencas);
                }

                return;
            case JsonArray lista:
                if (atual is not JsonArray atualLista)
                {
                    diferencas.Add($"{caminho}: era lista");
                    return;
                }

                foreach (var item in lista)
                {
                    if (!atualLista.Any(a => JsonNode.DeepEquals(a, item)) && !(item is JsonObject && atualLista.Any(a => Contem(item, a))))
                    {
                        diferencas.Add($"{caminho}: item removido {item?.ToJsonString()}");
                    }
                }

                return;
            default:
                if (!JsonNode.DeepEquals(esperado, atual))
                {
                    diferencas.Add($"{caminho}: {esperado.ToJsonString()} → {atual?.ToJsonString() ?? "ausente"}");
                }

                return;
        }
    }

    private static bool Contem(JsonNode? esperado, JsonNode? atual)
    {
        var diferencas = new List<string>();
        Conferir(esperado, atual, string.Empty, diferencas);
        return diferencas.Count == 0;
    }
}
