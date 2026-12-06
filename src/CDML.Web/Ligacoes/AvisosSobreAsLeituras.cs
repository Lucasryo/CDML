using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Analise;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Moldura;
using CDML.Web.Telas;

namespace CDML.Web.Ligacoes;

/// <summary>
/// A central de avisos (O1) sobre as leituras que as telas já fazem: a fila "Precisa de você" do Início
/// (<see cref="IPainelFinanceiro"/>, que já vem do motor na ordem do mais urgente) e as contagens do menu do faturamento
/// (<see cref="IContagensDoMenu"/>: autorizações e glosas que pedem ação; a régua de cobrança, onde houver), a meta de receita que
/// falta (<see cref="IIndicadoresNaTela.MetasQueFaltamAsync"/>, pela RegraDoAvisoDeMeta, só para quem pode defini-la) e os lotes
/// gerados aguardando entrega (a mesma leitura da aba Lotes, <see cref="ILotesNaTela"/>) e o que a recepção e o faturamento precisam
/// resolver do atendimento (<see cref="IAgendaNaTela.AvisosAsync"/>: horários do próximo dia útil sem confirmação, carteirinha vencida
/// ou ausente de quem está agendado, e atendimento de convênio sem guia; cada número só vem para quem tem a permissão). Só traduz:
/// nenhum número é calculado aqui. Como fala com os contratos das telas, vale igual no modo real e na prévia.
/// Cada aviso só chega a quem pode abrir a tela dele (<see cref="PermissaoDasTelas"/>). Uma fonte que falha não apaga a
/// outra: a resposta sai marcada como incompleta.
/// </summary>
public sealed partial class AvisosSobreAsLeituras(IPainelFinanceiro painel, IContagensDoMenu contagens, IUsuarioAtual usuario, IRelogio relogio,
    ILogger<AvisosSobreAsLeituras> log, IIndicadoresNaTela? indicadores = null, ILotesNaTela? lotes = null, IAgendaNaTela? agenda = null,
    IBalcaoNaTela? balcao = null,
    IMarcacaoNaTela? marcacao = null,
    IPendenciasNaTela? pendencias = null,
    IMesaNaTela? mesa = null,
    IRecadosInternosNaTela? recadosInternos = null,
    CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null,
    CDML.Aplicacao.Portal.IServicoDosPedidosDoPortal? pedidos = null,
    CDML.Aplicacao.Financeiro.Particular.IServicoDePacotes? pacotes = null,
    IPrimeiraConfiguracao? primeiraConfiguracao = null,
    IFilaNaTela? fila = null,
    CDML.Aplicacao.Consultorio.IDocumentosProfissionais? documentosPro = null, MemoriaDaLeitura? memoria = null,
    CDML.Aplicacao.Portal.IServicoDoOrcamentoNoPortal? orcamentos = null) : IAvisosDaCentral
{
    /// <summary>As contagens do menu que viram aviso (as do financeiro já vêm, com frase, da fila do Início).</summary>
    private static readonly IReadOnlyList<(string Chave, string Tom, string Singular, string Plural, string Apoio, string Href)> DoMenu =
    [
        ("autorizacoes", "atencao", "autorização pede ação", "autorizações pedem ação", "Sem senha, vencida ou vencendo", "faturamento/autorizacoes"),
        ("envio", "erro", "guia perto do prazo de envio", "guias perto do prazo de envio", "Baixe no portal antes que o convênio deixe de aceitar", "faturamento/guias"),
        ("glosas", "atencao", "glosa com prazo de recurso correndo", "glosas com prazo de recurso correndo", "Prazo vencendo ou já vencido", "faturamento/glosas"),
        ("cobranca", "info", "tarefa na régua de cobrança", "tarefas na régua de cobrança", "Mensagens para mandar hoje", "cobranca"),
    ];

    public async Task<AvisosDaCentral> LerAsync(CancellationToken ct = default)
    {
        var itens = new List<AvisoDaCentral>();
        var incompleto = false;

        if (usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            try
            {
                var hoje = relogio.Hoje;
                var p = await painel.LerAsync(hoje.Year, hoje.Month, ct);
                // A meta que falta também vem na fila do Início; aqui ela tem fonte própria (abaixo), que vale também para quem não vê o financeiro.
                itens.AddRange(p.Pendencias.Where(x => x.Href.Length > 0 && !EnderecosDaMeta.Contains(x.Href)).Select(x => new AvisoDaCentral(
                    $"fila:{x.Href}:{x.Titulo ?? x.Texto}", x.Estado, x.Titulo ?? x.Texto, x.Titulo is null ? x.Rotulo : x.Apoio, x.Href, x.Quantidade)));
            }
#pragma warning disable CA1031 // a fila que falha fica de fora, dita como "incompleto"; a do faturamento continua
            catch (Exception ex) { FonteFalhou(log, ex, "a fila do Início"); incompleto = true; }
#pragma warning restore CA1031
        }

        try
        {
            // v98: dentro da leitura da moldura, as contagens já lidas (MemoriaDaLeitura); fora dela, lê como antes.
            var n = memoria?.Contagens ?? await contagens.LerAsync(ct);
            foreach (var (chave, tom, singular, plural, apoio, href) in DoMenu)
                if (n.TryGetValue(chave, out var q) && q > 0)
                    itens.Add(new AvisoDaCentral($"menu:{chave}", tom, $"{q} {(q == 1 ? singular : plural)}", apoio, href, q));
        }
#pragma warning disable CA1031 // idem: o que veio da fila continua
        catch (Exception ex) { FonteFalhou(log, ex, "as contagens do menu"); incompleto = true; }
#pragma warning restore CA1031

        if (indicadores is not null && usuario.Pode(PermissoesDaAnalise.DefinirMeta))
        {
            try
            {
                itens.AddRange((await indicadores.MetasQueFaltamAsync(ct)).Select(m => new AvisoDaCentral(
                    $"meta:{m.Tipo}:{m.Inicio:yyyy-MM-dd}", "atencao", RegraDoAvisoDeMeta.Titulo(m), RegraDoAvisoDeMeta.Apoio(m), Enderecos.DefinirMeta(m.Tipo), 1)));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "a meta de receita"); incompleto = true; }
#pragma warning restore CA1031
        }

        if (lotes is not null && usuario.Pode(PermissoesDoFaturamento.Ver))
        {
            try
            {
                var r = (await lotes.LerAsync(ct)).Resumo;
                if (r.AguardandoEntrega > 0)
                    itens.Add(new AvisoDaCentral("lotes:aguardando", "atencao",
                        $"{r.AguardandoEntrega} {(r.AguardandoEntrega == 1 ? "lote gerado aguardando entrega" : "lotes gerados aguardando entrega")}",
                        $"{Formato.Dinheiro(r.ValorAguardando)} · entregue no portal e registre a entrega", PortaDosLotes, r.AguardandoEntrega));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "os lotes"); incompleto = true; }
#pragma warning restore CA1031
        }

        if (agenda is not null && (usuario.Pode(PermissoesDaRecepcao.Ver) || usuario.Pode(PermissoesDoFaturamento.Ver)))
        {
            try
            {
                var r = await agenda.AvisosAsync(ct);
                if (r.AmanhaSemConfirmar > 0)
                    itens.Add(new AvisoDaCentral($"recepcao:confirmar:{r.Amanha:yyyy-MM-dd}", "info",
                        $"{r.AmanhaSemConfirmar} {(r.AmanhaSemConfirmar == 1 ? "horário" : "horários")} de {Formato.DataCurta(r.Amanha)} sem confirmação",
                        "Na agenda, o selo do WhatsApp mostra quem não respondeu", PortaDaConfirmacao, r.AmanhaSemConfirmar));
                if (r.CarteirinhasComProblema > 0)
                    itens.Add(new AvisoDaCentral("recepcao:carteirinhas", "atencao",
                        $"{r.CarteirinhasComProblema} {(r.CarteirinhasComProblema == 1 ? "paciente agendado" : "pacientes agendados")} com carteirinha vencida ou ausente",
                        $"Nos próximos {ConsultasDaRecepcao.DiasParaConferirCarteirinha} dias · peça a carteirinha nova", PortaDaRecepcao, r.CarteirinhasComProblema));
                if (r.AtendimentosSemGuia > 0)
                    itens.Add(new AvisoDaCentral("faturamento:sem-guia", "erro",
                        $"{r.AtendimentosSemGuia} {(r.AtendimentosSemGuia == 1 ? "atendimento de convênio sem guia" : "atendimentos de convênio sem guia")}",
                        "O rascunho não nasceu sozinho: veja o motivo", PortaDosSemGuia, r.AtendimentosSemGuia));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "a recepção"); incompleto = true; }
