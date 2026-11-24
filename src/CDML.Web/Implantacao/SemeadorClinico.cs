using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Implantacao;

/// <summary>
/// Quem age no semeador clínico: o semeador (marca na agenda) ou, no consultório, o usuário ligado ao profissional do horário,
/// para o ato clínico ser dele (o serviço do consultório só deixa o profissional atender os próprios pacientes).
/// </summary>
public sealed class UsuarioTrocavel : IUsuarioAtual
{
    public Guid? Id { get; private set; } = UsuarioDoSemeador.IdFixo;

    public string Nome { get; private set; } = "Semeador fictício";

    public bool Pode(string permissao) => true;

    public void Ser(Guid? id, string nome)
    {
        Id = id;
        Nome = nome;
    }

    public void SerOSemeador() => Ser(UsuarioDoSemeador.IdFixo, "Semeador fictício");
}

/// <summary>O que o semeador clínico criou.</summary>
public sealed class ResumoDoSemeadorClinico
{
    public int Atendimentos { get; set; }
    public int Receitas { get; set; }
    public int Atestados { get; set; }
    public int PedidosDeExame { get; set; }
    public int Profissionais { get; set; }
    public List<string> Recusas { get; } = [];

    /// <summary>Profissionais sem usuário ligado: não atendem pelo serviço do consultório, ficam sem histórico.</summary>
    public List<string> SemUsuario { get; } = [];

    public override string ToString() =>
        $"atendimentos finalizados {Atendimentos} (profissionais {Profissionais}) · receitas {Receitas} · atestados {Atestados} · pedidos de exame {PedidosDeExame} · " +
        $"passos recusados pelas regras {Recusas.Count}" + (SemUsuario.Count == 0 ? string.Empty : $" · sem usuário ligado (sem histórico): {string.Join(", ", SemUsuario)}");
}

/// <summary>
/// O histórico clínico fictício (pedido do Servidor e do Chefe para o teste de uso de 24/11/2026): numa base já semeada, cria
/// consultas PASSADAS de pacientes de convênio (sem conta a receber; o particular abriria conta prevista no passado) e as atende
/// pelo serviço do consultório de verdade, como o profissional do horário, com o relógio andando no dia: chegada pelo profissional,
/// evolução curta (queixa, exame, conduta e um CID comum), parte com receita, atestado e pedido de exame, e finalizar. Nada sai
/// para fora (e-mail desligado; WhatsApp só sai com consentimento e para o futuro). Roda uma vez por base (a marca na observação do
/// horário), salvo --forcar. Só dados fictícios.
/// </summary>
public sealed class SemeadorClinico(IServiceProvider servicos, RelogioDoSemeador relogio, UsuarioTrocavel usuario, TextWriter log)
{
    public const string Marca = "Consulta fictícia com prontuário (semeador clínico)";
    public const int DiasParaTras = 12;

    private static readonly (string Queixa, string Exame, string Conduta, string Cid, string Item, string Exame2)[] Casos =
    [
        ("Dor de garganta e coriza há 3 dias, sem febre.", "Orofaringe hiperemiada, sem placas. Ausculta pulmonar limpa.", "Sintomáticos, hidratação e retorno se febre.",
            "J06.9", "Paracetamol 750 mg — 1 comprimido de 8/8 h se dor ou febre, por 3 dias", "Hemograma completo"),
        ("Controle de pressão; sem queixas novas.", "PA controlada. Bom estado geral.", "Mantém losartana; dieta com pouco sal; retorno em 3 meses.",
            "I10", "Losartana 50 mg — 1 comprimido ao dia, uso contínuo", "Creatinina e potássio"),
        ("Dor lombar após esforço, sem irradiação.", "Dor à palpação paravertebral lombar. Lasègue negativo.", "Analgésico, calor local e alongamento.",
            "M54.5", "Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 5 dias", "Urina tipo 1"),
        ("Azia e queimação após as refeições.", "Abdome flácido, dor leve em epigástrio.", "Orientação alimentar e inibidor de bomba por 4 semanas.",
            "K21.9", "Omeprazol 20 mg — 1 cápsula em jejum, por 28 dias", "Endoscopia digestiva alta"),
        ("Cefaleia frontal há 2 dias, piora no fim do dia.", "Sem sinais neurológicos focais. PA normal.", "Analgésico, hidratação e diário da dor.",
            "R51", "Paracetamol 500 mg — 2 comprimidos de 6/6 h se dor", "Glicemia de jejum"),
    ];

