using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// O atendimento no consultório: nasce de um agendamento com o paciente presente (chegou) e guarda a evolução. Um por
/// agendamento. A evolução se escreve quantas vezes for preciso enquanto o atendimento está aberto; finalizado, ela fica
/// imutável e a correção entra como <see cref="AdendoDaEvolucao"/>. Dado de saúde (LGPD): só o profissional de saúde lê.
/// </summary>
public sealed class AtendimentoClinico
{
    public const int QueixaMaxima = 500;
    public const int AnamneseMaxima = 4000;
    public const int EvolucaoMaxima = 8000;

    private AtendimentoClinico()
    {
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    /// <summary>A contraparte do tipo Paciente.</summary>
    public Guid PacienteId { get; private set; }

    /// <summary>O <see cref="Faturamento.ProfissionalDaClinica"/>.</summary>
    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public SituacaoDoAtendimentoClinico Situacao { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? ChamadoEm { get; private set; }

    public DateTimeOffset? IniciadoEm { get; private set; }

    public DateTimeOffset? FinalizadoEm { get; private set; }

    public string? FinalizadoPorNome { get; private set; }

    public Guid? FinalizadoPorId { get; private set; }

    public string? Queixa { get; private set; }

    public string? Anamnese { get; private set; }

    public int? PressaoSistolica { get; private set; }

    public int? PressaoDiastolica { get; private set; }

    public int? FrequenciaCardiaca { get; private set; }

    /// <summary>°C, uma casa.</summary>
    public decimal? Temperatura { get; private set; }

    /// <summary>SpO2 em %.</summary>
    public int? Saturacao { get; private set; }

    /// <summary>kg, uma casa.</summary>
    public decimal? Peso { get; private set; }

    /// <summary>cm.</summary>
    public int? Altura { get; private set; }

    public string? Evolucao { get; private set; }

    public string? Cid { get; private set; }

    public DateTimeOffset? EvolucaoAlteradaEm { get; private set; }

    public bool Finalizado => Situacao == SituacaoDoAtendimentoClinico.Finalizado;

    /// <summary>
    /// v118 (A7 do "errei, e agora?"): quando o registro foi marcado como "lançado no paciente errado". O texto clínico sai deste
    /// prontuário (fica lacrado em <see cref="RegistroRetiradoDoProntuario"/>); o atendimento (a visita) continua, com a marca.
    /// </summary>
    public DateTimeOffset? PacienteErradoEm { get; private set; }

    public Guid? PacienteErradoPorId { get; private set; }

    public string? PacienteErradoPorNome { get; private set; }

    public string? MotivoDoPacienteErrado { get; private set; }

    /// <summary>v118 (A7): o limite do motivo do "lançado no paciente errado", próprio (revisão da Qualidade: não emprestado do DICOM).</summary>
    public const int MotivoDoPacienteErradoMaximo = 200;

    public bool NoPacienteErrado => PacienteErradoEm is not null;

    /// <summary>
    /// O sistema de onde o atendimento veio ("Amplimed"), quando foi importado; nulo no atendimento feito aqui. O importado é SÓ
    /// LEITURA: já nasce finalizado, não reabre, não se reassina e não conta como emitido no CDML; a tela mostra o selo.
    /// </summary>
    public string? ImportadoDe { get; private set; }

    public const int SistemaDeOrigemMaximo = 40;

    /// <summary>
    /// O atendimento histórico de outro sistema, já finalizado na data de lá, ligado ao agendamento histórico (atendido) do mesmo
    /// paciente e profissional. A evolução chega em texto limpo (até <see cref="EvolucaoMaxima"/>; o resto entra como adendo, por
    /// quem importa). Sinais vitais só os medidos (os que passam na conferência de sempre).
    /// </summary>
    public static AtendimentoClinico Importar(Agendamento agendamento, string? evolucao, SinaisInformados sinais, string? cid, DateTimeOffset em,
        string profissionalNome, string sistema)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(sinais);
        if (agendamento.Situacao != SituacaoDoAgendamento.Atendido)
        {
            throw new RegraVioladaException("O atendimento importado precisa de um agendamento atendido.", "situacao");
        }

        var s = sistema?.Trim();
        if (string.IsNullOrEmpty(s) || s.Length > SistemaDeOrigemMaximo)
        {
            throw new RegraVioladaException("Diga de que sistema o atendimento veio.", "sistema");
        }

        var ev = RegrasDoConsultorio.Texto(evolucao, EvolucaoMaxima, "evolucao", "A evolução")
            ?? throw new RegraVioladaException("O atendimento importado veio sem evolução.", "evolucao");
        RegrasDoConsultorio.ConferirSinais(sinais);
        var nome = string.IsNullOrWhiteSpace(profissionalNome) ? "Profissional" : profissionalNome.Trim();
        return new AtendimentoClinico
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamento.Id, PacienteId = agendamento.PacienteId, ProfissionalId = agendamento.ProfissionalId,
            Situacao = SituacaoDoAtendimentoClinico.Finalizado, CriadoEm = em, CriadoPorNome = nome.Length > 200 ? nome[..200] : nome, IniciadoEm = em,
            FinalizadoEm = em, FinalizadoPorNome = nome.Length > 200 ? nome[..200] : nome, Evolucao = ev, Cid = RegrasDoConsultorio.Cid(cid),
            PressaoSistolica = sinais.PressaoSistolica, PressaoDiastolica = sinais.PressaoDiastolica, FrequenciaCardiaca = sinais.FrequenciaCardiaca,
            Temperatura = sinais.Temperatura, Saturacao = sinais.Saturacao, Peso = sinais.Peso, Altura = sinais.Altura, EvolucaoAlteradaEm = em, ImportadoDe = s,
        };
    }

