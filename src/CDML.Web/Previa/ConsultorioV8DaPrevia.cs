using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>
/// O consultório v8 na prévia. A agenda do médico e a lista de procedimentos rodam os serviços de verdade sobre os dados da
/// recepção da prévia (a ausência avisada aparece na Mesa; o retorno pedido aparece nos retornos da recepção). O prontuário da
/// prévia fica em memória (ConsultorioDaPrevia): os procedimentos, a glicemia e os sinais antigos também ficam aqui, inventados
/// e fixos por paciente. Nada é real.
/// </summary>
public sealed class ConsultorioV8DaPrevia(ConsultorioDaPrevia consultorio, RecepcaoDaPrevia recepcao)
{
    internal sealed record Marcado(Guid Id, Guid AtendimentoId, Guid PrecoId, string Codigo, string Descricao, int Quantidade, decimal Unitario, string Por, DateTimeOffset Em)
    {
        public decimal Valor => RegrasDosProcedimentos.Valor(Unitario, Quantidade);
    }

    internal readonly ConcurrentDictionary<Guid, Marcado> Procedimentos = new();
    internal readonly ConcurrentDictionary<Guid, (Guid PacienteId, int Valor, bool Jejum, DateTimeOffset Em)> Glicemias = new();
    internal readonly ConcurrentDictionary<Guid, RetornoPedido> Retornos = new();

    public IConsultorioV8NaTela Servico(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = recepcao.PartesDoConsultorioV8(sp);
        var real = new ConsultorioV8SobreOMotor(new ServicoDoAtendimentoV8(dados, usuario, relogio), new ServicoDaAgendaDoMedico(dados, usuario, relogio));
        return new Na(this, consultorio, real, dados, usuario, relogio);
    }