    private readonly ResumoDoSemeadorClinico _resumo = new();

    private T S<T>()
        where T : notnull => servicos.GetRequiredService<T>();

    public static async Task<bool> JaSemeadoAsync(IDadosDoFinanceiro dados, CancellationToken ct = default) =>
        await dados.ExisteAsync(dados.Ler<Agendamento>().Where(a => a.Observacao == Marca), ct).ConfigureAwait(false);

    private bool Ok(Resultado r, string passo)
    {
        if (r.Sucesso) return true;
        var frase = $"{passo}: {r.Mensagem}";
        _resumo.Recusas.Add(frase);
        log.WriteLine("  recusado pela regra · " + frase);
        return false;
    }

    public async Task<ResumoDoSemeadorClinico> SemearAsync(CancellationToken ct = default)
    {
        var agoraReal = relogio.Agora;
        var hoje = relogio.Hoje;
        var dados = S<IDadosDoFinanceiro>();
        dados.Adicionar(RegistroDeAuditoria.Novo("semeador.clinico", "Semeador", null, "Início do semeador clínico (histórico fictício)", null,
            new Autor(UsuarioDoSemeador.IdFixo, "Semeador fictício"), agoraReal));
        await dados.SalvarAsync(ct).ConfigureAwait(false);

        // Os profissionais com agenda e cadastro completo, e os pacientes de convênio (carteirinha ativa).
        var agendas = await dados.ListarAsync(
            from a in dados.Ler<AgendaDoProfissional>()
            join p in dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo) on a.Id equals p.Id
            select new { a.Id, p.Nome, a.UsuarioId }, ct).ConfigureAwait(false);
        var carteirinhas = await dados.ListarAsync(
            from c in dados.Ler<CarteirinhaDoPaciente>().Where(c => c.Ativa)
            join cv in dados.Ler<ConvenioDeFaturamento>().Where(cv => cv.Situacao == SituacaoDoConvenio.Ativo) on c.ConvenioId equals cv.Id
            join pc in dados.Ler<Contraparte>().Where(x => x.Tipo == TipoDeContraparte.Paciente && x.Ativa) on c.PacienteId equals pc.Id
            select new { c.PacienteId, c.ConvenioId }, ct).ConfigureAwait(false);
        var pacientes = carteirinhas.GroupBy(c => c.PacienteId).Select(g => g.First()).Take(20).ToList();
        if (agendas.Count == 0 || pacientes.Count == 0)
        {
            log.WriteLine("Sem profissional com agenda ou sem paciente de convênio: rode antes o semear-ficticio.");
            return _resumo;
        }

        var dias = Enumerable.Range(1, DiasParaTras * 2).Select(i => hoje.AddDays(-i)).Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Take(DiasParaTras).OrderBy(d => d).ToList();
        var k = 0;
        // Só o profissional com usuário ligado atende (o serviço do consultório exige; criar acesso não é do semeador). Os outros
        // ficam no resumo: ligue o usuário em Agenda › Grade (Master) e rode de novo com --forcar.
        foreach (var ag in agendas.Where(a => a.UsuarioId is null)) _resumo.SemUsuario.Add(ag.Nome);
        foreach (var ag in agendas.Where(a => a.UsuarioId is not null).Take(6))
        {
            var feitosAntes = _resumo.Atendimentos;
            try
            {
                foreach (var dia in dias)
                {
                    var (pacienteId, convenioId) = (pacientes[k % pacientes.Count].PacienteId, pacientes[k % pacientes.Count].ConvenioId);
                    await AtenderAsync(ag.Id, ag.UsuarioId!.Value, ag.Nome, pacienteId, convenioId, dia, new TimeOnly(9 + (k % 7), 0), k, ct).ConfigureAwait(false);
                    k++;
                }
            }
            finally
            {
                usuario.SerOSemeador();
            }

            if (_resumo.Atendimentos > feitosAntes) _resumo.Profissionais++;
        }

