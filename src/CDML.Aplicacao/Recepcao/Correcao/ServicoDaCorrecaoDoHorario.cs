using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v118 (A1, decisão em docs/decisoes/corrigir-profissional-ou-paciente.md): o horário de HOJE lançado com o profissional ou o
/// paciente errado se corrige no lugar. Dia, hora, tipo e pagamento ficam no mesmo horário; o dinheiro é do Financeiro
/// (<see cref="IContaNaCorrecaoDoAtendimento"/>). Trocado o paciente, o registro clínico (evolução, documentos, anexos) acompanha o
/// horário até o paciente certo; documento já emitido passa junto, mas a tela avisa que o papel saiu com o nome de antes e a trilha
/// registra. O profissional não se troca depois que o atendimento foi aberto no consultório: quem abriu é quem atendeu.
/// </summary>
public sealed partial class ServicoDaCorrecaoDoHorario(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IContaNaCorrecaoDoAtendimento conta) : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDaCorrecaoDoHorario
{
    public const string FraseDeOutroDia = "Só se corrige por aqui o horário de hoje. O de outro dia vai pela correção do gerente.";

    public const string FraseDoExameDeImagem =
        "Este atendimento tem exame de imagem: mova o exame na ficha do paciente (Exames de imagem, Mover) e depois corrija o horário.";

    public static string FraseDoConsultorio(string quem) =>
        $"O atendimento já foi aberto no consultório por {quem}: o profissional do horário é quem atendeu. Corrija só o paciente, se for o caso.";

    public static string FraseDoHorarioOcupado(TimeOnly inicio) =>
        $"O profissional certo já tem paciente às {inicio:HH\\:mm}: remarque este horário pela agenda.";

    /// <summary>
    /// Revisão da Qualidade (v118, A1): a sessão de pacote já baixada neste horário é do paciente de antes; trocado o paciente, ela
    /// ficaria gasta por uma visita que não foi dele. Recusa e diz a saída (devolver a sessão em Pacotes, que relança na chegada).
    /// </summary>
    public const string FraseDoPacote =
        "Este horário já gastou uma sessão do pacote do paciente de antes: devolva a sessão em Financeiro › Pacotes e corrija de novo.";

    public const string FraseDaAutorizacao =
        "A autorização do convênio deste horário foi pedida para o paciente de antes: remarque pela agenda no paciente certo.";

    public const string FraseDaTeleconsulta =
        "O paciente de antes já aceitou a teleconsulta deste horário: remarque pela agenda no paciente certo.";

    public const string FraseDaCarteirinha = "O paciente certo não tem carteirinha ativa deste convênio: cadastre a carteirinha na ficha dele e corrija de novo.";