#pragma warning restore CA1031
        }

        // Pacote acabando ou vencendo (dono, 25/11/2026): "Pacote de Fulano: resta 1 sessão", para a recepção oferecer a renovação.
        if (pacotes is not null && usuario.Pode(PermissoesDaRecepcao.Ver))
        {
            try
            {
                var acabando = await pacotes.AcabandoAsync(ct);
                const int Detalhados = 5;
                itens.AddRange(acabando.Take(Detalhados).Select(x => new AvisoDaCentral($"pacote:acabando:{x.PacoteId:N}:{x.Restantes}", "atencao", x.Frase,
                    $"{x.Nome} · ofereça a renovação na próxima vinda", $"recepcao/pacientes?paciente={x.PacienteId}", 1)));
                if (acabando.Count > Detalhados)
                {
                    var resto = acabando.Count - Detalhados;
                    itens.Add(new AvisoDaCentral("pacote:acabando:outros", "atencao", $"Mais {resto} {(resto == 1 ? "pacote acabando" : "pacotes acabando")}",
                        "Veja em Recepção › Pacotes", "pacotes", resto));
                }
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "os pacotes"); incompleto = true; }
#pragma warning restore CA1031
        }

        // Quem foi chamado agora (dono, 26/11/2026: o médico só chama e atende; "assim aparece aviso para a recepção"): as chamadas
        // dos últimos 15 minutos, uma por aviso (a chave é a chamada: a lida não volta), com o "A receber" para a recepção cobrar.
        if (fila is not null && usuario.Pode(PermissoesDaRecepcao.Ver))
        {
            try
            {
                foreach (var c in (await fila.ChamadasRecentesAsync(15, ct)).Take(3))
                {
                    itens.Add(new AvisoDaCentral($"recepcao:chamada:{c.ChamadaId:N}", c.AReceber ? "atencao" : "info", $"{c.ChamadaPor} chamou {c.Paciente}",
                        $"{c.Sala} · {Formato.Hora(c.Em)}{(c.AReceber ? " · A receber: cobre na recepção" : string.Empty)}", "recepcao", 1));
                }
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "as chamadas"); incompleto = true; }
#pragma warning restore CA1031
        }

        // Os pedidos do portal que esperam a recepção (dono, 22/11/2026): o horário está reservado e o prazo corre.
        if (pedidos is not null && usuario.Pode(PermissoesDaRecepcao.Ver))
        {
            try
            {
                var n = await pedidos.EsperamARecepcaoAsync(ct);
                if (n > 0)
                    itens.Add(new AvisoDaCentral("recepcao:pedidos-do-portal", "atencao", $"{n} {(n == 1 ? "pedido do portal esperando" : "pedidos do portal esperando")}",
                        "O horário está reservado até você responder", "recepcao/pedidos-do-portal", n));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "os pedidos do portal"); incompleto = true; }
