using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.Relacionamento;

/// <summary>Um aniversariante: quem, em que dia, quantos anos faz e o link wa.me com o parabéns pronto (nulo sem celular).</summary>
/// <param name="LinkParaParabenizar">Abre o WhatsApp de quem está no balcão com o texto pronto. Nada é enviado pelo sistema.</param>
public sealed record Aniversariante(Guid PacienteId, string Nome, DateOnly Dia, int Anos, string? Telefone, string? LinkParaParabenizar);

/// <summary>Os aniversariantes de hoje e dos próximos 6 dias (a semana a partir de amanhã), do mais próximo ao mais distante.</summary>
public sealed record AniversariantesDaSemana(DateOnly Hoje, IReadOnlyList<Aniversariante> DeHoje, IReadOnlyList<Aniversariante> DaSemana);

/// <summary>
/// O comprovante de agendamento que o paciente leva ou recebe: data, hora, profissional e o endereço da clínica (da
/// configuração, nunca do código). Sem convênio, valor nem motivo da consulta.
/// </summary>
/// <param name="LinkParaCompartilhar">wa.me com o texto do comprovante: para o celular do paciente, se houver; sem número, o
/// WhatsApp abre para a pessoa escolher o contato. Nada é enviado pelo sistema.</param>
public sealed record ComprovanteDeAgendamento(
    Guid AgendamentoId,
    string Codigo,
    string Paciente,
    DateOnly Data,
    TimeOnly Inicio,
    string Profissional,
    string? Especialidade,
    string Clinica,
    string? Endereco,
    string? Telefone,
    string Texto,
    string LinkParaCompartilhar,
    string EmitidoPor,
    DateTimeOffset EmitidoEm);

/// <summary>Recepção v8 · relacionamento com o paciente: aniversariantes e comprovante de agendamento. Só leitura.</summary>
public interface IConsultasDoRelacionamento
{
    /// <summary>Recepcao.Ver. Quem faz aniversário hoje e nos próximos 6 dias.</summary>
    Task<Resultado<AniversariantesDaSemana>> AniversariantesAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. O comprovante de um horário marcado (não de horário cancelado nem de falta).</summary>
    Task<Resultado<ComprovanteDeAgendamento>> ComprovanteAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. v100: o nome, o endereço e os textos da clínica para as mensagens do balcão (wa.me).</summary>
    Task<Resultado<TextosDoBalcao>> TextosDoBalcaoAsync(CancellationToken ct = default);
}

/// <summary>
/// As leituras do relacionamento sobre a mesma porta de dados da recepção. As regras (quem entra na semana, 29 de fevereiro,
/// idade, texto do parabéns e do comprovante, quando não há comprovante) moram aqui, com teste
/// (tests/CDML.Testes/Recepcao/RelacionamentoTests.cs). A tela só desenha.
/// </summary>
public sealed class ConsultasDoRelacionamento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IConsultasDoRelacionamento
{
    /// <summary>Quantos dias depois de hoje entram na "semana" (amanhã até hoje + 6).</summary>
    public const int DiasDaSemana = 6;

