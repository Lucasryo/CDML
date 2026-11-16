using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// O vocabulário dos filtros das telas da recepção, num lugar só: as palavras do endereço (?profissional=, ?situacao=…), as
/// opções de cada filtro e a tradução do que a pessoa escolheu para o filtro tipado da consulta (FiltroDaAgenda,
/// FiltroDosRecados…). É vocabulário, não regra: QUEM passa no filtro é a camada de aplicação que decide.
/// </summary>
public static class FiltrosNaTela
{
    // As palavras do endereço. As mesmas em todas as telas: o link de uma tela abre a outra com o mesmo filtro.
    public const string Profissional = "profissional", Especialidade = "especialidade", Tipo = "tipo", Convenio = "convenio", Situacao = "situacao",
        Encaixe = "encaixe", PrimeiraVez = "primeira-vez", Prioridade = "prioridade", Pedido = "tipo-de-pedido", Recebido = "recebido", Prazo = "prazo",
        Motivo = "motivo", Periodo = "periodo", AtendidaPor = "atendida-por", Destino = "destino", Urgencia = "urgencia", Faltas = "faltas",
        SemWhatsApp = "sem-whatsapp", SemCelular = "sem-celular", Incompleto = "incompleto", UltimoAtendimento = "ultimo-atendimento", WhatsApp = "whatsapp";

    /// <summary>O "convênio" particular no filtro (o horário sem convênio).</summary>
    public const string Particular = "particular";

    // ───── Opções ─────

    public static IReadOnlyList<Opcao> Profissionais(IEnumerable<ProfissionalNaAgenda> ps) =>
        ps.OrderBy(p => p.Nome, StringComparer.Create(Formato.PtBr, true)).Select(p => new Opcao(p.ProfissionalId.ToString(), p.Nome)).ToList();

    public static IReadOnlyList<Opcao> Especialidades(IEnumerable<ProfissionalNaAgenda> ps) =>
        ps.Where(p => p.Especialidade is not null).Select(p => p.Especialidade!).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(e => e, StringComparer.Create(Formato.PtBr, true)).Select(e => new Opcao(e, e)).ToList();

    public static IReadOnlyList<Opcao> Tipos(IEnumerable<TipoDeAtendimentoNaTela> tipos) =>
        tipos.Where(t => t.Ativo).Select(t => new Opcao(t.TipoId.ToString(), t.Nome)).ToList();

    /// <summary>Os convênios e, primeiro, o particular.</summary>
    public static IReadOnlyList<Opcao> Convenios(IEnumerable<ConvenioDaRecepcao> convenios, bool comParticular = true) =>
        [.. comParticular ? [new Opcao(Particular, "Particular")] : Array.Empty<Opcao>(),
            .. convenios.OrderBy(c => c.Nome, StringComparer.Create(Formato.PtBr, true)).Select(c => new Opcao(c.ConvenioId.ToString(), c.Nome))];

    public static IReadOnlyList<Opcao> OpcoesDeSituacao { get; } =
        Enum.GetValues<SituacaoNaAgenda>().Select(s => new Opcao(s.ToString(), CDML.Aplicacao.Recepcao.SituacoesNaAgenda.Rotulo(s))).ToList();

    /// <summary>As situações da fila do dia (sem os pedidos do WhatsApp, que moram no pré-atendimento).</summary>
    public static IReadOnlyList<Opcao> SituacoesNaFila { get; } = OpcoesDeSituacao.Where(o => o.Valor is not (nameof(SituacaoNaAgenda.PediuRemarcar) or nameof(SituacaoNaAgenda.PediuCancelar))).ToList();

    public static IReadOnlyList<Opcao> PrioridadesDaEspera { get; } =
        Enum.GetValues<PrioridadeDaEspera>().Reverse().Select(p => new Opcao(p.ToString(), RegrasDaListaDeEspera.Rotulo(p))).ToList();

    public static IReadOnlyList<Opcao> GruposDaConfirmacao { get; } =
    [
        new(nameof(GrupoDaConfirmacao.Pedido), "Pediram remarcar ou cancelar"), new(nameof(GrupoDaConfirmacao.Aguardando), "Aguardando resposta"),
        new(nameof(GrupoDaConfirmacao.NaoRecebeu), "Não receberam"), new(nameof(GrupoDaConfirmacao.Confirmado), "Confirmados"), new(nameof(GrupoDaConfirmacao.Encerrado), "Cancelados"),
    ];

