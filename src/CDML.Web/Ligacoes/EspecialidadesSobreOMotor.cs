using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>As especialidades sobre o serviço do motor: só tradução (o nome do campo do motor vira o da tela).</summary>
public sealed class EspecialidadesSobreOMotor(IServicoDeEspecialidades servico) : IEspecialidadesNaTela
{
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["nome"] = "Nome", ["titulo"] = "Titulo", ["ordem"] = "Ordem", ["profissionais"] = "Profissionais",
    };

    public Task<IReadOnlyList<EspecialidadeNaTela>> ListarAsync(bool incluirInativas = false, CancellationToken ct = default) => servico.ListarAsync(incluirInativas, ct);

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? especialidadeId, DadosDaEspecialidade dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (Traducao.Faltando((string.IsNullOrWhiteSpace(dados.Nome), "Nome", "Dê o nome da especialidade (por exemplo: Pediatria).")) is { } falta) return falta;
        var nome = dados.Nome!.Trim();
        if (especialidadeId is { } id)
        {
            return DaRecepcao.Traduzir(await servico.AlterarAsync(id, dados, ct), $"{nome} salva. Quem já a usava passa a ver o nome novo.", Campos, id);
        }

        var r = await servico.CriarAsync(dados, ct);
        return DaRecepcao.Traduzir(r, $"{nome} incluída nas especialidades.", Campos, r.Valor);
    }

    public async Task<ResultadoDaAcao> AtivarAsync(Guid especialidadeId, bool ativa, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.DefinirAtivaAsync(especialidadeId, ativa, ct),
            ativa ? "Especialidade reativada." : "Especialidade desativada: sai da escolha; o que já foi gravado com ela continua.", Campos, especialidadeId);

    public async Task<CatalogoNaTela> CarregarCatalogoInicialAsync(CancellationToken ct = default)
    {
        var r = await servico.CarregarCatalogoInicialAsync(ct);
        var resumo = r.Sucesso ? r.Valor : null;
        var feito = resumo is null ? string.Empty : $"Catálogo carregado: {Plural(resumo.Criados, "criado", "criados")}, {Plural(resumo.JaExistiam, "já existia", "já existiam")}.";
        return new(DaRecepcao.Traduzir(r, feito, Campos), resumo);
    }

    private static string Plural(int n, string um, string varios) => $"{n} {(n == 1 ? um : varios)}";

    public async Task<ResultadoDaAcao> DispensarLigacaoAsync(Guid especialidadeId, bool dispensada, CancellationToken ct = default) =>
        DaRecepcao.Traduzir(await servico.DispensarLigacaoAsync(especialidadeId, dispensada, ct),
            dispensada ? "Dispensada: a especialidade fica sem profissional ligado." : "A especialidade volta a pedir quem atende.", Campos, especialidadeId);
}
