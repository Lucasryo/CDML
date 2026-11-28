using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A Equipe e o cadastro do profissional completo sobre <see cref="IServicoDoProfissionalCompleto"/>. Só tradução.</summary>
public sealed class ProfissionalCompletoSobreOMotor(IServicoDoProfissionalCompleto servico) : IProfissionalCompletoNaTela
{
    public Task<IReadOnlyList<MembroDaEquipe>> EquipeAsync(bool incluirInativos, CancellationToken ct = default) => servico.EquipeAsync(incluirInativos, ct);

    public Task<ProfissionalParaEditar?> LerAsync(Guid profissionalId, CancellationToken ct = default) => servico.LerAsync(profissionalId, ct);

    public Task<IReadOnlyList<GradeParaCopiar>> GradesParaCopiarAsync(CancellationToken ct = default) => servico.GradesParaCopiarAsync(ct);

    public Task<OpcoesDoAcesso?> OpcoesDoAcessoAsync(CancellationToken ct = default) => servico.OpcoesDoAcessoAsync(ct);

    public async Task<CadastroDoProfissionalGravado> SalvarAsync(DadosDoProfissionalCompleto dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var r = await servico.SalvarAsync(dados, ct);
        if (r.Sucesso && r.Valor is { } g)
            return new(ResultadoDaAcao.Feito(dados.ProfissionalId is null ? $"{g.Nome} cadastrado." : $"{g.Nome}: cadastro salvo.", g.ProfissionalId), g, null);
        return Recusa(r.Mensagem, r.Campo, r.Erros.Select(e => (e.Campo, e.Frase)).ToList());
    }

    public async Task<(ResultadoDaAcao Acao, AcessoCriado? Criado)> CriarAcessoAsync(string nome, string? email, Guid? perfilId, CancellationToken ct = default)
    {
        var r = await servico.CriarAcessoAsync(nome, email, perfilId, ct);
        return r.Sucesso && r.Valor is { } c ? (ResultadoDaAcao.Feito($"Acesso criado para {c.Nome}."), c) : (Traducao.Acao(r, string.Empty), null);
    }

    /// <summary>"agenda/turnos" vira o passo Agenda e o campo "Turnos"; sem campo, a frase fica no topo do passo.</summary>
    public static CadastroDoProfissionalGravado Recusa(string? mensagem, string? campo, IReadOnlyList<(string Campo, string Frase)> erros)
    {
        ArgumentNullException.ThrowIfNull(erros);
        var todos = erros.Count > 0 ? erros : campo is null ? [] : [(campo, mensagem ?? "Nada foi gravado.")];
        PassoDoProfissional? passo = null;
        var campos = new Dictionary<string, string>();
        foreach (var (c, frase) in todos)
        {
            var (p, nome) = Separar(c);
            passo ??= p;
            if (nome.Length > 0) campos[char.ToUpperInvariant(nome[0]) + nome[1..]] = frase;
        }

        passo ??= Separar(campo).Passo;
        var resumo = campos.Count == 0 ? mensagem ?? "Nada foi gravado." : "Nada foi gravado. Corrija o campo marcado.";
        return new(campos.Count == 0 ? ResultadoDaAcao.Recusado(resumo) : ResultadoDaAcao.Recusado(resumo, campos), null, passo);
    }

    private static (PassoDoProfissional? Passo, string Campo) Separar(string? campo)
    {
        if (string.IsNullOrEmpty(campo)) return (null, string.Empty);
        var i = campo.IndexOf('/', StringComparison.Ordinal);
        if (i < 0) return (null, campo);
        PassoDoProfissional? passo = campo[..i] switch
        {
            "quem" => PassoDoProfissional.QuemE,
            "agenda" => PassoDoProfissional.Agenda,
            "acesso" => PassoDoProfissional.Acesso,
            "valores" => PassoDoProfissional.Valores,
            _ => null,
        };
        return (passo, campo[(i + 1)..]);
    }
}
