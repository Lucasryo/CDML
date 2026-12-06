using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>Os retornos devidos: a lista de quem deve voltar, o pedido do profissional, o contato, a dispensa e os prazos do cadastro.</summary>
public sealed partial class ServicoDasPendencias
{
    public async Task<IReadOnlyList<RetornoNaTela>> RetornosAsync(bool soOsMeus, CancellationToken ct = default)
    {
        if (!soOsMeus)
        {
            ExigirLeitura(PermissoesDasPendencias.RetornosDevidos);
            return await RetornosLidosAsync(null, ct).ConfigureAwait(false);
        }

        ExigirLeitura(PermissoesDaRecepcao.VerPropriaAgenda);
        var meu = await MeuProfissionalAsync(ct).ConfigureAwait(false);
        return meu is null ? [] : await RetornosLidosAsync(null, ct, meu).ConfigureAwait(false);
    }

    /// <summary>Os retornos abertos com o estado de hoje: "marcado" é lido da agenda (o horário depois da origem que cumpre o retorno).</summary>
    private async Task<List<RetornoNaTela>> RetornosLidosAsync(Guid? paciente, CancellationToken ct, Guid? pedidoPor = null)
    {
        var q = Dados.Ler<RetornoDevido>().Where(r => r.Situacao == SituacaoDoRetorno.Aberto);
        if (paciente is { } p) q = q.Where(r => r.PacienteId == p);
        if (pedidoPor is { } pp) q = q.Where(r => r.PedidoPorProfissionalId == pp);
        var retornos = await Dados.ListarAsync(q, ct).ConfigureAwait(false);
        if (retornos.Count == 0) return [];
        var pacientes = retornos.Select(r => r.PacienteId).Distinct().ToList();
        var desde = retornos.Min(r => r.DataDeOrigem);
        var agendamentos = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => pacientes.Contains(a.PacienteId) && a.Data > desde
            && a.Situacao != SituacaoDoAgendamento.Cancelado && a.Situacao != SituacaoDoAgendamento.Faltou), ct).ConfigureAwait(false)).ToLookup(a => a.PacienteId);
        var profissionais = await ProfissionaisPorIdAsync(ct).ConfigureAwait(false);
        var pessoas = await PessoasAsync(pacientes, ct).ConfigureAwait(false);
        var hoje = Hoje;
        return retornos
            .Select(r =>
            {
                var marcado = agendamentos[r.PacienteId].Where(a => RegrasDoRetorno.Cumpre(r, a))
                    .OrderBy(a => a.Data).FirstOrDefault();
                var pessoa = pessoas.GetValueOrDefault(r.PacienteId);
                var com = r.ProfissionalId is { } c ? profissionais.GetValueOrDefault(c).Nome ?? "Profissional" : "Qualquer profissional"; // v95: sem especialidade
                return new RetornoNaTela(r.Id, r.PacienteId, pessoa.Nome ?? "Paciente", pessoa.Telefone, r.Origem, r.ProfissionalId, com,
                    r.PedidoPorProfissionalId is { } pp ? profissionais.GetValueOrDefault(pp).Nome : null, r.DataDeOrigem, r.APartirDe, r.Prazo,
                    RegrasDoRetorno.Estado(r, marcado is not null, hoje), r.Orientacao, r.Tentativas, r.UltimoContatoEm, r.UltimoContatoResumo, marcado?.Data,
                    RegrasDoRetorno.DiaParaAgendar(r, hoje));
            })
            .OrderBy(r => r.Estado == EstadoDoRetorno.Marcado)
            .ThenBy(r => r.Prazo)
            .ThenBy(r => r.Paciente, StringComparer.Create(PtBr, true))
            .ToList();
    }

    public Task<Resultado<Guid>> PedirRetornoAsync(PedidoDeRetorno pedido, CancellationToken ct = default) =>
        ExecutarAsync(Usuario.Pode(PermissoesDasPendencias.RetornosDevidos) ? PermissoesDasPendencias.RetornosDevidos : PermissoesDaRecepcao.VerPropriaAgenda, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            var meu = await MeuProfissionalAsync(ct).ConfigureAwait(false);
            Guid pedidoPor;
            if (pedido.PedidoPorProfissionalId is { } emNomeDe && Usuario.Pode(PermissoesDasPendencias.RetornosDevidos))
            {
                pedidoPor = emNomeDe;
            }
            else if (meu is { } m)
            {
                pedidoPor = m;

                // O profissional pede retorno só de quem ele atende (LGPD: nada de paciente dos outros).
                if (!await Dados.ExisteAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pedido.PacienteId && a.ProfissionalId == m), ct).ConfigureAwait(false))
                {
                    throw new SemPermissaoException("Você só pede retorno de pacientes que você atende.");
                }
            }
            else
            {
                throw new RegraVioladaException("Escolha o profissional que pediu o retorno.", "profissional");
            }

            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pedido.PacienteId && c.Tipo == TipoDeContraparte.Paciente),
                "Escolha o paciente.", "paciente", ct).ConfigureAwait(false);
            await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pedidoPor), "Profissional não encontrado.", "profissional", ct).ConfigureAwait(false);
            if (pedido.ComProfissionalId is { } com)
            {
                await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == com && p.Ativo), "Escolha um profissional ativo.", "comProfissional", ct).ConfigureAwait(false);
            }

            // v95 (dono, 29/11: "Retirar todo vínculo de especialidade"): o retorno é com ele ou com outro profissional, nunca uma especialidade.
            var r = RetornoDevido.Pedir(pedido.PacienteId, pedidoPor, pedido.ComProfissionalId, null, pedido.EmDias, pedido.Orientacao,
                pedido.AgendamentoDeOrigemId, Hoje, Autor, Agora);
            Dados.Adicionar(r);
            Auditar("recepcao.retorno-pedido", nameof(RetornoDevido), r.Id,
                $"{RegrasDoRetorno.Rotulo(r.Origem)} de {paciente.Nome} em {pedido.EmDias} dias (até {r.Prazo:dd/MM/yyyy})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return r.Id;
        }, ct);

    public Task<Resultado> RegistrarContatoDoRetornoAsync(Guid retornoId, MeioDeContato meio, string? resumo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.RetornosDevidos, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<RetornoDevido>().Where(x => x.Id == retornoId), "Retorno não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            var texto = string.IsNullOrWhiteSpace(resumo)
                ? throw new RegraVioladaException("Diga no que deu (por exemplo: não atendeu, vai ligar de volta para marcar).", "resumo")
                : resumo.Trim();
            var contato = ContatoComPaciente.Registrar(r.PacienteId, meio, $"Retorno a marcar: {texto}", Autor, Agora);
            r.RegistrarContato(texto.Length > 200 ? texto[..200] : texto, Agora);
            Dados.Adicionar(contato);
            Auditar("recepcao.retorno-contato", nameof(RetornoDevido), r.Id, $"Contato para marcar o retorno ({r.Tentativas}ª tentativa)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DispensarRetornoAsync(Guid retornoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.RetornosDevidos, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<RetornoDevido>().Where(x => x.Id == retornoId), "Retorno não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            r.Dispensar(motivo, Autor, Agora);
            Auditar("recepcao.retorno-dispensado", nameof(RetornoDevido), r.Id, "Retorno dispensado", r.MotivoDaDispensa);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ───────────── O prazo de retorno do cadastro ─────────────

    public async Task<IReadOnlyList<PrazoDeRetornoNaTela>> PrazosDeRetornoAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.ConfigurarAgenda)) ExigirLeitura(PermissoesDasPendencias.RetornosDevidos);
        var prazos = await Dados.ListarAsync(Dados.Ler<PrazoDeRetorno>().Where(p => p.Ativo), ct).ConfigureAwait(false);
        var tipos = (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nome);
        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        return prazos
            .Select(p => new PrazoDeRetornoNaTela(p.Id, p.TipoDeAtendimentoId, tipos.GetValueOrDefault(p.TipoDeAtendimentoId) ?? "Tipo", p.ConvenioId,
                p.ConvenioId is { } c ? convenios.GetValueOrDefault(c) ?? "Convênio" : "Todos (e particular)", p.Dias, p.DefinidoEm, p.DefinidoPorNome))
            .OrderBy(p => p.Tipo, StringComparer.Create(PtBr, true)).ThenBy(p => p.ConvenioId is not null).ThenBy(p => p.Convenio, StringComparer.Create(PtBr, true))
            .ToList();
    }

    public Task<Resultado<Guid>> DefinirPrazoDeRetornoAsync(DadosDoPrazoDeRetorno dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var tipo = await ObterAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == dados.TipoDeAtendimentoId), "Escolha o tipo de atendimento.", "tipo", ct)
                .ConfigureAwait(false);
            if (dados.ConvenioId is { } convenio)
            {
                await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenio), "Escolha o convênio de novo.", "convenio", ct).ConfigureAwait(false);
            }

            var novo = PrazoDeRetorno.Definir(dados.TipoDeAtendimentoId, dados.ConvenioId, dados.Dias, Autor, Agora);
            var anteriores = await Dados.ListarAsync(Dados.Consultar<PrazoDeRetorno>()
                .Where(p => p.Ativo && p.TipoDeAtendimentoId == dados.TipoDeAtendimentoId && p.ConvenioId == dados.ConvenioId), ct).ConfigureAwait(false);
            anteriores.ForEach(p => p.Desativar(Autor, Agora));
            Dados.Adicionar(novo);
            Auditar("agenda.prazo-de-retorno", nameof(PrazoDeRetorno), novo.Id,
                $"{tipo.Nome}{(dados.ConvenioId is null ? " (todos)" : string.Empty)}: {(dados.Dias == 0 ? "não dá retorno" : $"retorno em {dados.Dias} dias")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> DesativarPrazoDeRetornoAsync(Guid prazoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var p = await ObterAsync(Dados.Consultar<PrazoDeRetorno>().Where(x => x.Id == prazoId && x.Ativo), "Prazo não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            p.Desativar(Autor, Agora);
            Auditar("agenda.prazo-de-retorno", nameof(PrazoDeRetorno), p.Id, "Prazo de retorno desativado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<PacienteDoProfissional>> MeusPacientesAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.VerPropriaAgenda);
        if (await MeuProfissionalAsync(ct).ConfigureAwait(false) is not { } meu) return [];
        var de = Hoje.AddDays(-30);
        var ate = Hoje.AddDays(7);
        var ags = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == meu && a.Data >= de && a.Data <= ate && a.Situacao != SituacaoDoAgendamento.Cancelado), ct)
            .ConfigureAwait(false);
        var pessoas = await PessoasAsync(ags.Select(a => a.PacienteId), ct).ConfigureAwait(false);
        var hoje = Hoje;
        return ags.GroupBy(a => a.PacienteId)
            .Select(g => g.OrderBy(a => Math.Abs(a.Data.DayNumber - hoje.DayNumber)).First())
            .Select(a => new PacienteDoProfissional(a.PacienteId, pessoas.GetValueOrDefault(a.PacienteId).Nome ?? "Paciente", a.Id, a.Data))
            .OrderBy(p => p.Nome, StringComparer.Create(PtBr, true))
            .ToList();
    }
}

