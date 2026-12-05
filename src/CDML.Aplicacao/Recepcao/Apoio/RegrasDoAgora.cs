using CDML.Dominio.Recursos;
using Con = CDML.Aplicacao.Consultorio.PermissoesDoConsultorio;
using Fat = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Rec = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Aplicacao.Recepcao.Apoio;

/// <summary>O início em que o cartão "Agora" aparece: a Recepção do dia, o Início de quem vê o financeiro e o Meu dia.</summary>
public enum InicioDoAgora
{
    Recepcao = 1,
    Gestao = 2,
    Consultorio = 3,
}

/// <summary>Um profissional atrasado sem aviso (o estado é da mesa do dia: <c>RegrasDaPresenca</c>).</summary>
public sealed record AtrasoNoAgora(string Nome, int Minutos);

/// <summary>
/// O que o serviço leu para as regras decidirem. Cada número só é lido quando a regra dele vale para a pessoa (permissão e
/// recurso); o que não foi lido fica em zero e a regra não diz nada.
/// </summary>
public sealed record FatosDoAgora(DateOnly Hoje, DateOnly Amanha)
{
    public IReadOnlyList<AtrasoNoAgora> Atrasados { get; init; } = [];

    /// <summary>Particulares de hoje que chegaram e ainda não pagaram (a regra é a do "A receber" da Recepção do dia).</summary>
    public int ChegaramSemPagar { get; init; }

    /// <summary>O primeiro deles pelo horário: o botão abre o detalhe dele.</summary>
    public Guid? PrimeiroSemPagar { get; init; }

    public int PedidosDoPortal { get; init; }

    /// <summary>Há quantos minutos o pedido mais antigo espera a recepção.</summary>
    public int MinutosDoPedidoMaisAntigo { get; init; }

    public int AmanhaSemConfirmar { get; init; }

    /// <summary>Particulares atendidos nos últimos dias sem conta a receber.</summary>
    public int AtendidosSemConta { get; init; }

    public int GuiasPendentes { get; init; }

    /// <summary>Pacientes do profissional que chegaram e esperam por ele.</summary>
    public int Esperando { get; init; }

    public int EvolucoesSemFinalizar { get; init; }

    /// <summary>Todas as evoluções abertas são de ontem (a frase diz "de ontem"; senão, "de dias anteriores").</summary>
    public bool EvolucoesSoDeOntem { get; init; }

    /// <summary>O atendimento mais antigo sem finalizar: o botão abre ele.</summary>
    public Guid? EvolucaoMaisAntiga { get; init; }

    /// <summary>v114 (uso real: 21 horários): horários de dias que já passaram ainda agendados, confirmados, com chegada ou em atendimento.</summary>
    public int PassadosEmAberto { get; init; }

    /// <summary>Em quantos dias eles estão.</summary>
    public int DiasPassadosEmAberto { get; init; }

    /// <summary>O dia mais antigo com horário em aberto: o botão abre a Recepção nesse dia.</summary>
    public DateOnly? DiaPassadoMaisAntigo { get; init; }
}

/// <summary>
/// Um item do cartão: a frase, o botão que resolve e para onde ele leva. <paramref name="PorQue"/> diz a regra em uma linha
/// (por que apareceu). <paramref name="NaTela"/>: a ação é da própria tela do início (o Meu dia chama o próximo); sem quem
/// a faça, o botão leva ao <paramref name="Href"/>.
/// </summary>
public sealed record ItemDoAgora(string Chave, int Prioridade, string Frase, string Acao, string Href, string PorQue, bool NaTela = false);

/// <summary>
/// Uma regra do "Agora": onde aparece, a ordem (menor = mais urgente), as permissões que a pessoa precisa ter (todas), o recurso
/// da área (desligado, a regra some) e a conta, que devolve o item ou nulo quando não há pendência.
/// </summary>
public sealed record RegraDoAgora(string Chave, InicioDoAgora Inicio, int Prioridade, IReadOnlyList<string> Permissoes, string Recurso, Func<FatosDoAgora, ItemDoAgora?> Avaliar);

/// <summary>O cartão pronto. <paramref name="Mostra"/> falso: desligado, ou nenhuma regra vale para a pessoa (o cartão não aparece).</summary>
/// <param name="Outras">Quantas pendências ficaram de fora das <see cref="RegrasDoAgora.Maximo"/> mais urgentes.</param>
public sealed record AgoraDoInicio(bool Mostra, IReadOnlyList<ItemDoAgora> Itens, int Outras = 0, DateOnly? Proximo = null)
{
    public static AgoraDoInicio Nada { get; } = new(false, []);
}