#pragma warning restore CA1031
        }

        // O orçamento aceito pelo paciente no portal (docs/decisoes/orcamento-aceito-no-portal.md): um aviso por aceite (a chave é o
        // orçamento: o lido não volta), para a recepção marcar o horário ou vender o pacote. Some quando o orçamento é convertido.
        if (orcamentos is not null && usuario.Pode(PermissoesDaRecepcao.Ver))
        {
            try
            {
                const int Detalhados = 5;
                var aceitos = await orcamentos.AceitosParaResolverAsync(ct);
                itens.AddRange(aceitos.Take(Detalhados).Select(x => new AvisoDaCentral($"recepcao:orcamento-aceito:{x.OrcamentoId:N}", "atencao",
                    $"{x.Paciente} aceitou o orçamento nº {x.Numero}", $"{Formato.Dinheiro(x.Total)} · pelo portal, em {Formato.DataHora(x.AceitoEm)} · converta em horário ou pacote",
                    $"recepcao/orcamentos?orcamento={x.OrcamentoId}", 1)));
                if (aceitos.Count > Detalhados)
                {
                    var resto = aceitos.Count - Detalhados;
                    itens.Add(new AvisoDaCentral("recepcao:orcamentos-aceitos:outros", "atencao", $"Mais {resto} {(resto == 1 ? "orçamento aceito" : "orçamentos aceitos")} pelo portal",
                        "Veja em Recepção › Orçamentos", "recepcao/orcamentos", resto));
                }
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "os orçamentos aceitos no portal"); incompleto = true; }
#pragma warning restore CA1031
        }

        // Os documentos que o Master emitiu em nome deste profissional (documentos profissionais, dono 26/11/2026): ele confere e,
        // se não reconhecer, cancela com motivo. Só chega ao profissional ligado (a leitura devolve vazio para os outros).
        if (documentosPro is not null && usuario.Pode(CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender))
        {
            try
            {
                var n = (await documentosPro.EmitidosEmMeuNomeAsync(true, ct)).Count;
                if (n > 0)
                    itens.Add(new AvisoDaCentral("consultorio:documentos-em-meu-nome", "atencao", "Documentos emitidos em seu nome",
                        n == 1 ? "1 para conferir" : $"{n} para conferir", "consultorio/documentos?emitidos-em-meu-nome=1", n));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "os documentos emitidos em nome do profissional"); incompleto = true; }
