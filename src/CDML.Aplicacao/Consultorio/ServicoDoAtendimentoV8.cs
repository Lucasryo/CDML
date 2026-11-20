using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// Procedimentos com valor, retorno em N dias e sinais vitais ao longo do tempo. Cada ato é um salvamento só, com a trilha no
/// mesmo salvamento; a trilha diz o que foi feito (nunca o conteúdo clínico).
/// </summary>
public sealed class ServicoDoAtendimentoV8(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDoAtendimentoV8
{
    public async Task<IReadOnlyList<ProcedimentoDaTabela>> ProcedimentosDaTabelaAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoConsultorio.Atender);
        if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return [];
        }

        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.CodigoDoProcedimento != null), ct).ConfigureAwait(false);
        return RegrasDosProcedimentos.Opcoes(precos, eu.Id, Hoje).Select(p => new ProcedimentoDaTabela(p.Id, p.CodigoDoProcedimento!, p.Descricao, p.Valor)).ToList();
    }

    public async Task<ContaDoAtendimento?> ContaAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoConsultorio.Atender);
        if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return null;
        }

        var at = await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.Id == atendimentoId && a.ProfissionalId == eu.Id), ct).ConfigureAwait(false);
        if (at is null)
        {
            return null;
        }

        var ag = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.Id == at.AgendamentoId), ct).ConfigureAwait(false);
        if (ag is null)
        {
            return null;
        }

        return await ContaDoAgendamentoAsync(Dados, ag, at.Finalizado, ct).ConfigureAwait(false);
    }

    /// <summary>A conta do agendamento: a consulta da tabela e os procedimentos marcados (a mesma soma do balcão e da finalização).</summary>
    internal static async Task<ContaDoAtendimento> ContaDoAgendamentoAsync(IDadosDoFinanceiro dados, Agendamento ag, bool finalizado, CancellationToken ct)
    {
        if (ag.ConvenioId is not null)
        {
            return new ContaDoAtendimento(false, null, null, [], null, finalizado);
        }

        var precos = await dados.ListarAsync(dados.Ler<PrecoDoParticular>().Where(p => p.Tipo == ag.Tipo), ct).ConfigureAwait(false);
        var consulta = TabelaDoParticular.PrecoPara(precos, ag.Tipo, ag.CodigoDoProcedimento, ag.ProfissionalId, ag.Data);
        var feitos = await dados.ListarAsync(dados.Ler<ProcedimentoNoAtendimento>().Where(p => p.AgendamentoId == ag.Id && p.Ativo).OrderBy(p => p.MarcadoEm), ct).ConfigureAwait(false);
        var marcados = feitos.Select(p => new ProcedimentoMarcado(p.Id, p.Codigo, p.Descricao, p.Quantidade, p.ValorUnitario, p.Valor, p.MarcadoPorNome, p.MarcadoEm)).ToList();
        return new ContaDoAtendimento(true, consulta?.Valor, consulta?.Descricao, marcados, RegrasDosProcedimentos.ValorNoBalcao(consulta?.Valor, feitos), finalizado);
    }

    public Task<Resultado<Guid>> MarcarProcedimentoAsync(Guid atendimentoId, Guid precoId, int quantidade, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            var ag = await ObterAsync(Dados.Ler<Agendamento>().Where(a => a.Id == at.AgendamentoId), "Agendamento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (ag.ConvenioId is not null)
            {
                throw new RegraVioladaException("Atendimento de convênio: o procedimento vai na guia, pelo faturamento (não no balcão).", "procedimento");
            }

            var preco = await ObterAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.Id == precoId), "Escolha um procedimento da tabela do particular.", "procedimento", ct).ConfigureAwait(false);
            if (!preco.VigenteEm(Hoje) || (preco.ProfissionalId is { } dono && dono != at.ProfissionalId))
            {
                throw new RegraVioladaException("Este preço não vale hoje para você: escolha de novo na lista.", "procedimento");
            }

            var p = ProcedimentoNoAtendimento.Marcar(at, preco, quantidade, Autor, Agora);
            Dados.Adicionar(p);
            Auditar("consultorio.procedimento", nameof(AtendimentoClinico), at.Id, $"Procedimento marcado: {p.Descricao} × {p.Quantidade}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return p.Id;
        }, ct);

    public Task<Resultado> RemoverProcedimentoAsync(Guid atendimentoId, Guid procedimentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            var p = await ObterAsync(Dados.Consultar<ProcedimentoNoAtendimento>().Where(x => x.Id == procedimentoId), "Procedimento não encontrado: recarregue a tela.", "procedimento", ct).ConfigureAwait(false);
            p.Remover(at, Autor, Agora);
            Auditar("consultorio.procedimento-removido", nameof(AtendimentoClinico), at.Id, $"Procedimento tirado: {p.Descricao} × {p.Quantidade}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> PedirRetornoAsync(Guid atendimentoId, RetornoInformado retorno, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(retorno);
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            if (retorno.EmDias is not { } dias)
            {
                throw new RegraVioladaException($"Diga em quantos dias o paciente deve voltar (de 1 a {RetornoDevido.DiasMaximos}).", "dias");
            }

            if (await PedidoDoAtendimentoAsync(at, ct).ConfigureAwait(false) is not null)
            {
                throw new RegraVioladaException("O retorno deste atendimento já foi pedido: a recepção agenda. Para mudar, fale com a recepção.", "dias");
            }

            var r = RetornoDevido.Pedir(at.PacienteId, at.ProfissionalId, null, null, dias, retorno.Orientacao, at.AgendamentoId, Hoje, Autor, Agora);
            Dados.Adicionar(r);
            Auditar("consultorio.retorno", nameof(RetornoDevido), r.Id, $"Retorno pedido em {dias} dias (a partir de {r.APartirDe:dd/MM/yyyy}, prazo {r.Prazo:dd/MM/yyyy})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return r.Id;
        }, ct);

    public async Task<RetornoPedido?> RetornoAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoConsultorio.Atender);
        if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return null;
        }

        var at = await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.Id == atendimentoId && a.ProfissionalId == eu.Id), ct).ConfigureAwait(false);
        var r = at is null ? null : await PedidoDoAtendimentoAsync(at, ct).ConfigureAwait(false);
        return r is null ? null : new RetornoPedido(r.Id, r.Prazo.DayNumber - RetornoDevido.FolgaDoPedido - r.DataDeOrigem.DayNumber, r.APartirDe, r.Prazo, r.Orientacao);
    }

    /// <summary>O retorno pedido pelo próprio profissional a partir deste atendimento (no máximo um, ainda aberto).</summary>
    private Task<RetornoDevido?> PedidoDoAtendimentoAsync(AtendimentoClinico at, CancellationToken ct) =>
        Dados.PrimeiroAsync(Dados.Ler<RetornoDevido>().Where(r => r.AgendamentoDeOrigemId == at.AgendamentoId && r.Origem == OrigemDoRetorno.PedidoDoProfissional
            && r.PedidoPorProfissionalId == at.ProfissionalId && r.Situacao == SituacaoDoRetorno.Aberto), ct);

    public Task<Resultado<Guid>> RegistrarGlicemiaAsync(Guid atendimentoId, int? valor, bool jejum, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            var g = GlicemiaNoAtendimento.Registrar(at, valor ?? 0, jejum, Autor, Agora);
            Dados.Adicionar(g);
            Auditar("consultorio.glicemia", nameof(AtendimentoClinico), at.Id, "Glicemia registrada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return g.Id;
        }, ct);

    public async Task<SinaisNoTempo?> SinaisNoTempoAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        // C20/C35 (Bot Consultório, 19/11): o peso, a altura, a pressão e a glicemia medidos na TRIAGEM não entravam (só o que o
        // médico digitava no atendimento): "Peso 0 · IMC 0 · Pressão 0" com 70 kg e 168 cm na triagem. Agora, por horário marcado,
        // vale o que o atendimento registrou e, no que ele não registrou, o da triagem.
        var doAtendimento = await Dados.ListarAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.PacienteId == pacienteId
                && (a.Peso != null || a.PressaoSistolica != null || a.Altura != null))
            .Select(a => new { a.AgendamentoId, Em = a.IniciadoEm ?? a.CriadoEm, a.Peso, a.Altura, a.PressaoSistolica, a.PressaoDiastolica }), ct).ConfigureAwait(false);
        var daTriagem = await Dados.ListarAsync(Dados.Ler<TriagemDoAtendimento>().Where(t => t.PacienteId == pacienteId)
            .Select(t => new { t.AgendamentoId, Em = t.RegistradaEm, t.Peso, t.Altura, t.PressaoSistolica, t.PressaoDiastolica, t.Glicemia }), ct).ConfigureAwait(false);
        var medidas = doAtendimento.Select(a => a.AgendamentoId).Union(daTriagem.Select(t => t.AgendamentoId))
            .Select(ag =>
            {
                var a = doAtendimento.FirstOrDefault(x => x.AgendamentoId == ag);
                var t = daTriagem.FirstOrDefault(x => x.AgendamentoId == ag);
                var pas = a?.PressaoSistolica ?? t?.PressaoSistolica;
                return new
                {
                    Em = a?.Em ?? t!.Em,
                    Peso = a?.Peso ?? t?.Peso,
                    Altura = a?.Altura ?? t?.Altura,
                    PressaoSistolica = pas,
                    PressaoDiastolica = a?.PressaoSistolica is not null ? a.PressaoDiastolica : t?.PressaoDiastolica,
                };
            })
            .Where(m => m.Peso is not null || m.Altura is not null || m.PressaoSistolica is not null)
            .OrderBy(m => m.Em).ToList();
        var glicemias = await Dados.ListarAsync(Dados.Ler<GlicemiaNoAtendimento>().Where(g => g.PacienteId == pacienteId).OrderBy(g => g.MedidaEm), ct).ConfigureAwait(false);

        var peso = new List<PontoDeSinal>();
        var imc = new List<PontoDeSinal>();
        var pressao = new List<PontoDeSinal>();
        int? altura = null;
        foreach (var m in medidas)
        {
            altura = RegrasDosSinais.AlturaParaImc(m.Altura, altura);
            if (m.Peso is { } kg)
            {
                peso.Add(new PontoDeSinal(m.Em, kg));
                if (RegrasDosSinais.Imc(kg, altura) is { } i)
                {
                    imc.Add(new PontoDeSinal(m.Em, i));
                }
            }

            if (m.PressaoSistolica is { } s)
            {
                pressao.Add(new PontoDeSinal(m.Em, s, m.PressaoDiastolica));
            }
        }

        var glicemia = glicemias.Select(g => new PontoDeSinal(g.MedidaEm, g.Valor, null, g.Jejum ? "em jejum" : null))
            .Concat(daTriagem.Where(t => t.Glicemia is not null).Select(t => new PontoDeSinal(t.Em, t.Glicemia!.Value, null, "na triagem")))
            .OrderBy(p => p.Em).ToList();
        return new SinaisNoTempo(pacienteId, peso, imc, pressao, glicemia);
    }
}