    public async Task<CorrecaoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        ExigirLeitura(P.CorrigirProfissionalOuPaciente);
        if (await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false) is not { } a) return null;
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo || p.Id == a.ProfissionalId)
            .Select(p => new ProfissionalNaCorrecao(p.Id, p.Nome)), ct).ConfigureAwait(false);
        var bloqueio = await BloqueioAsync(a, ct).ConfigureAwait(false);
        // v118 (Design, revisão do A1): o que a conta já impede se sabe ao abrir, antes de a pessoa preencher (a mesma pergunta ao contrato do Financeiro, sem mudança).
        var daConta = bloqueio is null
            ? (await conta.PreverAsync(new CorrecaoDoAtendimento(a.Id, a.ProfissionalId, a.ProfissionalId, a.PacienteId, a.PacienteId, string.Empty), ct).ConfigureAwait(false)).Bloqueio
            : null;
        return new CorrecaoNaTela(a.Id, a.PacienteId, await NomeDoPacienteAsync(a.PacienteId, ct).ConfigureAwait(false), a.ProfissionalId,
            await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, a.ProfissionalId, ct).ConfigureAwait(false), a.Data, a.Inicio, a.ConvenioId is not null,
            bloqueio, profissionais.OrderBy(p => p.Nome, StringComparer.Create(PtBr, true)).ToList(), daConta);
    }

    public Task<Resultado<PreviaDaCorrecao>> PreverAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(P.CorrigirProfissionalOuPaciente, () => CorrecaoAsync(agendamentoId, profissionalId, pacienteId, null, gravar: false, ct), ct);

    public Task<Resultado<PreviaDaCorrecao>> CorrigirAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(P.CorrigirProfissionalOuPaciente, () => CorrecaoAsync(agendamentoId, profissionalId, pacienteId, motivo, gravar: true, ct), ct);

    private async Task<PreviaDaCorrecao> CorrecaoAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, string? motivo, bool gravar, CancellationToken ct)
    {
        var m = (motivo ?? string.Empty).Trim();
        if (gravar && m.Length == 0) throw new RegraVioladaException("Diga o que estava errado (por exemplo: marquei com o médico errado).", "motivo");
        if (m.Length > 300) throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo");

        var a = await ObterAsync((gravar ? Dados.Consultar<Agendamento>() : Dados.Ler<Agendamento>()).Where(x => x.Id == agendamentoId),
            "Horário não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
        if (await BloqueioAsync(a, ct).ConfigureAwait(false) is { } bloqueio) throw new RegraVioladaException(bloqueio, "situacao");

        var (profDe, pacDe) = (a.ProfissionalId, a.PacienteId);
        var profPara = profissionalId ?? profDe;
        var pacPara = pacienteId ?? pacDe;
        if (profPara == profDe && pacPara == pacDe) throw new RegraVioladaException("Nada mudou: escolha o profissional ou o paciente certo.", "profissional");

        var at = await Dados.PrimeiroAsync((gravar ? Dados.Consultar<AtendimentoClinico>() : Dados.Ler<AtendimentoClinico>()).Where(x => x.AgendamentoId == a.Id), ct)
            .ConfigureAwait(false);
        if (profPara != profDe)
        {
            if (!await Dados.ExisteAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profPara && p.Ativo), ct).ConfigureAwait(false))
                throw new RegraVioladaException("Escolha um profissional ativo da lista.", "profissional");
            if (at is not null) throw new RegraVioladaException(FraseDoConsultorio(at.CriadoPorNome), "profissional");
            var (dia, inicio, fim) = (a.Data, a.Inicio, a.Fim);
            var ocupados = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(x => x.ProfissionalId == profPara && x.Data == dia && x.Id != a.Id
                && x.Situacao != SituacaoDoAgendamento.Cancelado && x.Situacao != SituacaoDoAgendamento.Faltou), ct).ConfigureAwait(false);
            if (ocupados.Any(x => x.Inicio < fim && inicio < x.Fim))
                throw new RegraVioladaException(FraseDoHorarioOcupado(a.Inicio), "profissional");
        }

        if (pacPara != pacDe)
        {
            if (!await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacPara && c.Tipo == TipoDeContraparte.Paciente && c.Ativa), ct).ConfigureAwait(false))
                throw new RegraVioladaException("Escolha o paciente certo na busca (um cadastro ativo).", "paciente");
            if (a.ConvenioId is { } convenio && !await Dados.ExisteAsync(Dados.Ler<CarteirinhaDoPaciente>()
                    .Where(c => c.PacienteId == pacPara && c.ConvenioId == convenio && c.Ativa), ct).ConfigureAwait(false))
                throw new RegraVioladaException(FraseDaCarteirinha, "paciente");
            if (await Dados.ExisteAsync(Dados.Ler<ConsumoDePacote>().Where(c => c.AgendamentoId == a.Id && c.DevolvidoEm == null), ct).ConfigureAwait(false))
                throw new RegraVioladaException(FraseDoPacote, "paciente");
            if (await Dados.ExisteAsync(Dados.Ler<AutorizacaoDoAgendamento>().Where(x => x.AgendamentoId == a.Id), ct).ConfigureAwait(false))
                throw new RegraVioladaException(FraseDaAutorizacao, "paciente");
            if (await Dados.ExisteAsync(Dados.Ler<CDML.Dominio.Consultorio.Teleconsulta.TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == a.Id && x.AceiteEm != null), ct)
                    .ConfigureAwait(false))
                throw new RegraVioladaException(FraseDaTeleconsulta, "paciente");
            if (at is not null && await Dados.ExisteAsync(Dados.Ler<ExameDicom>().Where(x => x.AtendimentoId == at.Id), ct).ConfigureAwait(false))
                throw new RegraVioladaException(FraseDoExameDeImagem, "paciente");
        }

        // O dinheiro: o Financeiro diz antes se deixa; só então marca (sem salvar). O agendamento ainda tem o "de".
        var correcao = new CorrecaoDoAtendimento(a.Id, profDe, profPara, pacDe, pacPara, m);
        var efeito = await conta.PreverAsync(correcao, ct).ConfigureAwait(false);
        if (gravar && efeito.Bloqueio is { } doDinheiro) throw new RegraVioladaException(doDinheiro, "situacao");

        var (acompanham, emitidos) = await RegistroAsync(a, at, pacPara, profPara, gravar, ct).ConfigureAwait(false);
        var previa = new PreviaDaCorrecao(
            await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, profDe, ct).ConfigureAwait(false),
            await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, profPara, ct).ConfigureAwait(false),
            await NomeDoPacienteAsync(pacDe, ct).ConfigureAwait(false), await NomeDoPacienteAsync(pacPara, ct).ConfigureAwait(false), efeito, acompanham, emitidos);
        if (!gravar) return previa;

        previa = previa with { Conta = await conta.AplicarAsync(correcao, ct).ConfigureAwait(false) };
        a.CorrigirProfissionalOuPaciente(profPara, pacPara);
        var mudou = string.Join("; ", new[]
        {
            profPara != profDe ? $"profissional: {previa.ProfissionalDe} → {previa.ProfissionalPara}" : null,
            pacPara != pacDe ? $"paciente: {previa.PacienteDe} → {previa.PacientePara}" : null,
        }.Where(x => x is not null));
        Auditar("recepcao.horario-corrigido", nameof(Agendamento), a.Id,
            $"Horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} corrigido ({mudou}); o pagamento fica no mesmo horário"
            + (acompanham.Count > 0 ? $"; acompanham: {string.Join(", ", acompanham)}" : null)
            + (emitidos.Count > 0 ? $"; já emitidos com o nome de antes: {string.Join("; ", emitidos)}" : null), m);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return previa;
    }

    private async Task<string?> BloqueioAsync(Agendamento a, CancellationToken ct) =>
        !Usuario.Pode(P.CorrigirProfissionalOuPaciente) ? FraseSemPermissao(P.CorrigirProfissionalOuPaciente)
        : a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou ? "Horário cancelado ou com falta: não se corrige o profissional nem o paciente."
        : a.Data != Hoje ? FraseDeOutroDia
        : a.ConvenioId is not null && a.GuiaId is not null ? Agendamento.FraseDaGuiaCriada
        : await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == a.Data.Year && f.Mes == a.Data.Month && f.ReabertoEm == null), ct).ConfigureAwait(false)
            ? ServicoDaTrocaDeAtendimento.FraseDoMesFechado(a.Data)
        : null;

    private async Task<string> NomeDoPacienteAsync(Guid id, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == id).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "Paciente";
}