    /// <summary>
    /// Abre o atendimento do agendamento. O paciente precisa estar presente (chegou ou já em atendimento na recepção) e o
    /// agendamento ser de hoje.
    /// </summary>
    public static AtendimentoClinico Abrir(Agendamento agendamento, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(autor);
        if (agendamento.Situacao is not (SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento))
        {
            throw new RegraVioladaException(agendamento.Aberto
                ? "O paciente ainda não chegou: a recepção registra a chegada antes do atendimento."
                : $"Agendamento {Agendamento.Rotulo(agendamento.Situacao).ToLowerInvariant()}: não dá para abrir o atendimento.", "situacao");
        }

        if (agendamento.Data != hoje)
        {
            throw new RegraVioladaException("Só se atende quem está na fila de hoje.", "situacao");
        }

        return new AtendimentoClinico
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamento.Id, PacienteId = agendamento.PacienteId, ProfissionalId = agendamento.ProfissionalId,
            Situacao = SituacaoDoAtendimentoClinico.Aguardando, CriadoEm = agora, CriadoPorNome = autor.Nome,
        };
    }

    /// <summary>Chamado pelo painel. Chamar de novo vale enquanto não começou (atualiza a hora).</summary>
    public void Chamar(DateTimeOffset agora)
    {
        ExigirAberto("chamar");
        if (Situacao == SituacaoDoAtendimentoClinico.EmAtendimento)
        {
            throw new RegraVioladaException("O paciente já está em atendimento.", "situacao");
        }

        Situacao = SituacaoDoAtendimentoClinico.Chamado;
        ChamadoEm = agora;
    }

    /// <summary>O paciente entrou no consultório.</summary>
    public void Iniciar(DateTimeOffset agora)
    {
        ExigirAberto("iniciar");
        if (Situacao == SituacaoDoAtendimentoClinico.EmAtendimento)
        {
            return;
        }

        Situacao = SituacaoDoAtendimentoClinico.EmAtendimento;
        IniciadoEm = agora;
    }

    /// <summary>
    /// v120 (dono, 15/12/2026): "Abriu por engano": o atendimento aberto volta à espera. Fica aberto (o mesmo registro), sem a hora
    /// de início; o texto já escrito (queixa, sinais, evolução, CID) fica como rascunho e reaparece no próximo "Atender". Quem chama
    /// confere o dono e o que mora em outras tabelas (documento, receita, adendo, mapa), que impede.
    /// </summary>
    public void DevolverAEspera()
    {
        ExigirAberto("devolver à espera");
        if (Situacao is not (SituacaoDoAtendimentoClinico.EmAtendimento or SituacaoDoAtendimentoClinico.Chamado))
        {
            throw new RegraVioladaException("O paciente já está na espera.", "situacao");
        }

        Situacao = SituacaoDoAtendimentoClinico.Aguardando;
        IniciadoEm = null;
    }

    /// <summary>Grava a evolução (substitui a versão anterior, que ainda era rascunho). Só enquanto aberto.</summary>
    public void RegistrarEvolucao(string? queixa, string? anamnese, SinaisInformados sinais, string? evolucao, string? cid, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(sinais);
        if (Finalizado)
        {
            throw new RegraVioladaException("O atendimento já foi finalizado: a evolução não muda mais. Acrescente um adendo.", "evolucao");
        }

        var q = RegrasDoConsultorio.Texto(queixa, QueixaMaxima, "queixa", "A queixa");
        var an = RegrasDoConsultorio.Texto(anamnese, AnamneseMaxima, "anamnese", "A anamnese");
        var ev = RegrasDoConsultorio.Texto(evolucao, EvolucaoMaxima, "evolucao", "A evolução");
        var c = RegrasDoConsultorio.Cid(cid);
        RegrasDoConsultorio.ConferirSinais(sinais);

        Queixa = q;
        Anamnese = an;
        Evolucao = ev;
        Cid = c;
        PressaoSistolica = sinais.PressaoSistolica;
        PressaoDiastolica = sinais.PressaoDiastolica;
        FrequenciaCardiaca = sinais.FrequenciaCardiaca;
        Temperatura = sinais.Temperatura;
        Saturacao = sinais.Saturacao;
        Peso = sinais.Peso;
        Altura = sinais.Altura;
        EvolucaoAlteradaEm = agora;
        if (Situacao != SituacaoDoAtendimentoClinico.EmAtendimento)
        {
            Situacao = SituacaoDoAtendimentoClinico.EmAtendimento;
            IniciadoEm ??= agora;
        }
    }

    /// <summary>Finaliza: pede a evolução escrita. Depois disso, nada da evolução muda.</summary>
    public void Finalizar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Finalizado)
        {
            throw new RegraVioladaException("Este atendimento já foi finalizado.", "situacao");
        }

        if (string.IsNullOrWhiteSpace(Evolucao))
        {
            throw new RegraVioladaException("Escreva a evolução antes de finalizar.", "evolucao");
        }

        Situacao = SituacaoDoAtendimentoClinico.Finalizado;
        IniciadoEm ??= agora;
        FinalizadoEm = agora;
        FinalizadoPorNome = autor.Nome;
        FinalizadoPorId = autor.Id;
    }

    /// <summary>
    /// v118 (A7): o registro finalizado foi escrito no paciente errado. Risca: a queixa, a anamnese, os sinais, a evolução e o CID
    /// saem deste prontuário (quem chama lacra antes o conteúdo em <see cref="RegistroRetiradoDoProntuario"/>, no mesmo salvamento).
    /// Só o finalizado feito aqui; o importado é de outro sistema e o aberto se corrige direto.
    /// </summary>
    public void MarcarNoPacienteErrado(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Finalizado)
        {
            throw new RegraVioladaException("O atendimento ainda está aberto: apague ou corrija a própria evolução.", "situacao");
        }

        if (ImportadoDe is not null)
        {
            throw new RegraVioladaException("O atendimento importado veio de outro sistema: não se marca aqui.", "situacao");
        }

        if (NoPacienteErrado)
        {
            throw new RegraVioladaException("Este registro já foi marcado como lançado no paciente errado.", "situacao");
        }

        var m = RegrasDoConsultorio.Texto(motivo, MotivoDoPacienteErradoMaximo, "motivo", "O motivo")
            ?? throw new RegraVioladaException("Diga o motivo (por exemplo: escrito no prontuário do paciente anterior).", "motivo");
        PacienteErradoEm = agora;
        PacienteErradoPorId = autor.Id;
        PacienteErradoPorNome = autor.Nome.Length > 200 ? autor.Nome[..200] : autor.Nome;
        MotivoDoPacienteErrado = m;
        Queixa = null;
        Anamnese = null;
        Evolucao = null;
        Cid = null;
        PressaoSistolica = null;
        PressaoDiastolica = null;
        FrequenciaCardiaca = null;
        Temperatura = null;
        Saturacao = null;
        Peso = null;
        Altura = null;
    }

    /// <summary>
    /// v118 (A7): a cópia do registro lançado no paciente errado chega ao atendimento ABERTO do paciente certo, no fim da evolução
    /// (o médico confere e finaliza). No finalizado, a cópia entra como adendo.
    /// </summary>
    public void ReceberCopia(string texto, DateTimeOffset agora)
    {
        ExigirAberto("receber a cópia");
        var junto = string.IsNullOrWhiteSpace(Evolucao) ? texto : $"{Evolucao}\n\n{texto}";
        if (junto.Length > EvolucaoMaxima)
        {
            throw new RegraVioladaException($"A evolução do paciente certo passaria de {EvolucaoMaxima} caracteres: resuma a dele antes de copiar.", "destino");
        }

        Evolucao = junto;
        EvolucaoAlteradaEm = agora;
        if (Situacao != SituacaoDoAtendimentoClinico.EmAtendimento)
        {
            Situacao = SituacaoDoAtendimentoClinico.EmAtendimento;
            IniciadoEm ??= agora;
        }
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    private void ExigirAberto(string acao)
    {
        if (Finalizado)
        {
            throw new RegraVioladaException($"O atendimento já foi finalizado: não dá para {acao}.", "situacao");
        }
    }
}

