using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Que pergunta a regra de retenção faz.</summary>
public enum TipoDaRegraDeRetencao
{
    /// <summary>"Paciente sem voltar há X dias": qualquer atendimento (ou só com o profissional ou a especialidade da regra).</summary>
    SemVoltar = 1,

    /// <summary>"Paciente que não faz [tipo de atendimento] há X dias" (exame anual, preventivo, retorno de acompanhamento).</summary>
    SemTipoDeAtendimento = 2,
}

/// <summary>Para quem a regra vale, pelo último atendimento que conta: qualquer um, só particular, só convênio.</summary>
public enum PagamentoNaRetencao
{
    Qualquer = 0,
    Particular = 1,
    Convenio = 2,
}

/// <summary>O modelo de mensagem (aprovado na Meta, categoria marketing) que o convite da regra usa. Nenhum cita procedimento.</summary>
public enum ModeloDaRetencao
{
    /// <summary>"Faz um tempo que você não vem à clínica": para quem sumiu.</summary>
    ConviteDeRetorno = 1,

    /// <summary>"Está na época de marcar o seu acompanhamento": para o cuidado periódico (exame anual, preventivo).</summary>
    LembreteDeCuidado = 2,
}

/// <summary>Por onde o paciente foi chamado de volta.</summary>
public enum MeioDoConvite
{
    /// <summary>O convite pelo WhatsApp oficial, enviado pelo sistema (a mensagem e o que a Meta contou ficam ligados).</summary>
    WhatsAppPeloSistema = 1,

    /// <summary>A recepção ligou e registrou.</summary>
    Telefone = 2,

    /// <summary>A recepção falou pelo WhatsApp do celular da clínica e registrou.</summary>
    WhatsAppManual = 3,

    /// <summary>Falou no balcão (o paciente estava na clínica por outro motivo).</summary>
    Presencial = 4,
}

/// <summary>O que o paciente respondeu ao convite (pelos botões do modelo ou ao telefone).</summary>
public enum RespostaAoConvite
{
    Nenhuma = 0,
    QuerAgendar = 1,
    AgoraNao = 2,
    PararDeReceber = 3,
}

/// <summary>Por que o paciente não recebe mais convite nenhum (vale para todas as regras).</summary>
public enum MotivoDeNaoReceber
{
    /// <summary>O paciente pediu à recepção (ao telefone, no balcão).</summary>
    PacientePediu = 1,

    /// <summary>O paciente tocou em "Parar de receber" no WhatsApp.</summary>
    PediuPeloWhatsApp = 2,

    /// <summary>A clínica soube do falecimento. Nenhum convite sai, por nenhuma regra, e não se volta atrás pela tela.</summary>
    Faleceu = 3,

    Outro = 4,
}

/// <summary>Em que pé o paciente está numa regra (calculado, nunca gravado).</summary>
public enum EstadoNaRetencao
{
    /// <summary>Caiu na regra e pode ser convidado agora.</summary>
    ParaConvidar = 1,

    /// <summary>Respondeu "Quero agendar" e ainda não tem horário: a recepção liga e marca.</summary>
    QuerAgendar = 2,

    /// <summary>Convidado (ou contatado) dentro do intervalo mínimo da regra: espera a resposta, não se convida de novo.</summary>
    Convidado = 3,

    /// <summary>Respondeu "Agora não": fica quieto até o intervalo mínimo passar.</summary>
    AgoraNao = 4,
}

/// <summary>Por que quem cairia na regra ficou fora da lista (a tela conta, para a clínica saber que existem).</summary>
public enum ForaDaRetencao
{
    /// <summary>Cadastro desativado.</summary>
    Inativo = 1,

    /// <summary>Cadastro duplicado, mesclado em outro (o que ficou responde pela pessoa).</summary>
    Mesclado = 2,

    /// <summary>Pediu para não receber convites, ou faleceu.</summary>
    NaoRecebe = 3,

    /// <summary>Já tem horário marcado que resolve a regra.</summary>
    HorarioMarcado = 4,

    /// <summary>Tem retorno devido em aberto: quem cuida é Recados e pendências › Retornos (uma porta por paciente).</summary>
    RetornoDevido = 5,

    /// <summary>A recepção dispensou desta regra (com motivo, até uma data ou sem prazo).</summary>
    Dispensado = 6,

    /// <summary>A regra tem faixa de idade e a ficha não tem a data de nascimento: o sistema não adivinha.</summary>
    SemNascimento = 7,
}

/// <summary>Se o convite pode ir pelo WhatsApp e, se não, por quê (a tela diz e oferece o telefone).</summary>
public enum CanalDoConvite
{
    PodeReceber = 1,

    /// <summary>Sem celular brasileiro válido no cadastro.</summary>
    SemCelular = 2,