    public Task<Resultado<AniversariantesDaSemana>> AniversariantesAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () =>
        {
            var hoje = Hoje;
            var fichas = await Dados.ListarAsync(Dados.Ler<Paciente>().Where(p => p.DataDeNascimento != null)
                .Select(p => new { p.Id, Nascimento = p.DataDeNascimento!.Value, p.NomeSocial, p.TelefoneSecundario }), ct).ConfigureAwait(false);
            var perto = fichas.Select(f => (f.Id, f.Nascimento, f.NomeSocial, f.TelefoneSecundario, Dia: ProximoAniversario(f.Nascimento, hoje)))
                .Where(f => f.Dia.DayNumber - hoje.DayNumber <= DiasDaSemana).ToList();
            if (perto.Count == 0)
            {
                return new AniversariantesDaSemana(hoje, [], []);
            }

            var ids = perto.Select(p => p.Id).ToList();
            var pessoas = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Nome, c.Telefone }), ct)
                .ConfigureAwait(false)).ToDictionary(c => c.Id);
            var clinica = await NomeDaClinicaAsync(ct).ConfigureAwait(false);
            var lista = perto.Where(p => pessoas.ContainsKey(p.Id)).Select(p =>
            {
                var pessoa = pessoas[p.Id];
                var nome = Paciente.NomeParaChamar(pessoa.Nome, p.NomeSocial);
                var telefone = pessoa.Telefone ?? p.TelefoneSecundario;
                var link = p.Dia == hoje ? MontadorDeEnvios.LinkDoWhatsApp(telefone, TextoDoParabens(nome, clinica)) : null;
                return new Aniversariante(p.Id, nome, p.Dia, p.Dia.Year - p.Nascimento.Year, telefone, link);
            }).OrderBy(a => a.Dia).ThenBy(a => a.Nome, StringComparer.Create(PtBr, true)).ToList();
            return new AniversariantesDaSemana(hoje, lista.Where(a => a.Dia == hoje).ToList(), lista.Where(a => a.Dia != hoje).ToList());
        }, ct);

    public Task<Resultado<ComprovanteDeAgendamento>> ComprovanteAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "Agendamento não encontrado.", null, ct).ConfigureAwait(false);
            if (a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou)
            {
                throw new RegraVioladaException(a.Situacao == SituacaoDoAgendamento.Cancelado
                    ? "Este horário foi cancelado: não há comprovante. Marque um horário novo para emitir."
                    : "O paciente faltou a este horário: não há comprovante. Marque um horário novo para emitir.", "situacao");
            }

            var c = await ObterAsync(Dados.Ler<Contraparte>().Where(x => x.Id == a.PacienteId), "Paciente não encontrado.", null, ct).ConfigureAwait(false);
            var f = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == a.PacienteId), ct).ConfigureAwait(false);
            var p = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == a.ProfissionalId), "Profissional não encontrado.", null, ct).ConfigureAwait(false);
            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var clinica = config.NomeDaClinica ?? config.RazaoSocial ?? "Clínica";
            var nome = Paciente.NomeParaChamar(c.Nome, f?.NomeSocial);
            var texto = TextoDoComprovante(nome, a.Data, a.Inicio, p.Nome, p.Especialidade, clinica, config.EnderecoNoRecibo);
            var link = MontadorDeEnvios.LinkDoWhatsApp(c.Telefone ?? f?.TelefoneSecundario, texto) ?? $"https://wa.me/?text={Uri.EscapeDataString(texto)}";
            return new ComprovanteDeAgendamento(a.Id, Codigo(a), nome, a.Data, a.Inicio, p.Nome, p.Especialidade, clinica, config.EnderecoNoRecibo,
                config.TelefoneDaClinica, texto, link, Autor.Nome, Agora);
        }, ct);

    public Task<Resultado<TextosDoBalcao>> TextosDoBalcaoAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () =>
        {
            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            // Os textos da clínica: o modelo ativo mais novo de cada finalidade do balcão (Integrações › WhatsApp do CRM).
            var modelos = await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Crm.ModeloDeWhatsAppDoCrm>()
                .Where(m => m.Ativo && (m.Finalidade == CDML.Dominio.Crm.FinalidadeDoModeloDoCrm.AvisoPeloBalcao
                    || m.Finalidade == CDML.Dominio.Crm.FinalidadeDoModeloDoCrm.ConfirmacaoPeloBalcao))
                .OrderByDescending(m => m.CriadoEm).Select(m => new { m.Finalidade, m.Corpo }), ct).ConfigureAwait(false);
            return new TextosDoBalcao(config.NomeDaClinica ?? config.RazaoSocial ?? "clínica", config.EnderecoNoRecibo,
                modelos.FirstOrDefault(m => m.Finalidade == CDML.Dominio.Crm.FinalidadeDoModeloDoCrm.AvisoPeloBalcao)?.Corpo,
                modelos.FirstOrDefault(m => m.Finalidade == CDML.Dominio.Crm.FinalidadeDoModeloDoCrm.ConfirmacaoPeloBalcao)?.Corpo);
        }, ct);

    /// <summary>
    /// O próximo aniversário a partir de hoje (hoje conta). Quem nasceu em 29 de fevereiro faz aniversário em 28 de fevereiro
    /// nos anos que não são bissextos.
    /// </summary>
    public static DateOnly ProximoAniversario(DateOnly nascimento, DateOnly hoje)
    {
        var dia = NoAno(nascimento, hoje.Year);
        return dia >= hoje ? dia : NoAno(nascimento, hoje.Year + 1);
    }

    /// <summary>O texto do parabéns, curto e sem promessa: a pessoa do balcão pode mudar antes de mandar.</summary>
    public static string TextoDoParabens(string nome, string clinica) =>
        $"Olá, {PrimeiroNome(nome)}! Hoje é o seu aniversário e toda a equipe da {clinica} deseja um novo ano com muita saúde. Um abraço!";

    /// <summary>O texto do comprovante (o mesmo da impressão), para compartilhar pelo WhatsApp.</summary>
    public static string TextoDoComprovante(string paciente, DateOnly data, TimeOnly inicio, string profissional, string? especialidade, string clinica, string? endereco)
    {
        var linhas = new List<string>
        {
            $"Comprovante de agendamento · {clinica}",
            paciente,
            $"{data.ToString("dddd", PtBr)}, {data.ToString("dd/MM/yyyy", PtBr)} às {inicio.ToString("HH\\:mm", PtBr)}",
            especialidade is null ? profissional : $"{profissional} · {especialidade}",
        };
        if (!string.IsNullOrWhiteSpace(endereco))
        {
            linhas.Add(endereco);
        }

        linhas.Add("Se não puder vir, avise a recepção para remarcar.");
        return string.Join("\n", linhas);
    }

    /// <summary>O código do comprovante: o mesmo para o mesmo horário (o paciente pode citar ao telefone).</summary>
    public static string Codigo(Agendamento agendamento)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        return $"AG-{agendamento.Id.ToString("N")[..8].ToUpperInvariant()}";
    }

    private static DateOnly NoAno(DateOnly nascimento, int ano) =>
        nascimento.Month == 2 && nascimento.Day == 29 && !DateTime.IsLeapYear(ano) ? new DateOnly(ano, 2, 28) : new DateOnly(ano, nascimento.Month, nascimento.Day);

    private static string PrimeiroNome(string nome) => nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? nome;

    private async Task<string> NomeDaClinicaAsync(CancellationToken ct)
    {
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        return config.NomeDaClinica ?? config.RazaoSocial ?? "clínica";
    }
}
