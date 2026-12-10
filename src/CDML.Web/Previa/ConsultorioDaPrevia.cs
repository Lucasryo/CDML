using System.Collections.Concurrent;
using System.Text;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// O consultório da prévia: a fila sai da agenda da recepção da prévia (o motor de verdade, dados fictícios), e chamar,
/// iniciar e finalizar passam pela recepção (o painel da TV toca, o balcão recebe o atendido). O prontuário (evolução,
/// prescrição, atestado, exame, anexos) fica em memória, com um histórico inventado para cada paciente. Nada é real.
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    /// <summary>O registro no conselho da prévia, no mesmo formato do sistema real ("CRM 123/RJ").</summary>
    internal const string ConselhoDaPrevia = "CRM 000000/RJ";

    internal sealed class Registro
    {
        public required Guid Id { get; init; }
        public required Guid AgendamentoId { get; init; }
        public required Guid PacienteId { get; init; }
        public required string Paciente { get; init; }
        public int? Idade { get; set; }
        public required string Profissional { get; init; }
        public required DateOnly Data { get; init; }
        public required string Tipo { get; init; }
        public bool Particular { get; init; }
        public string? Convenio { get; init; }
        public SituacaoDoAtendimentoClinico Situacao { get; set; }
        public DateTimeOffset? ChamadoEm { get; set; }
        public DateTimeOffset? IniciadoEm { get; set; }
        public DateTimeOffset? FinalizadoEm { get; set; }
        public EvolucaoInformada Evolucao { get; set; } = new(null, null, null, null, null);
        public DateTimeOffset? EvolucaoAlteradaEm { get; set; }
        public List<AdendoNaTela> Adendos { get; } = [];
        public List<PrescricaoNaTela> Prescricoes { get; } = [];
        public List<AtestadoNaTela> Atestados { get; } = [];
        public List<PedidoDeExameNaTela> Exames { get; } = [];

        /// <summary>O exame por região (mapa do corpo), um por região.</summary>
        public Dictionary<string, AchadoPorRegiaoNaTela> Achados { get; } = [];

        /// <summary>Os adendos ao exame por região, depois de finalizado (nunca substituem o assinado).</summary>
        public List<AchadoPorRegiaoNaTela> AdendosDoExame { get; } = [];

        /// <summary>Documento sem atendimento (Documentos › Novo documento): registro só para guardar o papel; não é consulta.</summary>
        public bool SemAtendimento { get; init; }

        /// <summary>Emitido pelo Master em nome do profissional (documentos profissionais, dono 26/11/2026).</summary>
        public bool EmNome { get; init; }

        /// <summary>v118 (A7): a marca do registro lançado no paciente errado (o conteúdo já saiu).</summary>
        public MarcaDePacienteErrado? PacienteErrado { get; set; }
    }

    /// <summary>O documento emitido sem atendimento → o registro que o guarda na prévia (a folha abre pelo id do documento).</summary>
    internal readonly ConcurrentDictionary<Guid, Guid> DocumentosSemAtendimento = new();

    /// <summary>
    /// O registro que guarda um documento sem atendimento na prévia (no sistema real o documento fica com AtendimentoId nulo).
    /// Nasce "em atendimento" para a emissão passar pelas mesmas regras e fecha logo depois.
    /// </summary>
    internal Registro AbrirSemAtendimento(Guid pacienteId, string paciente, string profissional, DateOnly hoje, bool emNome = false)
    {
        var r = new Registro
        {
            Id = Guid.NewGuid(), AgendamentoId = Guid.Empty, PacienteId = pacienteId, Paciente = paciente, Profissional = profissional, Data = hoje,
            Tipo = "Documento", Particular = true, Situacao = SituacaoDoAtendimentoClinico.EmAtendimento, SemAtendimento = true, EmNome = emNome,
        };
        Atendimentos[r.Id] = r;
        return r;
    }

    /// <summary>Fecha o registro do documento sem atendimento: emitido, guarda o papel; recusado, some (nada pela metade).</summary>
    internal void FecharSemAtendimento(Registro r, Guid? documentoId, DateTimeOffset agora)
    {
        if (documentoId is { } id)
        {
            r.Situacao = SituacaoDoAtendimentoClinico.Finalizado;
            r.FinalizadoEm = agora;
            DocumentosSemAtendimento[id] = r.Id;
        }
        else
        {
            Atendimentos.TryRemove(r.Id, out _);
        }
    }

    internal sealed record Anexo(AnexoNaTela Dados, Guid PacienteId, byte[] Bytes, Guid? AgendamentoId = null);

    internal readonly ConcurrentDictionary<Guid, Registro> Atendimentos = new();

    /// <summary>
    /// Mapa do corpo, fase 2 (fictício): os exames do cadastro ligados ao mapa e, por paciente, os resultados lançados. Cada
    /// paciente nasce com um eco (FE 58 → 61 → 64 %), um Doppler de carótidas e uma glicemia em série, e duas evoluções antigas
    /// com exame por região, para os robôs e as capturas terem o que mostrar.
    /// </summary>
    internal static readonly IReadOnlyList<(ExameNoMapa Exame, decimal? Referencia, bool Minima)> ExamesDoMapa =
    [
        (new(new Guid("6b1f3a10-0000-4000-8000-00000000e001"), "Ecocardiograma", "coracao", "FE", "%"), 54m, true),
        (new(new Guid("6b1f3a10-0000-4000-8000-00000000e002"), "Doppler de carótidas", "carotidas", null, null), null, false),
        (new(new Guid("6b1f3a10-0000-4000-8000-00000000e003"), "Glicemia de jejum", "corpo", "Glicemia", "mg/dL"), 99m, false),
        (new(new Guid("6b1f3a10-0000-4000-8000-00000000e004"), "Ultrassom de abdome", "figado", null, null), null, false),
    ];

    internal readonly ConcurrentDictionary<Guid, List<(Guid TipoId, ExameDaRegiao Exame)>> Resultados = new();

    internal readonly ConcurrentDictionary<Guid, List<EvolucaoNoMapa>> EvolucoesAntigas = new();

    internal List<(Guid TipoId, ExameDaRegiao Exame)> ResultadosDe(Guid pacienteId, DateOnly hoje) => Resultados.GetOrAdd(pacienteId, _ =>
    {
        ExameDaRegiao R(int i, string regiao, string nome, DateOnly d, decimal? v, string? u, string resumo, string autor) =>
            new(Guid.NewGuid(), regiao, nome, d, autor, resumo, v, u, false);
        var (eco, dop, gli, usg) = (ExamesDoMapa[0].Exame, ExamesDoMapa[1].Exame, ExamesDoMapa[2].Exame, ExamesDoMapa[3].Exame);
        return
        [
            (eco.Id, R(0, "coracao", eco.Nome, hoje.AddMonths(-20), 58m, "%", "FE 58 %. Hipertrofia leve do VE.", "Dr. Paulo Nunes Fictício")),
            (eco.Id, R(1, "coracao", eco.Nome, hoje.AddMonths(-14), 61m, "%", "FE 61 %. Sem alteração segmentar.", "Dr. Paulo Nunes Fictício")),
            (eco.Id, R(2, "coracao", eco.Nome, hoje.AddMonths(-8), 64m, "%", "FE 64 %, normal. Valvas sem alteração.", "Dr. Paulo Nunes Fictício")),
            (dop.Id, R(3, "carotidas", dop.Nome, hoje.AddMonths(-3), null, null, "Placa à esquerda, menor que 50 %: acompanhar.", "Dra. Ana Prado Fictícia")),
            (gli.Id, R(4, "corpo", gli.Nome, hoje.AddMonths(-18), 104m, "mg/dL", "Glicemia de jejum 104 mg/dL.", "Laboratório fictício")),
            (gli.Id, R(5, "corpo", gli.Nome, hoje.AddMonths(-12), 118m, "mg/dL", "Glicemia de jejum 118 mg/dL.", "Laboratório fictício")),
            (gli.Id, R(6, "corpo", gli.Nome, hoje.AddMonths(-6), 131m, "mg/dL", "Glicemia de jejum 131 mg/dL.", "Laboratório fictício")),
            (gli.Id, R(7, "corpo", gli.Nome, hoje.AddMonths(-1), 162m, "mg/dL", "Glicemia de jejum 162 mg/dL: acima da referência.", "Laboratório fictício")),
            (usg.Id, R(8, "figado", usg.Nome, hoje.AddMonths(-10), null, null, "Esteatose hepática leve.", "Dra. Ana Prado Fictícia")),
        ];
    });

    internal List<EvolucaoNoMapa> EvolucoesDe(Guid pacienteId, DateTimeOffset agora) => EvolucoesAntigas.GetOrAdd(pacienteId, _ =>
    {
        AchadoPorRegiaoNaTela A(string chave, string achado, EstadoDaRegiao e, LadoDoCorpo? lado, DateTimeOffset em)
        {
            var r = RegioesDoCorpo.Achar(chave)!;
            return new(Guid.NewGuid(), r.Chave, r.Nome, r.Ordem, achado, lado, e, null, "Dra. Lívia Moraes", em);
        }

        var d1 = agora.AddDays(-41);
        var d2 = agora.AddDays(-90);
        return
        [
            new(Guid.NewGuid(), d1, "Dra. Lívia Moraes", "Retorno de rotina",
                [A("coracao", "Ritmo regular em 2 tempos, bulhas normofonéticas, sem sopros.", EstadoDaRegiao.SemAlteracao, null, d1),
                 A("pulmoes", "Murmúrio vesicular presente, sem ruídos adventícios.", EstadoDaRegiao.SemAlteracao, LadoDoCorpo.Ambos, d1)]),
            new(Guid.NewGuid(), d2, "Dra. Lívia Moraes", "Tontura ao levantar",
                [A("carotidas", "Sopro carotídeo leve.", EstadoDaRegiao.Acompanhar, LadoDoCorpo.Esquerdo, d2),
                 A("figado", "Fígado não palpável.", EstadoDaRegiao.SemAlteracao, null, d2)]),
        ];
    });
    internal readonly ConcurrentDictionary<Guid, Anexo> Anexos = new();
    internal readonly ConcurrentDictionary<Guid, ModeloDePrescricaoNaTela> Modelos = new();
    internal readonly ConcurrentDictionary<Guid, ResumoClinicoInformado> Resumos = new();
    internal readonly object Trava = new();

    public ConsultorioDaPrevia()
    {
        foreach (var m in new[]
        {
            new ModeloDePrescricaoNaTela(Guid.NewGuid(), "Dor e febre", ["Dipirona 500 mg — 1 comprimido de 6/6 h se dor ou febre, por até 3 dias"], "Beber bastante água."),
            new ModeloDePrescricaoNaTela(Guid.NewGuid(), "Lombalgia", ["Ibuprofeno 400 mg — 1 comprimido de 8/8 h após as refeições, por 5 dias", "Ciclobenzaprina 5 mg — 1 comprimido à noite, por 5 dias"], "Evitar carregar peso. Calor local 20 min, 2 vezes ao dia."),
            new ModeloDePrescricaoNaTela(Guid.NewGuid(), "Rinite", ["Loratadina 10 mg — 1 comprimido ao dia, por 7 dias", "Soro fisiológico 0,9% — lavar as narinas 3 vezes ao dia"], null),
        })
        {
            Modelos[m.Id] = m;
        }
    }

    public IConsultorioNaTela Servico(IServiceProvider sp) => new Na(this,
        sp.GetRequiredService<IAgendaNaTela>(), sp.GetRequiredService<IFilaNaTela>(), sp.GetRequiredService<IPacientesNaTela>(),
        sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>(), sp.GetRequiredService<RecepcaoDaPrevia>(), sp);

    /// <summary>O histórico inventado (e fixo por paciente): três consultas antigas com a mesma profissional e um exame anexado.</summary>
    internal void SemearHistorico(Guid pacienteId, string paciente, string profissional, DateOnly hoje)
    {
        lock (Trava)
        {
            if (Atendimentos.Values.Any(a => a.PacienteId == pacienteId && a.Data < hoje)) return;
            var semente = Math.Abs(pacienteId.GetHashCode() % 3);
            var queixas = new[] { "Dor lombar há 5 dias, sem irradiação.", "Coriza e espirros há uma semana.", "Retorno: dor lombar melhorou, quer orientação de exercício." };
            for (var i = 0; i < 3; i++)
            {
                var data = hoje.AddDays(-(i + 1) * 41 - semente * 7);
                var quando = new DateTimeOffset(data.ToDateTime(new TimeOnly(9 + i, 20)), TimeSpan.FromHours(-3));
                var r = new Registro
                {
                    Id = Guid.NewGuid(), AgendamentoId = Guid.NewGuid(), PacienteId = pacienteId, Paciente = paciente, Profissional = profissional,
                    Data = data, Tipo = i == 2 ? "Retorno" : "Consulta", Particular = true, Situacao = SituacaoDoAtendimentoClinico.Finalizado,
                    ChamadoEm = quando, IniciadoEm = quando.AddMinutes(2), FinalizadoEm = quando.AddMinutes(18),
                    Evolucao = new EvolucaoInformada(queixas[(i + semente) % 3], null, new SinaisVitais(120 + i * 4, 80, 72, 36.5m, 98),
                        "Exame físico sem alterações relevantes. Conduta: orientação, analgesia se dor e retorno em 30 dias.", null),
                    EvolucaoAlteradaEm = quando.AddMinutes(18),
                };
                if (i != 1)
                {
                    r.Prescricoes.Add(new PrescricaoNaTela(Guid.NewGuid(), ["Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias"], "Beber bastante água.", profissional, quando.AddMinutes(15), ConselhoDaPrevia));
                }

                if (i == 0)
                {
                    r.Exames.Add(new PedidoDeExameNaTela(Guid.NewGuid(), "Hemograma completo", "Rotina", profissional, quando.AddMinutes(16), ConselhoDaPrevia));
                }

                Atendimentos[r.Id] = r;
            }

            var exame = hoje.AddDays(-30);
            var anexo = new AnexoNaTela(Guid.NewGuid(), TipoDeAnexo.ResultadoDeExame, "Hemograma completo", exame, "hemograma.svg", "image/svg+xml", ImagemDoExame.Length,
                "Recepção", new DateTimeOffset(exame.ToDateTime(new TimeOnly(15, 10)), TimeSpan.FromHours(-3)), null);
            Anexos[anexo.Id] = new Anexo(anexo, pacienteId, ImagemDoExame);
        }
    }

    /// <summary>Um "resultado de exame" desenhado, para a ficha ter o que mostrar (fictício).</summary>
    internal static readonly byte[] ImagemDoExame = Encoding.UTF8.GetBytes(
        "<svg xmlns='http://www.w3.org/2000/svg' width='480' height='320' viewBox='0 0 480 320'><rect width='480' height='320' fill='#ffffff'/>" +
        "<text x='24' y='48' font-family='sans-serif' font-size='20' fill='#1f2933'>Hemograma completo · laboratório fictício</text>" +
        "<text x='24' y='96' font-family='sans-serif' font-size='16' fill='#52606d'>Hemoglobina 13,8 g/dL · Leucócitos 6.400/mm³</text>" +
        "<text x='24' y='128' font-family='sans-serif' font-size='16' fill='#52606d'>Plaquetas 240.000/mm³ · dentro da referência</text></svg>");

    private sealed class Na(ConsultorioDaPrevia banco, IAgendaNaTela agenda, IFilaNaTela fila, IPacientesNaTela pacientes, IUsuarioAtual usuario, IRelogio relogio,
        RecepcaoDaPrevia recepcao, IServiceProvider sp) : IConsultorioNaTela
    {
        private const string Clinica = "Centro Médico Lagomar (prévia)";

        // D042 na prévia (QA do Design, 20/11): quem vê o consultório de todos (Master e Gerente, no "ver como") não é o profissional,
        // como no sistema real (GestaoNaoAssina): não chama, não atende, e as linhas não são dele. Para atender na prévia, "ver como
        // Profissional" (a médica fictícia).
        private bool Atende => usuario.Pode(PermissoesDoConsultorio.Atender) && !usuario.Pode(PermissoesDoConsultorio.VerTodos);

        /// <summary>
        /// A ficha do paciente para o consultório da prévia. O serviço de pacientes é da recepção e pede Recepcao.Ver, que o
        /// profissional de saúde não tem (ele não vê a recepção): sem ela, a prévia segue sem a ficha (sem a idade e o CPF).
        /// Assim o médico da prévia chega ao Meu dia e ao atendimento. O núcleo de verdade lê o paciente direto, sem esse limite.
        /// </summary>
        internal async Task<FichaDoPaciente?> FichaAsync(Guid pacienteId, CancellationToken ct)
        {
            try { return await pacientes.ObterAsync(pacienteId, ct); }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>
        /// A agenda do próprio profissional, quando quem lê tem uma (VerPropriaAgenda). A recepção abre a ficha e o histórico
        /// sem ter agenda: aí volta nulo, em vez de derrubar a ficha.
        /// </summary>
        private async Task<MinhaAgenda?> MinhaAsync(CancellationToken ct)
        {
            try { return await agenda.MinhaAgendaAsync(relogio.Hoje, ct); }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>O nome do paciente: da ficha, ou do agendamento dele na agenda do próprio profissional.</summary>
        private async Task<string?> NomeAsync(Guid pacienteId, CancellationToken ct)
        {
            if (await FichaAsync(pacienteId, ct) is { } f) return f.Dados.Nome;
            var minha = await MinhaAsync(ct);
            return minha?.Dias.SelectMany(d => d.Agendamentos).FirstOrDefault(a => a.PacienteId == pacienteId)?.Paciente
                ?? banco.Atendimentos.Values.FirstOrDefault(r => r.PacienteId == pacienteId)?.Paciente;
        }

        public async Task<FilaDoConsultorio> FilaAsync(CancellationToken ct = default)
        {
            var minha = await agenda.MinhaAgendaAsync(relogio.Hoje, ct);
            if (!minha.Ligado) return new FilaDoConsultorio(false, null, null, relogio.Hoje, []);
            var hoje = minha.Dias.FirstOrDefault(d => d.Data == minha.Hoje)?.Agendamentos ?? [];
            var linhas = new List<LinhaDaFilaDoConsultorio>();
            foreach (var a in hoje.Where(a => a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido))
            {
                var registro = banco.Atendimentos.Values.FirstOrDefault(r => r.AgendamentoId == a.AgendamentoId);
                var situacao = registro?.Situacao ?? a.Situacao switch
                {
                    SituacaoDoAgendamento.Atendido => SituacaoDoAtendimentoClinico.Finalizado,
                    SituacaoDoAgendamento.EmAtendimento => SituacaoDoAtendimentoClinico.EmAtendimento,
                    _ => a.ChamadoEm is null ? SituacaoDoAtendimentoClinico.Aguardando : SituacaoDoAtendimentoClinico.Chamado,
                };
                var chegou = a.ChegouEm ?? relogio.Agora;
                var ate = registro?.ChamadoEm ?? a.ChamadoEm ?? relogio.Agora;
                var ficha = await FichaAsync(a.PacienteId, ct);
                linhas.Add(new LinhaDaFilaDoConsultorio(a.AgendamentoId, registro?.Id, a.PacienteId, a.Paciente, ficha?.Idade, a.Inicio, a.SemHorario,
                    a.Tipo == TipoDeAgendamento.Retorno ? "Retorno" : "Consulta", a.ConvenioId is null, a.Convenio, situacao, chegou, registro?.ChamadoEm ?? a.ChamadoEm,
                    a.Chamadas, a.Sala, Math.Max(0, (int)(ate - chegou).TotalMinutes), (int)a.Prioridade, a.MotivosDaPrioridade ?? [],
                    minha.Profissional, Atende));
            }

            return new FilaDoConsultorio(true, null, minha.Profissional, minha.Hoje,
                linhas.OrderBy(l => l.Situacao == SituacaoDoAtendimentoClinico.Finalizado).ThenByDescending(l => l.NivelDePrioridade).ThenBy(l => l.ChegouEm).ToList());
        }

        /// <summary>A agenda da recepção com a permissão de registrar a chegada: o consultório confere a de atender antes (B26).</summary>
        private IAgendaNaTela AgendaDaRecepcao => _agendaDaRecepcao ??= recepcao.AgendaParaOConsultorio(sp);
        private IAgendaNaTela? _agendaDaRecepcao;

        /// <summary>O histórico inventado só para o paciente da semente da prévia; quem foi cadastrado agora começa vazio (B21).</summary>
        private void Semear(Guid pacienteId, string paciente, string profissional, DateOnly hoje)
        {
            if (!recepcao.CadastradoNaDemonstracao(pacienteId)) banco.SemearHistorico(pacienteId, paciente, profissional, hoje);
        }

        /// <summary>
        /// Como o núcleo (ServicoDoConsultorio.ChegadaPeloProfissional, dono 20/11/2026): o paciente de hoje que ainda não chegou ganha
        /// a chegada pelo Chamar/Atender do médico, pago ou não (a cobrança é da recepção). Nulo: seguiu (chegou agora ou já tinha chegado).
        /// </summary>
        private async Task<ResultadoDaAcao?> ChegadaPeloProfissionalAsync(Guid agendamentoId, CancellationToken ct)
        {
            var minha = await MinhaAsync(ct);
            if (minha?.Dias.FirstOrDefault(d => d.Data == minha.Hoje)?.Agendamentos.FirstOrDefault(x => x.AgendamentoId == agendamentoId) is not { Aberto: true } a)
            {
                return null;
            }

            var chegada = await AgendaDaRecepcao.RegistrarChegadaAsync(agendamentoId, new ConferenciaDaChegada(null, null, null), ct);
            return chegada.Ok ? null : chegada;
        }

        private async Task<(Registro? Registro, ResultadoDaAcao? Recusa)> AbrirAsync(Guid agendamentoId, CancellationToken ct)
        {
            if (!Atende) return (null, ResultadoDaAcao.Recusado("Só o profissional de saúde ligado a este usuário atende."));
            var existente = banco.Atendimentos.Values.FirstOrDefault(r => r.AgendamentoId == agendamentoId);
            if (existente is not null) return (existente, null);
            if (await ChegadaPeloProfissionalAsync(agendamentoId, ct) is { } recusaDaChegada) return (null, recusaDaChegada);
            var fila = await FilaAsync(ct);
            if (fila.Linhas.FirstOrDefault(l => l.AgendamentoId == agendamentoId) is not { } l)
            {
                return (null, ResultadoDaAcao.Recusado("Este paciente não está na sua fila de hoje."));
            }

            var r = new Registro
            {
                Id = Guid.NewGuid(), AgendamentoId = agendamentoId, PacienteId = l.PacienteId, Paciente = l.Paciente, Idade = l.Idade,
                Profissional = fila.Profissional ?? "Profissional", Data = fila.Hoje, Tipo = l.Tipo, Particular = l.Particular, Convenio = l.Convenio,
                Situacao = SituacaoDoAtendimentoClinico.Aguardando,
            };
            banco.Atendimentos[r.Id] = r;
            Semear(l.PacienteId, l.Paciente, r.Profissional, fila.Hoje);
            return (r, null);
        }

        public async Task<ChamadaNaTela> ChamarAsync(Guid agendamentoId, CancellationToken ct = default)
        {
            var (r, recusa) = await AbrirAsync(agendamentoId, ct);
            if (r is null) return new ChamadaNaTela(recusa!, null);
            var chamada = await fila.ChamarAsync(agendamentoId, null, ct);
            if (!chamada.Ok) return new ChamadaNaTela(chamada, null);
            r.ChamadoEm = relogio.Agora;
            if (r.Situacao == SituacaoDoAtendimentoClinico.Aguardando) r.Situacao = SituacaoDoAtendimentoClinico.Chamado;
            var nome = r.Paciente.Split(' ');
            var painel = nome.Length > 1 ? $"{nome[0]} {nome[^1][0]}." : nome[0];
            return new ChamadaNaTela(ResultadoDaAcao.Feito(chamada.Mensagem, r.Id), new ChamadaDoConsultorio(r.Id, painel, "Consultório 1", 1));
        }

        public async Task<ResultadoDaAcao> IniciarAsync(Guid agendamentoId, CancellationToken ct = default)
        {
            var (r, recusa) = await AbrirAsync(agendamentoId, ct);
            if (r is null) return recusa!;
            if (r.Situacao is SituacaoDoAtendimentoClinico.Aguardando or SituacaoDoAtendimentoClinico.Chamado)
            {
                await AgendaDaRecepcao.IniciarAtendimentoAsync(agendamentoId, ct);
                r.Situacao = SituacaoDoAtendimentoClinico.EmAtendimento;
                r.IniciadoEm = relogio.Agora;
            }

            return ResultadoDaAcao.Feito("Atendimento iniciado", r.Id);
        }

        public async Task<AtendimentoNaTela?> AtendimentoAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            if (!await LeProntuarioAsync(ct) || !banco.Atendimentos.TryGetValue(atendimentoId, out var r)) return null;
            var e = r.Evolucao;
            return new AtendimentoNaTela(r.Id, r.AgendamentoId, r.PacienteId, r.Paciente, r.Idade, r.Profissional, r.Data, r.Tipo, r.Particular, r.Convenio,
                r.Situacao, r.ChamadoEm, r.IniciadoEm, r.FinalizadoEm, e.Queixa, e.Anamnese, e.Sinais ?? SinaisVitais.Nenhum, e.Texto, e.Cid, r.EvolucaoAlteradaEm,
                r.Adendos.ToList(), r.Prescricoes.ToList(), r.Atestados.ToList(), r.Exames.ToList(),
                banco.Anexos.Values.Where(a => a.Dados.AtendimentoId == r.Id).Select(a => a.Dados).ToList(), Atende && r.Situacao != SituacaoDoAtendimentoClinico.Finalizado,
                null, r.Achados.Values.Concat(r.AdendosDoExame).OrderBy(x => x.Ordem).ThenBy(x => x.Adendo).ThenBy(x => x.Em).ToList(),
                Atende && r.Situacao == SituacaoDoAtendimentoClinico.Finalizado,
                (await FichaAsync(r.PacienteId, ct))?.Dados.Sexo ?? CDML.Dominio.Recepcao.SexoDoPaciente.NaoInformado, null, r.PacienteErrado);
        }

        // v118 (A7) na prévia: as mesmas regras do serviço (só quem atende, só o finalizado, motivo, destino do mesmo dia).
        private IEnumerable<Registro> Destinos(Registro r) => banco.Atendimentos.Values
            .Where(x => x.Profissional == r.Profissional && x.Data == r.Data && x.Id != r.Id && x.PacienteId != r.PacienteId && !x.SemAtendimento && x.PacienteErrado is null)
            .OrderBy(x => x.ChamadoEm ?? x.IniciadoEm ?? x.FinalizadoEm).ThenBy(x => x.Id);

        private static TimeOnly HoraDe(Registro r) =>
            (r.ChamadoEm ?? r.IniciadoEm ?? r.FinalizadoEm) is { } em ? TimeOnly.FromDateTime(em.ToOffset(TimeSpan.FromHours(-3)).DateTime) : TimeOnly.MinValue;

        public Task<IReadOnlyList<DestinoDaCopia>> DestinosDaCopiaAsync(Guid atendimentoId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DestinoDaCopia>>(!Atende || !banco.Atendimentos.TryGetValue(atendimentoId, out var r) ? [] :
                Destinos(r).Select(x => new DestinoDaCopia(x.Id, x.Paciente, HoraDe(x), x.Situacao != SituacaoDoAtendimentoClinico.Finalizado)).ToList());

        public Task<ResultadoDaAcao> MarcarNoPacienteErradoAsync(Guid atendimentoId, string? motivo, Guid? copiarPara, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r) || !Atende) return Task.FromResult(ResultadoDaAcao.Recusado("Atendimento não encontrado."));
            if (r.Situacao != SituacaoDoAtendimentoClinico.Finalizado || r.PacienteErrado is not null)
                return Task.FromResult(ResultadoDaAcao.Recusado("Este registro não pode ser marcado: recarregue a tela."));
            if (string.IsNullOrWhiteSpace(motivo)) return Task.FromResult(Campo("Motivo", "Diga o motivo (por exemplo: escrito no prontuário do paciente anterior)."));
            Registro? destino = null;
            if (copiarPara is { } para && (destino = Destinos(r).FirstOrDefault(x => x.Id == para)) is null)
                return Task.FromResult(Campo("Destino", "Este atendimento não pode receber a cópia: escolha um da lista."));

            var e = r.Evolucao;
            var copia = $"Copiado do registro lançado por engano no prontuário de outro paciente:{(e.Queixa is { } q ? "\nQueixa: " + q : null)}{(e.Texto is { } t ? "\n\n" + t : null)}"
                + string.Concat(r.Adendos.Select(a => $"\n\nAdendo ({a.Autor}): {a.Texto}"));
            r.PacienteErrado = new MarcaDePacienteErrado(relogio.Agora, r.Profissional, motivo.Trim());
            r.Evolucao = new EvolucaoInformada(null, null, null, null, null);
            r.Adendos.Clear();
            r.Achados.Clear();
            r.AdendosDoExame.Clear();
            if (destino is not null)
            {
                if (destino.Situacao == SituacaoDoAtendimentoClinico.Finalizado)
                    destino.Adendos.Add(new AdendoNaTela(Guid.NewGuid(), copia, destino.Profissional, relogio.Agora));
                else
                    destino.Evolucao = destino.Evolucao with { Texto = string.IsNullOrWhiteSpace(destino.Evolucao.Texto) ? copia : destino.Evolucao.Texto + "\n\n" + copia };
            }

            return Task.FromResult(ResultadoDaAcao.Feito(destino is null ? "Registro retirado deste prontuário" : "Registro retirado deste prontuário e copiado para o paciente certo"));
        }

        private ResultadoDaAcao? Editavel(Guid id, out Registro? r)
        {
            if (!banco.Atendimentos.TryGetValue(id, out r)) return ResultadoDaAcao.Recusado("Atendimento não encontrado.");
            if (!Atende && !r.EmNome) return ResultadoDaAcao.Recusado("Só o profissional de saúde ligado a este usuário atende.");
            return r.Situacao == SituacaoDoAtendimentoClinico.Finalizado ? ResultadoDaAcao.Recusado("O atendimento já foi finalizado: a correção entra como adendo.") : null;
        }

        public Task<ResultadoDaAcao> SalvarEvolucaoAsync(Guid atendimentoId, EvolucaoInformada evolucao, CancellationToken ct = default)
        {
            if (Editavel(atendimentoId, out var r) is { } recusa) return Task.FromResult(recusa);
            r!.Evolucao = evolucao;
            r.EvolucaoAlteradaEm = relogio.Agora;
            return Task.FromResult(ResultadoDaAcao.Feito("Evolução salva"));
        }

        public async Task<FinalizacaoNaTela> FinalizarAsync(Guid atendimentoId, EvolucaoInformada? ultimaVersao, CancellationToken ct = default)
        {
            if (Editavel(atendimentoId, out var r) is { } recusa) return new FinalizacaoNaTela(recusa, null);
            var texto = (ultimaVersao ?? r!.Evolucao).Texto;
            if (string.IsNullOrWhiteSpace(texto))
            {
                return new FinalizacaoNaTela(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.",
                    new Dictionary<string, string> { ["Texto"] = "Escreva a evolução antes de finalizar." }), null);
            }

            lock (banco.Trava)
            {
                if (r!.Situacao == SituacaoDoAtendimentoClinico.Finalizado) return new FinalizacaoNaTela(ResultadoDaAcao.Recusado("O atendimento já foi finalizado."), null);
                if (ultimaVersao is not null) r.Evolucao = ultimaVersao;
                r.Situacao = SituacaoDoAtendimentoClinico.Finalizado;
                r.FinalizadoEm = relogio.Agora;
                r.EvolucaoAlteradaEm = relogio.Agora;
            }

            // B26: o "em atendimento" e o "atendido" chegam à recepção (a Recepção do dia e o Início acompanham o consultório).
            if (r.IniciadoEm is null) await AgendaDaRecepcao.IniciarAtendimentoAsync(r.AgendamentoId, ct);
            await AgendaDaRecepcao.MarcarAtendidoAsync(r.AgendamentoId, ct);
            // A frase diz a verdade: quem pagou ao marcar ou na chegada não tem nada a receber; sem valor inventado.
            var pago = (await agenda.MinhaAgendaAsync(relogio.Hoje, ct)).Dias.SelectMany(d => d.Agendamentos).FirstOrDefault(x => x.AgendamentoId == r.AgendamentoId)?.Pago == true;
            var primeiro = r.Paciente.Split(' ')[0];
            var cobranca = r.Particular
                ? r.Tipo == "Retorno"
                    ? new CobrancaDoAtendimento(true, 0m, "Retorno (sem cobrança)", "Retorno sem cobrança: o balcão só registra a saída.")
                    : pago
                        ? new CobrancaDoAtendimento(true, null, "Consulta particular", $"Consulta já paga ({primeiro}): nada a receber no balcão.")
                        : new CobrancaDoAtendimento(true, null, "Consulta particular", $"A receber no balcão ({primeiro}): a recepção cobra na saída.")
                : null;
            var final = new AtendimentoFinalizado(r.Id, r.FinalizadoEm!.Value, cobranca, r.Particular ? null : $"Guia de {r.Convenio} pendente para o faturamento.");
            return new FinalizacaoNaTela(ResultadoDaAcao.Feito(final.Frase, r.Id, cobranca?.ValorDaTabela), final);
        }

        /// <summary>Como o núcleo (AchadoPorRegiao): uma por região, todos os erros de uma vez, e finalizado só por adendo.</summary>
        public async Task<MapaDoPaciente?> MapaDoPacienteAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            if (!await LeProntuarioAsync(ct) || !banco.Atendimentos.TryGetValue(atendimentoId, out var r)) return null;
            var resultados = banco.ResultadosDe(r.PacienteId, relogio.Hoje);
            List<(Guid TipoId, ExameDaRegiao Exame)> copia;
            lock (resultados) copia = [.. resultados];
            var tipos = ExamesDoMapa.ToDictionary(t => t.Exame.Id);
            var series = copia.Where(x => x.Exame.Valor is not null && tipos[x.TipoId].Exame.Medida is not null).GroupBy(x => x.TipoId)
                .Select(g =>
                {
                    var t = tipos[g.Key];
                    return new SerieDaRegiao(t.Exame.Regiao, t.Exame.Nome, t.Exame.Medida!, t.Exame.Unidade, t.Referencia, t.Minima,
                        g.OrderBy(x => x.Exame.Data).Select(x => new PontoDaSerie(x.Exame.Data, x.Exame.Valor!.Value)).ToList());
                }).ToList();
            return new MapaDoPaciente(MapaDoPacienteMontado.Ultimos(copia.Select(x => x.Exame)), series, banco.EvolucoesDe(r.PacienteId, relogio.Agora),
                ExamesDoMapa.Select(t => t.Exame).ToList());
        }

        public Task<ResultadoDaAcao> RegistrarResultadoAsync(Guid atendimentoId, ResultadoInformado resultado, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r) || !Atende) return Task.FromResult(ResultadoDaAcao.Recusado("Atendimento não encontrado."));
            var tipo = ExamesDoMapa.FirstOrDefault(t => t.Exame.Id == resultado.TipoDeExameId);
            var erros = new Dictionary<string, string>();
            if (tipo.Exame is null) erros["Exame"] = "Escolha o exame.";
            if (resultado.RealizadoEm is not { } data) erros["RealizadoEm"] = "Diga a data do exame.";
            else if (data > relogio.Hoje) erros["RealizadoEm"] = "A data do exame não pode ser depois de hoje.";
            if (string.IsNullOrWhiteSpace(resultado.Resumo)) erros["Resumo"] = "Escreva a leitura do laudo (o resumo).";
            if (resultado.Valor is not null && tipo.Exame?.Medida is null) erros["Valor"] = "Este exame não tem medida em número no cadastro.";
            if (erros.Count > 0) return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", erros));
            var e = new ExameDaRegiao(Guid.NewGuid(), tipo.Exame!.Regiao, tipo.Exame.Nome, resultado.RealizadoEm!.Value,
                string.IsNullOrWhiteSpace(resultado.LaudadoPor) ? r.Profissional : resultado.LaudadoPor.Trim(), resultado.Resumo!.Trim(), resultado.Valor, tipo.Exame.Unidade, false);
            var lista = banco.ResultadosDe(r.PacienteId, relogio.Hoje);
            lock (lista) lista.Add((tipo.Exame.Id, e));
            return Task.FromResult(ResultadoDaAcao.Feito("Resultado lançado", e.Id));
        }

        public Task<ResultadoDaAcao> AvaliarRegiaoAsync(Guid atendimentoId, AvaliacaoDaRegiao avaliacao, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r) || !Atende) return Task.FromResult(ResultadoDaAcao.Recusado("Atendimento não encontrado."));
            if (RegioesDoCorpo.Achar(avaliacao.Regiao) is not { } regiao) return Task.FromResult(Campo("Regiao", "Escolha a região no mapa do corpo."));
            var erros = new Dictionary<string, string>();
            if (string.IsNullOrWhiteSpace(avaliacao.Achado)) erros["Achado"] = "Escreva o achado ou escolha uma frase pronta.";
            if (avaliacao.Estado is null) erros["Estado"] = AchadoPorRegiao.FraseSemEstado;
            if (avaliacao.Lado is not null && !regiao.TemLado) erros["Lado"] = $"{regiao.Nome}: sem lado para escolher.";
            if (erros.Count > 0) return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", erros));
            if (r.Situacao == SituacaoDoAtendimentoClinico.Finalizado)
            {
                // Depois de assinado: adendo ao exame, registro novo; o assinado fica como estava.
                var adendo = new AchadoPorRegiaoNaTela(Guid.NewGuid(), regiao.Chave, regiao.Nome, regiao.Ordem, avaliacao.Achado!.Trim(), regiao.TemLado ? avaliacao.Lado : null,
                    avaliacao.Estado!.Value, string.IsNullOrWhiteSpace(avaliacao.Conduta) ? null : avaliacao.Conduta.Trim(), r.Profissional, relogio.Agora, Adendo: true);
                lock (r.AdendosDoExame) r.AdendosDoExame.Add(adendo);
                return Task.FromResult(ResultadoDaAcao.Feito("Adendo ao exame gravado", adendo.Id));
            }

            var id = r.Achados.TryGetValue(regiao.Chave, out var antes) ? antes.Id : Guid.NewGuid();
            r.Achados[regiao.Chave] = new AchadoPorRegiaoNaTela(id, regiao.Chave, regiao.Nome, regiao.Ordem, avaliacao.Achado!.Trim(), regiao.TemLado ? avaliacao.Lado : null,
                avaliacao.Estado!.Value, string.IsNullOrWhiteSpace(avaliacao.Conduta) ? null : avaliacao.Conduta.Trim(), r.Profissional, relogio.Agora);
            return Task.FromResult(ResultadoDaAcao.Feito("Região avaliada", id));
        }

        public Task<ResultadoDaAcao> AdicionarAdendoAsync(Guid atendimentoId, string? texto, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r) || !Atende) return Task.FromResult(ResultadoDaAcao.Recusado("Atendimento não encontrado."));
            if (string.IsNullOrWhiteSpace(texto)) return Task.FromResult(Campo("Texto", "Escreva o adendo."));
            var a = new AdendoNaTela(Guid.NewGuid(), texto.Trim(), r.Profissional, relogio.Agora);
            r.Adendos.Add(a);
            return Task.FromResult(ResultadoDaAcao.Feito("Adendo gravado", a.Id));
        }

        public Task<ResultadoDaAcao> PrescreverAsync(Guid atendimentoId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia = false, CancellationToken ct = default)
        {
            if (Editavel(atendimentoId, out var r) is { } recusa) return Task.FromResult(recusa);
            var limpos = (itens ?? []).Select(i => i.Trim()).Where(i => i.Length > 0).ToList();
            if (limpos.Count == 0) return Task.FromResult(Campo("Itens", "Escreva ao menos um medicamento, com a dose."));
            try { CDML.Dominio.Consultorio.RegrasDaNotificacaoDeReceita.Conferir(limpos); }
            catch (CDML.Dominio.Financeiro.RegraVioladaException e) { return Task.FromResult(Campo("Itens", e.Message)); }
            var p = new PrescricaoNaTela(Guid.NewGuid(), limpos, string.IsNullOrWhiteSpace(orientacoes) ? null : orientacoes.Trim(), r!.Profissional, relogio.Agora, recepcao.ConselhoNaPrevia(sp, r.Profissional) ?? ConselhoDaPrevia);
            r.Prescricoes.Add(p);
            return Task.FromResult(ResultadoDaAcao.Feito("Receita pronta para imprimir", p.Id));
        }

        public Task<IReadOnlyList<ModeloDePrescricaoNaTela>> ModelosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ModeloDePrescricaoNaTela>>(banco.Modelos.Values.OrderBy(m => m.Nome, StringComparer.Create(new("pt-BR"), true)).ToList());

        public Task<ResultadoDaAcao> SalvarModeloAsync(Guid? modeloId, ModeloInformado modelo, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(modelo.Nome)) return Task.FromResult(Campo("Nome", "Dê um nome ao modelo."));
            if (modelo.Itens is not { Count: > 0 }) return Task.FromResult(Campo("Itens", "O modelo precisa de ao menos um medicamento."));
            var m = new ModeloDePrescricaoNaTela(modeloId ?? Guid.NewGuid(), modelo.Nome.Trim(), modelo.Itens, modelo.Orientacoes);
            banco.Modelos[m.Id] = m;
            return Task.FromResult(ResultadoDaAcao.Feito($"Modelo \"{m.Nome}\" salvo", m.Id));
        }

        public Task<AtestadoEmitido> EmitirAtestadoAsync(Guid atendimentoId, AtestadoInformado atestado, CancellationToken ct = default)
        {
            if (Editavel(atendimentoId, out var r) is { } recusa) return Task.FromResult(new AtestadoEmitido(recusa, null));
            if (atestado.Dias is < 1 or > 90) return Task.FromResult(new AtestadoEmitido(Campo("Dias", "De 1 a 90 dias."), null));
            var a = new AtestadoNaTela(Guid.NewGuid(), $"AT-{r!.Atestados.Count + 1:000}{Math.Abs(r.Id.GetHashCode() % 1000):000}", r.Paciente, r.Data, atestado.Dias,
                atestado.CidAutorizadoPeloPaciente ? atestado.Cid : null, atestado.Observacao, r.Profissional, recepcao.ConselhoNaPrevia(sp, r.Profissional) ?? ConselhoDaPrevia, Clinica, relogio.Agora);
            r.Atestados.Add(a);
            return Task.FromResult(new AtestadoEmitido(ResultadoDaAcao.Feito("Atestado pronto para imprimir", a.Id), a));
        }

        public async Task<DeclaracaoNaTela> EmitirDeclaracaoAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r)) return new DeclaracaoNaTela(ResultadoDaAcao.Recusado("Atendimento não encontrado."), null);
            if (!Atende) return new DeclaracaoNaTela(ResultadoDaAcao.Recusado("Só o profissional de saúde ligado a este usuário emite pelo consultório."), null);
            // Como o núcleo (ServicoDoConsultorio.EmitirDeclaracaoAsync): a permissão é a de atender, não a da recepção; a regra é a
            // mesma (quem veio, da chegada à saída, sem dado clínico). Ainda na sala: a saída é agora.
            var minha = await agenda.MinhaAgendaAsync(relogio.Hoje, ct);
            var a = minha.Dias.SelectMany(d => d.Agendamentos).FirstOrDefault(x => x.AgendamentoId == r.AgendamentoId);
            var chegou = a?.ChegouEm ?? r.ChamadoEm ?? r.IniciadoEm ?? relogio.Agora;
            var saiu = a?.SaiuEm ?? a?.AtendidoEm ?? r.FinalizadoEm; // sem saída nem atendido: "a partir das" (D6)
            // O nascimento é opcional na declaração; a ficha da recepção pede a permissão dela, que o profissional não tem.
            DateOnly? nascimento = null;
            try { nascimento = (await pacientes.ObterAsync(r.PacienteId, ct))?.Dados.DataDeNascimento; }
            catch (UnauthorizedAccessException) { }
            var hora = (DateTimeOffset q) => TimeOnly.FromDateTime(q.ToOffset(TimeSpan.FromHours(-3)).DateTime);
            var d = new DeclaracaoDeComparecimento($"DC-{Math.Abs(r.Id.GetHashCode()) % 100000:00000}", r.Paciente, nascimento, r.Data,
                hora(chegou), saiu is { } s ? hora(s) : null, Clinica, null, null, null, usuario.Nome, relogio.Agora);
            return new DeclaracaoNaTela(ResultadoDaAcao.Feito("Declaração pronta para imprimir"), d);
        }

        public Task<ResultadoDaAcao> PedirExameAsync(Guid atendimentoId, PedidoDeExameInformado pedido, CancellationToken ct = default)
        {
            if (Editavel(atendimentoId, out var r) is { } recusa) return Task.FromResult(recusa);
            if (string.IsNullOrWhiteSpace(pedido.Exame)) return Task.FromResult(Campo("Exame", "Diga qual exame."));
            var p = new PedidoDeExameNaTela(Guid.NewGuid(), pedido.Exame.Trim(), string.IsNullOrWhiteSpace(pedido.Indicacao) ? null : pedido.Indicacao.Trim(), r!.Profissional, relogio.Agora, recepcao.ConselhoNaPrevia(sp, r.Profissional) ?? ConselhoDaPrevia);
            r.Exames.Add(p);
            return Task.FromResult(ResultadoDaAcao.Feito("Exame pedido: a recepção encaminha", p.Id));
        }

        private async Task<(Registro? Registro, ResultadoDaAcao? Recusa)> SemAtendimentoAsync(Guid pacienteId, CancellationToken ct)
        {
            if (!Atende) return (null, ResultadoDaAcao.Recusado("Só o profissional de saúde ligado a este usuário emite documento."));
            if (recepcao.NomeDoPaciente(sp, pacienteId) is not { } nome) return (null, Campo("Paciente", "Escolha o paciente: busque pelo nome ou cadastre na hora."));
            var minha = await MinhaAsync(ct);
            var registro = banco.AbrirSemAtendimento(pacienteId, nome, minha?.Profissional ?? "Dra. Lívia Moraes", relogio.Hoje);
            registro.Idade = await recepcao.IdadeNaPreviaAsync(sp, pacienteId, ct);
            return (registro, null);
        }

        public async Task<ResultadoDaAcao> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia,
            Guid? assinanteId, CancellationToken ct = default)
        {
            if (assinanteId is null) return await PrescreverSemAtendimentoAsync(pacienteId, itens, orientacoes, confirmouAlergia, ct);
            var (r, recusa) = await SemAtendimentoAsync(pacienteId, assinanteId, ct);
            if (recusa is not null) return recusa;
            var feito = await PrescreverAsync(r!.Id, itens, orientacoes, confirmouAlergia, ct);
            banco.FecharSemAtendimento(r, feito.Ok ? feito.Id : null, relogio.Agora);
            if (feito.Ok && r.EmNome && feito.Id is { } id) recepcao.RegistrarEmNomeNaPrevia(sp, TipoNaCentral.Receita, id, pacienteId, "Receita", assinanteId.Value, usuario.Nome);
            return feito;
        }

        public async Task<AtestadoEmitido> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, Guid? assinanteId, CancellationToken ct = default)
        {
            if (assinanteId is null) return await EmitirAtestadoSemAtendimentoAsync(pacienteId, atestado, ct);
            var (r, recusa) = await SemAtendimentoAsync(pacienteId, assinanteId, ct);
            if (recusa is not null) return new AtestadoEmitido(recusa, null);
            var feito = await EmitirAtestadoAsync(r!.Id, atestado, ct);
            banco.FecharSemAtendimento(r, feito.Atestado?.Id, relogio.Agora);
            if (r.EmNome && feito.Atestado is { } a) recepcao.RegistrarEmNomeNaPrevia(sp, TipoNaCentral.Atestado, a.Id, pacienteId, "Atestado médico", assinanteId.Value, usuario.Nome);
            return feito;
        }

        public async Task<ResultadoDaAcao> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, Guid? assinanteId, CancellationToken ct = default)
        {
            if (assinanteId is null) return await PedirExameSemAtendimentoAsync(pacienteId, pedido, ct);
            var (r, recusa) = await SemAtendimentoAsync(pacienteId, assinanteId, ct);
            if (recusa is not null) return recusa;
            var feito = await PedirExameAsync(r!.Id, pedido, ct);
            banco.FecharSemAtendimento(r, feito.Ok ? feito.Id : null, relogio.Agora);
            if (feito.Ok && r.EmNome && feito.Id is { } id) recepcao.RegistrarEmNomeNaPrevia(sp, TipoNaCentral.PedidoDeExame, id, pacienteId, $"Pedido de exame: {pedido.Exame}", assinanteId.Value, usuario.Nome);
            return feito.Ok ? ResultadoDaAcao.Feito("Pedido de exame pronto para imprimir", feito.Id) : feito;
        }

        /// <summary>
        /// Com quem assina escolhido: o profissional (Dra. Lívia) só emite por si; o Master, com a permissão, em nome de um profissional
        /// ativo com conselho. A folha sai com o nome do assinante.
        /// </summary>
        private async Task<(Registro? Registro, ResultadoDaAcao? Recusa)> SemAtendimentoAsync(Guid pacienteId, Guid? assinanteId, CancellationToken ct)
        {
            if (Atende || assinanteId is null) return await SemAtendimentoAsync(pacienteId, ct);
            if (!usuario.Pode(PermissoesDoConsultorio.EmitirEmNome) || !usuario.Pode(PermissoesDoConsultorio.Atender))
                return (null, ResultadoDaAcao.Recusado("Emitir em nome de um profissional é do Master (ou de quem ele autorizar)."));
            if (recepcao.AssinanteDaPrevia(sp, assinanteId.Value) is not { } assinante) return (null, Campo("Assinante", "Escolha quem assina: um profissional ativo e com registro no conselho."));
            if (recepcao.NomeDoPaciente(sp, pacienteId) is not { } nome) return (null, Campo("Paciente", "Escolha o paciente: busque pelo nome ou cadastre na hora."));
            var registro = banco.AbrirSemAtendimento(pacienteId, nome, assinante, relogio.Hoje, emNome: true);
            registro.Idade = await recepcao.IdadeNaPreviaAsync(sp, pacienteId, ct);
            return (registro, null);
        }

        public async Task<ResultadoDaAcao> PrescreverSemAtendimentoAsync(Guid pacienteId, IReadOnlyList<string>? itens, string? orientacoes, bool confirmouAlergia = false, CancellationToken ct = default)
        {
            var (r, recusa) = await SemAtendimentoAsync(pacienteId, ct);
            if (recusa is not null) return recusa;
            var feito = await PrescreverAsync(r!.Id, itens, orientacoes, confirmouAlergia, ct);
            banco.FecharSemAtendimento(r, feito.Ok ? feito.Id : null, relogio.Agora);
            return feito;
        }

        public async Task<AtestadoEmitido> EmitirAtestadoSemAtendimentoAsync(Guid pacienteId, AtestadoInformado atestado, CancellationToken ct = default)
        {
            var (r, recusa) = await SemAtendimentoAsync(pacienteId, ct);
            if (recusa is not null) return new AtestadoEmitido(recusa, null);
            var feito = await EmitirAtestadoAsync(r!.Id, atestado, ct);
            banco.FecharSemAtendimento(r, feito.Atestado?.Id, relogio.Agora);
            return feito;
        }

        public async Task<ResultadoDaAcao> PedirExameSemAtendimentoAsync(Guid pacienteId, PedidoDeExameInformado pedido, CancellationToken ct = default)
        {
            var (r, recusa) = await SemAtendimentoAsync(pacienteId, ct);
            if (recusa is not null) return recusa;
            var feito = await PedirExameAsync(r!.Id, pedido, ct);
            banco.FecharSemAtendimento(r, feito.Ok ? feito.Id : null, relogio.Agora);
            return feito.Ok ? ResultadoDaAcao.Feito("Pedido de exame pronto para imprimir", feito.Id) : feito;
        }

        public async Task<AtendimentoNaTela?> FolhaSemAtendimentoAsync(string documento, Guid documentoId, CancellationToken ct = default) =>
            banco.DocumentosSemAtendimento.TryGetValue(documentoId, out var registro) ? await AtendimentoAsync(registro, ct) : null;

        /// <summary>O registro importado fictício da prévia (um paciente só); os demais não têm base importada.</summary>
        public Task<DocumentoImportadoNaTela?> DocumentoImportadoAsync(Guid documentoId, CancellationToken ct = default) => Task.FromResult(banco.Importado(documentoId));

        public async Task<ResultadoDaAcao> AnexarAsync(AnexoInformado anexo, Stream conteudo, CancellationToken ct = default)
        {
            if (!usuario.Pode(PermissoesDoConsultorio.Anexar)) return ResultadoDaAcao.Recusado("Você não pode anexar arquivos.");
            using var memoria = new MemoryStream();
            await conteudo.CopyToAsync(memoria, ct);
            if (memoria.Length == 0) return Campo("Arquivo", "O arquivo está vazio.");
            if (ArquivoAceito.Recusa(anexo.NomeOriginal, memoria.ToArray().AsSpan(0, (int)Math.Min(memoria.Length, ArquivoAceito.BytesDoInicio))) is { } recusa) return Campo("Arquivo", recusa);
            var dados = new AnexoNaTela(Guid.NewGuid(), anexo.Tipo, string.IsNullOrWhiteSpace(anexo.Descricao) ? anexo.NomeOriginal : anexo.Descricao.Trim(), anexo.DataDoDocumento,
                anexo.NomeOriginal, anexo.TipoDeConteudo, memoria.Length, usuario.Nome, relogio.Agora, anexo.AtendimentoId);
            banco.Anexos[dados.Id] = new Anexo(dados, anexo.PacienteId, memoria.ToArray(), anexo.AgendamentoId);
            return ResultadoDaAcao.Feito("Arquivo guardado na ficha", dados.Id);
        }

        public async Task<HistoricoDoPaciente?> HistoricoAsync(Guid pacienteId, CancellationToken ct = default)
        {
            var nome = await NomeAsync(pacienteId, ct);
            if (nome is null) return null;
            var minha = await MinhaAsync(ct);
            Semear(pacienteId, nome, minha?.Profissional ?? "Dra. Lívia Moraes", relogio.Hoje);
            var prontuario = await LeProntuarioAsync(ct);
            var itens = new List<ItemDoHistorico>();
            foreach (var r in banco.Atendimentos.Values.Where(r => r.PacienteId == pacienteId))
            {
                var quando = r.IniciadoEm ?? r.ChamadoEm ?? new DateTimeOffset(r.Data.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
                // Documento sem atendimento: não é consulta (não entra como atendimento) e o papel vai sem atendimento, como no motor.
                Guid? doAtendimento = r.SemAtendimento ? null : r.Id;
                if (!r.SemAtendimento)
                {
                    // Como no motor (ConsultasDoConsultorio): o item do atendimento leva o id do agendamento, quando veio da agenda.
                    itens.Add(new ItemDoHistorico(TipoNoHistorico.Atendimento, r.AgendamentoId == Guid.Empty ? r.Id : r.AgendamentoId, r.Id, quando, $"{r.Tipo} com {r.Profissional}",
                        prontuario ? r.Evolucao.Queixa : null, r.Profissional, r.Situacao != SituacaoDoAtendimentoClinico.Finalizado));
                }

                if (!prontuario) continue;
                if (r.Evolucao.Texto is { } t && r.Situacao == SituacaoDoAtendimentoClinico.Finalizado)
                {
                    itens.Add(new ItemDoHistorico(TipoNoHistorico.Evolucao, r.Id, r.Id, r.EvolucaoAlteradaEm ?? quando, "Evolução", t, r.Profissional));
                }

                itens.AddRange(r.Adendos.Select(a => new ItemDoHistorico(TipoNoHistorico.Adendo, a.Id, r.Id, a.Em, "Adendo", a.Texto, a.Autor)));
                itens.AddRange(r.Prescricoes.Select(p => new ItemDoHistorico(TipoNoHistorico.Prescricao, p.Id, doAtendimento, p.EmitidaEm,
                    p.Itens.Count == 1 ? "Prescrição (1 item)" : $"Prescrição ({p.Itens.Count} itens)", string.Join(" · ", p.Itens), p.Profissional)));
                itens.AddRange(r.Atestados.Select(a => new ItemDoHistorico(TipoNoHistorico.Atestado, a.Id, doAtendimento, a.EmitidoEm,
                    a.Dias == 1 ? "Atestado de 1 dia" : $"Atestado de {a.Dias} dias", a.Observacao, a.Profissional)));
                itens.AddRange(r.Exames.Select(e => new ItemDoHistorico(TipoNoHistorico.PedidoDeExame, e.Id, doAtendimento, e.PedidoEm, $"Exame: {e.Exame}", e.Indicacao, e.Profissional)));
                // Linha do tempo (22/11/2026): as avaliações do mapa do corpo, como no motor.
                itens.AddRange(r.Achados.Values.Select(a => new ItemDoHistorico(TipoNoHistorico.AvaliacaoNoMapa, a.Id, r.Id, a.Em, $"Mapa do corpo: {a.Nome}", a.Achado, a.Autor)));
            }

            // As faltas da agenda da prévia (administrativas, como no motor).
            itens.AddRange(recepcao.FaltasDoPaciente(sp, pacienteId));

            if (prontuario)
            {
                itens.AddRange(banco.ItensDosDocumentos(pacienteId));
                itens.AddRange(banco.Anexos.Values.Where(a => a.PacienteId == pacienteId)
                    .Select(a => new ItemDoHistorico(TipoNoHistorico.Anexo, a.Dados.Id, a.Dados.AtendimentoId, a.Dados.EnviadoEm, a.Dados.Descricao, RotulosDoConsultorio.Rotulo(a.Dados.Tipo), a.Dados.EnviadoPor)));
            }

            var ultima = banco.Atendimentos.Values.Where(r => r.PacienteId == pacienteId && r.Situacao == SituacaoDoAtendimentoClinico.Finalizado).MaxBy(r => r.Data);
            var resumo = prontuario
                ? new ResumoClinico(ultima?.Data, ultima?.Profissional,
                    banco.Resumos.TryGetValue(pacienteId, out var rs) ? rs.Alergias : recepcao.CadastradoNaDemonstracao(pacienteId) ? null : "Dipirona (urticária)",
                    banco.Resumos.TryGetValue(pacienteId, out var rm) ? rm.MedicamentosEmUso : recepcao.CadastradoNaDemonstracao(pacienteId) ? null : "Losartana 50 mg, 1 vez ao dia",
                    relogio.Agora.AddDays(-30), minha?.Profissional)
                : null;
            return new HistoricoDoPaciente(pacienteId, nome, prontuario, resumo, itens.OrderByDescending(i => i.Em).ToList());
        }

        public async Task<IReadOnlyList<AnexoNaTela>> AnexosAsync(Guid pacienteId, CancellationToken ct = default)
        {
            if (await NomeAsync(pacienteId, ct) is { } nomeDoPaciente)
            {
                var minha = await MinhaAsync(ct);
                Semear(pacienteId, nomeDoPaciente, minha?.Profissional ?? "Dra. Lívia Moraes", relogio.Hoje);
            }

            // Como o motor (Chefe, 02/12): quem só vê as evoluções, sem o prontuário, vê só os exames trazidos.
            var soTrazidos = !usuario.Pode(PermissoesDoConsultorio.VerProntuario) && usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes);
            return banco.Anexos.Values.Where(a => a.PacienteId == pacienteId && !banco.Apagados.ContainsKey(a.Dados.Id) && (!soTrazidos || a.AgendamentoId is not null))
                .Select(a => a.Dados).OrderByDescending(a => a.EnviadoEm).ToList();
        }

        public async Task<ArquivoDoAnexo?> AbrirAnexoAsync(Guid anexoId, CancellationToken ct = default) =>
            banco.Anexos.TryGetValue(anexoId, out var a) && !banco.Apagados.ContainsKey(anexoId)
            && (await LeProntuarioAsync(ct) || usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes) && a.AgendamentoId is not null)
                ? new ArquivoDoAnexo(new MemoryStream(a.Bytes, false), a.Dados.NomeOriginal, a.Dados.TipoDeConteudo)
                : null;

        public async Task<bool> LeProntuarioAsync(CancellationToken ct = default) =>
            usuario.Pode(PermissoesDoConsultorio.VerProntuario) && (await agenda.MinhaAgendaAsync(relogio.Hoje, ct)).Ligado;

        public Task<ResultadoDaAcao> SalvarResumoClinicoAsync(Guid pacienteId, ResumoClinicoInformado resumo, CancellationToken ct = default)
        {
            if (!Atende) return Task.FromResult(ResultadoDaAcao.Recusado("Só o profissional de saúde altera o resumo clínico."));
            banco.Resumos[pacienteId] = resumo;
            return Task.FromResult(ResultadoDaAcao.Feito("Resumo clínico salvo"));
        }

        private static ResultadoDaAcao Campo(string campo, string frase) =>
            ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = frase });
    }
}
