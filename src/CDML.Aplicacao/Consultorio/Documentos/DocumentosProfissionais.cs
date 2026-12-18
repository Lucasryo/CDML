using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>Quem pode emitir para o paciente e quem assina (o padrão: o profissional do último atendimento dele).</summary>
public sealed record QuemAssina(bool PodeEmitir, bool PodeEscolher, string? MotivoSeNaoPode, Guid? PadraoId, IReadOnlyList<AssinanteNaLista> Assinantes);

/// <summary>Um profissional que assina. Conselho já formatado ("CRM 00000/SP").</summary>
public sealed record AssinanteNaLista(Guid ProfissionalId, string Nome, string Conselho, string? Especialidade, bool DoUltimoAtendimento);

/// <summary>
/// Um campo da ficha para os marcadores. <see cref="Marcador"/> sem chaves ("cpf"); <see cref="Valor"/> nulo quando falta;
/// <see cref="OndeCompletar"/> é a ficha do paciente, para completar sem sair do fluxo.
/// </summary>
public sealed record CampoDaFicha(string Marcador, string Rotulo, string? Valor, bool Falta, string? OndeCompletar);

/// <summary>Os dados da ficha que os documentos usam, e o que falta nela.</summary>
public sealed record FichaNoDocumento(Guid PacienteId, string Nome, IReadOnlyList<CampoDaFicha> Campos)
{
    public IReadOnlyList<CampoDaFicha> Faltando => Campos.Where(c => c.Falta).ToList();

    /// <summary>
    /// Os valores para <see cref="MarcadoresDoDocumento.Preencher"/>: a ficha mais o assinante, a data, o CID (só o autorizado:
    /// sem autorização, passe nulo), os dias do atestado e os exames do pedido. A prévia e a emissão usam este mesmo dicionário.
    /// </summary>
    public IReadOnlyDictionary<string, string?> Valores(string? profissional, DateOnly data, string? cidAutorizado = null, int? dias = null,
        IEnumerable<string>? exames = null)
    {
        var v = Campos.ToDictionary(c => MarcadoresDoDocumento.Chave(c.Marcador), c => c.Valor, StringComparer.Ordinal);
        v[MarcadoresDoDocumento.Profissional] = profissional;
        v[MarcadoresDoDocumento.Data] = data.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        v[MarcadoresDoDocumento.Cid] = cidAutorizado;
        v[MarcadoresDoDocumento.Dias] = dias is { } d ? (d == 1 ? "1 (um) dia" : $"{d} dias") : null;
        v[MarcadoresDoDocumento.Exames] = exames is null ? null : string.Join('\n', exames.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim())) is { Length: > 0 } s ? s : null;
        return v;
    }
}

/// <summary>
/// O texto do modelo JÁ com os dados do paciente escritos (dono, 27/11/2026: nenhuma chave em tela), e o que falta na ficha À
/// PARTE, para o aviso ao lado ("Falta o CPF na ficha · Completar"). O texto nunca tem chave nem "[falta".
/// </summary>
public sealed record TextoPreparado(string Texto, IReadOnlyList<CampoDaFicha> Faltando);

/// <summary>
/// Duplicar: o documento antigo como rascunho do fluxo. Nada é gravado; emitir passa pelas regras de hoje. v119 ("Corrigir"):
/// <paramref name="Medidas"/> são as medidas guardadas do laudo; <paramref name="CorrigeId"/> e <paramref name="CorrigeNumero"/>, o documento
/// que a emissão vai SUBSTITUIR (nulos no Duplicar).
/// </summary>
public sealed record RascunhoDoDocumento(Guid PacienteId, TipoNaCentral Tipo, string Titulo, string? Texto, string? Especialidade, string? Cid,
    IReadOnlyList<string> Itens, int? Dias, Guid? AssinanteId, IReadOnlyList<MedidaDoLaudo>? Medidas = null, Guid? CorrigeId = null, string? CorrigeNumero = null,
    Guid? AtendimentoId = null);

/// <summary>Um documento emitido em nome do profissional logado (o aviso do sino e a lista dele).</summary>
public sealed record DocumentoEmMeuNome(Guid Id, string Numero, string Codigo, TipoNaCentral Tipo, string Titulo, string Paciente,
    string EmitidoPorNome, DateTimeOffset EmitidoEm, SituacaoNaCentral Situacao, bool Visto);