    /// <summary>Não consentiu contato por WhatsApp (o consentimento da ficha).</summary>
    SemWhatsApp = 3,

    /// <summary>Consentiu o WhatsApp para a confirmação do horário, mas não o convite da clínica (finalidade diferente, LGPD).</summary>
    SemAceiteDoConvite = 4,
}

/// <summary>O que a clínica cadastra numa regra de retenção.</summary>
public sealed record DadosDaRegraDeRetencao(
    string? Nome,
    TipoDaRegraDeRetencao Tipo,
    int Dias,
    Guid? ProfissionalId,
    string? Especialidade,
    Guid? TipoDeAtendimentoId,
    int? IdadeMinima,
    int? IdadeMaxima,
    PagamentoNaRetencao Pagamento,
    Guid? ConvenioId,
    ModeloDaRetencao Modelo,
    int IntervaloEmDias,
    int JanelaDoResultadoEmDias,
    DateOnly VigenteDesde,
    DateOnly? VigenteAte);

/// <summary>
/// Uma regra de retenção que a clínica cadastra (nunca código): "paciente sem voltar há X dias" ou "paciente que não faz [tipo de
/// atendimento] há X dias", para quem vale (profissional ou especialidade, idade, particular ou convênio), a mensagem que o
/// convite usa, o intervalo mínimo entre dois convites da mesma regra ao mesmo paciente e a janela em que "agendou depois do
/// convite" conta como retorno. Tem vigência; sai de uso desativada (nada se apaga: os convites antigos apontam para ela). Quem
/// cadastrou, alterou e desativou fica na regra e na trilha.
/// </summary>
public sealed class RegraDeRetencao
{
    public const int NomeMaximo = 80;
    public const int DiasMinimos = 7;
    public const int DiasMaximos = 1825;
    public const int IntervaloMinimo = 15;
    public const int IntervaloMaximo = 365;
    public const int JanelaMinima = 7;
    public const int JanelaMaxima = 90;

    private RegraDeRetencao()
    {
        Nome = string.Empty;
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    public TipoDaRegraDeRetencao Tipo { get; private set; }

    /// <summary>Há quantos dias sem o atendimento que conta, no mínimo, para cair na regra.</summary>
    public int Dias { get; private set; }

    /// <summary>Só o atendimento com este profissional conta (nulo: qualquer um).</summary>
    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só o atendimento de profissional desta especialidade conta (nulo: qualquer uma).</summary>
    public string? Especialidade { get; private set; }

    /// <summary>A especialidade foi renomeada no cadastro da clínica: passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = novoNome;

    /// <summary>Na regra "não faz [tipo] há X dias": o tipo de atendimento do cadastro da agenda.</summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    public int? IdadeMinima { get; private set; }

    public int? IdadeMaxima { get; private set; }

    public PagamentoNaRetencao Pagamento { get; private set; }

    /// <summary>Com <see cref="PagamentoNaRetencao.Convenio"/>: só este convênio (nulo: qualquer convênio).</summary>
    public Guid? ConvenioId { get; private set; }

    public ModeloDaRetencao Modelo { get; private set; }

    /// <summary>O mesmo paciente não recebe convite desta regra de novo antes deste intervalo (conta também o contato por telefone).</summary>
    public int IntervaloEmDias { get; private set; }

    /// <summary>"Agendou depois do convite" conta se o horário foi marcado até N dias depois do convite.</summary>
    public int JanelaDoResultadoEmDias { get; private set; }

    public DateOnly VigenteDesde { get; private set; }

    public DateOnly? VigenteAte { get; private set; }

    public bool Ativa { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; }

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string? AlteradaPorNome { get; private set; }

    public DateTimeOffset? DesativadaEm { get; private set; }

    public string? DesativadaPorNome { get; private set; }

    public static RegraDeRetencao Criar(DadosDaRegraDeRetencao dados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var r = new RegraDeRetencao { Id = Guid.NewGuid(), Ativa = true, CriadaEm = agora, CriadaPorNome = autor.Nome };
        r.Definir(dados);
        return r;
    }

    /// <summary>Muda a regra. Os convites já feitos continuam contando para ela (o resultado mostra a regra como está agora).</summary>
    public void Alterar(DadosDaRegraDeRetencao dados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Definir(dados);
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    public void Desativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Ativa)
        {
            throw new RegraVioladaException("Esta regra já está desativada.", "regra");
        }

        Ativa = false;
        DesativadaEm = agora;
        DesativadaPorNome = autor.Nome;
    }