    public static IReadOnlyList<Opcao> TiposDePedido { get; } =
    [
        new(nameof(TipoDePedidoDoPaciente.Remarcar), "Pediu para remarcar"), new(nameof(TipoDePedidoDoPaciente.Cancelar), "Pediu para cancelar"),
        new(nameof(TipoDePedidoDoPaciente.Confirmou), "Confirmou"), new(nameof(TipoDePedidoDoPaciente.RespostaAVaga), "Resposta à vaga"),
        new(nameof(TipoDePedidoDoPaciente.Mensagem), "Mensagem escrita"),
    ];

    public static IReadOnlyList<Opcao> PeriodosParaTras { get; } = [new("hoje", "Hoje"), new("7d", "Últimos 7 dias"), new("30d", "Últimos 30 dias"), new("mes", "Este mês")];

    public static IReadOnlyList<Opcao> EstadosDaAutorizacao { get; } =
        Enum.GetValues<EstadoDaAutorizacaoPrevia>().Select(e => new Opcao(e.ToString(), RegrasDaAutorizacaoPrevia.Rotulo(e))).ToList();

    public static IReadOnlyList<Opcao> PrazosDaAutorizacao { get; } =
        [new(nameof(PrazoDaAutorizacao.Urgente), "Urgente (atendimento em poucos dias)"), new(nameof(PrazoDaAutorizacao.ProximosSeteDias), "Próximos 7 dias")];

    public static IReadOnlyList<Opcao> MotivosDaLigacao { get; } =
        Enum.GetValues<MotivoDaLigacao>().Select(m => new Opcao(m.ToString(), LigacaoRecebida.Rotulo(m))).ToList();

    public static IReadOnlyList<Opcao> DestinosDoRecado { get; } =
        Enum.GetValues<DestinoDoRecado>().Select(d => new Opcao(d.ToString(), RegrasDosRecados.Rotulo(d))).ToList();

    public static IReadOnlyList<Opcao> UrgenciasDoRecado { get; } = [new(nameof(UrgenciaDoRecado.Urgente), "Urgente"), new(nameof(UrgenciaDoRecado.Normal), "Normal")];

    public static IReadOnlyList<Opcao> SituacoesDoRecado { get; } =
        Enum.GetValues<SituacaoDoRecado>().Select(s => new Opcao(s.ToString(), RegrasDosRecados.Rotulo(s))).ToList();

    public static IReadOnlyList<Opcao> PrazosDoRecado { get; } =
        [new(nameof(PrazoDoRecado.Atrasado), "Atrasado"), new(nameof(PrazoDoRecado.Hoje), "Vence hoje"), new(nameof(PrazoDoRecado.ProximosSeteDias), "Próximos 7 dias")];

    public static IReadOnlyList<Opcao> UltimosAtendimentos { get; } =
        [new("30d", "Nos últimos 30 dias"), new("90d", "Nos últimos 90 dias"), new("180d+", "Há mais de 6 meses")];

    /// <summary>Os estados na lista da retenção, na ordem do que pede ação.</summary>
    public static IReadOnlyList<Opcao> EstadosNaRetencao { get; } =
        new[] { EstadoNaRetencao.QuerAgendar, EstadoNaRetencao.ParaConvidar, EstadoNaRetencao.Convidado, EstadoNaRetencao.AgoraNao }
            .Select(e => new Opcao(e.ToString(), RegrasDaRetencao.Rotulo(e))).ToList();

    /// <summary>O canal do convite: pode receber pelo WhatsApp, sem aceite, sem consentimento, sem celular.</summary>
    public static IReadOnlyList<Opcao> CanaisDoConvite { get; } =
        Enum.GetValues<CanalDoConvite>().Select(c => new Opcao(c.ToString(), RegrasDaRetencao.Rotulo(c))).ToList();

    public static IReadOnlyList<Opcao> ProfissionaisDaRetencao(IEnumerable<ProfissionalNaRetencao> ps) =>
        ps.OrderBy(p => p.Nome, StringComparer.Create(Formato.PtBr, true)).Select(p => new Opcao(p.Id.ToString(), p.Nome)).ToList();