/// <summary>
/// Os documentos profissionais (dono, 26/11/2026; Shared/CDML/documentos-pro/CONTRATOS.md): quem assina, os campos da ficha, o
/// duplicar, e o lado do profissional (os emitidos em seu nome: ver e cancelar com motivo). A emissão é a dos serviços de sempre,
/// com o assinanteId.
/// </summary>
public interface IDocumentosProfissionais
{
    Task<QuemAssina> AssinantesAsync(Guid pacienteId, CancellationToken ct = default);

    Task<FichaNoDocumento?> FichaAsync(Guid pacienteId, Guid? atendimentoId, CancellationToken ct = default);

    Task<RascunhoDoDocumento?> DuplicarAsync(Guid documentoNaCentralId, CancellationToken ct = default);

    /// <summary>
    /// v119, "Corrigir": o documento válido como rascunho, com o mesmo assinante e as medidas do laudo, marcado para substituir o
    /// antigo na emissão (<see cref="CorrecaoDoDocumento"/>). <paramref name="documentoId"/>: o id na central ou o da origem
    /// (o laudo do atendimento). Nulo quando a pessoa não corrige este documento (<c>PodeCorrigir</c>) ou ele já foi cancelado.
    /// </summary>
    Task<RascunhoDoDocumento?> CorrigirAsync(Guid documentoId, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentoEmMeuNome>> EmitidosEmMeuNomeAsync(bool soNaoVistos, CancellationToken ct = default);

    Task<Resultado> MarcarComoVistosAsync(CancellationToken ct = default);

    Task<Resultado> CancelarEmitidoEmMeuNomeAsync(Guid documentoNaCentralId, string motivo, CancellationToken ct = default);

    /// <summary>
    /// O texto (do modelo escolhido, ou já escrito) com os dados do paciente escritos, para o editor de texto puro da emissão.
    /// <paramref name="assinanteId"/>: quem assina (o {profissional}); nulo, o profissional logado. Dias, CID (só o autorizado) e
    /// exames valem para atestado e pedido. Nulo quando quem pede não emite documento.
    /// </summary>
    /// <summary>
    /// O cabeçalho do paciente para qualquer folha (laudo, atestado, receita, pedido): os dados de cadastro, não clínicos. Para quem
    /// emite, lê o prontuário ou atende no balcão; vazio para os outros. Com o atendimento, o convênio é o do horário (v122, B18).
    /// </summary>
    Task<IReadOnlyList<CampoDaFicha>> CabecalhoAsync(Guid pacienteId, Guid? atendimentoId = null, CancellationToken ct = default);

    Task<TextoPreparado?> PrepararTextoAsync(Guid pacienteId, string? texto, Guid? assinanteId = null, Guid? atendimentoId = null, int? dias = null,
        string? cidAutorizado = null, IReadOnlyList<string>? exames = null, CancellationToken ct = default);
}

/// <summary>A leitura da ficha para o cabeçalho da folha e para os modelos antigos, num lugar só (a prévia da tela e a emissão).</summary>
public static class FichaDoDocumento
{
    /// <summary>
    /// O cabeçalho do paciente em toda folha (dono, 27/11/2026): nome, idade, CPF, nascimento, sexo, endereço, convênio e carteirinha,
    /// na ordem da folha. O que a ficha não tem vem com Falta = true (a tela avisa fora da folha). Vazio se o paciente não existe.
    /// </summary>
    public static Task<IReadOnlyList<CampoDaFicha>> CabecalhoAsync(IDadosDoFinanceiro dados, Guid pacienteId, DateOnly hoje, CancellationToken ct) =>
        CabecalhoAsync(dados, pacienteId, null, hoje, ct);