        relogio.Voltar(agoraReal);
        usuario.SerOSemeador();
        dados.Adicionar(RegistroDeAuditoria.Novo("semeador.clinico", "Semeador", null, "Fim do semeador clínico: " + _resumo, null,
            new Autor(UsuarioDoSemeador.IdFixo, "Semeador fictício"), agoraReal));
        await dados.SalvarAsync(ct).ConfigureAwait(false);
        return _resumo;
    }

    private async Task AtenderAsync(Guid profissionalId, Guid usuarioDoProfissional, string nomeDoProfissional, Guid pacienteId, Guid convenioId, DateOnly dia,
        TimeOnly hora, int k, CancellationToken ct)
    {
        // A recepção marca (encaixe: não disputa a grade nem os horários já semeados), de manhã cedo no próprio dia.
        usuario.SerOSemeador();
        relogio.Em(dia, 7);
        var pedido = new DadosDoAgendamento(pacienteId, profissionalId, dia, hora, TipoDeAgendamento.Consulta, convenioId, Encaixe: true, Observacao: Marca);
        var marcado = await S<IServicoDaAgenda>().MarcarAsync(pedido, ct).ConfigureAwait(false);
        if (!marcado.Sucesso && (marcado.Mensagem ?? string.Empty).Contains("consulta a cada", StringComparison.Ordinal))
        {
            // O convênio permite uma consulta a cada N dias e o paciente já teve uma: a volta entra como retorno, como a recepção faria.
            marcado = await S<IServicoDaAgenda>().MarcarAsync(pedido with { Tipo = TipoDeAgendamento.Retorno }, ct).ConfigureAwait(false);
        }

        if (!Ok(marcado, $"marcar {dia:dd/MM} {hora:HH\\:mm}")) return;
        var agendamentoId = marcado.Valor!.AgendamentoId;

        // O profissional atende: o Atender registra a chegada, abre o atendimento e finaliza como ele.
        usuario.Ser(usuarioDoProfissional, nomeDoProfissional);
        relogio.Em(dia, hora.Hour, hora.Minute + 5);
        var consultorio = S<IServicoDoConsultorio>();
        var iniciado = await consultorio.IniciarAsync(agendamentoId, ct).ConfigureAwait(false);
        if (!Ok(iniciado, $"atender {dia:dd/MM}")) return;
        var at = iniciado.Valor;
        var caso = Casos[k % Casos.Length];
        var sinais = new SinaisVitais(PressaoSistolica: 110 + (k % 5) * 5, PressaoDiastolica: 70 + (k % 3) * 5, FrequenciaCardiaca: 68 + (k % 10));
        var texto = $"Exame físico: {caso.Exame}\nConduta: {caso.Conduta}";
        if (!Ok(await consultorio.SalvarEvolucaoAsync(at, new EvolucaoInformada(caso.Queixa, null, sinais, texto, caso.Cid), ct).ConfigureAwait(false), "evolução")) return;

        relogio.Em(dia, hora.Hour, hora.Minute + 15);
        if (k % 2 == 0 && Ok(await consultorio.PrescreverAsync(at, [caso.Item], "Retornar se piorar.", confirmouAlergia: true, ct).ConfigureAwait(false), "receita")) _resumo.Receitas++;
        if (k % 3 == 0 && Ok(await consultorio.EmitirAtestadoAsync(at, new AtestadoInformado(1, null, false, null), ct).ConfigureAwait(false), "atestado")) _resumo.Atestados++;
        if (k % 4 == 1 && Ok(await consultorio.PedirExameAsync(at, new PedidoDeExameInformado(null, caso.Exame2, "Investigação (fictícia)"), ct).ConfigureAwait(false), "pedido de exame"))
        {
            _resumo.PedidosDeExame++;
        }

        relogio.Em(dia, hora.Hour, hora.Minute + 25);
        if (Ok(await consultorio.FinalizarAsync(at, null, ct).ConfigureAwait(false), "finalizar")) _resumo.Atendimentos++;
        usuario.SerOSemeador();
    }
}