/// <summary>Os sinais vitais como chegam da tela (todos opcionais).</summary>
public sealed record SinaisInformados(int? PressaoSistolica, int? PressaoDiastolica, int? FrequenciaCardiaca, decimal? Temperatura, int? Saturacao, decimal? Peso, int? Altura)
{
    public static SinaisInformados Nenhum { get; } = new(null, null, null, null, null, null, null);
}

/// <summary>A correção de uma evolução finalizada. Não apaga nada: acrescenta, com quem e quando.</summary>
public sealed class AdendoDaEvolucao
{
    public const int TextoMaximo = 4000;

    private AdendoDaEvolucao()
    {
        Texto = string.Empty;
        AutorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AtendimentoId { get; private set; }

    public string Texto { get; private set; }

    public Guid? AutorId { get; private set; }

    public string AutorNome { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public static AdendoDaEvolucao Registrar(AtendimentoClinico atendimento, string? texto, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (!atendimento.Finalizado)
        {
            throw new RegraVioladaException("O atendimento ainda está aberto: corrija a própria evolução.", "texto");
        }

        var t = RegrasDoConsultorio.Texto(texto, TextoMaximo, "texto", "O adendo")
            ?? throw new RegraVioladaException("Escreva o adendo.", "texto");
        return new AdendoDaEvolucao { Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, Texto = t, AutorId = autor.Id, AutorNome = autor.Nome, Em = agora };
    }

    /// <summary>
    /// A continuação do texto de um atendimento IMPORTADO que passou do tamanho da evolução: o mesmo texto de lá, em partes, com a
    /// data e o profissional de lá. Só para atendimento importado.
    /// </summary>
    public static AdendoDaEvolucao ContinuacaoImportada(AtendimentoClinico atendimento, string? texto)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        if (atendimento.ImportadoDe is null || atendimento.FinalizadoEm is not { } em)
        {
            throw new RegraVioladaException("A continuação só existe no atendimento importado.", "texto");
        }

        var t = RegrasDoConsultorio.Texto(texto, TextoMaximo, "texto", "O adendo")
            ?? throw new RegraVioladaException("A continuação veio vazia.", "texto");
        return new AdendoDaEvolucao { Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, Texto = t, AutorNome = atendimento.FinalizadoPorNome ?? atendimento.CriadoPorNome, Em = em };
    }
}

/// <summary>As regras de texto e de medida do consultório, num lugar só.</summary>
public static class RegrasDoConsultorio
{
    /// <summary>"COREN-SP 123456" a partir do cadastro do profissional; vazio quando falta o número.</summary>
    public static string RegistroNoConselho(string? conselho, string? numero, string? uf) =>
        string.IsNullOrWhiteSpace(numero) ? string.Empty : $"{(string.IsNullOrWhiteSpace(conselho) ? "Conselho" : conselho.Trim())}{(string.IsNullOrWhiteSpace(uf) ? string.Empty : "-" + uf.Trim())} {numero.Trim()}";