    /// <summary>O cabeçalho da folha de um atendimento: o convênio é o do horário, e o particular diz "Particular" (v122, B18).</summary>
    public static async Task<IReadOnlyList<CampoDaFicha>> CabecalhoAsync(IDadosDoFinanceiro dados, Guid pacienteId, Guid? atendimentoId, DateOnly hoje,
        CancellationToken ct) =>
        (await LerAsync(dados, pacienteId, atendimentoId, hoje, ct).ConfigureAwait(false))?.Campos
            .Where(c => c.Marcador != MarcadoresDoDocumento.DataDoAtendimento).ToList() ?? [];

    public static async Task<FichaNoDocumento?> LerAsync(IDadosDoFinanceiro dados, Guid pacienteId, Guid? atendimentoId, DateOnly hoje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var c = await dados.PrimeiroAsync(dados.Ler<Contraparte>().Where(x => x.Id == pacienteId && x.Tipo == TipoDeContraparte.Paciente)
            .Select(x => new { x.Nome, x.Documento, x.Endereco }), ct).ConfigureAwait(false);
        if (c is null)
        {
            return null;
        }

        var f = await dados.PrimeiroAsync(dados.Ler<Paciente>().Where(x => x.Id == pacienteId).Select(x => new { x.NomeSocial, x.DataDeNascimento, x.Sexo }), ct)
            .ConfigureAwait(false);
        var carteirinha = await dados.PrimeiroAsync(
            from k in dados.Ler<CarteirinhaDoPaciente>()
            join cv in dados.Ler<ConvenioDeFaturamento>() on k.ConvenioId equals cv.Id
            join op in dados.Ler<Contraparte>() on cv.ContraparteId equals op.Id
            where k.PacienteId == pacienteId && k.Ativa
            orderby k.CriadaEm descending
            select new { op.Nome, k.Numero }, ct).ConfigureAwait(false);
        DateOnly? dataDoAtendimento = null;
        var atendidoParticular = false;
        if (atendimentoId is { } atId)
        {
            var ag = await dados.PrimeiroAsync(
                from at in dados.Ler<AtendimentoClinico>().Where(x => x.Id == atId && x.PacienteId == pacienteId)
                join a in dados.Ler<Agendamento>() on at.AgendamentoId equals a.Id
                select new { a.Data, a.ConvenioId }, ct).ConfigureAwait(false);
            dataDoAtendimento = ag?.Data;
            // v122 (B18): a folha de um atendimento particular diz "Particular", mesmo que o paciente tenha carteirinha.
            atendidoParticular = ag is { ConvenioId: null };
        }

        var ficha = $"/pacientes/{pacienteId}";
        var nome = Paciente.NomeParaChamar(c.Nome, f?.NomeSocial);
        string? cpf = null;
        if (!string.IsNullOrWhiteSpace(c.Documento))
        {
            try { cpf = DocumentoFiscal.Ler(c.Documento).Formatado; }
            catch (RegraVioladaException) { cpf = null; }
        }

        var sexo = f?.Sexo switch { SexoDoPaciente.Feminino => "Feminino", SexoDoPaciente.Masculino => "Masculino", _ => null };
        var nascimento = f?.DataDeNascimento;
        var convenio = carteirinha is null || atendidoParticular ? "Particular" : $"{carteirinha.Nome} · carteirinha {carteirinha.Numero}";
        CampoDaFicha Campo(string marcador, string rotulo, string? valor, bool daFicha = true) =>
            new(marcador, rotulo, valor, daFicha && string.IsNullOrWhiteSpace(valor), daFicha ? ficha : null);
        return new FichaNoDocumento(pacienteId, nome,
        [
            Campo(MarcadoresDoDocumento.Nome, "Nome do paciente", nome),
            Campo(MarcadoresDoDocumento.Idade, "Idade", nascimento is { } n && n <= hoje ? $"{Paciente.Idade(n, hoje)} anos" : null),
            Campo(MarcadoresDoDocumento.Cpf, "CPF", cpf),
            Campo(MarcadoresDoDocumento.Nascimento, "Data de nascimento", nascimento?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)),
            Campo(MarcadoresDoDocumento.Sexo, "Sexo", sexo),
            Campo(MarcadoresDoDocumento.Endereco, "Endereço", c.Endereco),
            Campo(MarcadoresDoDocumento.Convenio, "Convênio e carteirinha", convenio),
            Campo(MarcadoresDoDocumento.DataDoAtendimento, "Data do atendimento",
                dataDoAtendimento?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture), daFicha: false),
        ]);
    }
}