    public static IReadOnlyList<Opcao> EspecialidadesDaRetencao(IEnumerable<ProfissionalNaRetencao> ps) =>
        ps.Where(p => !string.IsNullOrWhiteSpace(p.Especialidade)).Select(p => p.Especialidade!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(e => e, StringComparer.Create(Formato.PtBr, true)).Select(e => new Opcao(e, e)).ToList();

    // ───── Do estado da barra para o filtro da consulta ─────

    public static EscolhaDeConvenio ConvenioDe(EstadoDosFiltros e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new EscolhaDeConvenio(e.Guids(Convenio), e.De(Convenio).Contains(Particular));
    }

    public static FiltroDaAgenda Agenda(EstadoDosFiltros e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDaAgenda
        {
            Profissionais = e.Guids(Profissional),
            Especialidade = e.Um(Especialidade),
            Tipos = e.Guids(Tipo),
            Convenio = ConvenioDe(e),
            Situacoes = e.Enums<SituacaoNaAgenda>(Situacao),
            SoEncaixes = e.Ligada(Encaixe),
            SoPrimeiraVez = e.Ligada(PrimeiraVez),
            SoPrioridade = e.Ligada(Prioridade),
            Paciente = e.Busca,
        };
    }

    public static FiltroDaEspera Espera(EstadoDosFiltros e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDaEspera
        {
            Profissionais = e.Guids(Profissional), Especialidade = e.Um(Especialidade), Tipos = e.Guids(Tipo), Convenio = ConvenioDe(e),
            Prioridades = e.Enums<PrioridadeDaEspera>(Prioridade), Paciente = e.Busca,
        };
    }

    public static FiltroDasConfirmacoes Confirmacoes(EstadoDosFiltros e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDasConfirmacoes
        {
            Grupos = e.Enums<GrupoDaConfirmacao>(Situacao), Profissionais = e.Guids(Profissional), Convenio = ConvenioDe(e), Tipos = e.Guids(Tipo), Paciente = e.Busca,
        };
    }

    public static FiltroDosPedidos Pedidos(EstadoDosFiltros e, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDosPedidos
        {
            Tipos = e.Enums<TipoDePedidoDoPaciente>(Pedido), Profissionais = e.Guids(Profissional),
            RecebidoEm = IntervaloDeDatas.DoAtalho(e.Um(Recebido), hoje) ?? IntervaloDeDatas.Sempre, Paciente = e.Busca,
        };
    }

    public static FiltroDasAutorizacoes Autorizacoes(EstadoDosFiltros e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDasAutorizacoes
        {
            Convenio = ConvenioDe(e), Estados = e.Enums<EstadoDaAutorizacaoPrevia>(Situacao), Prazo = e.Enum1<PrazoDaAutorizacao>(Prazo),
            Profissionais = e.Guids(Profissional), Paciente = e.Busca,
        };
    }

    public static FiltroDasLigacoes Ligacoes(EstadoDosFiltros e, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDasLigacoes
        {
            Motivos = e.Enums<MotivoDaLigacao>(Motivo), Periodo = IntervaloDeDatas.DoAtalho(e.Um(Periodo), hoje) ?? IntervaloDeDatas.Sempre, AtendidaPor = e.De(AtendidaPor),
        };
    }

    public static FiltroDosRecados Recados(EstadoDosFiltros e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDosRecados
        {
            Destinos = e.Enums<DestinoDoRecado>(Destino), Urgencias = e.Enums<UrgenciaDoRecado>(Urgencia), Situacoes = e.Enums<SituacaoDoRecado>(Situacao),
            Prazo = e.Enum1<PrazoDoRecado>(Prazo), Profissionais = e.Guids(Profissional), Texto = e.Busca,
        };
    }

    public static FiltroDePacientes Pacientes(EstadoDosFiltros e, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDePacientes
        {
            Convenios = e.Guids(Convenio), ComFaltas = e.Ligada(Faltas), SemConsentimentoDeWhatsApp = e.Ligada(SemWhatsApp), SemCelular = e.Ligada(SemCelular),
            CadastroIncompleto = e.Ligada(Incompleto), UltimoAtendimento = IntervaloDeDatas.DoAtalho(e.Um(UltimoAtendimento), hoje) ?? IntervaloDeDatas.Sempre,
        };
    }

    public static FiltroDaRetencao Retencao(EstadoDosFiltros e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new FiltroDaRetencao
        {
            Estados = e.Enums<EstadoNaRetencao>(Situacao), Canais = e.Enums<CanalDoConvite>(WhatsApp), Profissionais = e.Guids(Profissional),
            Especialidade = e.Um(Especialidade), Paciente = e.Busca,
        };
    }
}