    /// <summary>O texto limpo; nulo quando vazio. Recusa o que passa do limite.</summary>
    public static string? Texto(string? texto, int maximo, string campo, string nome)
    {
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        return t.Length > maximo ? throw new RegraVioladaException($"{nome} passa de {maximo} caracteres: resuma.", campo) : t;
    }

    /// <summary>CID-10: uma letra, dois algarismos e, opcional, ponto e um algarismo (J06.9). Nulo quando vazio.</summary>
    public static string? Cid(string? cid)
    {
        var c = cid?.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);
        if (string.IsNullOrEmpty(c))
        {
            return null;
        }

        if (c.Length == 4 && c[3] != '.' && char.IsAsciiDigit(c[3]))
        {
            c = $"{c[..3]}.{c[3]}";
        }

        var valido = c.Length is 3 or 5 && char.IsAsciiLetterUpper(c[0]) && char.IsAsciiDigit(c[1]) && char.IsAsciiDigit(c[2])
            && (c.Length == 3 || (c[3] == '.' && char.IsAsciiDigit(c[4])));
        return valido ? c : throw new RegraVioladaException("O CID tem uma letra e dois números, e pode ter ponto e mais um número (por exemplo: J06.9).", "cid");
    }

    /// <summary>Confere as faixas dos sinais e recusa com TODOS os campos errados de uma vez (lição 3; B16 da v13).</summary>
    public static void ConferirSinais(SinaisInformados s)
    {
        var erros = ErrosDosSinais(s);
        if (erros.Count > 0)
        {
            throw new RegrasVioladasException(erros);
        }
    }

