using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Satisfacao;

/// <summary>
/// v111: a satisfação dos pacientes para Master e Gerente. Só soma e conta as respostas gravadas no portal (nenhum modelo, nenhum
/// serviço de fora): a faixa de cada nota, a conta do NPS e os termos vêm de <see cref="RegrasDaSatisfacao"/>. O paciente do
/// comentário é o do agendamento (segue a mescla de cadastros). Nada aqui muda o atendimento de ninguém: é leitura.
/// </summary>
public sealed class ServicoDaSatisfacao(IDadosDoFinanceiro dados, IUsuarioAtual usuario, CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null) : IServicoDaSatisfacao
{
    public const string FraseSemPermissao = "A satisfação dos pacientes é da gerência. Peça ao Master para liberar.";
    public const string FraseDesligada = "A satisfação dos pacientes está desligada pela clínica (Configuração, O que a clínica usa).";
    public const int PeriodoMaximoEmDias = 366;

    public async Task<Resultado<PainelDaSatisfacao>> LerAsync(DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        if (!usuario.Pode(PermissoesDaSatisfacao.Ver)) return Resultado.Falha<PainelDaSatisfacao>(FraseSemPermissao, null, MotivoDaFalha.SemPermissao);
        if (!await CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoAsync(recursos, CDML.Dominio.Recursos.RecursosDoPortalDepois.Satisfacao, ct).ConfigureAwait(false))
        {
            return Resultado.Falha<PainelDaSatisfacao>(FraseDesligada, "recurso");
        }

        if (ate < de) return Resultado.Falha<PainelDaSatisfacao>("O fim do período vem depois do começo.", "ate");
        if (ate.DayNumber - de.DayNumber > PeriodoMaximoEmDias) return Resultado.Falha<PainelDaSatisfacao>("Escolha um período de até um ano.", "de");

        var respostas = await dados.ListarAsync(dados.Ler<AvaliacaoDaConsulta>().Where(a => a.DataDaConsulta >= de && a.DataDaConsulta <= ate), ct).ConfigureAwait(false);
        var comNota = respostas.Where(r => r.Nota is not null).ToList();
        var profissionais = comNota.Select(r => r.ProfissionalId).Distinct().ToList();
        var nomes = (await dados.ListarAsync(dados.Ler<ProfissionalDaClinica>().Where(p => profissionais.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome);
        string Profissional(Guid id) => nomes.GetValueOrDefault(id, "Profissional da clínica");

        var porMes = comNota.GroupBy(r => (r.DataDaConsulta.Year, r.DataDaConsulta.Month)).OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g => new NpsDoMes(g.Key.Year, g.Key.Month, RegrasDaSatisfacao.Contar(g.Select(r => r.Nota!.Value)))).ToList();
        var porProfissional = comNota.GroupBy(r => r.ProfissionalId)
            .Select(g => new NpsDoProfissional(g.Key, Profissional(g.Key), RegrasDaSatisfacao.Contar(g.Select(r => r.Nota!.Value))))
            .OrderByDescending(p => p.Conta.Respostas).ThenBy(p => p.Nome, StringComparer.Ordinal).ToList();

        var comComentario = comNota.Where(r => r.Comentario is not null).ToList();
        var naLista = comComentario.OrderByDescending(r => RegrasDaSatisfacao.NotaBaixa(r.Nota!.Value)).ThenByDescending(r => r.RespondidaEm)
            .Take(IServicoDaSatisfacao.ComentariosNaLista).ToList();
        var consultas = naLista.Select(r => r.AgendamentoId).ToList();
        var pacientes = (await dados.ListarAsync(
            from a in dados.Ler<Agendamento>().Where(a => consultas.Contains(a.Id))
            join c in dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            select new { a.Id, a.PacienteId, c.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id);
        var comentarios = naLista.Select(r => pacientes.TryGetValue(r.AgendamentoId, out var p)
                ? new ComentarioDoPaciente(r.Id, r.Nota!.Value, r.Comentario!, r.DataDaConsulta, Profissional(r.ProfissionalId), p.PacienteId, p.Nome, r.RespondidaEm)
                : new ComentarioDoPaciente(r.Id, r.Nota!.Value, r.Comentario!, r.DataDaConsulta, Profissional(r.ProfissionalId), r.PacienteId, "Paciente", r.RespondidaEm))
            .ToList();
        var termos = RegrasDaSatisfacao.TermosMaisCitados(comComentario.Select(r => r.Comentario)).Select(t => new TermoCitado(t.Termo, t.Comentarios)).ToList();

        return Resultado.Ok(new PainelDaSatisfacao(de, ate, RegrasDaSatisfacao.Contar(comNota.Select(r => r.Nota!.Value)), respostas.Count - comNota.Count, porMes,
            porProfissional, comentarios, comComentario.Count, termos));
    }
}