#pragma warning restore CA1031
        }

        // Recados internos para esta pessoa ou para todos (decisão do dono, 19/11/2026): chegam a quem está logado, sem permissão.
        // Com o chat da equipe ligado (21/11/2026), a conversa da equipe avisa pelo ícone do chat: o sino não repete os recados.
        var chatLigado = false;
        if (recursos is not null)
        {
            try { chatLigado = !(await recursos.DesligadosAsync(ct)).Contains(CDML.Dominio.Recursos.CatalogoDeRecursos.ChatDaEquipe); }
#pragma warning disable CA1031 // sem a leitura, o sino continua avisando os recados (nada some)
            catch (Exception ex) { FonteFalhou(log, ex, "os recursos"); }
#pragma warning restore CA1031
        }

        if (recadosInternos is not null && !chatLigado)
        {
            try
            {
                var r = await recadosInternos.NovosAsync(ct);
                if (r.Quantidade > 0)
                    itens.Add(new AvisoDaCentral("recados:internos", r.Urgentes > 0 ? "erro" : "atencao",
                        $"{r.Quantidade} {(r.Quantidade == 1 ? "recado novo" : "recados novos")}{(r.Urgentes > 0 ? $", {r.Urgentes} {(r.Urgentes == 1 ? "urgente" : "urgentes")}" : string.Empty)}",
                        r.UltimoDe is null ? null : $"De {r.UltimoDe}: {r.UltimoAssunto}", "recados", r.Quantidade));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "os recados internos"); incompleto = true; }
#pragma warning restore CA1031
        }

        // A primeira configuração (dono, 26/11/2026: um lugar só para o que pede decisão humana), no sino de quem configura (o Master
        // e o Gerente) até terminar. O que tem padrão seguro nasce sozinho e não entra aqui.
        if (primeiraConfiguracao is not null && memoria?.ClinicaPronta != true && usuario.Pode(PermissoesDoFinanceiro.Configurar))
        {
            try
            {
                var roteiro = memoria?.Roteiro ?? await primeiraConfiguracao.AvaliarAsync(ct);
                if (!roteiro.ProntoParaAbrir && roteiro.Proximo is { } proximo)
                {
                    var faltam = roteiro.Passos.Count(p => p.Situacao == CDML.Aplicacao.Implantacao.SituacaoDoPasso.Falta);
                    if (faltam > 0)
                        itens.Add(new AvisoDaCentral(ChaveDaPrimeiraConfiguracao, "atencao",
                            $"Primeira configuração: {(faltam == 1 ? "falta 1 passo" : $"faltam {faltam} passos")}", $"{proximo.Rotulo}: {proximo.Frase}", "configuracao/inicial", faltam));
                }
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "a primeira configuração"); incompleto = true; }
#pragma warning restore CA1031
        }

        // O balcão da recepção, para o financeiro: o pedido de estorno (regra de UX 6). Caixa simples (dono, 26/11/2026): sem contagem
        // nem fechamento a conferir (o dia fecha sozinho), o aviso da diferença de caixa saiu.
        if (balcao is not null && usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            try
            {
                var c = await balcao.ConferenciaAsync(ct);
                // Só para quem estorna (B5, v13): quem só vê não encontraria o botão.
                if (c.Pedidos.Count > 0 && usuario.Pode(PermissoesDoFinanceiro.DevolverAoPaciente))
                    itens.Add(new AvisoDaCentral("balcao:estornos", "atencao",
                        $"{c.Pedidos.Count} {(c.Pedidos.Count == 1 ? "pedido de estorno do balcão" : "pedidos de estorno do balcão")}",
                        "A recepção pediu; confira e estorne em Entradas e saídas", PortaDoBalcao, c.Pedidos.Count));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "o balcão"); incompleto = true; }