    public void Reativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Ativa)
        {
            throw new RegraVioladaException("Esta regra já está ativa.", "regra");
        }

        Ativa = true;
        DesativadaEm = null;
        DesativadaPorNome = null;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    /// <summary>Ativa e dentro da vigência hoje.</summary>
    public bool Vigente(DateOnly hoje) => Ativa && VigenteDesde <= hoje && (VigenteAte is null || VigenteAte >= hoje);

    /// <summary>Este atendimento (passado ou marcado) é do que a regra pergunta? Profissional, especialidade e tipo da regra.</summary>
    public bool Combina(VisitaNaRetencao v)
    {
        ArgumentNullException.ThrowIfNull(v);
        if (ProfissionalId is { } p && v.ProfissionalId != p)
        {
            return false;
        }

        if (Especialidade is { } e && !string.Equals(e, v.Especialidade?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Tipo != TipoDaRegraDeRetencao.SemTipoDeAtendimento || v.TipoDeAtendimentoId == TipoDeAtendimentoId;
    }

    private void Definir(DadosDaRegraDeRetencao d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var nome = (d.Nome ?? string.Empty).Trim();
        if (nome.Length == 0)
        {
            throw new RegraVioladaException("Dê um nome à regra (por exemplo: Sem voltar há 1 ano, Exame anual).", "nome");
        }

        if (nome.Length > NomeMaximo)
        {
            throw new RegraVioladaException($"O nome passa de {NomeMaximo} caracteres: resuma.", "nome");
        }

        if (!Enum.IsDefined(d.Tipo))
        {
            throw new RegraVioladaException("Escolha o que a regra pergunta: sem voltar, ou sem fazer um tipo de atendimento.", "tipo");
        }

        if (d.Dias is < DiasMinimos or > DiasMaximos)
        {
            throw new RegraVioladaException($"Os dias vão de {DiasMinimos} a {DiasMaximos} (5 anos).", "dias");
        }

        if (d.Tipo == TipoDaRegraDeRetencao.SemTipoDeAtendimento && d.TipoDeAtendimentoId is null)
        {
            throw new RegraVioladaException("Escolha o tipo de atendimento que o paciente deixou de fazer.", "tipoDeAtendimento");
        }

        var especialidade = string.IsNullOrWhiteSpace(d.Especialidade) ? null : d.Especialidade.Trim();
        if (d.ProfissionalId is not null && especialidade is not null)
        {
            throw new RegraVioladaException("Escolha um profissional OU uma especialidade (o profissional já diz a especialidade).", "especialidade");
        }

        if (especialidade?.Length > TipoDeAtendimentoDaAgenda.EspecialidadeMaxima)
        {
            throw new RegraVioladaException($"A especialidade passa de {TipoDeAtendimentoDaAgenda.EspecialidadeMaxima} caracteres.", "especialidade");
        }

        if (d.IdadeMinima is < 0 or > 130 || d.IdadeMaxima is < 0 or > 130)
        {
            throw new RegraVioladaException("A idade vai de 0 a 130 anos.", "idade");
        }

        if (d.IdadeMinima is { } min && d.IdadeMaxima is { } max && min > max)
        {
            throw new RegraVioladaException("A idade mínima passa da máxima: confira.", "idade");
        }

        if (!Enum.IsDefined(d.Pagamento))
        {
            throw new RegraVioladaException("Escolha para quem vale: qualquer um, só particular ou só convênio.", "pagamento");
        }

        if (d.ConvenioId is not null && d.Pagamento != PagamentoNaRetencao.Convenio)
        {
            throw new RegraVioladaException("O convênio só vale quando a regra é \"só convênio\".", "convenio");
        }

        if (!Enum.IsDefined(d.Modelo))
        {
            throw new RegraVioladaException("Escolha a mensagem do convite.", "modelo");
        }

        if (d.IntervaloEmDias is < IntervaloMinimo or > IntervaloMaximo)
        {
            throw new RegraVioladaException($"O intervalo entre dois convites vai de {IntervaloMinimo} a {IntervaloMaximo} dias.", "intervalo");
        }

        if (d.JanelaDoResultadoEmDias is < JanelaMinima or > JanelaMaxima)
        {
            throw new RegraVioladaException($"A janela do resultado vai de {JanelaMinima} a {JanelaMaxima} dias.", "janela");
        }

        if (d.VigenteAte is { } ate && ate < d.VigenteDesde)
        {
            throw new RegraVioladaException("O \"vale até\" vem antes do \"vale desde\": confira as datas.", "vigenteAte");
        }

        Nome = nome;
        Tipo = d.Tipo;
        Dias = d.Dias;
        ProfissionalId = d.ProfissionalId;
        Especialidade = especialidade;
        TipoDeAtendimentoId = d.Tipo == TipoDaRegraDeRetencao.SemTipoDeAtendimento ? d.TipoDeAtendimentoId : null;
        IdadeMinima = d.IdadeMinima;
        IdadeMaxima = d.IdadeMaxima;
        Pagamento = d.Pagamento;
        ConvenioId = d.ConvenioId;
        Modelo = d.Modelo;
        IntervaloEmDias = d.IntervaloEmDias;
        JanelaDoResultadoEmDias = d.JanelaDoResultadoEmDias;
        VigenteDesde = d.VigenteDesde;
        VigenteAte = d.VigenteAte;
    }
}

/// <summary>
/// Um convite de retenção: o paciente foi chamado de volta por uma regra, pelo WhatsApp do sistema (com a mensagem ligada) ou
/// por contato que a recepção registrou (telefone, WhatsApp do celular, balcão). Conta para o intervalo mínimo da regra e para o
/// resultado ("agendou depois do convite" é lido da agenda, nunca gravado). Nada se apaga.
/// </summary>
public sealed class ConviteDeRetencao
{
    public const int ResumoMaximo = 200;

    private ConviteDeRetencao()
    {
        PorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid RegraId { get; private set; }

    public Guid PacienteId { get; private set; }

    public MeioDoConvite Meio { get; private set; }

    /// <summary>A mensagem do WhatsApp (só no convite pelo sistema): a situação (entregue, lida) é a dela.</summary>
    public Guid? MensagemId { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public string PorNome { get; private set; }

    /// <summary>No contato registrado: no que deu (administrativo, nunca dado clínico).</summary>
    public string? Resumo { get; private set; }

    public RespostaAoConvite Resposta { get; private set; }

    public DateTimeOffset? RespondidoEm { get; private set; }

    public static ConviteDeRetencao PeloWhatsApp(Guid regraId, Guid pacienteId, Guid mensagemId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        return new ConviteDeRetencao
        {
            Id = Guid.NewGuid(), RegraId = regraId, PacienteId = pacienteId, Meio = MeioDoConvite.WhatsAppPeloSistema, MensagemId = mensagemId, Em = agora,
            PorNome = autor.Nome,
        };
    }

    /// <summary>A recepção falou com o paciente (ou tentou) e registra no que deu, e o que ele respondeu, se respondeu.</summary>
    public static ConviteDeRetencao PorContato(Guid regraId, Guid pacienteId, MeioDoConvite meio, string? resumo, RespostaAoConvite resposta, Autor autor,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (meio == MeioDoConvite.WhatsAppPeloSistema || !Enum.IsDefined(meio))
        {
            throw new RegraVioladaException("Escolha por onde falou com o paciente.", "meio");
        }

        var texto = (resumo ?? string.Empty).Trim();
        if (texto.Length == 0)
        {
            throw new RegraVioladaException("Diga no que deu (por exemplo: não atendeu; vai ver a agenda e ligar).", "resumo");
        }

        if (texto.Length > ResumoMaximo)
        {
            throw new RegraVioladaException($"O resumo passa de {ResumoMaximo} caracteres: resuma (e nunca escreva dado clínico).", "resumo");
        }

        if (!Enum.IsDefined(resposta))
        {
            throw new RegraVioladaException("Escolha o que o paciente respondeu.", "resposta");
        }

        return new ConviteDeRetencao
        {
            Id = Guid.NewGuid(), RegraId = regraId, PacienteId = pacienteId, Meio = meio, Em = agora, PorNome = autor.Nome, Resumo = texto, Resposta = resposta,
            RespondidoEm = resposta == RespostaAoConvite.Nenhuma ? null : agora,
        };
    }

    /// <summary>A mescla de cadastros: o convite passa para o cadastro que fica.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    /// <summary>
    /// A resposta do paciente. Vale a mais nova (ele pode mudar de ideia: "Agora não" e depois "Quero agendar"); "Parar de receber"
    /// não volta atrás por aqui. Devolve se mudou algo.
    /// </summary>
    public bool RegistrarResposta(RespostaAoConvite resposta, DateTimeOffset quando)
    {
        if (resposta == RespostaAoConvite.Nenhuma || resposta == Resposta || Resposta == RespostaAoConvite.PararDeReceber)
        {
            return false;
        }

        Resposta = resposta;
        RespondidoEm = quando;
        return true;
    }
}

/// <summary>
/// A recepção dispensou o paciente de uma regra ("fez o exame em outra clínica", "mudou de cidade"), até uma data ou sem prazo.
/// Uma dispensa nova vale sobre a anterior; nada se apaga.
/// </summary>
public sealed class DispensaDaRetencao
{
    public const int MotivoMaximo = 200;

    private DispensaDaRetencao()
    {
        Motivo = string.Empty;
        PorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid RegraId { get; private set; }

    public Guid PacienteId { get; private set; }

    public string Motivo { get; private set; }

    /// <summary>Até quando (inclusive); nulo: enquanto a regra existir.</summary>
    public DateOnly? Ate { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public string PorNome { get; private set; }

    public static DispensaDaRetencao Registrar(Guid regraId, Guid pacienteId, string? motivo, DateOnly? ate, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga por que dispensar (por exemplo: fez o exame em outra clínica).", "motivo");
        }

        if (m.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres: resuma.", "motivo");
        }

        if (ate is { } a && a < hoje)
        {
            throw new RegraVioladaException("A data já passou: escolha uma data de hoje em diante, ou deixe em branco (sem prazo).", "ate");
        }

        return new DispensaDaRetencao { Id = Guid.NewGuid(), RegraId = regraId, PacienteId = pacienteId, Motivo = m, Ate = ate, Em = agora, PorNome = autor.Nome };
    }

    public bool Vigente(DateOnly hoje) => Ate is null || Ate >= hoje;

    /// <summary>A mescla de cadastros: a dispensa passa para o cadastro que fica.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>
/// O que o paciente disse sobre os convites da clínica (uma linha por paciente; o Id é o do paciente). Duas coisas, separadas de
/// propósito (LGPD, finalidade): o <b>aceite do convite</b> (marketing: "quero receber os convites da clínica pelo WhatsApp"),
/// que o consentimento de WhatsApp da ficha (dado para a confirmação do horário) não cobre; e o <b>não receber mais</b>, que tira
/// o paciente de todas as regras. Cada mudança vai para a trilha; o "faleceu" não volta atrás pela tela.
/// </summary>
public sealed class PreferenciaDeRetencao
{
    public const int TextoMaximo = 200;

    private PreferenciaDeRetencao()
    {
    }

    /// <summary>O mesmo Id da contraparte do tipo Paciente.</summary>
    public Guid Id { get; private set; }

    public bool AceitaConvites { get; private set; }

    /// <summary>Como o aceite foi dado ("ficha assinada na recepção", "pediu por telefone").</summary>
    public string? OrigemDoAceite { get; private set; }

    public DateTimeOffset? AceiteEm { get; private set; }

    public string? AceitePorNome { get; private set; }

    public bool NaoRecebe { get; private set; }

    public MotivoDeNaoReceber? MotivoDeNaoReceber { get; private set; }

    public string? ObservacaoDeNaoReceber { get; private set; }

    public DateTimeOffset? NaoRecebeDesde { get; private set; }

    public string? NaoRecebePorNome { get; private set; }

    public static PreferenciaDeRetencao Nova(Guid pacienteId) => new() { Id = pacienteId };

    /// <summary>Registra (ou retira) o aceite do convite pelo WhatsApp. Aceitar pede a origem; aceitar de novo tira o "não receber".</summary>
    public void RegistrarAceite(bool aceita, string? origem, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var o = string.IsNullOrWhiteSpace(origem) ? null : origem.Trim();
        if (aceita && o is null)
        {
            throw new RegraVioladaException("Diga como o paciente aceitou (por exemplo: \"ficha assinada na recepção\").", "origem");
        }

        if (o?.Length > TextoMaximo)
        {
            throw new RegraVioladaException($"A origem passa de {TextoMaximo} caracteres: resuma.", "origem");
        }

        if (aceita && MotivoDeNaoReceber == Recepcao.MotivoDeNaoReceber.Faleceu)
        {
            throw new RegraVioladaException("O cadastro está marcado como falecido: nenhum convite sai para ele.", "origem");
        }

        AceitaConvites = aceita;
        OrigemDoAceite = o;
        AceiteEm = agora;
        AceitePorNome = autor.Nome;
        if (aceita)
        {
            NaoRecebe = false;
            MotivoDeNaoReceber = null;
            ObservacaoDeNaoReceber = null;
            NaoRecebeDesde = null;
            NaoRecebePorNome = null;
        }
    }

    /// <summary>Tira o paciente de todas as regras de retenção (e retira o aceite do convite). Devolve se mudou algo.</summary>
    public bool NaoReceberMais(MotivoDeNaoReceber motivo, string? observacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(motivo))
        {
            throw new RegraVioladaException("Escolha o motivo.", "motivo");
        }

        var o = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (motivo == Recepcao.MotivoDeNaoReceber.Outro && o is null)
        {
            throw new RegraVioladaException("Diga o motivo em poucas palavras.", "observacao");
        }

        if (o?.Length > TextoMaximo)
        {
            throw new RegraVioladaException($"A observação passa de {TextoMaximo} caracteres: resuma.", "observacao");
        }

        if (NaoRecebe && MotivoDeNaoReceber == motivo)
        {
            return false;
        }

        NaoRecebe = true;
        MotivoDeNaoReceber = motivo;
        ObservacaoDeNaoReceber = o;
        NaoRecebeDesde = agora;
        NaoRecebePorNome = autor.Nome;
        AceitaConvites = false;
        return true;
    }
}

/// <summary>
/// A decisão da clínica sobre os convites (uma linha): ligados ou não (ligar é decisão da direção, LGPD: envio a terceiro com
/// finalidade de marketing) e o preço que a Meta cobra por mensagem de marketing, em reais, para a estimativa de custo do lote.
/// </summary>
public sealed class ConfiguracaoDaRetencao
{
    public static readonly Guid IdUnico = new("5e7e0c10-0000-4000-8000-000000000001");

    /// <summary>Preço unitário com 4 casas (a tabela da Meta tem frações de centavo); o total do lote arredonda para 2 casas.</summary>
    public const decimal PrecoMaximo = 10m;

    private ConfiguracaoDaRetencao()
    {
        AlteradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public bool ConvitesLigados { get; private set; }

    public decimal? PrecoPorMensagem { get; private set; }

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string AlteradaPorNome { get; private set; }

    public static ConfiguracaoDaRetencao Padrao() => new() { Id = IdUnico };

    public void Definir(bool ligados, decimal? preco, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (preco is < 0 or > PrecoMaximo)
        {
            throw new RegraVioladaException($"O preço por mensagem vai de R$ 0 a R$ {PrecoMaximo:0}: confira na tabela da Meta.", "preco");
        }

        ConvitesLigados = ligados;
        PrecoPorMensagem = preco is { } p ? Math.Round(p, 4, MidpointRounding.AwayFromZero) : null;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }
}

/// <summary>Um atendimento do paciente (passado ou marcado), como a regra de retenção o lê.</summary>
/// <param name="Especialidade">A especialidade do profissional do atendimento.</param>
/// <param name="CriadoEm">Quando o horário foi marcado (para "agendou depois do convite").</param>
public sealed record VisitaNaRetencao(Guid ProfissionalId, string? Especialidade, Guid? TipoDeAtendimentoId, Guid? ConvenioId, DateOnly Data,
    SituacaoDoAgendamento Situacao, DateTimeOffset CriadoEm);

/// <summary>O paciente como a regra o lê.</summary>
/// <param name="TemRetornoDevidoAberto">Há um retorno devido em aberto: a porta dele é Recados e pendências › Retornos.</param>
public sealed record PacienteNaRetencao(Guid PacienteId, DateOnly? Nascimento, bool Ativo, bool Mesclado, bool NaoRecebe, bool TemRetornoDevidoAberto);

/// <summary>Um convite já feito ao paciente nesta regra.</summary>
public sealed record ConviteFeito(DateTimeOffset Em, RespostaAoConvite Resposta, MeioDoConvite Meio);

/// <summary>Como o paciente está numa regra hoje.</summary>
/// <param name="Cai">Está na lista (caiu na regra e nenhuma exclusão vale).</param>
/// <param name="Fora">Cairia na regra, mas ficou fora por este motivo (nulo: não cai, ou cai e está na lista).</param>
/// <param name="Ultimo">O último atendimento que conta para a regra.</param>
/// <param name="PodeConvidarEm">Dentro do intervalo mínimo: a partir de quando pode ser convidado de novo.</param>
public sealed record AvaliacaoDaRetencao(bool Cai, ForaDaRetencao? Fora, VisitaNaRetencao? Ultimo, int DiasSem, EstadoNaRetencao Estado, DateOnly? PodeConvidarEm,
    ConviteFeito? UltimoConvite)
{
    public static AvaliacaoDaRetencao NaoCai(VisitaNaRetencao? ultimo, int dias) => new(false, null, ultimo, dias, EstadoNaRetencao.ParaConvidar, null, null);
}

/// <summary>
/// As regras da retenção, sem banco: quem cai em cada regra, quem fica fora e por quê, o intervalo mínimo entre convites, se o
/// convite pode ir pelo WhatsApp, quem agendou depois do convite e o custo estimado do lote.
/// </summary>
public static class RegrasDaRetencao
{
    /// <summary>Um lote manda no máximo isto (a tela espera; e um portfólio novo da Meta alcança 250 pessoas por dia, contando as confirmações).</summary>
    public const int LoteMaximo = 100;

    /// <summary>
    /// Avalia o paciente numa regra. O último atendimento que conta é o último ATENDIDO que combina com a regra; cai quem está
    /// sem ele há pelo menos <see cref="RegraDeRetencao.Dias"/>. Fica fora (com o motivo) quem está inativo, mesclado, pediu para
    /// não receber (ou faleceu), já tem horário marcado que resolve a regra, tem retorno devido em aberto, foi dispensado da
    /// regra ou, quando a regra tem faixa de idade, não tem data de nascimento na ficha. A idade e o pagamento fora da regra não
    /// são "fora": a regra simplesmente não é para ele.
    /// </summary>
    public static AvaliacaoDaRetencao Avaliar(RegraDeRetencao regra, PacienteNaRetencao paciente, IEnumerable<VisitaNaRetencao> visitas,
        IEnumerable<ConviteFeito> convites, IEnumerable<DispensaDaRetencao> dispensas, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(regra);
        ArgumentNullException.ThrowIfNull(paciente);
        ArgumentNullException.ThrowIfNull(visitas);
        ArgumentNullException.ThrowIfNull(convites);
        ArgumentNullException.ThrowIfNull(dispensas);
        var todas = visitas.ToList();
        var ultimo = todas.Where(v => v.Situacao == SituacaoDoAgendamento.Atendido && v.Data <= hoje && regra.Combina(v))
            .OrderByDescending(v => v.Data).FirstOrDefault();
        if (ultimo is null)
        {
            return AvaliacaoDaRetencao.NaoCai(null, 0);
        }

        var dias = hoje.DayNumber - ultimo.Data.DayNumber;
        if (dias < regra.Dias)
        {
            return AvaliacaoDaRetencao.NaoCai(ultimo, dias);
        }

        if (!PagamentoCombina(regra, ultimo))
        {
            return AvaliacaoDaRetencao.NaoCai(ultimo, dias);
        }

        ForaDaRetencao? fora = null;
        if (regra.IdadeMinima is not null || regra.IdadeMaxima is not null)
        {
            if (paciente.Nascimento is not { } nascimento)
            {
                fora = ForaDaRetencao.SemNascimento;
            }
            else
            {
                var idade = Paciente.Idade(nascimento, hoje);
                if (idade < (regra.IdadeMinima ?? 0) || idade > (regra.IdadeMaxima ?? int.MaxValue))
                {
                    return AvaliacaoDaRetencao.NaoCai(ultimo, dias);
                }
            }
        }

        fora = !paciente.Ativo ? ForaDaRetencao.Inativo
            : paciente.Mesclado ? ForaDaRetencao.Mesclado
            : paciente.NaoRecebe ? ForaDaRetencao.NaoRecebe
            : todas.Any(v => v.Data >= hoje && v.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado && regra.Combina(v)) ? ForaDaRetencao.HorarioMarcado
            : paciente.TemRetornoDevidoAberto ? ForaDaRetencao.RetornoDevido
            : dispensas.Any(d => d.RegraId == regra.Id && d.Vigente(hoje)) ? ForaDaRetencao.Dispensado
            : fora;
        if (fora is not null)
        {
            return new AvaliacaoDaRetencao(false, fora, ultimo, dias, EstadoNaRetencao.ParaConvidar, null, null);
        }

        var convite = convites.OrderByDescending(c => c.Em).FirstOrDefault();
        var (estado, podeEm) = Estado(regra, convite, hoje);
        return new AvaliacaoDaRetencao(true, null, ultimo, dias, estado, podeEm, convite);
    }

    /// <summary>
    /// O intervalo mínimo: dentro dele, o paciente fica no estado da resposta (quer agendar, agora não, convidado) e não recebe
    /// outro convite DESTA regra. Depois dele, volta a "para convidar". O contato por telefone conta igual ao WhatsApp.
    /// </summary>
    public static (EstadoNaRetencao Estado, DateOnly? PodeConvidarEm) Estado(RegraDeRetencao regra, ConviteFeito? ultimo, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(regra);
        if (ultimo is null)
        {
            return (EstadoNaRetencao.ParaConvidar, null);
        }

        var podeEm = DiaEmBrasilia.De(ultimo.Em).AddDays(regra.IntervaloEmDias);
        if (podeEm <= hoje)
        {
            return (EstadoNaRetencao.ParaConvidar, null);
        }

        return (ultimo.Resposta switch
        {
            RespostaAoConvite.QuerAgendar => EstadoNaRetencao.QuerAgendar,
            RespostaAoConvite.AgoraNao => EstadoNaRetencao.AgoraNao,
            _ => EstadoNaRetencao.Convidado,
        }, podeEm);
    }

    /// <summary>Pode convidar agora (o serviço confere de novo na hora do envio, para o duplo clique e o lote).</summary>
    public static bool PodeConvidar(AvaliacaoDaRetencao a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return a.Cai && a.Estado == EstadoNaRetencao.ParaConvidar;
    }

    /// <summary>
    /// Se o convite pode ir pelo WhatsApp: celular brasileiro válido, consentimento de WhatsApp da ficha E o aceite do convite (a
    /// confirmação do horário é outra finalidade; o consentimento dela não cobre o convite de marketing).
    /// </summary>
    public static CanalDoConvite Canal(string? telefone, bool consenteWhatsApp, bool aceitaConvites) =>
        TelefoneCelular.Normalizar(telefone) is null ? CanalDoConvite.SemCelular
        : !consenteWhatsApp ? CanalDoConvite.SemWhatsApp
        : !aceitaConvites ? CanalDoConvite.SemAceiteDoConvite
        : CanalDoConvite.PodeReceber;

    /// <summary>
    /// Agendou depois do convite: um horário que combina com a regra, marcado entre o convite e a janela da regra, e não
    /// cancelado. Lido da agenda, nunca gravado.
    /// </summary>
    public static bool AgendouDepois(RegraDeRetencao regra, DateTimeOffset conviteEm, IEnumerable<VisitaNaRetencao> visitas)
    {
        ArgumentNullException.ThrowIfNull(regra);
        ArgumentNullException.ThrowIfNull(visitas);
        var ate = conviteEm.AddDays(regra.JanelaDoResultadoEmDias);
        return visitas.Any(v => v.CriadoEm >= conviteEm && v.CriadoEm <= ate && v.Situacao != SituacaoDoAgendamento.Cancelado && regra.Combina(v));
    }

    /// <summary>O custo estimado de N mensagens de marketing: N × preço, arredondado para 2 casas (meio para cima). Nulo sem preço.</summary>
    public static decimal? CustoEstimado(int mensagens, decimal? precoPorMensagem) =>
        precoPorMensagem is { } p ? Dinheiro.Arredondar(Math.Max(0, mensagens) * p) : null;

    /// <summary>A chave de idempotência do convite: a mesma regra, o mesmo paciente, o mesmo dia não manda duas mensagens.</summary>
    public static string Chave(Guid regraId, Guid pacienteId, DateOnly dia) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ret-{regraId.ToString("N")[..8]}-{pacienteId:N}-{dia:yyyyMMdd}");

    private static bool PagamentoCombina(RegraDeRetencao regra, VisitaNaRetencao ultimo) => regra.Pagamento switch
    {
        PagamentoNaRetencao.Particular => ultimo.ConvenioId is null,
        PagamentoNaRetencao.Convenio => ultimo.ConvenioId is { } c && (regra.ConvenioId is null || regra.ConvenioId == c),
        _ => true,
    };

    public static string Rotulo(EstadoNaRetencao e) => e switch
    {
        EstadoNaRetencao.QuerAgendar => "Quer agendar",
        EstadoNaRetencao.Convidado => "Convidado",
        EstadoNaRetencao.AgoraNao => "Agora não",
        _ => "Para convidar",
    };

    public static string Rotulo(ForaDaRetencao f) => f switch
    {
        ForaDaRetencao.Inativo => "cadastro inativo",
        ForaDaRetencao.Mesclado => "cadastro mesclado",
        ForaDaRetencao.NaoRecebe => "não recebem convites",
        ForaDaRetencao.HorarioMarcado => "já têm horário marcado",
        ForaDaRetencao.RetornoDevido => "com retorno devido (em Recados e pendências)",
        ForaDaRetencao.Dispensado => "dispensados desta regra",
        _ => "sem data de nascimento",
    };

    public static string Rotulo(CanalDoConvite c) => c switch
    {
        CanalDoConvite.PodeReceber => "Pode receber",
        CanalDoConvite.SemCelular => "Sem celular",
        CanalDoConvite.SemWhatsApp => "Sem consentimento de WhatsApp",
        _ => "Sem aceite do convite",
    };

    public static string Rotulo(MeioDoConvite m) => m switch
    {
        MeioDoConvite.WhatsAppPeloSistema => "WhatsApp (pelo sistema)",
        MeioDoConvite.Telefone => "Telefone",
        MeioDoConvite.WhatsAppManual => "WhatsApp do celular da clínica",
        _ => "No balcão",
    };

    public static string Rotulo(RespostaAoConvite r) => r switch
    {
        RespostaAoConvite.QuerAgendar => "Quer agendar",
        RespostaAoConvite.AgoraNao => "Agora não",
        RespostaAoConvite.PararDeReceber => "Parar de receber",
        _ => "Sem resposta",
    };

    public static string Rotulo(MotivoDeNaoReceber m) => m switch
    {
        MotivoDeNaoReceber.PacientePediu => "O paciente pediu",
        MotivoDeNaoReceber.PediuPeloWhatsApp => "Pediu pelo WhatsApp",
        MotivoDeNaoReceber.Faleceu => "Falecimento",
        _ => "Outro",
    };
}
