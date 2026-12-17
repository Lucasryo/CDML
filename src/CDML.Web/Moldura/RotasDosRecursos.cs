using CDML.Dominio.Recursos;

namespace CDML.Web.Moldura;

/// <summary>
/// Que rota pertence a que recurso (Configuração › Recursos), num lugar só: a moldura tira o item do menu e do Ctrl K e mostra
/// "Recurso desligado pela clínica" no lugar da tela; o layout do portal faz o mesmo nas páginas do paciente. A rota mais
/// específica vence (portal/pagar é do PIX, o resto de portal/ é do portal).
/// </summary>
public static class RotasDosRecursos
{
    private static readonly (string Rota, string Chave)[] DoNucleo =
    [
        ("portal/pagar", CatalogoDeRecursos.PixNoPortal),
        ("portal", CatalogoDeRecursos.PortalDoPaciente),
        ("recados", CatalogoDeRecursos.RecadosInternos),
        ("recepcao", CatalogoDeRecursos.RecepcaoDoDia),
        ("recepcao/agenda", CatalogoDeRecursos.Agenda),
        ("recepcao/orcamentos", CatalogoDeRecursos.Orcamentos),
        ("configuracao/equipe", CatalogoDeRecursos.ProfissionaisDaClinica),   // v88: Equipe abre nos Profissionais
        ("vendas", CatalogoDeRecursos.Pacotes),   // v89: o "vendas" da v88 abre nos Pacotes
        ("recepcao/pendencias", CatalogoDeRecursos.RecadosEPendencias),
        ("recepcao/retencao", CatalogoDeRecursos.Retencao),
        ("recepcao/pacientes", CatalogoDeRecursos.Pacientes),
        ("recepcao/caixa", CatalogoDeRecursos.CaixaDoBalcao),
        ("recepcao/salas", CatalogoDeRecursos.SalasEPainel),
        ("configuracao/a-clinica/salas", CatalogoDeRecursos.SalasEPainel),   // v93: o cadastro das salas foi para A clínica
        ("consultorio", CatalogoDeRecursos.MeuDia),
        ("minha-agenda", CatalogoDeRecursos.MinhaAgenda),
        ("consultorio/sala", CatalogoDeRecursos.Procedimentos),
        ("consultorio/documentos", CatalogoDeRecursos.Documentos),
        ("consultorio/conferir", CatalogoDeRecursos.ConferirDocumento),
        ("exames", CatalogoDeRecursos.ExamesDeImagem),
        ("recepcao/exames-de-imagem", CatalogoDeRecursos.ExamesDeImagem),
        ("caixa", CatalogoDeRecursos.CaixaDoDia),
        ("pacotes", CatalogoDeRecursos.Pacotes),
        ("receber", CatalogoDeRecursos.ContasAReceber),
        ("pagar", CatalogoDeRecursos.ContasAPagar),
        ("recorrentes", CatalogoDeRecursos.ContasRecorrentes),
        ("conciliacao", CatalogoDeRecursos.Conciliacao),
        ("previsao", CatalogoDeRecursos.PrevisaoDeCaixa),
        ("fluxo", CatalogoDeRecursos.FluxoEResultado),
        ("repasses", CatalogoDeRecursos.Repasses),
        ("repasses/valores", CatalogoDeRecursos.Repasses),
        ("estoque", CatalogoDeRecursos.Estoque),
        ("notas-fiscais", CatalogoDeRecursos.NotasFiscais),
        ("fechamento", CatalogoDeRecursos.FechamentoDoMes),
        ("dmed", CatalogoDeRecursos.Dmed),
        ("faturamento", CatalogoDeRecursos.PainelDoFaturamento),
        ("faturamento/guias", CatalogoDeRecursos.Guias),
        ("faturamento/autorizacoes", CatalogoDeRecursos.Autorizacoes),
        ("faturamento/lotes", CatalogoDeRecursos.AuditoriaELotes),
        ("faturamento/glosas", CatalogoDeRecursos.GlosasERecursos),
        ("gestao/leituras-do-prontuario", CatalogoDeRecursos.QuemLeuOProntuario),
        ("gestao/auditoria", CatalogoDeRecursos.Auditoria),
        ("indicadores", CatalogoDeRecursos.Indicadores),
        ("relatorios", CatalogoDeRecursos.Relatorios),
        ("configuracao/inicial", CatalogoDeRecursos.PrimeiraConfiguracao),
        ("configuracao/convenios", CatalogoDeRecursos.ConveniosEPrecos),
        ("configuracao/particular", CatalogoDeRecursos.TabelaDoParticular),
        ("configuracao/profissionais", CatalogoDeRecursos.ProfissionaisDaClinica),
        ("configuracao/especialidades", CatalogoDeRecursos.EspecialidadesEExames),
        ("configuracao/servicos-e-precos", CatalogoDeRecursos.EspecialidadesEExames),   // v88: Serviços e preços abre nas Especialidades
        ("configuracao/procedimentos", CatalogoDeRecursos.EspecialidadesEExames),   // v91: Procedimentos e sessões (o mesmo cadastro de tipos)
        ("configuracao/cadastros", CatalogoDeRecursos.Cadastros),
        ("configuracao/integracoes", CatalogoDeRecursos.Integracoes),
        // v93 (adendo A): a porta "A clínica" junta o que era de Integrações (dados e timbre), da Agenda (horário), das Salas e
        // dos Cadastros (contas do balcão e do banco); cada aba segue o recurso de onde veio.
        ("configuracao/a-clinica", CatalogoDeRecursos.Integracoes),
        ("configuracao/a-clinica/horario", CatalogoDeRecursos.Agenda),
        ("configuracao/a-clinica/salas", CatalogoDeRecursos.SalasEPainel),
        ("configuracao/a-clinica/recebimentos", CatalogoDeRecursos.Cadastros),
        ("configuracao/importar", CatalogoDeRecursos.ImportarPlanilhas),
        ("configuracao/exportar", CatalogoDeRecursos.ExportarOsDados),
        ("recepcao/crm", CatalogoDeRecursos.Retencao),   // redireciona para Pacientes para voltar (22/11/2026)
        ("recepcao/pedidos-do-portal", CatalogoDeRecursos.PedidoPeloPortal),
        ("recepcao/rodada", CatalogoDeRecursos.Crm),
        ("recepcao/conversas", CatalogoDeRecursos.Crm),
        ("treinamento", CatalogoDeRecursos.Treinamento),
    ];

