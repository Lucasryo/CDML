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
        "O seu usuário não está ligado a um profissional da clínica. Quem liga é o Master, em Usuários e acessos. "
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

    /// <summary>
    /// Que arquivos da ficha a pessoa abre (v100; decisão do Chefe, 02/12/2026, o padrão mais seguro): quem lê o prontuário abre
    /// todos, como antes; quem só tem "ver e imprimir evoluções" (a recepção, por permissão) abre só os exames trazidos para um
    /// horário (com AgendamentoId), nunca o laudo, o PDF do DICOM nem o documento do médico. Toda abertura vai para "Quem leu".
    /// </summary>
    protected async Task<AcessoAosAnexos> AcessoAosAnexosAsync(CancellationToken ct) =>
        await LeProntuarioInternoAsync(ct).ConfigureAwait(false) ? AcessoAosAnexos.Todos
        : Usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes) ? AcessoAosAnexos.SoTrazidos
        : AcessoAosAnexos.Nenhum;

    /// <summary>Quem abre os exames trazidos para um horário: quem lê o prontuário ou quem vê as evoluções.</summary>
    protected async Task<bool> LeExamesTrazidosAsync(CancellationToken ct) =>
        await AcessoAosAnexosAsync(ct).ConfigureAwait(false) != AcessoAosAnexos.Nenhum;

    /// <summary>O alcance de <see cref="AcessoAosAnexosAsync"/>.</summary>
    protected enum AcessoAosAnexos { Nenhum, SoTrazidos, Todos }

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

    /// <summary>
    /// Documento sem atendimento com quem assina escolhido (documentos profissionais, dono 26/11/2026). Sem
    /// <paramref name="assinanteId"/>, ou com o próprio profissional, é o de sempre. Com outro profissional: só quem tem
    /// <see cref="PermissoesDoConsultorio.EmitirEmNome"/> (o Master de partida; o Gerente não), para um profissional ativo e com
    /// conselho. Daí em diante o ato sai com o nome, o conselho e o carimbo do ASSINANTE; quem emitiu fica na central e na trilha.
    /// </summary>
    protected async Task<OrigemDoDocumento> SemAtendimentoAsync(Guid pacienteId, Guid? assinanteId, CancellationToken ct)
    {
        if (assinanteId is not { } escolhido || escolhido == Guid.Empty)
        {
            return await SemAtendimentoAsync(pacienteId, ct).ConfigureAwait(false);
        }

        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        if (eu?.Id == escolhido)
        {
            return await SemAtendimentoAsync(pacienteId, ct).ConfigureAwait(false);
        }

        if (!Usuario.Pode(PermissoesDoConsultorio.EmitirEmNome))
        {
            throw new SemPermissaoException(eu is null
                ? "Emitir em nome de um profissional é do Master (ou de quem ele autorizar)."
                : "Você emite só em seu nome: o documento sai com o seu carimbo.");
        }

        var assinante = await Dados.PrimeiroAsync(Dados.Ler<Dominio.Faturamento.ProfissionalDaClinica>()
                .Where(p => p.Id == escolhido && p.Ativo && p.Conselho != "" && p.NumeroNoConselho != "").Select(p => new { p.Id, p.Nome }), ct)
            .ConfigureAwait(false)
            ?? throw new Dominio.Financeiro.RegraVioladaException("Escolha quem assina: um profissional ativo e com registro no conselho.", "assinante");
        if (!await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false))
        {
            throw new Dominio.Financeiro.RegraVioladaException("Escolha o paciente: busque pelo nome ou cadastre na hora.", "paciente");
        }

        _nomeDoProfissional = assinante.Nome;
        _emNomeDe = (assinante.Id, assinante.Nome);
        return OrigemDoDocumento.SemAtendimento(pacienteId, assinante.Id);
    }

    private (Guid Id, string Nome)? _emNomeDe;

    /// <summary>Verdadeiro depois de <see cref="SemAtendimentoAsync(Guid, Guid?, CancellationToken)"/> com outro assinante.</summary>
    protected bool EmNome => _emNomeDe is not null;

    /// <summary>
    /// Registra o documento na central (número, código, conteúdo congelado) com quem ASSINA. Emitido em nome: quem emitiu é o login
    /// real (o Master), e a trilha ganha "documento.emitido-em-nome". Quem chama salva.
    /// </summary>
    protected async Task<DocumentoNaCentralDeDocumentos> RegistrarNaCentralAsync(TipoNaCentral tipo, Guid origemId, OrigemDoDocumento o, string titulo,
        string conteudo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        var registro = await CentralDeDocumentos.RegistrarSemSalvarAsync(Dados, tipo, origemId, o.AtendimentoId, o.PacienteId, titulo, conteudo,
            AutorClinico.Nome, AutorClinico, Agora, ct).ConfigureAwait(false);
        if (_emNomeDe is { } assinante && assinante.Id == o.ProfissionalId)
        {
            registro.Assinar(assinante.Id, Autor);
            Auditar("documento.emitido-em-nome", nameof(DocumentoNaCentralDeDocumentos), registro.Id,
                $"Documento emitido em nome de {assinante.Nome}: {RotulosDosDocumentos.Rotulo(registro.Tipo)} nº {registro.Numero} (código {registro.Codigo}), "
                + $"emitido por {Autor.Nome}");
        }
        else
        {
            registro.Assinar(o.ProfissionalId, null);
        }

        if (CorrecaoDoDocumento.EmCurso is { } correcao)
        {
            await SubstituirAsync(correcao, registro, ct).ConfigureAwait(false);
        }

        return registro;
    }

    /// <summary>
    /// v119, quem CORRIGE um documento (a regra num lugar só: o botão, o rascunho e a gravação): quem atende e pode emitir de novo com o
    /// mesmo assinante (a regra do Duplicar: o profissional, o que ele assinou; o Master, em nome) E pode cancelar o antigo (a regra de
    /// hoje: quem emitiu, a gestão, ou o profissional em cujo nome foi emitido). Só o válido; a declaração de comparecimento não se
    /// corrige (sai da chegada e da saída do dia). <paramref name="profissionalId"/>: o profissional ligado ao usuário, se houver.
    /// </summary>
    protected bool PodeCorrigir(DocumentoNaCentralDeDocumentos d, Guid? profissionalId)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) || d.Situacao != SituacaoNaCentral.Valido || d.Tipo == TipoNaCentral.DeclaracaoDeComparecimento)
        {
            return false;
        }

        var assinou = d.AssinanteId is { } a ? profissionalId == a : d.EmitidoPorId == Usuario.Id;
        // O documento do atendimento sai de novo pelo atendimento, e no atendimento só quem atendeu escreve (MeuAtendimentoAsync):
        // ninguém o corrige em nome de outro.
        var emite = profissionalId is not null ? assinou : d.AtendimentoId is null && Usuario.Pode(PermissoesDoConsultorio.EmitirEmNome);
        var cancela = d.EmitidoPorId == Usuario.Id || Usuario.Pode(PermissoesDoConsultorio.VerLeiturasDoProntuario) || (d.EmitidoEmNome && assinou);
        return emite && cancela;
    }

    /// <summary>
    /// v119, o botão "Corrigir": o documento antigo fica cancelado e aponta para o novo, na MESMA gravação (quem chama salva uma vez só).
    /// Corrige quem pode emitir de novo com o mesmo assinante (a regra do Duplicar) E pode cancelar o antigo (a regra de hoje: quem
    /// emitiu, a gestão, ou o profissional em cujo nome foi emitido). Recusa sobe como regra: nada é gravado.
    /// </summary>
    private async Task SubstituirAsync(CorrecaoDoDocumento.Pedido correcao, DocumentoNaCentralDeDocumentos novo, CancellationToken ct)
    {
        var antigo = await ObterAsync(Dados.Consultar<DocumentoNaCentralDeDocumentos>().Where(x => x.Id == correcao.AntigoId),
            "O documento a corrigir não foi encontrado: recarregue a tela.", "corrige", ct).ConfigureAwait(false);
        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        if (!PodeCorrigir(antigo, eu?.Id))
        {
            throw new SemPermissaoException("Só quem pode emitir e cancelar este documento o corrige.");
        }

        if (novo.AssinanteId != antigo.AssinanteId && antigo.AssinanteId is not null)
        {
            throw new Dominio.Financeiro.RegraVioladaException("A correção sai com o mesmo profissional que assinou o documento.", "assinante");
        }

        antigo.SubstituirPor(novo, correcao.Motivo, AutorClinico, Agora);
        var rotulo = RotulosDosDocumentos.Rotulo(novo.Tipo);
        Auditar("consultorio.documento-corrigido", nameof(DocumentoNaCentralDeDocumentos), antigo.Id,
            $"{rotulo} nº {antigo.Numero} ({antigo.Codigo}) substituído pelo nº {novo.Numero}", antigo.MotivoDoCancelamento);
        Auditar("consultorio.documento-correcao", nameof(DocumentoNaCentralDeDocumentos), novo.Id,
            $"{rotulo} nº {novo.Numero} ({novo.Codigo}) corrige o nº {antigo.Numero}", correcao.Motivo);
    }

    /// <summary>
    /// Os marcadores ({nome}, {idade}, {cpf}, {endereço}, {convênio}, {cid}, {dias}, {exames}, {profissional}...) trocados pelo SERVIÇO
    /// antes de gravar, em todo tipo de documento (Chefe, 26/11/2026): a folha nunca depende da tela. Um lugar só: a regra é
    /// <see cref="MarcadoresDoDocumento"/> sobre <see cref="FichaDoDocumento"/>. Texto sem "{" volta igual.
    /// </summary>
    protected async Task<string?> PreencherMarcadoresAsync(string? texto, OrigemDoDocumento o, DateOnly data, string? cidAutorizado, int? dias,
        IEnumerable<string>? exames, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (texto is null || !texto.Contains('{', StringComparison.Ordinal))
        {
            return texto;
        }

        var ficha = await FichaDoDocumento.LerAsync(Dados, o.PacienteId, o.AtendimentoId, Hoje, ct).ConfigureAwait(false);
        var valores = ficha?.Valores(AutorClinico.Nome, data, cidAutorizado, dias, exames)
            ?? new Dictionary<string, string?>(StringComparer.Ordinal) { [MarcadoresDoDocumento.Profissional] = AutorClinico.Nome };
        return MarcadoresDoDocumento.Preencher(texto, valores).Texto;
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
