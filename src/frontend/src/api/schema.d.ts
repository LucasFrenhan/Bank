// Arquivo gerado por `npm run api:tipos` a partir de /openapi/v1.json. Não editar.
export interface paths {
    "/health": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Indica se a API está em execução. */
        get: operations["ConsultarSaude"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/autenticacao/registrar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Cadastra um usuário PF ou PJ e cria sua carteira. */
        post: operations["Registrar"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/autenticacao/login": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Valida as credenciais, inicia a sessão e emite o token de acesso (JWT).
         * @description Grava a credencial de renovação no cookie `bank_renovacao` (HttpOnly, Secure, SameSite=Strict, Path=/api/v1/autenticacao). Um cookie de sessão anterior é revogado.
         */
        post: operations["Login"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/autenticacao/renovar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Troca a credencial de renovação do cookie por uma nova e emite um novo token de acesso.
         * @description Lê e regrava o cookie `bank_renovacao`. Qualquer recusa (cookie ausente, vencido, revogado, sessão inativa, limite absoluto ou reuso) responde 401 `nao-autenticado` e remove o cookie.
         */
        post: operations["RenovarSessao"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/autenticacao/sair": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Encerra a sessão do cookie no servidor e remove o cookie.
         * @description Idempotente: responde 204 com ou sem cookie. O token de acesso já emitido vale até expirar.
         */
        post: operations["Sair"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/usuarios/me": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Retorna os dados cadastrais do usuário autenticado. */
        get: operations["ObterTitular"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/carteiras/minha": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Retorna a carteira e o saldo atual do usuário autenticado. */
        get: operations["ObterMinhaCarteira"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/transferencias": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Transfere da carteira do usuário (PF) para uma conta PF ou PJ, com idempotência.
         * @description Reenvios com o mesmo cabeçalho Idempotency-Key devolvem 200 com o comprovante original, sem novo débito. Valor acima do limite por operação ou do limite diário (dia de Brasília) recebe 422 limite-excedido, com tipoLimite, limite e valorDisponivel.
         */
        post: operations["Transferir"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/transferencias/destinatarios/consultar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Confirma o nome e o tipo de conta do destinatário pelo documento, antes de transferir. */
        post: operations["ConsultarDestinatario"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/transferencias/extrato": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Lista os lançamentos da carteira do usuário (PF e PJ), do mais recente para o mais antigo. */
        get: operations["ObterExtrato"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/transferencias/limites": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Limites de transferência da PF e quanto ainda pode ser enviado hoje (dia de Brasília).
         * @description Informativo: o envio verifica os limites de novo. Limites e disponível nulos = sem limite.
         */
        get: operations["ConsultarLimites"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/transferencias/{transferenciaId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Reabre o comprovante de uma transferência (pagador ou recebedor).
         * @description Para o recebedor, chaveIdempotencia vem nula. Transferência inexistente ou de que o usuário não participa recebe o mesmo 404.
         */
        get: operations["ConsultarTransferencia"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cartoes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Solicita o cartão de crédito escolhendo a bandeira (001 Visa, 002 Mastercard) e, opcionalmente, o limite.
         * @description Cada CPF tem no máximo um cartão e a bandeira não muda depois. O cartão é registrado na bandeira; se ela não confirmar, volta com estado pendente-registro e é registrado depois.
         */
        post: operations["SolicitarCartao"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cartoes/meu": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Cartão do usuário, com limites; sem número completo nem CVV. */
        get: operations["ObterMeuCartao"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cartoes/meu/opcoes-parcelamento": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Opções de parcelamento do cartão para um valor: de 1 até 24 parcelas, sem juros até 12x.
         * @description Cada opção traz a 1ª parcela, as demais, os juros e o total. As que passam do limite disponível vêm marcadas, mas continuam válidas no pagamento.
         */
        get: operations["ConsultarOpcoesParcelamento"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cartoes/limites": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Faixa do limite do cartão (mínimo, máximo e padrão), para a tela de solicitação. */
        get: operations["ObterLimitesCartao"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cartoes/meu/dados": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Nome, número, validade e CVV do próprio cartão, para exibição ao titular.
         * @description Os dados não são gravados nem guardados em cache (Cache-Control: no-store).
         */
        get: operations["ExibirDadosDoCartao"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/faturas": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Faturas do cartão, da mais nova para a mais antiga, com a do ciclo atual. */
        get: operations["ListarFaturas"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/faturas/{competencia}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Fatura do mês (AAAA-MM), com os lançamentos.
         * @description valorAPagar traz o total com os juros de hoje em faturas disponíveis ou vencidas. sequencia é opcional (padrão 1); nos lançamentos parcelados, parcela e restante mostram a parcela N de X e o quanto falta.
         */
        get: operations["ObterFatura"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/faturas/{competencia}/simulacao-pagamento": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Simula o pagamento de parte da fatura disponível ou vencida: restante, juros e competência de destino.
         * @description valor vai do pagamento mínimo ao valor a pagar, com até 2 casas. Com o total, restante e juros são 0 e competenciaDestino é nula. sequencia é opcional (padrão 1).
         */
        get: operations["SimularPagamentoFatura"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/faturas/{competencia}/pagar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Paga a fatura com o saldo da carteira, do mínimo ao total, com idempotência.
         * @description Sem corpo, ou sem valor, paga o total. Com valor, paga do mínimo (30% do valor a pagar) ao total; o restante vai, com juros do mês, para a fatura seguinte, e só o principal volta ao limite. Fatura vencida inclui juros por dia de atraso. Antes do fechamento, paga o total lançado até o momento, sem juros (adiantamento), se não houver fatura vencida no cartão. sequencia é opcional (padrão 1).
         */
        post: operations["PagarFatura"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Emite uma cobrança na carteira do lojista (PJ).
         * @description Com destinatarioDocumento (CPF de uma PF com cartão de crédito ativo), a cobrança é direcionada: só o lojista e a destinatária a veem, e ela é avisada na caixa de notificações (specs/028-notificacoes-clientes). prazoDias (1 a 30, padrão 7) define até quando ela vale, no horário de Brasília; depois disso, ela aparece como Expirada. Sem destinatarioDocumento, a cobrança é por link, sem prazo: informar prazoDias é erro de validação.
         */
        post: operations["EmitirCobranca"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/minhas": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Cobranças emitidas pelo lojista, das mais novas para as mais antigas. */
        get: operations["ListarMinhasCobrancas"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/recebidas": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Cobranças direcionadas à pessoa física do token, das mais novas para as mais antigas.
         * @description status: Pendente, Paga, Cancelada, Recusada ou Expirada; ausente, todas. A pendente com o prazo encerrado aparece como Expirada. A cobrança por link não aparece, mesmo paga pela pessoa.
         */
        get: operations["ListarCobrancasRecebidas"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/codigo/{codigo}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Dados de uma cobrança pelo código curto do link (XXXX-XXXX).
         * @description Aceita minúsculas, espaços e o código sem hífen. Mesma resposta e visibilidade da consulta pelo identificador; código malformado ou inexistente = 404.
         */
        get: operations["ConsultarCobrancaPorCodigo"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/{cobrancaId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Dados de uma cobrança, para quem vai pagar ou para o emissor.
         * @description pagamento só aparece para o emissor e o pagador; ultimaRecusa, só para o emissor. Cobrança direcionada: só o emissor e a destinatária a veem; para os outros, 404.
         */
        get: operations["ConsultarCobranca"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/{cobrancaId}/cancelar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Cancela uma cobrança pendente do próprio lojista. */
        post: operations["CancelarCobranca"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/{cobrancaId}/estorno": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Pede o estorno de uma cobrança paga com cartão, até 30 dias depois da compra (specs/027-pagamento-parcial-estorno).
         * @description A bandeira decide depois: a resposta 202 traz a cobrança com o estorno AguardandoBandeira. Com o recebível pendente, ele é suspenso; se o cobrador já recebeu, o valor recebido é debitado da carteira (422 saldo-insuficiente sem saldo). 409 cobranca-nao-estornavel ou estorno-ja-existente; 422 prazo-estorno-encerrado.
         */
        post: operations["SolicitarEstornoCobranca"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/{cobrancaId}/pagar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Paga uma cobrança com o cartão One Bank do próprio pagador (PF), com idempotência.
         * @description A bandeira externa decide (specs/025-bandeira-externa). Recusas com 422: cartao-nao-autorizado, cartao-bloqueado-fatura-vencida, limite-cartao-insuficiente, cartao-pendente-registro, cartao-bloqueado ou recusada-pela-bandeira. Sem resposta da bandeira, 503 servico-pagamento-indisponivel com Retry-After: 5; repetir com a mesma chave consulta de novo. A recusa mantém a cobrança pendente e não consome a chave. Cobrança direcionada: 404 para terceiros e 409 cobranca-direcionada para a destinatária, que a aprova com o próprio cartão.
         */
        post: operations["PagarCobranca"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/{cobrancaId}/aprovar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Aprova uma cobrança direcionada com o cartão One Bank da própria destinatária (PF), sem digitar os dados, com idempotência.
         * @description Só a destinatária: para os outros, e para a cobrança por link, 404. Corpo opcional { "parcelas" } (à vista quando ausente). Recusas com 422, como no /pagar, e também sem-cartao-credito e cartao-vencido. Sem resposta da bandeira, 503 servico-pagamento-indisponivel; repetir com a mesma chave consulta de novo. Mesma chave com outras parcelas: 409 idempotencia-divergente.
         */
        post: operations["AprovarCobranca"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/cobrancas/{cobrancaId}/recusar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Recusa uma cobrança direcionada pendente, em definitivo, pela própria destinatária (PF).
         * @description Sem corpo. O lojista é avisado na caixa de notificações. Para os outros, e para a cobrança por link, 404. Paga, recusada, cancelada ou com o prazo encerrado: 409 cobranca-nao-pendente.
         */
        post: operations["RecusarCobranca"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/recebiveis": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Recebíveis do lojista, dos mais novos para os mais antigos. */
        get: operations["ListarRecebiveis"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/recebiveis/{recebivelId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Um recebível do lojista. */
        get: operations["ObterRecebivel"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/recebiveis/{recebivelId}/antecipar": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Antecipa um recebível com taxa de 2% e crédito imediato, com idempotência. */
        post: operations["AnteciparRecebivel"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/notificacoes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Notificações do usuário, das mais novas para as mais antigas, dos últimos 90 dias.
         * @description tipo e recurso.tipo podem ganhar valores novos; o cliente deve tolerar valores desconhecidos.
         */
        get: operations["ListarNotificacoes"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/notificacoes/nao-lidas/contagem": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Quantidade de notificações não lidas, para o sino. */
        get: operations["ContarNotificacoesNaoLidas"];
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/notificacoes/lidas": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Marca como lidas todas as notificações não lidas do usuário. */
        post: operations["MarcarTodasNotificacoesLidas"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/notificacoes/{notificacaoId}/lida": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Marca uma notificação do usuário como lida; repetir devolve a mesma data.
         * @description 404 notificacao-nao-encontrada para id inexistente, de outro usuário ou fora da retenção.
         */
        post: operations["MarcarNotificacaoLida"];
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
}
export type webhooks = Record<string, never>;
export interface components {
    schemas: {
        AdiantamentoResposta: {
            disponivel: boolean;
            motivo: null | string;
        };
        AprovarCobrancaRequisicao: {
            /** Format: int32 */
            parcelas?: null | number | string;
        };
        BancoResposta: {
            codigo: string;
            nome: string;
        };
        BandeiraResposta: {
            codigo: string;
            nome: string;
        };
        CartaoResposta: {
            /** Format: uuid */
            cartaoId: string;
            bandeira: components["schemas"]["BandeiraResposta"];
            nomeImpresso: string;
            ultimosDigitos: string;
            validade: string;
            /** Format: double */
            limiteTotal: number | string;
            /** Format: double */
            limiteDisponivel: number | string;
            /** Format: double */
            comprasALancar: number | string;
            /** Format: date-time */
            criadoEm: string;
            estado: string;
        };
        CobrancaResposta: {
            /** Format: uuid */
            cobrancaId: string;
            codigo: string;
            lojista: components["schemas"]["LojistaResposta"];
            /** Format: double */
            valor: number | string;
            descricao: string;
            status: string;
            /** Format: date-time */
            criadoEm: string;
            /** Format: date-time */
            pagaEm: null | string;
            /** Format: date-time */
            canceladaEm: null | string;
            pagamento: null | components["schemas"]["PagamentoDaCobrancaResposta"];
            ultimaRecusa: null | components["schemas"]["UltimaRecusaResposta"];
            estorno?: null | components["schemas"]["EstornoCobrancaResposta"];
            estornoDisponivel?: null | components["schemas"]["EstornoDisponivelResposta"];
            /** @default link */
            tipo: string;
            destinatario?: null | components["schemas"]["DestinatarioCobrancaResposta"];
            /** Format: date */
            validaAte?: null | string;
            /** Format: date-time */
            recusadaEm?: null | string;
        };
        ComprovanteResposta: {
            /** Format: uuid */
            transferenciaId: string;
            /** Format: uuid */
            chaveIdempotencia: null | string;
            pagador: components["schemas"]["PagadorResposta"];
            recebedor: components["schemas"]["RecebedorResposta"];
            /** Format: double */
            valor: number | string;
            descricao: null | string;
            status: string;
            /** Format: date-time */
            criadoEm: string;
        };
        ConsultaDestinatarioRequisicao: {
            documento: null | string;
        };
        ContaBancariaResposta: {
            banco: components["schemas"]["BancoResposta"];
            agencia: string;
            numero: string;
            digito: string;
            tipo: string;
        };
        ContagemNaoLidasResposta: {
            /** Format: int32 */
            naoLidas: number | string;
        };
        ContraparteResposta: {
            nome: string;
            documento: string;
            tipoConta: string;
        };
        DadosCartaoResposta: {
            nomeImpresso: string;
            numero: string;
            validade: string;
            cvv: string;
            bandeira: components["schemas"]["BandeiraResposta"];
        };
        DestinatarioCobrancaResposta: {
            /** Format: uuid */
            usuarioId: string;
            nome: string;
            documento: string;
        };
        DestinatarioResposta: {
            nome: string;
            tipoConta: string;
        };
        EmitirCobrancaRequisicao: {
            /** Format: double */
            valor: null | number | string;
            descricao: null | string;
            destinatarioDocumento?: null | string;
            /** Format: int32 */
            prazoDias?: null | number | string;
        };
        EstornoCobrancaResposta: {
            estado: string;
            origem: string;
            motivo: null | string;
            /** Format: date-time */
            solicitadoEm: string;
            /** Format: date-time */
            decididoEm: null | string;
            /** Format: double */
            valorDebitado: null | number | string;
        };
        EstornoDisponivelResposta: {
            disponivel: boolean;
            motivo: null | string;
            /** Format: double */
            valorADebitar: null | number | string;
        };
        EstornoLancamentoResposta: {
            estado: string;
        };
        ExtratoResposta: {
            itens: components["schemas"]["ItemExtratoResposta"][];
            /** Format: int32 */
            paginaAtual: number | string;
            /** Format: int32 */
            tamanhoPagina: number | string;
            /** Format: int32 */
            totalItens: number | string;
        };
        FaturaDetalhadaResposta: {
            competencia: string;
            /** Format: date */
            inicio: string;
            /** Format: date */
            fechamento: string;
            /** Format: date */
            vencimento: string;
            situacao: string;
            /** Format: double */
            total: number | string;
            /** Format: int32 */
            diasAtraso: number | string;
            /** Format: double */
            juros: number | string;
            /** Format: double */
            valorAPagar: null | number | string;
            /** Format: date-time */
            pagaEm: null | string;
            /** Format: double */
            valorPago: null | number | string;
            lancamentos: components["schemas"]["LancamentoFaturaResposta"][];
            /** Format: int32 */
            sequencia: number | string;
            periodo: string;
            adiantada: boolean;
            adiantamento: components["schemas"]["AdiantamentoResposta"];
            /** Format: double */
            pagamentoMinimo: null | number | string;
            pagamentoParcial: boolean;
            /** Format: double */
            creditoDisponivel: number | string;
        };
        FaturaResposta: {
            competencia: string;
            /** Format: date */
            inicio: string;
            /** Format: date */
            fechamento: string;
            /** Format: date */
            vencimento: string;
            situacao: string;
            /** Format: double */
            total: number | string;
            /** Format: int32 */
            diasAtraso: number | string;
            /** Format: double */
            juros: number | string;
            /** Format: double */
            valorAPagar: null | number | string;
            /** Format: date-time */
            pagaEm: null | string;
            /** Format: double */
            valorPago: null | number | string;
            /** Format: int32 */
            sequencia: number | string;
            periodo: string;
            adiantada: boolean;
            adiantamento: components["schemas"]["AdiantamentoResposta"];
            /** Format: double */
            pagamentoMinimo: null | number | string;
            pagamentoParcial: boolean;
            /** Format: double */
            creditoDisponivel: number | string;
        };
        HttpValidationProblemDetails: {
            type?: null | string;
            title?: null | string;
            /** Format: int32 */
            status?: null | number | string;
            detail?: null | string;
            instance?: null | string;
            errors?: {
                [key: string]: string[];
            };
        };
        ItemExtratoResposta: {
            /** Format: uuid */
            lancamentoId: string;
            tipo: string;
            direcao: string;
            /** Format: uuid */
            transferenciaId: null | string;
            contraparte: null | components["schemas"]["ContraparteResposta"];
            /** Format: double */
            valor: number | string;
            descricao: null | string;
            /** Format: date-time */
            criadoEm: string;
        };
        LancamentoFaturaResposta: {
            estabelecimento: string;
            descricao: string;
            /** Format: double */
            valor: number | string;
            /** Format: date */
            dataCompra: string;
            parcela: null | components["schemas"]["ParcelaResposta"];
            restante: null | components["schemas"]["RestanteResposta"];
            tipo: string;
            /** Format: double */
            taxaPercentual: null | number | string;
            estorno: null | components["schemas"]["EstornoLancamentoResposta"];
        };
        LimitesCartaoResposta: {
            /** Format: double */
            minimo: number | string;
            /** Format: double */
            maximo: number | string;
            /** Format: double */
            padrao: number | string;
            moeda: string;
        };
        LimitesResposta: {
            /** Format: double */
            porOperacao: null | number | string;
            /** Format: double */
            diario: null | number | string;
            /** Format: double */
            transferidoHoje: number | string;
            /** Format: double */
            disponivelHoje: null | number | string;
            /** Format: date */
            dia: string;
        };
        LoginRequisicao: {
            email: null | string;
            senha: null | string;
        };
        LoginResposta: {
            tokenAcesso: string;
            tipoToken: string;
            /** Format: int32 */
            expiraEmSegundos: number | string;
            /** Format: int32 */
            sessaoExpiraPorInatividadeEmSegundos: number | string;
            /** Format: int32 */
            sessaoExpiraEmSegundos: number | string;
        };
        LojistaResposta: {
            /** Format: uuid */
            usuarioId: string;
            nome: string;
            documento: string;
        };
        MarcadasResposta: {
            /** Format: int32 */
            marcadas: number | string;
        };
        MinhaCarteiraResposta: {
            /** Format: uuid */
            carteiraId: string;
            /** Format: uuid */
            usuarioId: string;
            nomeTitular: string;
            tipoConta: string;
            /** Format: double */
            saldo: number | string;
            moeda: string;
            /** Format: date-time */
            atualizadoEm: string;
            contaBancaria: components["schemas"]["ContaBancariaResposta"];
            /** Format: double */
            dividaEmAberto: number | string;
        };
        NotificacaoResposta: {
            /** Format: uuid */
            notificacaoId: string;
            tipo: string;
            titulo: string;
            mensagem: string;
            recurso: components["schemas"]["RecursoResposta"];
            /** Format: date-time */
            criadoEm: string;
            /** Format: date-time */
            lidaEm: null | string;
        };
        OpcaoParcelamentoResposta: {
            /** Format: int32 */
            parcelas: number | string;
            /** Format: double */
            valorPrimeiraParcela: number | string;
            /** Format: double */
            valorDemaisParcelas: number | string;
            /** Format: double */
            jurosPercentual: number | string;
            /** Format: double */
            total: number | string;
            acimaDoLimiteDisponivel: boolean;
        };
        OpcoesParcelamentoResposta: {
            /** Format: double */
            valor: number | string;
            moeda: string;
            /** Format: double */
            limiteDisponivel: null | number | string;
            opcoes: components["schemas"]["OpcaoParcelamentoResposta"][];
        };
        PagadorResposta: {
            /** Format: uuid */
            usuarioId: string;
            nome: string;
            documento: string;
        };
        PagamentoDaCobrancaResposta: {
            bandeira: components["schemas"]["BandeiraResposta"];
            ultimosDigitosCartao: string;
            codigoAutorizacao: string;
        };
        PagamentoResposta: {
            /** Format: uuid */
            cobrancaId: string;
            status: string;
            /** Format: double */
            valor: number | string;
            bandeira: components["schemas"]["BandeiraResposta"];
            ultimosDigitosCartao: string;
            codigoAutorizacao: string;
            lojistaNome: string;
            /** Format: date-time */
            pagaEm: string;
            /** Format: int32 */
            parcelas: number | string;
            /** Format: double */
            total: number | string;
        };
        PagarCobrancaRequisicao: {
            nomeTitularCartao: null | string;
            numeroCartao: null | string;
            validade: null | string;
            cvv: null | string;
            /** Format: int32 */
            parcelas?: null | number | string;
        };
        PagarFaturaRequisicao: {
            /** Format: double */
            valor: null | number | string;
        };
        PaginaCobrancasResposta: {
            itens: components["schemas"]["CobrancaResposta"][];
            /** Format: int32 */
            paginaAtual: number | string;
            /** Format: int32 */
            tamanhoPagina: number | string;
            /** Format: int32 */
            totalItens: number | string;
        };
        PaginaFaturasResposta: {
            itens: components["schemas"]["FaturaResposta"][];
            /** Format: int32 */
            paginaAtual: number | string;
            /** Format: int32 */
            tamanhoPagina: number | string;
            /** Format: int32 */
            totalItens: number | string;
        };
        PaginaNotificacoesResposta: {
            itens: components["schemas"]["NotificacaoResposta"][];
            /** Format: int32 */
            paginaAtual: number | string;
            /** Format: int32 */
            tamanhoPagina: number | string;
            /** Format: int32 */
            totalItens: number | string;
        };
        PaginaRecebiveisResposta: {
            itens: components["schemas"]["RecebivelResposta"][];
            /** Format: int32 */
            paginaAtual: number | string;
            /** Format: int32 */
            tamanhoPagina: number | string;
            /** Format: int32 */
            totalItens: number | string;
        };
        ParcelaResposta: {
            /** Format: int32 */
            numero: number | string;
            /** Format: int32 */
            quantidade: number | string;
        };
        ProblemDetails: {
            type?: null | string;
            title?: null | string;
            /** Format: int32 */
            status?: null | number | string;
            detail?: null | string;
            instance?: null | string;
        };
        RecebedorResposta: {
            /** Format: uuid */
            usuarioId: string;
            nome: string;
            documento: string;
            tipoConta: string;
        };
        RecebivelResposta: {
            /** Format: uuid */
            recebivelId: string;
            /** Format: uuid */
            cobrancaId: string;
            descricao: string;
            situacao: string;
            /** Format: double */
            valorBruto: number | string;
            /** Format: double */
            taxa: number | string;
            /** Format: double */
            valorLiquido: number | string;
            /** Format: date */
            dataPrevista: string;
            /** Format: date-time */
            recebidoEm: null | string;
            /** Format: date-time */
            criadoEm: string;
            suspenso: boolean;
        };
        RecursoResposta: {
            tipo: string;
            /** Format: uuid */
            id: string;
            competencia: null | string;
            /** Format: int32 */
            sequencia: null | number | string;
        };
        RegistrarRequisicao: {
            nomeCompleto: null | string;
            email: null | string;
            documento: null | string;
            tipoConta: null | string;
            senha: null | string;
        };
        RestanteResposta: {
            /** Format: double */
            valor: number | string;
            /** Format: int32 */
            parcelas: number | string;
            /** Format: int32 */
            parcelasAdiantadas: number | string;
        };
        SimulacaoPagamentoResposta: {
            /** Format: double */
            valor: number | string;
            /** Format: double */
            valorAPagar: number | string;
            /** Format: double */
            restante: number | string;
            /** Format: double */
            taxaJurosPercentual: number | string;
            /** Format: double */
            juros: number | string;
            competenciaDestino: null | string;
        };
        SolicitarCartaoRequisicao: {
            bandeira: null | string;
            /** Format: double */
            limite?: null | number | string;
        };
        TitularResposta: {
            /** Format: uuid */
            usuarioId: string;
            nomeCompleto: string;
            email: string;
            documento: string;
            tipoConta: string;
            /** Format: date-time */
            criadoEm: string;
        };
        TransferenciaRequisicao: {
            documentoDestino: null | string;
            /** Format: double */
            valor: null | number | string;
            descricao: null | string;
        };
        UltimaRecusaResposta: {
            motivo: string;
            /** Format: date-time */
            em: string;
        };
        UsuarioRegistradoResposta: {
            /** Format: uuid */
            usuarioId: string;
            /** Format: uuid */
            carteiraId: string;
            nomeCompleto: string;
            email: string;
            documento: string;
            tipoConta: string;
            /** Format: double */
            saldoInicial: number | string;
            moeda: string;
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
}
export type $defs = Record<string, never>;
export interface operations {
    ConsultarSaude: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "text/plain": string;
                };
            };
            /** @description Service Unavailable */
            503: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "text/plain": string;
                };
            };
        };
    };
    Registrar: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody: {
            content: {
                "application/json": components["schemas"]["RegistrarRequisicao"];
            };
        };
        responses: {
            /** @description Created */
            201: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["UsuarioRegistradoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    Login: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody: {
            content: {
                "application/json": components["schemas"]["LoginRequisicao"];
            };
        };
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["LoginResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    RenovarSessao: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["LoginResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    Sair: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description No Content */
            204: {
                headers: {
                    [name: string]: unknown;
                };
                content?: never;
            };
        };
    };
    ObterTitular: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["TitularResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ObterMinhaCarteira: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["MinhaCarteiraResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    Transferir: {
        parameters: {
            query?: never;
            header: {
                /** @description UUID gerado pelo cliente; reenvios com a mesma chave não debitam de novo. */
                "Idempotency-Key": string;
            };
            path?: never;
            cookie?: never;
        };
        requestBody: {
            content: {
                "application/json": components["schemas"]["TransferenciaRequisicao"];
            };
        };
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["ComprovanteResposta"];
                };
            };
            /** @description Created */
            201: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["ComprovanteResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Unprocessable Entity */
            422: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ConsultarDestinatario: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody: {
            content: {
                "application/json": components["schemas"]["ConsultaDestinatarioRequisicao"];
            };
        };
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["DestinatarioResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Unprocessable Entity */
            422: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ObterExtrato: {
        parameters: {
            query?: {
                pagina?: string;
                tamanhoPagina?: string;
                direcao?: string;
            };
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["ExtratoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ConsultarLimites: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["LimitesResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ConsultarTransferencia: {
        parameters: {
            query?: never;
            header?: never;
            path: {
                transferenciaId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["ComprovanteResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    SolicitarCartao: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody: {
            content: {
                "application/json": components["schemas"]["SolicitarCartaoRequisicao"];
            };
        };
        responses: {
            /** @description Created */
            201: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CartaoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ObterMeuCartao: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CartaoResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ConsultarOpcoesParcelamento: {
        parameters: {
            query?: {
                valor?: string;
            };
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["OpcoesParcelamentoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ObterLimitesCartao: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["LimitesCartaoResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ExibirDadosDoCartao: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["DadosCartaoResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ListarFaturas: {
        parameters: {
            query?: {
                pagina?: string;
                tamanhoPagina?: string;
            };
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["PaginaFaturasResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ObterFatura: {
        parameters: {
            query?: {
                sequencia?: string;
            };
            header?: never;
            path: {
                competencia: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["FaturaDetalhadaResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    SimularPagamentoFatura: {
        parameters: {
            query?: {
                valor?: string;
                sequencia?: string;
            };
            header?: never;
            path: {
                competencia: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["SimulacaoPagamentoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    PagarFatura: {
        parameters: {
            query?: {
                sequencia?: string;
            };
            header: {
                /** @description UUID gerado pelo cliente; reenvios com a mesma chave não debitam de novo. */
                "Idempotency-Key": string;
            };
            path: {
                competencia: string;
            };
            cookie?: never;
        };
        requestBody?: {
            content: {
                "application/json": null | components["schemas"]["PagarFaturaRequisicao"];
            };
        };
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["FaturaDetalhadaResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Unprocessable Entity */
            422: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    EmitirCobranca: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody: {
            content: {
                "application/json": components["schemas"]["EmitirCobrancaRequisicao"];
            };
        };
        responses: {
            /** @description Created */
            201: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CobrancaResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ListarMinhasCobrancas: {
        parameters: {
            query?: {
                status?: string;
                pagina?: string;
                tamanhoPagina?: string;
            };
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["PaginaCobrancasResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ListarCobrancasRecebidas: {
        parameters: {
            query?: {
                status?: string;
                pagina?: string;
                tamanhoPagina?: string;
            };
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["PaginaCobrancasResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ConsultarCobrancaPorCodigo: {
        parameters: {
            query?: never;
            header?: never;
            path: {
                codigo: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CobrancaResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ConsultarCobranca: {
        parameters: {
            query?: never;
            header?: never;
            path: {
                cobrancaId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CobrancaResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    CancelarCobranca: {
        parameters: {
            query?: never;
            header?: never;
            path: {
                cobrancaId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CobrancaResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    SolicitarEstornoCobranca: {
        parameters: {
            query?: never;
            header: {
                /** @description UUID gerado pelo cliente; reenvios com a mesma chave devolvem o estorno original. */
                "Idempotency-Key": string;
            };
            path: {
                cobrancaId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description Accepted */
            202: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CobrancaResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Unprocessable Entity */
            422: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    PagarCobranca: {
        parameters: {
            query?: never;
            header: {
                /** @description UUID gerado pelo cliente; reenvios com a mesma chave devolvem o pagamento original. */
                "Idempotency-Key": string;
            };
            path: {
                cobrancaId: string;
            };
            cookie?: never;
        };
        requestBody: {
            content: {
                "application/json": components["schemas"]["PagarCobrancaRequisicao"];
            };
        };
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["PagamentoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Unprocessable Entity */
            422: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Service Unavailable */
            503: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    AprovarCobranca: {
        parameters: {
            query?: never;
            header: {
                /** @description UUID gerado pelo cliente; reenvios com a mesma chave devolvem a aprovação original. */
                "Idempotency-Key": string;
            };
            path: {
                cobrancaId: string;
            };
            cookie?: never;
        };
        requestBody?: {
            content: {
                "application/json": null | components["schemas"]["AprovarCobrancaRequisicao"];
            };
        };
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["PagamentoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Unprocessable Entity */
            422: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Service Unavailable */
            503: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    RecusarCobranca: {
        parameters: {
            query?: never;
            header?: never;
            path: {
                cobrancaId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["CobrancaResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ListarRecebiveis: {
        parameters: {
            query?: {
                situacao?: string;
                pagina?: string;
                tamanhoPagina?: string;
            };
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["PaginaRecebiveisResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ObterRecebivel: {
        parameters: {
            query?: never;
            header?: never;
            path: {
                recebivelId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["RecebivelResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    AnteciparRecebivel: {
        parameters: {
            query?: never;
            header: {
                /** @description UUID gerado pelo cliente; reenvios com a mesma chave não creditam de novo. */
                "Idempotency-Key": string;
            };
            path: {
                recebivelId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["RecebivelResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Forbidden */
            403: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Conflict */
            409: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ListarNotificacoes: {
        parameters: {
            query?: {
                pagina?: string;
                tamanhoPagina?: string;
                somenteNaoLidas?: string;
            };
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["PaginaNotificacoesResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    ContarNotificacoesNaoLidas: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["ContagemNaoLidasResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    MarcarTodasNotificacoesLidas: {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["MarcadasResposta"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
    MarcarNotificacaoLida: {
        parameters: {
            query?: never;
            header?: never;
            path: {
                notificacaoId: string;
            };
            cookie?: never;
        };
        requestBody?: never;
        responses: {
            /** @description OK */
            200: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/json": components["schemas"]["NotificacaoResposta"];
                };
            };
            /** @description Bad Request */
            400: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                };
            };
            /** @description Unauthorized */
            401: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
            /** @description Not Found */
            404: {
                headers: {
                    [name: string]: unknown;
                };
                content: {
                    "application/problem+json": components["schemas"]["ProblemDetails"];
                };
            };
        };
    };
}