#pragma warning restore CA1031
        }

        // As vagas dos próximos dias que combinam com alguém da lista de espera (IMarcacaoNaTela.VagasComEsperaAsync, pela
        // RegrasDaListaDeEspera): só para quem cuida da lista (o motor devolve zero para os outros).
        if (marcacao is not null && usuario.Pode(PermissoesDaRecepcao.ListaDeEspera))
        {
            try
            {
                var v = await marcacao.VagasComEsperaAsync(ct);
                if (v.Vagas > 0)
                    itens.Add(new AvisoDaCentral($"recepcao:espera:{v.Primeira?.Data:yyyy-MM-dd}", "info",
                        $"{v.Vagas} {(v.Vagas == 1 ? "vaga combina" : "vagas combinam")} com a lista de espera",
                        $"{v.Pessoas} {(v.Pessoas == 1 ? "paciente esperando" : "pacientes esperando")} · próximos {v.Dias} dias · ofereça na agenda",
                        PortaDaEspera, v.Vagas));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "a lista de espera"); incompleto = true; }
#pragma warning restore CA1031
        }

        // Recados, retornos devidos e documentos (IPendenciasNaTela.AvisosAsync): o motor só conta para quem cuida de cada um, e
        // o aviso leva SÓ o número (LGPD: nunca o assunto do recado, nunca o nome do paciente nem o documento).
        if (pendencias is not null)
        {
            try
            {
                var p = await pendencias.AvisosAsync(ct);
                if (p.RecadosParaMim > 0)
                    itens.Add(new AvisoDaCentral("pendencias:recados-para-mim", "atencao",
                        $"{p.RecadosParaMim} {(p.RecadosParaMim == 1 ? "recado para você" : "recados para você")}", "Anotado pela recepção · responda para ela dar o retorno",
                        PortaDosMeusRecados, p.RecadosParaMim));
                if (p.RecadosAtrasados > 0)
                    itens.Add(new AvisoDaCentral("pendencias:recados-atrasados", "erro",
                        $"{p.RecadosAtrasados} {(p.RecadosAtrasados == 1 ? "recado com o prazo vencido" : "recados com o prazo vencido")}", "Quem ligou está esperando a resposta",
                        PortaDosRecados, p.RecadosAtrasados));
                if (p.RecadosParaDarRetorno > 0)
                    itens.Add(new AvisoDaCentral("pendencias:recados-retorno", "atencao",
                        $"{p.RecadosParaDarRetorno} {(p.RecadosParaDarRetorno == 1 ? "recado pede o retorno da recepção" : "recados pedem o retorno da recepção")}",
                        "Respondido ou para a recepção · ligue de volta", PortaDosRecados, p.RecadosParaDarRetorno));
                if (p.RetornosVencendo > 0)
                    itens.Add(new AvisoDaCentral("pendencias:retornos", "atencao",
                        $"{p.RetornosVencendo} {(p.RetornosVencendo == 1 ? "retorno vence" : "retornos vencem")} em {CDML.Dominio.Recepcao.RegrasDoRetorno.DiasParaVencer} dias sem horário",
                        "Ligue e marque, ou dispense com o motivo", PortaDosRetornos, p.RetornosVencendo));
                if (p.DocumentosParados > 0)
                    itens.Add(new AvisoDaCentral("pendencias:documentos", "atencao",
                        $"{p.DocumentosParados} {(p.DocumentosParados == 1 ? "documento parado" : "documentos parados")}", "Atrasado, sem aviso ou sem retirada",
                        PortaDosDocumentos, p.DocumentosParados));
                if (p.DocumentosPedidosAMim > 0)
                    itens.Add(new AvisoDaCentral("pendencias:documentos-pedidos", "info",
                        $"{p.DocumentosPedidosAMim} {(p.DocumentosPedidosAMim == 1 ? "documento pedido a você" : "documentos pedidos a você")}", "Relatório, atestado ou laudo para o paciente",
                        PortaDosDocumentosPedidos, p.DocumentosPedidosAMim));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "os recados e pendências"); incompleto = true; }
