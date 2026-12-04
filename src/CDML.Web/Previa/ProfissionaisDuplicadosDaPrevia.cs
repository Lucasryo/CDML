using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v111: os duplicados na prévia, em memória, com a MESMA regra de parecidos do motor (<see cref="ProfissionaisParecidos"/>). Juntar
/// desativa o que sai e passa o acesso; as contagens são do que a prévia guarda (acesso, preço e repasse).
/// </summary>
public sealed class ProfissionaisDuplicadosDaPrevia(EquipeDaPrevia e, IProfissionaisDaClinica profissionais, IUsuarioAtual usuario) : IProfissionaisDuplicados
{
    private bool Master => usuario.Pode(PermissoesDoAcesso.Gerenciar);

    public async Task<IReadOnlyList<ProfissionalParecido>> ParecidosAsync(string? nome, string? conselho, string? numero, string? uf, Guid? exceto = null, CancellationToken ct = default)
    {
        var lista = await profissionais.ListarAsync(true, ct);
        lock (e.Trava)
        {
            return lista.Where(p => p.ProfissionalId != exceto && !e.Juntados.ContainsKey(p.ProfissionalId))
                .Select(p => (P: p, Grau: ProfissionaisParecidos.Comparar(nome, conselho, numero, uf, p.Nome, p.Conselho, p.NumeroNoConselho, p.UfDoConselho)))
                .Where(x => x.Grau != SemelhancaDeProfissional.Nenhuma).OrderByDescending(x => x.Grau)
                .Select(x => new ProfissionalParecido(x.P.ProfissionalId, x.P.Nome, Registro(x.P), x.P.Ativo, 0, e.Ligados.ContainsKey(x.P.ProfissionalId),
                    x.Grau == SemelhancaDeProfissional.MesmoRegistro)).ToList();
        }
    }

    public async Task<IReadOnlyList<ParDeDuplicados>> PossiveisDuplicadosAsync(CancellationToken ct = default)
    {
        var lista = (await profissionais.ListarAsync(true, ct)).ToList();
        lock (e.Trava)
        {
            var vivos = lista.Where(p => !e.Juntados.ContainsKey(p.ProfissionalId)).ToList();
            var pares = new List<ParDeDuplicados>();
            foreach (var a in vivos.Where(p => p.Ativo))
            {
                var outro = vivos.Where(b => b.ProfissionalId != a.ProfissionalId && !e.Diferentes.Contains(Par(a.ProfissionalId, b.ProfissionalId))
                        && ProfissionaisParecidos.Comparar(a.Nome, a.Conselho, a.NumeroNoConselho, a.UfDoConselho, b.Nome, b.Conselho, b.NumeroNoConselho, b.UfDoConselho) != SemelhancaDeProfissional.Nenhuma)
                    .OrderByDescending(b => b.Ativo).FirstOrDefault();
                if (outro is not null) pares.Add(new ParDeDuplicados(a.ProfissionalId, outro.ProfissionalId, outro.Nome));
            }

            return pares;
        }
    }

    public async Task<Resultado<PrevisaoDaJuncao>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default)
    {
        if (!Master) return Resultado.Falha<PrevisaoDaJuncao>("Juntar profissionais é de quem administra os acessos (o Master).", null, MotivoDaFalha.SemPermissao);
        var lista = await profissionais.ListarAsync(true, ct);
        if (lista.FirstOrDefault(p => p.ProfissionalId == ficaId) is not { } fica || lista.FirstOrDefault(p => p.ProfissionalId == saiId) is not { } sai || ficaId == saiId)
            return Resultado.Falha<PrevisaoDaJuncao>("O cadastro não foi encontrado: recarregue a tela.", "profissional");
        lock (e.Trava)
        {
            var passam = new List<(string, int)>();
            var avisos = new List<string>();
            if (e.Ligados.ContainsKey(saiId))
            {
                if (e.Ligados.ContainsKey(ficaId)) avisos.Add($"Os dois têm acesso. O de {fica.Nome} continua; o outro login deixa de ser de profissional: desative-o em Acessos se não for mais usado.");
                else passam.Add(("acesso ao sistema", 1));
            }

            if (e.ComPreco.Contains(saiId) && !e.ComPreco.Contains(ficaId)) passam.Add(("preços do particular", 1));
            if (e.ComRepasse.Contains(saiId) && !e.ComRepasse.Contains(ficaId)) passam.Add(("regras de repasse", 1));
            if (!fica.Ativo) avisos.Add($"{fica.Nome} está desativado: volta a ficar ativo.");
            return Resultado.Ok(new PrevisaoDaJuncao(ficaId, fica.Nome, Registro(fica), saiId, sai.Nome, Registro(sai), passam, avisos,
                e.Juntados.ContainsKey(saiId) ? $"O cadastro de {sai.Nome} já foi juntado em outro." : null));
        }
    }

    public async Task<Resultado> JuntarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default)
    {
        var previsao = await PreverAsync(ficaId, saiId, ct);
        if (!previsao.Sucesso) return Resultado.Falha(previsao.Mensagem ?? "Nada foi juntado.", previsao.Campo);
        if (previsao.Valor!.Impedimento is { } impedimento) return Resultado.Falha(impedimento, "profissional");
        if (string.IsNullOrWhiteSpace(motivo)) return Resultado.Falha("Diga por que são a mesma pessoa (por exemplo: cadastrado de novo junto com o login).", "motivo");
        await profissionais.DefinirAtivoAsync(saiId, false, ct);
        if (!previsao.Valor.Avisos.All(a => !a.Contains("desativado", StringComparison.Ordinal))) await profissionais.DefinirAtivoAsync(ficaId, true, ct);
        lock (e.Trava)
        {
            if (e.Ligados.Remove(saiId, out var u) && !e.Ligados.ContainsKey(ficaId)) e.Ligados[ficaId] = u;
            if (e.ComPreco.Remove(saiId)) e.ComPreco.Add(ficaId);
            if (e.ComRepasse.Remove(saiId)) e.ComRepasse.Add(ficaId);
            e.Juntados[saiId] = ficaId;
        }

        return Resultado.Ok();
    }

    public Task<Resultado> SaoPessoasDiferentesAsync(Guid profissionalId, Guid outroId, CancellationToken ct = default)
    {
        lock (e.Trava) e.Diferentes.Add(Par(profissionalId, outroId));
        return Task.FromResult(Resultado.Ok());
    }

    internal static (Guid, Guid) Par(Guid a, Guid b) => a.CompareTo(b) <= 0 ? (a, b) : (b, a);

    private static string Registro(CDML.Aplicacao.Faturamento.ItemDeProfissional p) => $"{p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}";
}