    private sealed class Na(ConsultorioV8DaPrevia v8, ConsultorioDaPrevia c, ConsultorioV8SobreOMotor real, CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro dados,
        CDML.Aplicacao.Portas.IUsuarioAtual usuario, CDML.Aplicacao.Portas.IRelogio relogio) : IConsultorioV8NaTela
    {
        private static ResultadoDaAcao Erro(string campo, string frase) =>
            ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = frase });

        private Autor Autor => new(usuario.Id, usuario.Nome);

        public Task<IReadOnlyList<ProcedimentoDaTabela>> ProcedimentosDaTabelaAsync(CancellationToken ct = default) => real.ProcedimentosDaTabelaAsync(ct);

        public async Task<ContaDoAtendimento?> ContaAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            await Task.Yield();
            if (!c.Atendimentos.TryGetValue(atendimentoId, out var r)) return null;
            if (!r.Particular) return new ContaDoAtendimento(false, null, null, [], null, r.Situacao == SituacaoDoAtendimentoClinico.Finalizado);
            var ag = dados.Ler<Agendamento>().FirstOrDefault(a => a.Id == r.AgendamentoId);
            var preco = ag is null ? null : TabelaDoParticular.PrecoPara(dados.Ler<PrecoDoParticular>().ToList(), ag.Tipo, ag.CodigoDoProcedimento, ag.ProfissionalId, ag.Data,
                dados.Ler<CDML.Dominio.Faturamento.ProfissionalDaClinica>().FirstOrDefault(p => p.Id == ag.ProfissionalId)?.Especialidade, ag.TipoDeAtendimentoId);
            var feitos = v8.Procedimentos.Values.Where(p => p.AtendimentoId == atendimentoId).OrderBy(p => p.Em)
                .Select(p => new ProcedimentoMarcado(p.Id, p.Codigo, p.Descricao, p.Quantidade, p.Unitario, p.Valor, p.Por, p.Em)).ToList();
            var soma = feitos.Sum(p => p.Valor);
            decimal? total = preco is null && soma == 0 ? null : (preco?.Valor ?? 0) + soma;
            return new ContaDoAtendimento(true, preco?.Valor, preco?.Descricao, feitos, total, r.Situacao == SituacaoDoAtendimentoClinico.Finalizado);
        }

        public async Task<ResultadoDaAcao> MarcarProcedimentoAsync(Guid atendimentoId, Guid precoId, int quantidade, CancellationToken ct = default)
        {
            await Task.Yield();
            if (!c.Atendimentos.TryGetValue(atendimentoId, out var r)) return ResultadoDaAcao.Recusado("Atendimento não encontrado: recarregue a tela.");
            if (r.Situacao == SituacaoDoAtendimentoClinico.Finalizado) return Erro("Procedimento", "O atendimento já foi finalizado: o balcão cobra o que estava marcado.");
            if (!r.Particular) return Erro("Procedimento", "Atendimento de convênio: o procedimento vai na guia, pelo faturamento (não no balcão).");
            if (quantidade is < 1 or > ProcedimentoNoAtendimento.QuantidadeMaxima) return Erro("Quantidade", $"A quantidade vai de 1 a {ProcedimentoNoAtendimento.QuantidadeMaxima}.");
            var p = dados.Ler<PrecoDoParticular>().FirstOrDefault(x => x.Id == precoId && x.CodigoDoProcedimento != null);
            if (p is null) return Erro("Procedimento", "Escolha um procedimento da tabela do particular.");
            var m = new Marcado(Guid.NewGuid(), atendimentoId, p.Id, p.CodigoDoProcedimento!, p.Descricao, quantidade, p.Valor, usuario.Nome, relogio.Agora);
            v8.Procedimentos[m.Id] = m;
            return ResultadoDaAcao.Feito("Procedimento marcado: entra na conta do balcão.", m.Id);
        }

        public async Task<ResultadoDaAcao> RemoverProcedimentoAsync(Guid atendimentoId, Guid procedimentoId, CancellationToken ct = default)
        {
            await Task.Yield();
            if (c.Atendimentos.TryGetValue(atendimentoId, out var r) && r.Situacao == SituacaoDoAtendimentoClinico.Finalizado)
                return Erro("Procedimento", "O atendimento já foi finalizado: o balcão cobra o que estava marcado.");
            return v8.Procedimentos.TryRemove(procedimentoId, out _) ? ResultadoDaAcao.Feito("Procedimento tirado da conta.") : ResultadoDaAcao.Recusado("Este procedimento já foi tirado.");
        }

        public async Task<ResultadoDaAcao> PedirRetornoAsync(Guid atendimentoId, RetornoInformado retorno, CancellationToken ct = default)
        {
            await Task.Yield();
            if (!c.Atendimentos.TryGetValue(atendimentoId, out var r)) return ResultadoDaAcao.Recusado("Atendimento não encontrado: recarregue a tela.");
            if (retorno.EmDias is not { } dias || dias is < 1 or > RetornoDevido.DiasMaximos) return Erro("Dias", $"Diga em quantos dias o paciente deve voltar (de 1 a {RetornoDevido.DiasMaximos}).");
            if (v8.Retornos.ContainsKey(atendimentoId)) return Erro("Dias", "O retorno deste atendimento já foi pedido: a recepção agenda. Para mudar, fale com a recepção.");
            var prof = dados.Ler<AgendaDoProfissional>().FirstOrDefault(a => a.UsuarioId == usuario.Id)?.Id;
            if (prof is not { } p) return ResultadoDaAcao.Recusado("O seu usuário não está ligado a um profissional da clínica.");
            try
            {
                // O mesmo retorno devido da recepção (a lista de retornos da prévia passa a mostrá-lo).
                var devido = RetornoDevido.Pedir(r.PacienteId, p, null, null, dias, retorno.Orientacao, r.AgendamentoId, relogio.Hoje, Autor, relogio.Agora);
                dados.Adicionar(devido);
                await dados.SalvarAsync(ct);
                v8.Retornos[atendimentoId] = new RetornoPedido(devido.Id, dias, devido.APartirDe, devido.Prazo, devido.Orientacao);
                return ResultadoDaAcao.Feito("Retorno pedido: a recepção agenda.", devido.Id);
            }
            catch (RegraVioladaException e)
            {
                return Erro(e.Campo is { Length: > 0 } k ? char.ToUpperInvariant(k[0]) + k[1..] : "Dias", e.Message);
            }
        }

        public Task<RetornoPedido?> RetornoAsync(Guid atendimentoId, CancellationToken ct = default) =>
            Task.FromResult(v8.Retornos.TryGetValue(atendimentoId, out var r) ? r : null);

        public async Task<ResultadoDaAcao> RegistrarGlicemiaAsync(Guid atendimentoId, int? valor, bool jejum, CancellationToken ct = default)
        {
            await Task.Yield();
            if (!c.Atendimentos.TryGetValue(atendimentoId, out var r)) return ResultadoDaAcao.Recusado("Atendimento não encontrado: recarregue a tela.");
            if (valor is not (>= GlicemiaNoAtendimento.Minima and <= GlicemiaNoAtendimento.Maxima))
                return Erro("Glicemia", $"A glicemia vai de {GlicemiaNoAtendimento.Minima} a {GlicemiaNoAtendimento.Maxima} mg/dL: confira o número.");
            v8.Glicemias[Guid.NewGuid()] = (r.PacienteId, valor.Value, jejum, relogio.Agora);
            return ResultadoDaAcao.Feito("Glicemia registrada.");
        }

        public async Task<SinaisNoTempo?> SinaisNoTempoAsync(Guid pacienteId, CancellationToken ct = default)
        {
            await Task.Yield();
            if (!usuario.Pode(PermissoesDoConsultorio.VerProntuario)) return null;

            // Uma série inventada e fixa por paciente: seis medidas nos últimos 15 meses, mais o que foi medido hoje.
            var semente = Math.Abs(pacienteId.GetHashCode() % 7);
            var hoje = relogio.Hoje;
            var altura = 158 + (semente * 3);
            var peso = new List<PontoDeSinal>();
            var imc = new List<PontoDeSinal>();
            var pressao = new List<PontoDeSinal>();
            var glicemia = new List<PontoDeSinal>();
            for (var i = 6; i >= 1; i--)
            {
                var em = new DateTimeOffset(hoje.AddDays(-i * 73 - semente).ToDateTime(new TimeOnly(9, 40)), TimeSpan.FromHours(-3));
                var kg = 71.8m + semente + (i * 0.9m) - ((i % 2) * 0.6m);
                peso.Add(new PontoDeSinal(em, kg));
                imc.Add(new PontoDeSinal(em, RegrasDosSinais.Imc(kg, altura)!.Value));
                pressao.Add(new PontoDeSinal(em, 128 + (i * 3) - (i % 3), 84 + i - (i % 2)));
                glicemia.Add(new PontoDeSinal(em, 96 + (i * 4) + (semente * 2) - (i % 3 * 5), null, i % 2 == 0 ? "em jejum" : null));
            }

            foreach (var r in c.Atendimentos.Values.Where(a => a.PacienteId == pacienteId && a.Data == hoje))
            {
                var s = r.Evolucao.Sinais;
                var em = r.IniciadoEm ?? relogio.Agora;
                if (s?.Peso is { } kg)
                {
                    peso.Add(new PontoDeSinal(em, kg));
                    if (RegrasDosSinais.Imc(kg, s.Altura ?? altura) is { } i) imc.Add(new PontoDeSinal(em, i));
                }

                if (s?.PressaoSistolica is { } sis) pressao.Add(new PontoDeSinal(em, sis, s.PressaoDiastolica));
            }

            glicemia.AddRange(v8.Glicemias.Values.Where(g => g.PacienteId == pacienteId).OrderBy(g => g.Em).Select(g => new PontoDeSinal(g.Em, g.Valor, null, g.Jejum ? "em jejum" : null)));
            return new SinaisNoTempo(pacienteId, peso, imc, pressao, glicemia);
        }

        public Task<IReadOnlyList<BloqueioNaMinhaAgenda>> BloqueiosAsync(CancellationToken ct = default) => real.BloqueiosAsync(ct);

        public Task<ResultadoDaAcao> BloquearAsync(BloqueioInformado bloqueio, CancellationToken ct = default) => real.BloquearAsync(bloqueio, ct);

        public Task<ResultadoDaAcao> TirarBloqueioAsync(Guid bloqueioId, CancellationToken ct = default) => real.TirarBloqueioAsync(bloqueioId, ct);

        public Task<PrevisaoDaAusenciaNaTela> PreverAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default) => real.PreverAusenciaAsync(ausencia, ct);

        public Task<ResultadoDaAcao> AvisarAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default) => real.AvisarAusenciaAsync(ausencia, ct);

        public Task<IReadOnlyList<AusenciaNaMinhaAgenda>> AusenciasAsync(CancellationToken ct = default) => real.AusenciasAsync(ct);

        /// <summary>O resumo de verdade (agenda da recepção da prévia) com os documentos do prontuário em memória da prévia.</summary>
        public async Task<ResumoNaTela> ResumoDoDiaAsync(CancellationToken ct = default)
        {
            var r = await real.ResumoDoDiaAsync(ct);
            if (r.Resumo is not { } s) return r;
            var deHoje = c.Atendimentos.Values.Where(a => a.Data == s.Data && a.Situacao != SituacaoDoAtendimentoClinico.Aguardando).ToList();
            var ids = deHoje.Select(a => a.Id).ToHashSet();
            return r with
            {
                Resumo = s with
                {
                    Receitas = s.Receitas + deHoje.Sum(a => a.Prescricoes.Count),
                    Atestados = s.Atestados + deHoje.Sum(a => a.Atestados.Count),
                    PedidosDeExame = s.PedidosDeExame + deHoje.Sum(a => a.Exames.Count),
                    Procedimentos = s.Procedimentos + v8.Procedimentos.Values.Count(p => ids.Contains(p.AtendimentoId)),
                    RetornosPedidos = Math.Max(s.RetornosPedidos, v8.Retornos.Keys.Count(ids.Contains)),
                },
            };
        }
    }
}