/// <summary>
/// v111: as regras do cartão "Agora", num lugar só. Cada uma é pequena, tem prioridade fixa e só fala do que a pessoa pode
/// resolver. Não é palpite nem pontuação: é contagem do que está pendente, e o item some quando a pendência some. No máximo
/// <see cref="Maximo"/> itens, os mais urgentes.
/// </summary>
public static class RegrasDoAgora
{
    public const int Maximo = 3;

    public const string ProfissionalAtrasado = "profissional-atrasado";
    public const string ChegaramSemPagar = "chegaram-sem-pagar";
    public const string PedidosDoPortal = "pedidos-do-portal";
    public const string AmanhaSemConfirmar = "amanha-sem-confirmacao";
    public const string AtendidosSemConta = "atendidos-sem-conta";
    public const string GuiasPendentes = "guias-pendentes";
    public const string PacientesEsperando = "pacientes-esperando";
    public const string EvolucoesSemFinalizar = "evolucoes-sem-finalizar";
    public const string DiasPassadosEmAberto = "dias-passados-em-aberto";

    public static IReadOnlyList<RegraDoAgora> Todas { get; } =
    [
        new(ProfissionalAtrasado, InicioDoAgora.Recepcao, 10, [Rec.Ver, Rec.RegistrarImprevisto], CatalogoDeRecursos.RecepcaoDoDia, f =>
        {
            if (f.Atrasados.Count == 0) return null;
            var maior = f.Atrasados.MaxBy(a => a.Minutos)!;
            var frase = f.Atrasados.Count == 1 ? $"{maior.Nome}: {maior.Minutos} min de atraso"
                : $"{f.Atrasados.Count} profissionais com atraso (o maior: {maior.Nome}, {maior.Minutos} min)";
            return Item(ProfissionalAtrasado, 10, frase, "Avisar os próximos", "recepcao/mesa", "Passou da hora do primeiro paciente e ninguém registrou a chegada nem um aviso.");
        }),
        new(ChegaramSemPagar, InicioDoAgora.Recepcao, 20, [Rec.Ver, Rec.ReceberNoBalcao], CatalogoDeRecursos.RecepcaoDoDia, f => f.ChegaramSemPagar == 0 ? null
            : Item(ChegaramSemPagar, 20, f.ChegaramSemPagar == 1 ? "1 paciente chegou e ainda não pagou" : $"{f.ChegaramSemPagar} pacientes chegaram e ainda não pagaram",
                "Receber", f.PrimeiroSemPagar is { } id ? $"recepcao?ag={id}" : "recepcao", "Particulares de hoje com chegada registrada e sem recebimento no balcão.")),
        new(PedidosDoPortal, InicioDoAgora.Recepcao, 30, [Rec.Ver, Rec.Agendar], CatalogoDeRecursos.PedidoPeloPortal, f => f.PedidosDoPortal == 0 ? null
            : Item(PedidosDoPortal, 30, $"{Quantos(f.PedidosDoPortal, "pedido do portal", "pedidos do portal")} esperando há {Espera(f.MinutosDoPedidoMaisAntigo)}",
                "Responder", "recepcao/pedidos-do-portal", "Pedidos de horário feitos no portal do paciente que ainda não tiveram resposta.")),
        new(AmanhaSemConfirmar, InicioDoAgora.Recepcao, 40, [Rec.Ver, Rec.Agendar], CatalogoDeRecursos.Agenda, f => f.AmanhaSemConfirmar == 0 ? null
            : Item(AmanhaSemConfirmar, 40, $"{Quantos(f.AmanhaSemConfirmar, "paciente", "pacientes")} de {DiaQueVem(f.Hoje, f.Amanha)} sem confirmação",
                "Confirmar", $"recepcao/agenda?dia={f.Amanha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}", "Horários do próximo dia de atendimento ainda sem confirmação de presença.")),
        // v114 (uso real): o dia que passou sem fechar. O caminho é o que já existe: a Recepção naquele dia, com "Marcar o dia como
        // atendido…", e a falta ou o cancelamento na linha. Só para quem pode marcar o atendido, com as correções ligadas.
        new(DiasPassadosEmAberto, InicioDoAgora.Recepcao, 25, [Rec.Ver, Rec.MarcarAtendidoForaDoSistema], RecursosDaClinica.CorrecoesDoGerente, f =>
            f.PassadosEmAberto == 0 || f.DiaPassadoMaisAntigo is not { } dia ? null
            : Item(DiasPassadosEmAberto, 25, FraseDosDiasPassados(f.PassadosEmAberto, f.DiasPassadosEmAberto), "Fechar o dia",
                $"recepcao?dia={dia.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}",
                $"Dias que já passaram com horário sem atendido, falta ou cancelamento. Abre o mais antigo ({dia:dd/MM}): lá, \"{MarcarODia}\" ou a falta na linha.")),
        new(AtendidosSemConta, InicioDoAgora.Gestao, 20, [Fin.Ver], CatalogoDeRecursos.ContasAReceber, f => f.AtendidosSemConta == 0 ? null
            : Item(AtendidosSemConta, 20, f.AtendidosSemConta == 1 ? "1 atendido sem conta" : $"{f.AtendidosSemConta} atendidos sem conta",
                "Ver", "receber", "Particulares atendidos nos últimos 7 dias sem conta a receber e sem pacote que cubra.")),
        new(GuiasPendentes, InicioDoAgora.Gestao, 30, [Fat.Ver], CatalogoDeRecursos.Guias, f => f.GuiasPendentes == 0 ? null
            : Item(GuiasPendentes, 30, f.GuiasPendentes == 1 ? "1 guia pendente" : $"{f.GuiasPendentes} guias pendentes",
                "Resolver", "faturamento/atendimentos-sem-guia", "Atendimentos de convênio já feitos cuja guia não foi criada.")),
        new(PacientesEsperando, InicioDoAgora.Consultorio, 10, [Con.Atender], CatalogoDeRecursos.MeuDia, f => f.Esperando == 0 ? null
            : Item(PacientesEsperando, 10, f.Esperando == 1 ? "1 paciente esperando" : $"{f.Esperando} pacientes esperando",
                "Chamar próximo", "consultorio", "Pacientes seus com chegada registrada hoje, ainda não chamados.", naTela: true)),
        new(EvolucoesSemFinalizar, InicioDoAgora.Consultorio, 20, [Con.Atender], CatalogoDeRecursos.MeuDia, f => f.EvolucoesSemFinalizar == 0 ? null
            : Item(EvolucoesSemFinalizar, 20,
                $"{Quantos(f.EvolucoesSemFinalizar, "evolução", "evoluções")} de {(f.EvolucoesSoDeOntem ? "ontem" : "dias anteriores")} sem finalizar",
                "Finalizar", f.EvolucaoMaisAntiga is { } id ? $"consultorio/atendimento/{id}" : "consultorio", "Atendimentos seus iniciados antes de hoje e ainda abertos.")),
    ];