public sealed class DocumentosProfissionais(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IDocumentosProfissionais
{
    public const int MotivoMinimo = 5;

    public async Task<QuemAssina> AssinantesAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        var emNome = Usuario.Pode(PermissoesDoConsultorio.EmitirEmNome);
        if (eu is { } p && Usuario.Pode(PermissoesDoConsultorio.Atender))
        {
            // O profissional emite por si, sem escolha (mesmo que alguém lhe tenha dado a permissão de emitir em nome).
            var meu = await AssinantesDaClinicaAsync(x => x.Id == p.Id, ct).ConfigureAwait(false);
            return new QuemAssina(true, false, null, p.Id,
                meu.Count > 0 ? meu : [new AssinanteNaLista(p.Id, p.Nome, string.Empty, null, false)]);
        }

        if (!emNome || !Usuario.Pode(PermissoesDoConsultorio.Atender))
        {
            return new QuemAssina(false, false, "Documento clínico é emitido pelo profissional de saúde ou pelo Master, em nome dele.", null, []);
        }

        var ultimo = await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.PacienteId == pacienteId)
            .OrderByDescending(a => a.CriadoEm).Select(a => (Guid?)a.ProfissionalId), ct).ConfigureAwait(false);
        var lista = await AssinantesDaClinicaAsync(_ => true, ct).ConfigureAwait(false);
        lista = lista.Select(a => a with { DoUltimoAtendimento = a.ProfissionalId == ultimo })
            .OrderByDescending(a => a.DoUltimoAtendimento).ThenBy(a => a.Nome, StringComparer.CurrentCulture).ToList();
        var padrao = lista.FirstOrDefault(a => a.DoUltimoAtendimento)?.ProfissionalId;
        return new QuemAssina(lista.Count > 0, true, lista.Count == 0 ? "Nenhum profissional ativo com registro no conselho: cadastre em Faturamento › Profissionais." : null,
            padrao, lista);
    }

    private async Task<List<AssinanteNaLista>> AssinantesDaClinicaAsync(System.Linq.Expressions.Expression<Func<ProfissionalDaClinica, bool>> filtro, CancellationToken ct)
    {
        var ativos = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(filtro)
            .Where(p => p.Ativo && p.Conselho != "" && p.NumeroNoConselho != "")
            .Select(p => new { p.Id, p.Nome, p.Conselho, p.NumeroNoConselho, p.UfDoConselho, p.Especialidade }), ct).ConfigureAwait(false);
        return ativos.Select(p => new AssinanteNaLista(p.Id, p.Nome, $"{p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}", p.Especialidade, false))
            .OrderBy(a => a.Nome, StringComparer.CurrentCulture).ToList();
    }

    public async Task<FichaNoDocumento?> FichaAsync(Guid pacienteId, Guid? atendimentoId, CancellationToken ct = default)
    {
        // Quem pode emitir lê os dados de cadastro (não clínicos) para preencher o documento.
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender)
            || (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is null && !Usuario.Pode(PermissoesDoConsultorio.EmitirEmNome)))
        {
            return null;
        }

        return await FichaDoDocumento.LerAsync(Dados, pacienteId, atendimentoId, Hoje, ct).ConfigureAwait(false);
    }

    public async Task<RascunhoDoDocumento?> DuplicarAsync(Guid documentoNaCentralId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender))
        {
            return null;
        }

        var d = await Dados.PrimeiroAsync(Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(x => x.Id == documentoNaCentralId), ct).ConfigureAwait(false);
        if (d is null)
        {
            return null;
        }

        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        var rascunho = await RascunhoAsync(d, ct).ConfigureAwait(false);
        if (rascunho is null)
        {
            return null;
        }

        // O profissional duplica o que ele assinou; quem emite em nome (o Master) duplica qualquer um. A leitura fica registrada.
        var assinante = rascunho.AssinanteId;
        // Documento de antes (sem assinante gravado): vale quem o emitiu.
        var pode = eu is { } p
            ? assinante == p.Id || (assinante is null && d.EmitidoPorId == Usuario.Id)
            : Usuario.Pode(PermissoesDoConsultorio.EmitirEmNome);
        if (!pode)
        {
            return null;
        }

        RegistrarLeitura(d.PacienteId, OndeFoiLido.Documento, d.Id, $"Documento {d.Numero} duplicado");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return eu is null ? rascunho : rascunho with { AssinanteId = eu.Value.Id };
    }

    public async Task<RascunhoDoDocumento?> CorrigirAsync(Guid documentoId, CancellationToken ct = default)
    {
        var d = await Dados.PrimeiroAsync(Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(x => x.Id == documentoId || x.OrigemId == documentoId)
            .OrderBy(x => x.Id == documentoId ? 0 : 1), ct).ConfigureAwait(false);
        var eu = d is null ? null : (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false))?.Id;
        if (d is null || !PodeCorrigir(d, eu) || await RascunhoAsync(d, ct).ConfigureAwait(false) is not { } rascunho)
        {
            return null;
        }

        RegistrarLeitura(d.PacienteId, OndeFoiLido.Documento, d.Id, $"Documento {d.Numero} aberto para corrigir");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        // O novo herda o atendimento do original e sai pelo mesmo caminho de emissão (revisão da Qualidade, 11/12): o laudo do atendimento
        // corrigido pela Central continua no atendimento.
        return rascunho with { AssinanteId = d.AssinanteId ?? eu ?? rascunho.AssinanteId, CorrigeId = d.Id, CorrigeNumero = d.Numero, AtendimentoId = d.AtendimentoId };
    }

    private async Task<RascunhoDoDocumento?> RascunhoAsync(DocumentoNaCentralDeDocumentos d, CancellationToken ct)
    {
        switch (d.Tipo)
        {
            case TipoNaCentral.Receita:
                var p = await Dados.PrimeiroAsync(Dados.Ler<Prescricao>().Where(x => x.Id == d.OrigemId), ct).ConfigureAwait(false);
                return p is null ? null : new RascunhoDoDocumento(d.PacienteId, d.Tipo, "Receita", p.Orientacoes, null, null, p.Itens.ToList(), null, d.AssinanteId ?? p.ProfissionalId);
            case TipoNaCentral.Atestado:
                var a = await Dados.PrimeiroAsync(Dados.Ler<Atestado>().Where(x => x.Id == d.OrigemId), ct).ConfigureAwait(false);
                return a is null ? null : new RascunhoDoDocumento(d.PacienteId, d.Tipo, "Atestado médico", a.Observacao, null, a.Cid, [], a.Dias, d.AssinanteId);
            case TipoNaCentral.PedidoDeExame:
                var e = await Dados.PrimeiroAsync(Dados.Ler<PedidoDeExame>().Where(x => x.Id == d.OrigemId), ct).ConfigureAwait(false);
                return e is null ? null : new RascunhoDoDocumento(d.PacienteId, d.Tipo, d.Titulo, e.Indicacao, null, null, [e.Exame], null, d.AssinanteId ?? e.ProfissionalId);
            case TipoNaCentral.Laudo or TipoNaCentral.Encaminhamento or TipoNaCentral.TermoDeConsentimento or TipoNaCentral.ReceitaDeControleEspecial:
                var c = await Dados.PrimeiroAsync(Dados.Ler<DocumentoClinico>().Where(x => x.Id == d.OrigemId), ct).ConfigureAwait(false);
                return c is null ? null : new RascunhoDoDocumento(d.PacienteId, d.Tipo, c.Titulo, c.Texto, c.Especialidade, c.Cid, c.Itens.ToList(), null, d.AssinanteId ?? c.ProfissionalId,
                    c.Tipo == TipoDeDocumentoClinico.Laudo ? MedidasGuardadas.DoJson(c.Medidas) : null);
            default:
                // A declaração de comparecimento sai da chegada e da saída do dia: não se duplica.
                return null;
        }
    }

    public async Task<IReadOnlyList<DocumentoEmMeuNome>> EmitidosEmMeuNomeAsync(bool soNaoVistos, CancellationToken ct = default)
    {
        if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return [];
        }

        var consulta = Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(d => d.AssinanteId == eu.Id && d.EmitidoEmNome);
        if (soNaoVistos)
        {
            consulta = consulta.Where(d => d.VistoPeloAssinanteEm == null && d.CanceladoEm == null);
        }

        var linhas = await Dados.ListarAsync(
            from d in consulta
            join c in Dados.Ler<Contraparte>() on d.PacienteId equals c.Id
            orderby d.EmitidoEm descending
            select new { Doc = d, Paciente = c.Nome }, ct).ConfigureAwait(false);
        return linhas.Select(l => new DocumentoEmMeuNome(l.Doc.Id, l.Doc.Numero, l.Doc.Codigo, l.Doc.Tipo, l.Doc.Titulo, l.Paciente, l.Doc.EmitidoPorNome,
            l.Doc.EmitidoEm, l.Doc.Situacao, l.Doc.VistoPeloAssinanteEm is not null)).ToList();
    }

    public Task<Resultado> MarcarComoVistosAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var naoVistos = await Dados.ListarAsync(Dados.Consultar<DocumentoNaCentralDeDocumentos>()
                .Where(d => d.AssinanteId == eu.Id && d.EmitidoEmNome && d.VistoPeloAssinanteEm == null), ct).ConfigureAwait(false);
            foreach (var d in naoVistos)
            {
                d.MarcarVisto(Agora);
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<CampoDaFicha>> CabecalhoAsync(Guid pacienteId, Guid? atendimentoId = null, CancellationToken ct = default) =>
        Usuario.Pode(PermissoesDoConsultorio.Atender) || Usuario.Pode(PermissoesDoConsultorio.VerProntuario)
            || Usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes) || Usuario.Pode(Recepcao.PermissoesDaRecepcao.Ver)
            ? await FichaDoDocumento.CabecalhoAsync(Dados, pacienteId, atendimentoId, Hoje, ct).ConfigureAwait(false)
            : [];

    public async Task<TextoPreparado?> PrepararTextoAsync(Guid pacienteId, string? texto, Guid? assinanteId = null, Guid? atendimentoId = null, int? dias = null,
        string? cidAutorizado = null, IReadOnlyList<string>? exames = null, CancellationToken ct = default)
    {
        var ficha = await FichaAsync(pacienteId, atendimentoId, ct).ConfigureAwait(false);
        if (ficha is null)
        {
            return null;
        }

        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        var quem = assinanteId is { } a && a != eu?.Id && Usuario.Pode(PermissoesDoConsultorio.EmitirEmNome)
            ? await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == a).Select(p => p.Nome), ct).ConfigureAwait(false)
            : eu?.Nome;
        var preenchido = MarcadoresDoDocumento.Preencher(texto, ficha.Valores(quem, Hoje, cidAutorizado, dias, exames));
        var faltando = ficha.Faltando.Where(f => preenchido.Faltando.Contains(MarcadoresDoDocumento.RotuloDe(f.Marcador), StringComparer.Ordinal)).ToList();
        return new TextoPreparado(preenchido.Texto, faltando);
    }

    public Task<Resultado> CancelarEmitidoEmMeuNomeAsync(Guid documentoNaCentralId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var d = await ObterAsync(Dados.Consultar<DocumentoNaCentralDeDocumentos>().Where(x => x.Id == documentoNaCentralId),
                "Documento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (d.AssinanteId != eu.Id)
            {
                throw new SemPermissaoException("Só o profissional que assina cancela o documento emitido em nome dele.");
            }

            if ((motivo ?? string.Empty).Trim().Length < MotivoMinimo)
            {
                throw new RegraVioladaException("Diga o motivo do cancelamento (por exemplo: não autorizei, dado errado).", "motivo");
            }

            d.Cancelar(motivo, AutorClinico, Agora);
            d.MarcarVisto(Agora);
            Auditar("documento.cancelado-pelo-assinante", nameof(DocumentoNaCentralDeDocumentos), d.Id,
                $"Documento cancelado pelo assinante, {d.ProfissionalNome}: {RotulosDosDocumentos.Rotulo(d.Tipo)} nº {d.Numero} (código {d.Codigo})"
                + (d.EmitidoEmNome ? $", emitido em nome dele por {d.EmitidoPorNome}" : string.Empty), d.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