    /// <summary>Os sinais fora da faixa, cada um com o seu campo. Vazio: tudo certo (ou nada medido).</summary>
    public static IReadOnlyList<ErroDeCampo> ErrosDosSinais(SinaisInformados s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var erros = new List<ErroDeCampo>();
        Faixa(erros, s.PressaoSistolica, 40, 300, "pressaoSistolica", "A pressão sistólica");
        Faixa(erros, s.PressaoDiastolica, 20, 200, "pressaoDiastolica", "A pressão diastólica");
        if (s.PressaoSistolica is { } ps && s.PressaoDiastolica is { } pd && pd >= ps && erros.All(e => e.Campo != "pressaoDiastolica"))
        {
            erros.Add(new ErroDeCampo("pressaoDiastolica", "A pressão diastólica precisa ser menor que a sistólica (por exemplo: 120 por 80)."));
        }

        Faixa(erros, s.FrequenciaCardiaca, 20, 250, "frequenciaCardiaca", "A frequência cardíaca");
        Faixa(erros, s.Temperatura, 30m, 45m, "temperatura", "A temperatura");
        Faixa(erros, s.Saturacao, 50, 100, "saturacao", "A saturação");
        Faixa(erros, s.Peso, 0.3m, 400m, "peso", "O peso");
        Faixa(erros, s.Altura, 20, 250, "altura", "A altura");
        return erros;
    }

    private static void Faixa<T>(List<ErroDeCampo> erros, T? valor, T minimo, T maximo, string campo, string nome)
        where T : struct, IComparable<T>
    {
        if (valor is { } v && (v.CompareTo(minimo) < 0 || v.CompareTo(maximo) > 0))
        {
            erros.Add(new ErroDeCampo(campo, $"{nome} fica entre {minimo} e {maximo}: confira o número."));
        }
    }
}