    /// <summary>As regras que valem para a pessoa neste início: tem todas as permissões e o recurso da área está ligado.</summary>
    public static IReadOnlyList<RegraDoAgora> Valem(InicioDoAgora inicio, Func<string, bool> pode, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(pode);
        ArgumentNullException.ThrowIfNull(desligados);
        return Todas.Where(r => r.Inicio == inicio && r.Permissoes.All(pode) && !desligados.Contains(r.Recurso)).ToList();
    }

    /// <summary>O cartão: das regras que valem, as que têm pendência, da mais urgente à menos, no máximo <see cref="Maximo"/>.</summary>
    public static AgoraDoInicio Escolher(InicioDoAgora inicio, FatosDoAgora fatos, Func<string, bool> pode, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(fatos);
        var valem = Valem(inicio, pode, desligados);
        if (valem.Count == 0) return AgoraDoInicio.Nada;
        var itens = valem.Select(r => r.Avaliar(fatos)).OfType<ItemDoAgora>().OrderBy(i => i.Prioridade).ThenBy(i => i.Chave, StringComparer.Ordinal).ToList();
        return new AgoraDoInicio(true, itens.Take(Maximo).ToList(), Math.Max(0, itens.Count - Maximo), fatos.Amanha);
    }

    /// <summary>"40 min", "3 h", "2 dias": há quanto tempo espera, arredondado para baixo.</summary>
    public static string Espera(int minutos) => minutos switch
    {
        < 1 => "menos de 1 min",
        < 60 => $"{minutos} min",
        < 48 * 60 => $"{minutos / 60} h",
        _ => $"{minutos / (24 * 60)} dias",
    };

    /// <summary>"amanhã" quando o próximo dia de atendimento é o dia seguinte; senão o dia da semana ("segunda-feira").</summary>
    public static string DiaQueVem(DateOnly hoje, DateOnly proximo) =>
        proximo == hoje.AddDays(1) ? "amanhã" : proximo.ToString("dddd", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    /// <summary>O texto da ação que fecha o dia na Recepção (o mesmo de CorrecoesNaTela.AcaoDoDia).</summary>
    public const string MarcarODia = "Marcar o dia como atendido…";

    /// <summary>"Há 21 horários de dias passados em aberto (em 6 dias)".</summary>
    public static string FraseDosDiasPassados(int horarios, int dias) =>
        $"Há {Quantos(horarios, "horário", "horários")} de dias passados em aberto{(dias > 1 ? $" (em {dias} dias)" : string.Empty)}";

    private static string Quantos(int n, string singular, string plural) => n == 1 ? $"1 {singular}" : $"{n} {plural}";

    private static ItemDoAgora Item(string chave, int prioridade, string frase, string acao, string href, string porQue, bool naTela = false) =>
        new(chave, prioridade, frase, acao, href, porQue, naTela);
}
