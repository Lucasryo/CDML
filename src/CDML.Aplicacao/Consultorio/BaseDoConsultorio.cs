using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// O que os serviços do consultório fazem igual: a porta de dados, a permissão e a trilha do motor, e a regra do prontuário
/// (LGPD) num lugar só: lê e escreve quem tem a permissão E está ligado a um profissional na agenda.
/// </summary>
public abstract class BaseDoConsultorio(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio) : ServicoDoFinanceiro(dados, usuario, relogio)
{
    /// <summary>
    /// B49: ligar o usuário ao profissional é do Master (dono, 19/11), e a gestão (Master e Gerente) nunca assina como profissional;
    /// ver o consultório de todos é uma permissão que o Master dá. A frase diz isso, num lugar só (motor e telas).
    /// </summary>
    public const string FraseSemProfissional =
        "O seu usuário não está ligado a um profissional da clínica. Quem liga é o Master, em Agenda › Grade dos profissionais. "
        + "Master e Gerente veem o consultório de todos, só leitura, e não assinam como profissional.";

    /// <summary>O profissional ligado ao usuário logado (pela agenda); nulo quando não há. Lido a cada chamada: a ligação pode mudar.</summary>
    protected async Task<(Guid Id, string Nome)?> ProfissionalDoUsuarioAsync(CancellationToken ct)
    {
        var eu = Usuario.Id;
        if (eu is null)
        {
            return null;
        }

        // Segurança: o Master e o Gerente nunca são "o profissional", nem com uma ligação antiga já gravada (GestaoNaoAssina).
        if (await Dados.ExisteAsync(CDML.Aplicacao.Acesso.GestaoNaoAssina.UsuariosDaGestao(Dados).Where(id => id == eu), ct).ConfigureAwait(false))
        {
            return null;
        }

        var achado = await Dados.PrimeiroAsync(
            from a in Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId == eu)
            join p in Dados.Ler<Dominio.Faturamento.ProfissionalDaClinica>() on a.Id equals p.Id
            select new { p.Id, p.Nome }, ct).ConfigureAwait(false);
        _nomeDoProfissional = achado?.Nome;
        return achado is null ? null : (achado.Id, achado.Nome);
    }

    private string? _nomeDoProfissional;

    /// <summary>
    /// Quem assina o ato clínico (receita, atestado, exame, documento, adendo, alergia, sala): o login (Id, para a trilha) com o
    /// NOME do profissional ligado (B50: as folhas saíam com "Medico", o nome do usuário, ao lado do CRM certo; a farmácia recusa a
    /// receita de controle especial). Vale depois de <see cref="ProfissionalDoUsuarioAsync"/> (que todo ato clínico chama ao
    /// exigir o profissional); sem profissional, o autor de sempre.
    /// </summary>
    protected Dominio.Financeiro.Autor AutorClinico => _nomeDoProfissional is { Length: > 0 } nome ? new Dominio.Financeiro.Autor(Usuario.Id, nome) : Autor;

    /// <summary>
    /// Lê o prontuário: a permissão e um profissional ligado ao usuário, ou a permissão de ver o consultório de todos (o Master;
    /// decisão do dono, 19/11/2026). Toda leitura fica no registro de leituras (RegistrarLeitura), também a de quem vê todos.
    /// </summary>
    protected async Task<bool> LeProntuarioInternoAsync(CancellationToken ct) =>
        Usuario.Pode(PermissoesDoConsultorio.VerProntuario)
        && (Usuario.Pode(PermissoesDoConsultorio.VerTodos) || await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not null);

    /// <summary>De quem é o consultório na tela (o próprio, um escolhido ou todos): a regra de <see cref="ProfissionalEmVista"/>.</summary>
    protected Task<EmVista> EmVistaAsync(CancellationToken ct) => ProfissionalEmVista.ResolverAsync(Dados, Usuario, ct);

    /// <summary>O profissional logado, ou recusa com a frase que diz o que fazer.</summary>
    protected async Task<(Guid Id, string Nome)> ExigirProfissionalAsync(CancellationToken ct) =>
        await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) ?? throw new SemPermissaoException(FraseSemProfissional);

    /// <summary>O atendimento do próprio profissional (para escrever). Outro profissional não escreve no atendimento alheio.</summary>
    protected async Task<AtendimentoClinico> MeuAtendimentoAsync(Guid atendimentoId, CancellationToken ct)
    {
        var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
        var a = await ObterAsync(Dados.Consultar<AtendimentoClinico>().Where(x => x.Id == atendimentoId), "Atendimento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
        return a.ProfissionalId == eu.Id ? a : throw new SemPermissaoException("Este atendimento é de outro profissional: só quem atendeu escreve nele.");
    }

    /// <summary>
    /// Documento sem atendimento (Documentos › Novo documento; dono, 20/11/2026): assina o profissional ligado ao usuário (Master e
    /// Gerente não, GestaoNaoAssina), para um paciente cadastrado. A mesma regra do documento do atendimento vale daí em diante.
    /// </summary>
    protected async Task<OrigemDoDocumento> SemAtendimentoAsync(Guid pacienteId, CancellationToken ct)
    {
        var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
        if (!await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false))
        {
            throw new Dominio.Financeiro.RegraVioladaException("Escolha o paciente: busque pelo nome ou cadastre na hora.", "paciente");
        }

        return OrigemDoDocumento.SemAtendimento(pacienteId, eu.Id);
    }

    /// <summary>A trilha do documento: no atendimento, quando há; sem atendimento, no paciente.</summary>
    protected void AuditarDocumento(string acao, OrigemDoDocumento origem, string resumo, string? motivo = null)
    {
        ArgumentNullException.ThrowIfNull(origem);
        Auditar(acao, origem.AtendimentoId is null ? "Paciente" : nameof(AtendimentoClinico), origem.AtendimentoId ?? origem.PacienteId, resumo, motivo);
    }

    /// <summary>O nome que a pessoa usa (social, quando há) e a idade hoje.</summary>
    protected async Task<(string Nome, int? Idade)> PacienteAsync(Guid pacienteId, CancellationToken ct)
    {
        var c = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == pacienteId).Select(x => x.Nome), ct).ConfigureAwait(false) ?? "Paciente";
        var f = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == pacienteId).Select(x => new { x.NomeSocial, x.DataDeNascimento }), ct).ConfigureAwait(false);
        return (Paciente.NomeParaChamar(c, f?.NomeSocial), f?.DataDeNascimento is { } n ? Paciente.Idade(n, Hoje) : null);
    }

    protected static SinaisInformados ParaDominio(SinaisVitais? s) => s is null
        ? SinaisInformados.Nenhum
        : new SinaisInformados(s.PressaoSistolica, s.PressaoDiastolica, s.FrequenciaCardiaca, s.Temperatura, s.Saturacao, s.Peso, s.Altura);

    protected static SinaisVitais ParaTela(AtendimentoClinico a) =>
        new(a.PressaoSistolica, a.PressaoDiastolica, a.FrequenciaCardiaca, a.Temperatura, a.Saturacao, a.Peso, a.Altura);

    /// <summary>LGPD: registra quem leu o prontuário (quem chama salva). Nunca leva conteúdo clínico no detalhe.</summary>
    protected void RegistrarLeitura(Guid pacienteId, OndeFoiLido onde, Guid? referenciaId, string? detalhe) =>
        Dados.Adicionar(LeituraDoProntuario.Registrar(pacienteId, onde, referenciaId, detalhe, Autor, Agora));
}