    /// <summary>As rotas do núcleo (acima) e as que cada recurso declara em <see cref="DefinicaoDeRecurso.Rotas"/> (v111).</summary>
    public static readonly IReadOnlyList<(string Rota, string Chave)> Rotas =
        [.. DoNucleo, .. CatalogoDeRecursos.Todos.SelectMany(d => (d.Rotas ?? []).Select(r => (r.Trim('/'), d.Chave)))];

    /// <summary>A chave do recurso da rota (sem barra no começo, com ou sem consulta); nula se a rota não é de recurso.</summary>
    public static string? ChaveDa(string caminho)
    {
        ArgumentNullException.ThrowIfNull(caminho);
        var c = caminho.Split('?', '#')[0].Trim('/');
        return Rotas.Where(r => c == r.Rota || c.StartsWith(r.Rota + "/", StringComparison.Ordinal))
            .OrderByDescending(r => r.Rota.Length).Select(r => r.Chave).FirstOrDefault();
    }

    /// <summary>
    /// v99 (Chefe, 01/12/2026): o endereço leva a uma tela ligada? Endereço que não é de recurso, sim. A regra geral de quem mostra
    /// um atalho para outra tela (o menu, a fila "Precisa de você"): atalho para tela desligada some junto com a tela.
    /// </summary>
    public static bool Abre(string href, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(href);
        ArgumentNullException.ThrowIfNull(desligados);
        return ChaveDa(href) is not { } c || !desligados.Contains(c);
    }

    /// <summary>
    /// Com o chat da equipe ligado (dono, 21/11/2026), "Recados" sai do menu: a conversa da equipe vai para o chat, e a tela fica
    /// com o que pedem à pessoa (de quem ligou, documentos e retornos), com o nome "Pedidos para você". Desligado, nada muda.
    /// </summary>
    public static IReadOnlyList<GrupoDoMenu> ComOChat(IReadOnlyList<GrupoDoMenu> grupos, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(desligados);
        if (desligados.Contains(CatalogoDeRecursos.ChatDaEquipe)) return grupos;
        return grupos.Select(g => g with { Itens = g.Itens.Select(i => i.Href == "recados" ? i with { Rotulo = "Pedidos para você", Icone = "arquivo" } : i).ToList() }).ToList();
    }

    /// <summary>O menu sem os itens de recurso desligado (a porta juntada, só com todas as visões desligadas); módulo que fica sem item que abra some.</summary>
    public static IReadOnlyList<GrupoDoMenu> SemDesligados(IReadOnlyList<GrupoDoMenu> grupos, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(desligados);
        if (desligados.Count == 0) return grupos;
        // v88: o item de uma porta juntada (Outros) some só quando TODAS as visões estão desligadas; se a primeira está, leva à próxima.
        bool Ligado(string e) => Abre(e, desligados);
        return grupos.Select(g => g with
            {
                Itens = g.Itens.Select(i => i.Enderecos.FirstOrDefault(Ligado) is { } e ? (e == i.Href ? i : i with { Href = e }) : null).OfType<ItemDoMenu>().ToList(),
            })
            .Where(g => g.Itens.Any(i => !i.Fase2)).ToList();
    }
}
