using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// As leituras do consultório e da ficha do paciente. A regra do prontuário (LGPD) mora em <see cref="BaseDoConsultorio"/>:
/// quem não lê o prontuário recebe nulo (atendimento, anexo) ou a versão administrativa (histórico).
/// </summary>
public sealed class ConsultasDoConsultorio(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos arquivos)
    : BaseDoConsultorio(dados, usuario, relogio), IConsultasDoConsultorio
{
    private const int TrechoMaximo = 160;

    public Task<bool> LeProntuarioAsync(CancellationToken ct = default) => LeProntuarioInternoAsync(ct);

    public async Task<FilaDoConsultorio> FilaAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoConsultorio.Atender);
        var hoje = Hoje;
        var vista = await EmVistaAsync(ct).ConfigureAwait(false);
        if (vista.Nenhum)
        {
            return new FilaDoConsultorio(false, null, null, hoje, []);
        }

        var doProfissional = vista.ProfissionalId;
        var nomes = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(x => new { x.Id, x.Nome }), ct).ConfigureAwait(false);
        var nomeDe = nomes.ToDictionary(x => x.Id, x => x.Nome);
        var linhas = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => (doProfissional == null || a.ProfissionalId == doProfissional) && a.Data == hoje && a.ChegouEm != null
                && (a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento || a.Situacao == SituacaoDoAgendamento.Atendido))
            join c in Dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join at in Dados.Ler<AtendimentoClinico>() on a.Id equals at.AgendamentoId into ats
            from at in ats.DefaultIfEmpty()
            select new
            {
                A = a, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, Nascimento = f == null ? null : f.DataDeNascimento, At = at,
            }, ct).ConfigureAwait(false);

        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var comSala = linhas.Where(l => l.A.SalaId is not null).Select(l => l.A.SalaId!.Value).Distinct().ToList();
        var salas = comSala.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<SalaDeAtendimento>().Where(s => comSala.Contains(s.Id)).Select(s => new { s.Id, s.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Nome);
        var agora = Agora;
        // v120: "Devolver à espera" no Meu dia: só no atendimento aberto do próprio usuário (o B22 deixa um por vez), lido um a um.
        var vazios = new HashSet<Guid>();
        if (Usuario.Pode(PermissoesDoConsultorio.DevolverAtendimentoAEspera))
        {
            foreach (var aberto in linhas.Where(l => l.At is { Situacao: SituacaoDoAtendimentoClinico.EmAtendimento } && vista.EhDoUsuario(l.A.ProfissionalId)).Select(l => l.At!))
            {
                if ((await OQueTemNoAtendimento.LerAsync(Dados, aberto, ct).ConfigureAwait(false)).Count == 0) vazios.Add(aberto.Id);
            }
        }

        var resultado = linhas
            .Select(l =>
            {
                var a = l.A;
                var situacao = Situacao(a, l.At);
                var ate = a.ChamadoEm ?? (situacao == SituacaoDoAtendimentoClinico.Aguardando ? agora : a.AtendimentoIniciadoEm ?? agora);
                var espera = Math.Max(0, (int)(ate - a.ChegouEm!.Value).TotalMinutes);
                return new LinhaDaFilaDoConsultorio(a.Id, l.At?.Id, a.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial),
                    l.Nascimento is { } n ? Paciente.Idade(n, hoje) : null, a.Inicio, a.SemHorario, Agendamento.Rotulo(a.Tipo), a.ConvenioId is null,
                    NomeDaForma(a, convenios), situacao, a.ChegouEm.Value, l.At?.ChamadoEm ?? a.ChamadoEm, a.Chamadas,
                    a.SalaId is { } s ? salas.GetValueOrDefault(s) : null, espera,
                    (int)RegrasDaFila.Nivel(l.Nascimento, a.Prioridade, hoje), RegrasDaFila.Motivos(l.Nascimento, a.Prioridade, hoje),
                    nomeDe.GetValueOrDefault(a.ProfissionalId), vista.EhDoUsuario(a.ProfissionalId), l.At is { } aberto && vazios.Contains(aberto.Id));
            })

            // Primeiro quem está com o profissional, depois quem foi chamado, quem espera (prioridade legal e chegada), e os finalizados por último.
            .OrderBy(l => Ordem(l.Situacao)).ThenByDescending(l => l.NivelDePrioridade).ThenBy(l => l.ChegouEm)
            .ToList();
        return new FilaDoConsultorio(true, vista.ProfissionalId, vista.Todos ? "Todos os profissionais" : vista.Nome, hoje, resultado, vista.Todos);
    }

    public async Task<AtendimentoNaTela?> AtendimentoAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        // Quem vê o consultório de todos (o Master) lê sem ser profissional: só escreve quem atendeu (PodeEscrever abaixo).
        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        var at = await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(x => x.Id == atendimentoId), ct).ConfigureAwait(false);
        if (at is null)
        {
            return null;
        }

        RegistrarLeitura(at.PacienteId, OndeFoiLido.Atendimento, at.Id, "Atendimento");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == at.AgendamentoId), ct).ConfigureAwait(false);
        var (paciente, idade) = await PacienteAsync(at.PacienteId, ct).ConfigureAwait(false);
        var prof = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == at.ProfissionalId), ct).ConfigureAwait(false);
        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);

        var adendos = await Dados.ListarAsync(Dados.Ler<AdendoDaEvolucao>().Where(x => x.AtendimentoId == at.Id).OrderBy(x => x.Em), ct).ConfigureAwait(false);
        var prescricoes = await Dados.ListarAsync(Dados.Ler<Prescricao>().Where(x => x.AtendimentoId == at.Id).OrderBy(x => x.EmitidaEm), ct).ConfigureAwait(false);
        var atestados = await Dados.ListarAsync(Dados.Ler<Atestado>().Where(x => x.AtendimentoId == at.Id).OrderBy(x => x.EmitidoEm), ct).ConfigureAwait(false);
        var exames = await Dados.ListarAsync(Dados.Ler<PedidoDeExame>().Where(x => x.AtendimentoId == at.Id).OrderBy(x => x.PedidoEm), ct).ConfigureAwait(false);
        var anexos = await Dados.ListarAsync(Dados.Ler<AnexoDoPaciente>().Where(x => x.AtendimentoId == at.Id && x.ApagadoEm == null).OrderBy(x => x.EnviadoEm), ct).ConfigureAwait(false);
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        // O sexo da ficha, para as calculadoras (o clearance muda na mulher); "não informado" a tela pede, nunca adivinha.
        var sexo = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(p => p.Id == at.PacienteId).Select(p => (SexoDoPaciente?)p.Sexo), ct).ConfigureAwait(false);

        return new AtendimentoNaTela(
            at.Id, at.AgendamentoId, at.PacienteId, paciente, idade, prof?.Nome ?? "Profissional", a?.Data ?? DateOnly.FromDateTime(at.CriadoEm.DateTime),
            a is null ? "Consulta" : Agendamento.Rotulo(a.Tipo), a?.ConvenioId is null, a is null ? null : NomeDaForma(a, convenios),
            at.Situacao, at.ChamadoEm, at.IniciadoEm, at.FinalizadoEm, at.Queixa, at.Anamnese, ParaTela(at), at.Evolucao, at.Cid, at.EvolucaoAlteradaEm,
            adendos.Select(x => new AdendoNaTela(x.Id, x.Texto, autor(x.AutorNome)!, x.Em)).ToList(),
            prescricoes.Select(x => new PrescricaoNaTela(x.Id, x.Itens, x.Orientacoes, autor(x.ProfissionalNome)!, x.EmitidaEm, RegistroNoConselho(prof))).ToList(),
            atestados.Select(x => AtestadoNaTela(x, paciente, prof, config, autor)).ToList(),
            exames.Select(x => new PedidoDeExameNaTela(x.Id, x.Exame, x.Indicacao, autor(x.ProfissionalNome)!, x.PedidoEm, RegistroNoConselho(prof))).ToList(),
            anexos.Select(ParaTela).ToList(),
            !at.Finalizado && eu is { } meu && at.ProfissionalId == meu.Id && Usuario.Pode(PermissoesDoConsultorio.Atender),
            a is null ? [] : RegrasDaFila.ParaQuemPrescreve(a.Prioridade),
            await AchadosAsync(at.Id, autor, ct).ConfigureAwait(false),
            at.Finalizado && eu is { } dono && at.ProfissionalId == dono.Id && Usuario.Pode(PermissoesDoConsultorio.Atender),
            sexo ?? SexoDoPaciente.NaoInformado, at.ProfissionalId,
            at.PacienteErradoEm is { } errado ? new MarcaDePacienteErrado(errado, autor(at.PacienteErradoPorNome) ?? at.PacienteErradoPorNome ?? "Profissional", at.MotivoDoPacienteErrado ?? string.Empty) : null,
            // v120: quem atende, hoje, com o atendimento aberto; se ainda está vazio, o serviço confere na hora do clique.
            !at.Finalizado && eu is { } quem && at.ProfissionalId == quem.Id && a?.Data == Hoje && Usuario.Pode(PermissoesDoConsultorio.DevolverAtendimentoAEspera)
                && at.Situacao is SituacaoDoAtendimentoClinico.EmAtendimento or SituacaoDoAtendimentoClinico.Chamado);
    }

    public async Task<HistoricoDoPaciente?> HistoricoAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var prontuario = await LeProntuarioInternoAsync(ct).ConfigureAwait(false);
        if (!prontuario && !Usuario.Pode(PermissoesDaRecepcao.Ver))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoConsultorio.VerProntuario));
        }

        if (!await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId), ct).ConfigureAwait(false))
        {
            return null;
        }

        var (paciente, _) = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);

        // O que todos veem: os atendimentos (atendido na recepção ou com atendimento aberto no consultório), com data e profissional.
        var atendidos = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId)
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            join at in Dados.Ler<AtendimentoClinico>() on a.Id equals at.AgendamentoId into ats
            from at in ats.DefaultIfEmpty()
            where a.Situacao == SituacaoDoAgendamento.Atendido || at != null
            select new { A = a, Profissional = p.Nome, At = at }, ct).ConfigureAwait(false);

        var itens = new List<ItemDoHistorico>();
        foreach (var x in atendidos)
        {
            var em = x.At?.FinalizadoEm ?? x.A.AtendidoEm ?? x.At?.IniciadoEm ?? x.A.ChegouEm ?? x.A.CriadoEm;
            var titulo = $"{Agendamento.Rotulo(x.A.Tipo)} com {x.Profissional}" + (x.At is { Finalizado: false } ? " · em aberto" : string.Empty)
                + (x.At?.ImportadoDe is { } origem ? " · " + DocumentoImportado.Selo(origem) : string.Empty)
                // v118 (A7): a visita fica; o registro dela foi retirado (lançado no paciente errado).
                + (x.At?.PacienteErradoEm is not null ? " · registro retirado (paciente errado)" : string.Empty);
            itens.Add(new ItemDoHistorico(TipoNoHistorico.Atendimento, x.A.Id, x.At?.Id, em, titulo, prontuario ? Trecho(x.At?.Evolucao) : null, x.Profissional,
                x.At is { Finalizado: false }));
        }

        // As faltas (linha do tempo, 22/11/2026): administrativas, todos que veem o histórico veem.
        var faltas = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Situacao == SituacaoDoAgendamento.Faltou)
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { A = a, Profissional = p.Nome }, ct).ConfigureAwait(false);
        foreach (var f in faltas)
        {
            var em = f.A.FaltaEm ?? new DateTimeOffset(f.A.Data.ToDateTime(f.A.Inicio), Agora.Offset);
            itens.Add(new ItemDoHistorico(TipoNoHistorico.Falta, f.A.Id, null, em, $"Faltou: {Agendamento.Rotulo(f.A.Tipo)} com {f.Profissional}",
                $"{f.A.Data.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)} às {f.A.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}", f.Profissional));
        }

        ResumoClinico? resumo = null;
        if (prontuario)
        {
            await AcrescentarProntuarioAsync(pacienteId, itens, ct).ConfigureAwait(false);
            var r = await Dados.PrimeiroAsync(Dados.Ler<ResumoClinicoDoPaciente>().Where(x => x.Id == pacienteId), ct).ConfigureAwait(false);
            var ultima = atendidos.Where(x => x.A.Situacao == SituacaoDoAgendamento.Atendido || x.At is { Finalizado: true })
                .OrderByDescending(x => x.A.Data).ThenByDescending(x => x.A.Inicio).FirstOrDefault();
            // As alergias vêm da lista estruturada (as ativas); o texto livre antigo virou um item dela na migração.
            var alergias = await Dados.ListarAsync(Dados.Ler<ProblemaDoPaciente>()
                .Where(x => x.PacienteId == pacienteId && x.Tipo == TipoDeProblema.Alergia && x.Situacao == SituacaoDoProblema.Ativo)
                .OrderBy(x => x.RegistradoEm).Select(x => x.Descricao), ct).ConfigureAwait(false);
            resumo = new ResumoClinico(ultima?.A.Data, ultima?.Profissional, alergias.Count == 0 ? null : string.Join("; ", alergias), r?.MedicamentosEmUso,
                r?.AtualizadoEm, r?.AtualizadoPorNome);
            RegistrarLeitura(pacienteId, OndeFoiLido.Historico, null, "Histórico");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }

        return new HistoricoDoPaciente(pacienteId, paciente, prontuario, resumo, itens.OrderByDescending(i => i.Em).ToList());
    }

    public async Task<DocumentoImportadoNaTela?> DocumentoImportadoAsync(Guid documentoId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        var d = await Dados.PrimeiroAsync(Dados.Ler<DocumentoImportado>().Where(x => x.Id == documentoId), ct).ConfigureAwait(false);
        if (d is null)
        {
            return null;
        }

        var (paciente, idade) = await PacienteAsync(d.PacienteId, ct).ConfigureAwait(false);
        // O profissional do documento (o do atendimento importado, quando o documento não diz): o registro vai no carimbo.
        var profissionalId = d.ProfissionalId ?? (d.AtendimentoId is { } atId
            ? await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.Id == atId).Select(a => (Guid?)a.ProfissionalId), ct).ConfigureAwait(false)
            : null);
        var prof = profissionalId is { } pid ? await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pid), ct).ConfigureAwait(false) : null;
        RegistrarLeitura(d.PacienteId, OndeFoiLido.Documento, d.Id, "Documento importado");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return new DocumentoImportadoNaTela(d.Id, d.PacienteId, paciente, idade, d.Tipo, d.Titulo, d.Texto, d.Em, d.AutorNome, DocumentoImportado.Selo(d.Sistema),
            RegistroNaAssinatura(prof));
    }

    public async Task<IReadOnlyList<AnexoNaTela>> AnexosAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var acesso = await AcessoAosAnexosAsync(ct).ConfigureAwait(false);
        if (acesso == AcessoAosAnexos.Nenhum)
        {
            return [];
        }

        var soTrazidos = acesso == AcessoAosAnexos.SoTrazidos;
        var lista = await Dados.ListarAsync(Dados.Ler<AnexoDoPaciente>().Where(a => a.PacienteId == pacienteId && a.ApagadoEm == null && (!soTrazidos || a.AgendamentoId != null))
            .OrderByDescending(a => a.EnviadoEm), ct).ConfigureAwait(false);
        return lista.Select(ParaTela).ToList();
    }

    public async Task<ArquivoDoAnexo?> AbrirAnexoAsync(Guid anexoId, CancellationToken ct = default)
    {
        var acesso = await AcessoAosAnexosAsync(ct).ConfigureAwait(false);
        if (acesso == AcessoAosAnexos.Nenhum)
        {
            return null;
        }

        var soTrazidos = acesso == AcessoAosAnexos.SoTrazidos;
        var a = await Dados.PrimeiroAsync(Dados.Ler<AnexoDoPaciente>().Where(x => x.Id == anexoId && x.ApagadoEm == null && (!soTrazidos || x.AgendamentoId != null)), ct)
            .ConfigureAwait(false);
        if (a is null)
        {
            return null;
        }

        RegistrarLeitura(a.PacienteId, OndeFoiLido.Anexo, a.Id, "Anexo");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        var conteudo = await arquivos.AbrirAsync(a.Chave, ct).ConfigureAwait(false);
        return conteudo is null ? null : new ArquivoDoAnexo(conteudo, a.NomeOriginal, a.TipoDeConteudo);
    }

    public async Task<IReadOnlyList<ModeloDePrescricaoNaTela>> ModelosAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) || await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return [];
        }

        var lista = await Dados.ListarAsync(Dados.Ler<ModeloDePrescricao>().Where(m => m.ProfissionalId == eu.Id && m.Ativo).OrderBy(m => m.Nome), ct).ConfigureAwait(false);
        return lista.Select(m => new ModeloDePrescricaoNaTela(m.Id, m.Nome, m.Itens, m.Orientacoes)).ToList();
    }

    /// <summary>
    /// A folha de um documento emitido SEM atendimento (receita, atestado ou pedido de exame; Documentos › Novo documento): a mesma
    /// leitura da folha do atendimento, só com esse documento, para a página limpa de impressão. Nulo quando não existe, é de
    /// atendimento, ou quem lê não lê o prontuário. A leitura fica no registro de leituras (LGPD).
    /// </summary>
    public async Task<AtendimentoNaTela?> FolhaSemAtendimentoAsync(string documento, Guid documentoId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        Guid pacienteId;
        Guid? profissionalId;
        DateTimeOffset em;
        DateOnly data;
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        IReadOnlyList<PrescricaoNaTela> receitas = [];
        IReadOnlyList<PedidoDeExameNaTela> exames = [];
        Atestado? atestado = null;
        switch (documento)
        {
            case "receita":
                var r = await Dados.PrimeiroAsync(Dados.Ler<Prescricao>().Where(x => x.Id == documentoId && x.AtendimentoId == null), ct).ConfigureAwait(false);
                if (r is null) return null;
                (pacienteId, profissionalId, em) = (r.PacienteId, r.ProfissionalId, r.EmitidaEm);
                break;
            case "exames":
                var e = await Dados.PrimeiroAsync(Dados.Ler<PedidoDeExame>().Where(x => x.Id == documentoId && x.AtendimentoId == null), ct).ConfigureAwait(false);
                if (e is null) return null;
                (pacienteId, profissionalId, em) = (e.PacienteId, e.ProfissionalId, e.PedidoEm);
                break;
            case "atestado":
                atestado = await Dados.PrimeiroAsync(Dados.Ler<Atestado>().Where(x => x.Id == documentoId && x.AtendimentoId == null), ct).ConfigureAwait(false);
                if (atestado is null) return null;
                // O atestado guarda o nome de quem assinou; o profissional (para o registro no conselho) vem de quem emitiu na central.
                profissionalId = await Dados.PrimeiroAsync(
                    from d in Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(d => d.OrigemId == documentoId)
                    join a in Dados.Ler<AgendaDoProfissional>() on d.EmitidoPorId equals a.UsuarioId
                    select (Guid?)a.Id, ct).ConfigureAwait(false);
                (pacienteId, em) = (atestado.PacienteId, atestado.EmitidoEm);
                break;
            default:
                return null;
        }

        data = DateOnly.FromDateTime(Formato(em));
        var prof = profissionalId is { } pid ? await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pid), ct).ConfigureAwait(false) : null;
        if (documento == "receita")
        {
            var r = await Dados.PrimeiroAsync(Dados.Ler<Prescricao>().Where(x => x.Id == documentoId), ct).ConfigureAwait(false);
            receitas = [new PrescricaoNaTela(r!.Id, r.Itens, r.Orientacoes, autor(r.ProfissionalNome)!, r.EmitidaEm, RegistroNoConselho(prof))];
        }
        else if (documento == "exames")
        {
            var x = await Dados.PrimeiroAsync(Dados.Ler<PedidoDeExame>().Where(p => p.Id == documentoId), ct).ConfigureAwait(false);
            exames = [new PedidoDeExameNaTela(x!.Id, x.Exame, x.Indicacao, autor(x.ProfissionalNome)!, x.PedidoEm, RegistroNoConselho(prof))];
        }

        var (paciente, idade) = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        RegistrarLeitura(pacienteId, OndeFoiLido.Documento, documentoId, "Documento sem atendimento");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        var profissional = prof?.Nome ?? autor(atestado?.ProfissionalNome) ?? "Profissional";
        return new AtendimentoNaTela(documentoId, Guid.Empty, pacienteId, paciente, idade, profissional, data, "Documento", true, null,
            SituacaoDoAtendimentoClinico.Finalizado, null, null, em, null, null, SinaisVitais.Nenhum, null, null, null, [],
            receitas, atestado is null ? [] : [AtestadoNaTela(atestado, paciente, prof, config, autor)], exames, [], false, ProfissionalId: prof?.Id);
    }

    private static DateTime Formato(DateTimeOffset em) => TimeZoneInfo.ConvertTime(em, FusoDaClinica).DateTime;

    private static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public async Task<MapaDoPaciente?> MapaDoPacienteAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        var at = await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(x => x.Id == atendimentoId), ct).ConfigureAwait(false);
        if (at is null)
        {
            return null;
        }

        var pid = at.PacienteId;
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        var tipos = (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.RegiaoDoCorpo != null), ct).ConfigureAwait(false)).ToDictionary(t => t.Id);
        var ids = tipos.Keys.ToList();
        var resultados = await Dados.ListarAsync(Dados.Ler<ResultadoDeExame>().Where(r => r.PacienteId == pid && ids.Contains(r.TipoDeExameId)), ct).ConfigureAwait(false);
        var pedidos = await Dados.ListarAsync(Dados.Ler<PedidoDeExame>().Where(p => p.PacienteId == pid && p.TipoDeAtendimentoId != null && ids.Contains(p.TipoDeAtendimentoId!.Value)), ct)
            .ConfigureAwait(false);

        var exames = new List<ExameDaRegiao>();
        exames.AddRange(resultados.Select(r => new ExameDaRegiao(r.Id, tipos[r.TipoDeExameId].RegiaoDoCorpo!, tipos[r.TipoDeExameId].Nome, r.RealizadoEm,
            r.LaudadoPor ?? autor(r.RegistradoPorNome), r.Resumo, r.Valor, tipos[r.TipoDeExameId].UnidadeDaSerie, false)));
        exames.AddRange(pedidos.Select(p => new ExameDaRegiao(p.Id, tipos[p.TipoDeAtendimentoId!.Value].RegiaoDoCorpo!, p.Exame,
            MapaDoPacienteMontado.DiaNaClinica(p.PedidoEm), autor(p.ProfissionalNome), p.Indicacao, null, null, true)));
        var ultimos = MapaDoPacienteMontado.Ultimos(exames);
        var series = MapaDoPacienteMontado.Series(resultados, tipos);
        var evolucoes = await EvolucoesNoMapaAsync(pid, at.Id, autor, ct).ConfigureAwait(false);
        var cadastro = tipos.Values.Where(t => t.Ativo).OrderBy(t => t.Nome, StringComparer.CurrentCulture)
            .Select(t => new ExameNoMapa(t.Id, t.Nome, t.RegiaoDoCorpo!, t.MedidaDaSerie, t.UnidadeDaSerie)).ToList();
        return new MapaDoPaciente(ultimos, series, evolucoes, cadastro);
    }

    /// <summary>As outras evoluções do paciente com exame por região, da mais nova para a mais antiga.</summary>
    private async Task<IReadOnlyList<EvolucaoNoMapa>> EvolucoesNoMapaAsync(Guid pacienteId, Guid atual, Func<string?, string?> autor, CancellationToken ct)
    {
        var achados = await Dados.ListarAsync(Dados.Ler<AchadoPorRegiao>().Where(x => x.PacienteId == pacienteId && x.AtendimentoId != atual), ct).ConfigureAwait(false);
        if (achados.Count == 0)
        {
            return [];
        }

        var adendos = await Dados.ListarAsync(Dados.Ler<AdendoAoExamePorRegiao>().Where(x => x.PacienteId == pacienteId && x.AtendimentoId != atual), ct).ConfigureAwait(false);
        var idsAt = achados.Select(x => x.AtendimentoId).Distinct().ToList();
        var ats = await Dados.ListarAsync(Dados.Ler<AtendimentoClinico>().Where(x => idsAt.Contains(x.Id)), ct).ConfigureAwait(false);
        var idsProf = ats.Select(x => x.ProfissionalId).Distinct().ToList();
        var profs = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => idsProf.Contains(p.Id)), ct).ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome);
        return ats.Select(a => new EvolucaoNoMapa(a.Id, a.FinalizadoEm ?? a.IniciadoEm ?? a.CriadoEm, profs.GetValueOrDefault(a.ProfissionalId, "Profissional"), a.Queixa,
                MapaDoPacienteMontado.NaOrdem(achados.Where(x => x.AtendimentoId == a.Id), adendos.Where(x => x.AtendimentoId == a.Id), autor)))
            .OrderByDescending(e => e.Em).ToList();
    }

    /// <summary>O exame por região do atendimento, na ordem do corpo (mapa do corpo).</summary>
    private async Task<IReadOnlyList<AchadoPorRegiaoNaTela>> AchadosAsync(Guid atendimentoId, Func<string?, string?> autor, CancellationToken ct)
    {
        var achados = await Dados.ListarAsync(Dados.Ler<AchadoPorRegiao>().Where(x => x.AtendimentoId == atendimentoId), ct).ConfigureAwait(false);
        var adendos = await Dados.ListarAsync(Dados.Ler<AdendoAoExamePorRegiao>().Where(x => x.AtendimentoId == atendimentoId), ct).ConfigureAwait(false);
        return MapaDoPacienteMontado.NaOrdem(achados, adendos, autor);
    }

    /// <summary>O atestado como a tela e o papel mostram. Uma montagem só (a emissão e a leitura usam a mesma).</summary>
    internal static AtestadoNaTela AtestadoNaTela(Atestado e, string paciente, ProfissionalDaClinica? prof, ConfiguracaoDoFinanceiro config,
        Func<string?, string?>? autor = null) =>
        new(e.Id, e.Codigo, paciente, e.Data, e.Dias, e.Cid, e.Observacao, autor?.Invoke(e.ProfissionalNome) ?? e.ProfissionalNome, RegistroNoConselho(prof),
            config.NomeDaClinica ?? config.RazaoSocial ?? "Clínica", e.EmitidoEm);

    /// <summary>
    /// O registro no carimbo da folha (evolução e documento importado; Chefe, 24/11/2026): "CRM 123/RJ" como nas outras folhas;
    /// nulo para o profissional que veio incompleto da importação ("A INFORMAR"): aí o carimbo leva só o nome.
    /// </summary>
    internal static string? RegistroNaAssinatura(ProfissionalDaClinica? prof) => prof is null || prof.Incompleto ? null : RegistroNoConselho(prof);

    /// <summary>O registro no conselho como vai no papel ("CRM 123/RJ"). Um lugar só para atestado, receita e pedido de exame (B34).</summary>
    internal static string? RegistroNoConselho(ProfissionalDaClinica? prof) =>
        prof is null ? null : $"{prof.Conselho} {prof.NumeroNoConselho}/{prof.UfDoConselho}";

    private async Task AcrescentarProntuarioAsync(Guid pacienteId, List<ItemDoHistorico> itens, CancellationToken ct)
    {
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        var adendos = await Dados.ListarAsync(
            from d in Dados.Ler<AdendoDaEvolucao>()
            join at in Dados.Ler<AtendimentoClinico>().Where(a => a.PacienteId == pacienteId) on d.AtendimentoId equals at.Id
            select d, ct).ConfigureAwait(false);
        itens.AddRange(adendos.Select(d => new ItemDoHistorico(TipoNoHistorico.Adendo, d.Id, d.AtendimentoId, d.Em, "Adendo à evolução", Trecho(d.Texto), autor(d.AutorNome)!)));

        var prescricoes = await Dados.ListarAsync(Dados.Ler<Prescricao>().Where(p => p.PacienteId == pacienteId), ct).ConfigureAwait(false);
        itens.AddRange(prescricoes.Select(p => new ItemDoHistorico(TipoNoHistorico.Prescricao, p.Id, p.AtendimentoId, p.EmitidaEm,
            $"Prescrição ({p.Itens.Count} {(p.Itens.Count == 1 ? "item" : "itens")})", Trecho(string.Join(" · ", p.Itens)), autor(p.ProfissionalNome)!)));

        var atestados = await Dados.ListarAsync(Dados.Ler<Atestado>().Where(a => a.PacienteId == pacienteId), ct).ConfigureAwait(false);
        itens.AddRange(atestados.Select(a => new ItemDoHistorico(TipoNoHistorico.Atestado, a.Id, a.AtendimentoId, a.EmitidoEm,
            a.Dias == 0 ? "Atestado (período do atendimento)" : $"Atestado de {a.Dias} {(a.Dias == 1 ? "dia" : "dias")}", a.Cid, autor(a.ProfissionalNome)!)));

        var exames = await Dados.ListarAsync(Dados.Ler<PedidoDeExame>().Where(p => p.PacienteId == pacienteId), ct).ConfigureAwait(false);
        itens.AddRange(exames.Select(p => new ItemDoHistorico(TipoNoHistorico.PedidoDeExame, p.Id, p.AtendimentoId, p.PedidoEm, $"Exame: {p.Exame}", Trecho(p.Indicacao), autor(p.ProfissionalNome)!)));

        var anexos = await Dados.ListarAsync(Dados.Ler<AnexoDoPaciente>().Where(a => a.PacienteId == pacienteId && a.ApagadoEm == null), ct).ConfigureAwait(false);
        // v100: o exame trazido para um horário diz que veio da recepção (a linha do tempo e a ficha mostram os antigos também).
        itens.AddRange(anexos.Select(a => new ItemDoHistorico(TipoNoHistorico.Anexo, a.Id, a.AtendimentoId,
            a.DataDoDocumento is { } d ? new DateTimeOffset(d.ToDateTime(TimeOnly.MinValue), a.EnviadoEm.Offset) : a.EnviadoEm,
            $"{(a.AgendamentoId is null ? RotulosDoConsultorio.Rotulo(a.Tipo) : "Exame trazido")}: {a.Descricao}", a.NomeOriginal, a.EnviadoPorNome)));

        // Importação (23/11/2026): receitas, documentos e pedidos de exame de outro sistema, com o texto inteiro (abre para ler e imprimir).
        var importados = await Dados.ListarAsync(Dados.Ler<DocumentoImportado>().Where(d => d.PacienteId == pacienteId), ct).ConfigureAwait(false);
        itens.AddRange(importados.Select(d => new ItemDoHistorico(TipoNoHistorico.DocumentoImportado, d.Id, d.AtendimentoId, d.Em,
            $"{d.Titulo} · {DocumentoImportado.Selo(d.Sistema)}", d.Texto, d.AutorNome)));

        // v8: os documentos novos (laudo, encaminhamento, termo, controle especial) e as fichas estruturadas.
        await ConsultasDosDocumentos.AcrescentarAoHistoricoAsync(Dados, pacienteId, itens, ct).ConfigureAwait(false);

        // Linha do tempo (22/11/2026): o que a Sala de procedimentos registrou e as avaliações do mapa do corpo.
        var sala = await Dados.ListarAsync(
            from e in Dados.Ler<ExecucaoNaSala>()
            join pr in Dados.Ler<ProcedimentoNoAtendimento>() on e.ProcedimentoId equals pr.Id
            join at in Dados.Ler<AtendimentoClinico>().Where(a => a.PacienteId == pacienteId) on pr.AtendimentoId equals (Guid?)at.Id
            select new { E = e, pr.Descricao, AtendimentoId = at.Id }, ct).ConfigureAwait(false);
        itens.AddRange(sala.Select(x => new ItemDoHistorico(TipoNoHistorico.ProcedimentoNaSala, x.E.Id, x.AtendimentoId, x.E.RegistradaEm,
            x.E.Desfecho == DesfechoNaSala.Feito ? $"Procedimento: {x.Descricao}" : $"Procedimento não realizado: {x.Descricao}",
            Trecho(x.E.Observacao), x.E.RegistradaPorNome)));

        var achados = await Dados.ListarAsync(Dados.Ler<AchadoPorRegiao>().Where(a => a.PacienteId == pacienteId), ct).ConfigureAwait(false);
        itens.AddRange(achados.Select(a => new ItemDoHistorico(TipoNoHistorico.AvaliacaoNoMapa, a.Id, a.AtendimentoId, a.AlteradoEm ?? a.RegistradoEm,
            $"Mapa do corpo: {RegioesDoCorpo.Achar(a.Regiao)?.Nome ?? a.Regiao}", Trecho(a.Achado), autor(a.RegistradoPorNome)!)));
    }

    private static AnexoNaTela ParaTela(AnexoDoPaciente a) =>
        new(a.Id, a.Tipo, a.Descricao, a.DataDoDocumento, a.NomeOriginal, a.TipoDeConteudo, a.Tamanho, a.EnviadoPorNome, a.EnviadoEm, a.AtendimentoId);

    /// <summary>A situação na fila: a do atendimento clínico, quando existe; senão, a do agendamento.</summary>
    internal static SituacaoDoAtendimentoClinico Situacao(Agendamento a, AtendimentoClinico? at) => at?.Situacao ?? a.Situacao switch
    {
        SituacaoDoAgendamento.Atendido => SituacaoDoAtendimentoClinico.Finalizado,
        SituacaoDoAgendamento.EmAtendimento => SituacaoDoAtendimentoClinico.EmAtendimento,
        _ when a.ChamadoEm is not null => SituacaoDoAtendimentoClinico.Chamado,
        _ => SituacaoDoAtendimentoClinico.Aguardando,
    };

    private static int Ordem(SituacaoDoAtendimentoClinico s) => s switch
    {
        SituacaoDoAtendimentoClinico.EmAtendimento => 0,
        SituacaoDoAtendimentoClinico.Chamado => 1,
        SituacaoDoAtendimentoClinico.Aguardando => 2,
        _ => 3,
    };

    private static string? Trecho(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var t = texto.Trim().ReplaceLineEndings(" ");
        return t.Length <= TrechoMaximo ? t : string.Concat(t.AsSpan(0, TrechoMaximo - 1), "…");
    }

    /// <summary>
    /// v114 (Bloco 2f): o nome da forma para o médico. O convênio com guia, pelo nome; o cartão ou a assistência sem ANS (particular pela
    /// tabela dela), "Particular · nome" (a mesma etiqueta da recepção); o particular, nulo.
    /// </summary>
    private static string? NomeDaForma(Agendamento a, Dictionary<Guid, string> convenios) =>
        a.ConvenioId is { } cv ? convenios.GetValueOrDefault(cv)
        : a.TabelaDoConvenioId is { } t && convenios.GetValueOrDefault(t) is { } nome ? CDML.Aplicacao.Recepcao.ConvenioSemTiss.Etiqueta(nome) : null;

    private async Task<Dictionary<Guid, string>> NomesDosConveniosAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>()
            join p in Dados.Ler<Contraparte>() on cv.ContraparteId equals p.Id
            select new { cv.Id, p.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
}
