using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.Faltas;

/// <summary>
/// O paciente faltoso (recepção v8): conta as faltas registradas na agenda (situação "Faltou") e aplica a regra da clínica. A
/// marca aparece no agendamento e na chegada com a sugestão de confirmar antes; não bloqueia nada. A regra é uma linha só
/// (<see cref="RegraDoFaltoso"/>), alterada por quem configura a agenda, com trilha.
/// </summary>
public sealed class ServicoDasFaltas(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDasFaltas
{
    /// <summary>Quantas faltas recentes a tela mostra no "Ver faltas".</summary>
    public const int UltimasNaTela = 5;

    public async Task<FaltasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var todas = await DosPacientesAsync([pacienteId], ct).ConfigureAwait(false);
        return todas[pacienteId];
    }

    public async Task<IReadOnlyDictionary<Guid, FaltasDoPaciente>> DosPacientesAsync(IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pacientes);
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var regra = await RegraDaClinicaAsync(ct).ConfigureAwait(false);
        var ids = pacientes.Distinct().ToList();
        var resposta = ids.ToDictionary(id => id, id => FaltasDoPaciente.Nenhuma(id, regra.MinimoDeFaltas, regra.JanelaEmMeses));
        if (ids.Count == 0)
        {
            return resposta;
        }

        var faltas = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => ids.Contains(a.PacienteId) && a.Situacao == SituacaoDoAgendamento.Faltou)
            .Select(a => new { a.PacienteId, a.ProfissionalId, a.Data, a.Inicio }), ct).ConfigureAwait(false);
        if (faltas.Count == 0)
        {
            return resposta;
        }

        var profs = faltas.Select(f => f.ProfissionalId).Distinct().ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => profs.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nome);
        var inicio = regra.InicioDaJanela(Hoje);
        foreach (var grupo in faltas.GroupBy(f => f.PacienteId))
        {
            var naJanela = grupo.Count(f => f.Data >= inicio && f.Data <= Hoje);
            var ultimas = grupo.OrderByDescending(f => f.Data).ThenByDescending(f => f.Inicio).Take(UltimasNaTela)
                .Select(f => new FaltaNaTela(f.Data, f.Inicio, nomes.GetValueOrDefault(f.ProfissionalId) ?? "Profissional")).ToList();
            resposta[grupo.Key] = new FaltasDoPaciente(grupo.Key, grupo.Count(), naJanela, regra.Faltoso(naJanela), ultimas, regra.MinimoDeFaltas, regra.JanelaEmMeses);
        }

        return resposta;
    }

    public async Task<RegraDoFaltosoNaTela> RegraAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var r = await RegraDaClinicaAsync(ct).ConfigureAwait(false);
        return new RegraDoFaltosoNaTela(r.MinimoDeFaltas, r.JanelaEmMeses, r.AlteradaEm, r.AlteradaEm is null ? null : r.AlteradaPorNome);
    }

    public Task<Resultado> DefinirRegraAsync(int minimo, int meses, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var atual = await Dados.PrimeiroAsync(Dados.Consultar<RegraDoFaltoso>().Where(r => r.Id == RegraDoFaltoso.IdUnico), ct).ConfigureAwait(false);
            var regra = atual ?? RegraDoFaltoso.Padrao();
            var antes = $"{regra.MinimoDeFaltas} em {regra.JanelaEmMeses} meses";
            regra.Definir(minimo, meses, Autor, Agora);
            if (atual is null)
            {
                Dados.Adicionar(regra);
            }

            Auditar("recepcao.regra-do-faltoso", nameof(RegraDoFaltoso), regra.Id, $"Faltoso: de {antes} para {minimo} faltas em {meses} meses");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<RegraDoFaltoso> RegraDaClinicaAsync(CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<RegraDoFaltoso>().Where(r => r.Id == RegraDoFaltoso.IdUnico), ct).ConfigureAwait(false) ?? RegraDoFaltoso.Padrao();
}