/// <summary>
/// O retorno que nasce do atendimento: chamado pelo "marcar atendido" da recepção, no MESMO salvamento (nada pela metade). O
/// prazo vem do cadastro (<see cref="PrazoDeRetorno"/>, por tipo de atendimento e convênio); sem prazo, não nasce nada.
/// </summary>
public static class RetornoDoAtendimento
{
    public static async Task GerarSemSalvarAsync(IDadosDoFinanceiro dados, Agendamento atendido, Autor autor, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(atendido);
        if (atendido.TipoDeAtendimentoId is not { } tipo) return;
        var prazos = await dados.ListarAsync(dados.Ler<PrazoDeRetorno>().Where(p => p.Ativo && p.TipoDeAtendimentoId == tipo), ct).ConfigureAwait(false);
        // v114 (Bloco 2c): o convênio sem ANS vai pela tabela dele (ConvenioId nulo): o prazo cadastrado para ele vale também.
        if (RegrasDoRetorno.Dias(prazos, tipo, atendido.ConvenioId ?? atendido.TabelaDoConvenioId) is not { } dias || RetornoDevido.DoDireito(atendido, dias, autor, agora) is not { } r) return;
        dados.Adicionar(r);
        dados.Adicionar(RegistroDeAuditoria.Novo("recepcao.retorno-devido", nameof(RetornoDevido), r.Id, $"Direito a retorno até {r.Prazo:dd/MM/yyyy}", null, autor, agora));
    }
}