#pragma warning restore CA1031
        }

        // A mesa da secretária: profissional atrasado sem aviso e paciente afetado por imprevisto sem decisão (regra de UX 6).
        if (mesa is not null && usuario.Pode(PermissoesDaRecepcao.Ver))
        {
            try
            {
                var m = await mesa.MesaAsync(relogio.Hoje, ct);
                foreach (var p in m.Profissionais.Where(p => p.Situacao.PedeAcao))
                    itens.Add(new AvisoDaCentral($"mesa:atrasado:{p.ProfissionalId:N}", "atencao", $"{p.Nome}: {p.Situacao.Minutos} min de atraso, sem aviso",
                        p.Esperando > 0 ? $"{p.Esperando} {(p.Esperando == 1 ? "paciente espera" : "pacientes esperam")} · ligue e registre o imprevisto" : "Ligue e registre o imprevisto",
                        PortaDaMesa, 1));
                if (m.AfetadosPendentes > 0)
                    itens.Add(new AvisoDaCentral("mesa:afetados", "atencao",
                        $"{m.AfetadosPendentes} {(m.AfetadosPendentes == 1 ? "paciente afetado por imprevisto sem decisão" : "pacientes afetados por imprevisto sem decisão")}",
                        "Avise, remarque, mantenha ou cancele na recepção", PortaDaMesa, m.AfetadosPendentes));
            }
#pragma warning disable CA1031 // idem
            catch (Exception ex) { FonteFalhou(log, ex, "a mesa da secretária"); incompleto = true; }
#pragma warning restore CA1031
        }

        // Do mais urgente ao menos; dentro do mesmo tom, a ordem de quem leu (o motor já ordena a fila). A Primeira configuração
        // vem no TOPO enquanto houver passo pendente (decisão do Chefe, 26/11/2026): no primeiro uso é o que destrava o resto.
        var ordenados = itens.Where(a => PermissaoDasTelas.PodeAbrir(usuario, a.Href))
            .Select((a, i) => (a, i)).OrderBy(x => x.a.Chave == ChaveDaPrimeiraConfiguracao ? 0 : 1).ThenBy(x => Urgencia(x.a.Tom)).ThenBy(x => x.i)
            .Select(x => x.a).ToList();
        return new(ordenados, incompleto);
    }

    public const string ChaveDaPrimeiraConfiguracao = "configuracao:inicial";

    /// <summary>A aba Lotes de Auditoria e lotes, onde o lote gerado é baixado e a entrega registrada.</summary>
    public const string PortaDosLotes = "faturamento/lotes?aba=lotes";

    /// <summary>A visão "Pedem ação" da agenda: as carteirinhas a pedir.</summary>
    public const string PortaDaRecepcao = "recepcao/agenda?visao=acao";

    /// <summary>A agenda: o selo do WhatsApp de cada horário diz se o paciente confirmou.</summary>
    public const string PortaDaConfirmacao = "recepcao/agenda";

    /// <summary>A recepção do dia, com a mesa da secretária (profissionais e imprevistos).</summary>
    public const string PortaDaMesa = "recepcao/mesa";

    /// <summary>Entradas e saídas, onde quem estorna acha o pedido da recepção (o detalhe do recebimento).</summary>
    public const string PortaDoBalcao = "recepcao/caixa";

    /// <summary>A lista de espera na agenda, com as vagas que combinam.</summary>
    public const string PortaDaEspera = "recepcao/agenda?visao=espera";

    /// <summary>Os recados de quem recebe (profissional, faturamento, financeiro, gerência).</summary>
    public const string PortaDosMeusRecados = "recados";

    /// <summary>O livro de recados da recepção.</summary>
    public const string PortaDosRecados = "recepcao/pendencias?aba=recados";

    /// <summary>Os retornos devidos.</summary>
    public const string PortaDosRetornos = "recepcao/pendencias?aba=retornos";

    /// <summary>Os documentos para entregar.</summary>
    public const string PortaDosDocumentos = "recepcao/pendencias?aba=documentos";

    /// <summary>Os documentos pedidos ao profissional.</summary>
    public const string PortaDosDocumentosPedidos = "recados?aba=documentos";

    /// <summary>Os atendimentos de convênio cujo rascunho de guia não nasceu.</summary>
    public const string PortaDosSemGuia = "faturamento/atendimentos-sem-guia";

    private static readonly HashSet<string> EnderecosDaMeta = [Enderecos.DefinirMeta(TipoDeMeta.Mensal), Enderecos.DefinirMeta(TipoDeMeta.Semanal)];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Central de avisos: {Fonte} não foi lida")]
    private static partial void FonteFalhou(ILogger logger, Exception ex, string fonte);

    private static int Urgencia(string tom) => tom switch { "erro" => 0, "atencao" => 1, "info" => 2, _ => 3 };
}
